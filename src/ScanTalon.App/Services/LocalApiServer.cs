using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;

namespace ScanTalon.App.Services;

/// <summary>A request to the local API.</summary>
/// <param name="Method">GET or POST.</param>
/// <param name="Path">The path, without the query, such as <c>/scan</c>.</param>
/// <param name="Body">The body as text; empty when there is none.</param>
internal sealed record LocalApiRequest(string Method, string Path, string Body);

/// <summary>An answer of the local API.</summary>
/// <param name="Status">The HTTP status.</param>
/// <param name="ContentType">The type of the body.</param>
/// <param name="Body">The body.</param>
/// <param name="FileName">For a file: its name, sent as Content-Disposition.</param>
internal sealed record LocalApiResponse(int Status, string ContentType, byte[] Body, string? FileName = null)
{
    /// <summary>A JSON answer.</summary>
    public static LocalApiResponse Json(int status, string json) => new(status, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json));

    /// <summary>A JSON error, <c>{"error": "..."}</c>, with a machine-readable word such as "busy".</summary>
    public static LocalApiResponse Error(int status, string error) => Json(status, $$"""{"error":"{{error}}"}""");
}

/// <summary>
/// A very small HTTP server on 127.0.0.1 through which other programs on this computer control ScanTalon:
/// Stream Deck, Home Assistant, Power Automate Desktop, scripts. Every request must carry the key, as
/// <c>Authorization: Bearer &lt;key&gt;</c> or <c>X-ScanTalon-Key</c>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="HttpListener"/> needs an administrator to reserve its address, so the requests are read from a
/// <see cref="TcpListener"/>, as for the scanner's events: one request per connection, closed after the answer.
/// </para>
/// <para>
/// Only the loopback addresses are listened on, so nothing on the network can reach it. A web page in a browser
/// on this computer could, so the key is required, the Host header must be localhost (against DNS
/// rebinding), and no CORS headers are sent, so a page's script cannot read an answer or send the key.
/// </para>
/// </remarks>
internal sealed class LocalApiServer : IDisposable
{
    private const int MaxRequest = 64 * 1024;

    private readonly List<TcpListener> _listeners = [];
    private readonly CancellationTokenSource _stop = new();
    private readonly byte[] _key;
    private readonly Func<LocalApiRequest, Task<LocalApiResponse>> _handle;
    private readonly ILogger _logger;

    /// <summary>
    /// Starts listening on 127.0.0.1 and [::1] at <paramref name="port"/>: "localhost" is ::1 first for many
    /// programs (Windows PowerShell among them), which would otherwise be refused.
    /// </summary>
    /// <exception cref="SocketException">The port is taken on 127.0.0.1.</exception>
    public LocalApiServer(int port, string key, Func<LocalApiRequest, Task<LocalApiResponse>> handle, ILogger logger)
    {
        _key = Encoding.UTF8.GetBytes(key);
        _handle = handle;
        _logger = logger;
        foreach (var address in new[] { IPAddress.Loopback, IPAddress.IPv6Loopback })
        {
            var listener = new TcpListener(address, port);
            try
            {
                listener.Start();
            }
            catch (SocketException) when (address.Equals(IPAddress.IPv6Loopback))
            {
                // No IPv6 on this computer: 127.0.0.1 is enough.
                continue;
            }
            catch
            {
                Dispose();
                throw;
            }
            _listeners.Add(listener);
            _ = AcceptAsync(listener);
        }
    }

    /// <summary>Stops listening.</summary>
    public void Dispose()
    {
        _stop.Cancel();
        foreach (var listener in _listeners) listener.Stop();
    }

    private async Task AcceptAsync(TcpListener listener)
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(_stop.Token);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                return;
            }
            _ = ServeAsync(client);
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            var stream = client.GetStream();
            LocalApiResponse response;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                var (request, headers) = await ReadAsync(stream, timeout.Token);
                response = request is null ? LocalApiResponse.Error(400, "bad request")
                    : !IsLocalHost(headers) ? LocalApiResponse.Error(403, "host")
                    : !HasKey(headers) ? LocalApiResponse.Error(401, "key")
                    : await _handle(request);
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or SocketException or FormatException)
            {
                _logger.LogDebug(ex, "Could not read a request to the local API");
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "The local API failed");
                response = LocalApiResponse.Error(500, "failed");
            }

            var head = new StringBuilder($"HTTP/1.1 {response.Status} {(response.Status < 300 ? "OK" : "Error")}\r\n")
                .Append($"Content-Type: {response.ContentType}\r\nContent-Length: {response.Body.Length}\r\nConnection: close\r\n");
            if (response.FileName is { } name) head.Append($"Content-Disposition: attachment; filename*=UTF-8''{Uri.EscapeDataString(name)}\r\n");
            try
            {
                await stream.WriteAsync(Encoding.ASCII.GetBytes(head.Append("\r\n").ToString()));
                await stream.WriteAsync(response.Body);
            }
            catch (Exception ex) when (ex is IOException or SocketException)
            {
                // The caller went away.
            }
        }
    }

    /// <summary>The request line, the headers and the body (by Content-Length); null for a request that is not HTTP.</summary>
    private static async Task<(LocalApiRequest? Request, Dictionary<string, string> Headers)> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int end;
        while ((end = buffer.GetBuffer().AsSpan(0, (int)buffer.Length).IndexOf("\r\n\r\n"u8)) < 0)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0 || buffer.Length > MaxRequest) return (null, []);
            buffer.Write(chunk, 0, read);
        }
        var lines = Encoding.ASCII.GetString(buffer.GetBuffer(), 0, end).Split("\r\n");
        var headers = lines.Skip(1).Select(l => l.Split(':', 2)).Where(p => p.Length == 2)
            .GroupBy(p => p[0].Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First()[1].Trim(), StringComparer.OrdinalIgnoreCase);
        var start = lines[0].Split(' ');
        if (start.Length < 3) return (null, headers);

        var length = headers.TryGetValue("Content-Length", out var given) ? int.Parse(given, System.Globalization.CultureInfo.InvariantCulture) : 0;
        if (length is < 0 or > MaxRequest) return (null, headers);
        while (buffer.Length - end - 4 < length)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0) break;
            buffer.Write(chunk, 0, read);
        }
        var body = Encoding.UTF8.GetString(buffer.GetBuffer(), end + 4, (int)Math.Min(length, buffer.Length - end - 4));
        return (new LocalApiRequest(start[0].ToUpperInvariant(), start[1].Split('?')[0], body), headers);
    }

    /// <summary>The request names this computer itself: localhost or 127.0.0.1, with or without the port.</summary>
    private static bool IsLocalHost(Dictionary<string, string> headers) =>
        headers.TryGetValue("Host", out var host) && HostName(host) is "localhost" or "127.0.0.1" or "[::1]";

    /// <summary>The host of a Host header without its port: "[::1]:47110" gives "[::1]", "localhost:47110" gives "localhost".</summary>
    private static string HostName(string host)
    {
        var end = host.StartsWith('[') ? host.IndexOf(']') + 1 : host.IndexOf(':');
        return (end > 0 ? host[..end] : host).ToLowerInvariant();
    }

    /// <summary>The request carries the key, compared in constant time.</summary>
    private bool HasKey(Dictionary<string, string> headers)
    {
        var given = headers.TryGetValue("X-ScanTalon-Key", out var key) ? key
            : headers.TryGetValue("Authorization", out var authorization) && authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? authorization[7..].Trim()
            : null;
        return given is not null && _key.Length > 0 && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), _key);
    }
}
