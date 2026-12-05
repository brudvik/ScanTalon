using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Infrastructure.Remote;

/// <summary>A request to the local API.</summary>
/// <param name="Method">GET or POST.</param>
/// <param name="Path">The path, without the query, such as <c>/scan</c>.</param>
/// <param name="Body">The body as text; empty when there is none.</param>
public sealed record LocalApiRequest(string Method, string Path, string Body);

/// <summary>An answer of the local API.</summary>
/// <param name="Status">The HTTP status.</param>
/// <param name="ContentType">The type of the body.</param>
/// <param name="Body">The body.</param>
/// <param name="FileName">For a file: its name, sent as Content-Disposition.</param>
public sealed record LocalApiResponse(int Status, string ContentType, byte[] Body, string? FileName = null)
{
    /// <summary>A JSON answer.</summary>
    public static LocalApiResponse Json(int status, string json) => new(status, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json));

    /// <summary>A JSON error, <c>{"error": "..."}</c>, with a machine-readable word such as "busy".</summary>
    public static LocalApiResponse Error(int status, string error) => Json(status, $$"""{"error":"{{error}}"}""");
}

/// <summary>
/// A very small HTTP server on the loopback addresses through which other programs on this computer control
/// ScanTalon: Stream Deck, Power Automate Desktop, scripts. Every request must carry the key, as
/// <c>Authorization: Bearer &lt;key&gt;</c> or <c>X-ScanTalon-Key</c>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="HttpListener"/> needs an administrator to reserve its address, so the requests are read from a
/// <see cref="TcpListener"/>, as for the scanner's events: one request per connection, closed after the answer.
/// Only what the API needs is understood: a body by Content-Length, of at most <see cref="MaxRequest"/> bytes.
/// A chunked body is refused with 411 rather than read as empty, which would scan with the wrong profile.
/// </para>
/// <para>
/// Only the loopback addresses are listened on, so nothing on the network can reach it. A web page in a browser
/// on this computer could, so the key is required, the Host header must be localhost (against DNS
/// rebinding), and no CORS headers are sent, so a page's script cannot read an answer or send the key.
/// </para>
/// <para>
/// Both 127.0.0.1 and [::1] are listened on, with the address for this socket alone: if another program
/// already holds either, the API does not start, rather than leave that program to receive the key from
/// every client that tries "localhost" there first. Only a computer without IPv6 does without [::1].
/// </para>
/// </remarks>
public sealed class LocalApiServer : IDisposable
{
    /// <summary>The largest request read, headers and body together.</summary>
    internal const int MaxRequest = 64 * 1024;

    private readonly List<TcpListener> _listeners = [];
    private readonly CancellationTokenSource _stop = new();
    private readonly byte[] _key;
    private readonly Func<LocalApiRequest, Task<LocalApiResponse>> _handle;
    private readonly ILogger _logger;

    /// <summary>Starts listening on 127.0.0.1 and [::1] at <paramref name="port"/>.</summary>
    /// <exception cref="SocketException">The port is taken.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The port is not 1–65535.</exception>
    public LocalApiServer(int port, string key, Func<LocalApiRequest, Task<LocalApiResponse>> handle, ILogger logger)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, IPEndPoint.MaxPort);
        _key = Encoding.UTF8.GetBytes(key);
        _handle = handle;
        _logger = logger;
        foreach (var address in new[] { IPAddress.Loopback, IPAddress.IPv6Loopback })
        {
            var listener = new TcpListener(address, port) { ExclusiveAddressUse = true };
            try
            {
                listener.Start();
            }
            catch (SocketException ex) when (address.Equals(IPAddress.IPv6Loopback) && ex.SocketErrorCode == SocketError.AddressFamilyNotSupported)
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

    /// <summary>The port listened on; the one asked for, or the one Windows chose for port 0 in tests.</summary>
    internal int Port => ((IPEndPoint)_listeners[0].LocalEndpoint).Port;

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
                var (request, headers, refused) = await ReadAsync(stream, timeout.Token);
                response = refused ?? (!IsLocalHost(headers) ? LocalApiResponse.Error(403, "host")
                    : !HasKey(headers) ? LocalApiResponse.Error(401, "key")
                    : await _handle(request!));
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or SocketException)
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

    /// <summary>
    /// The request line, the headers and the body (by Content-Length); or, for a request the API does not
    /// take, the answer that says why (400, 411 or 413) and no request.
    /// </summary>
    private static async Task<(LocalApiRequest? Request, Dictionary<string, string> Headers, LocalApiResponse? Refused)> ReadAsync(
        Stream stream, CancellationToken cancellationToken)
    {
        var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int end;
        while ((end = buffer.GetBuffer().AsSpan(0, (int)buffer.Length).IndexOf("\r\n\r\n"u8)) < 0)
        {
            if (buffer.Length > MaxRequest) return (null, [], LocalApiResponse.Error(413, "too large"));
            var read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0) return (null, [], LocalApiResponse.Error(400, "bad request"));
            buffer.Write(chunk, 0, read);
        }
        var lines = Encoding.ASCII.GetString(buffer.GetBuffer(), 0, end).Split("\r\n");
        var headers = lines.Skip(1).Select(l => l.Split(':', 2)).Where(p => p.Length == 2)
            .GroupBy(p => p[0].Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First()[1].Trim(), StringComparer.OrdinalIgnoreCase);
        var start = lines[0].Split(' ');
        if (start.Length < 3 || !start[1].StartsWith('/')) return (null, headers, LocalApiResponse.Error(400, "bad request"));
        if (headers.ContainsKey("Transfer-Encoding")) return (null, headers, LocalApiResponse.Error(411, "length required"));

        var length = 0;
        if (headers.TryGetValue("Content-Length", out var given)
            && !int.TryParse(given, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out length))
            return (null, headers, LocalApiResponse.Error(400, "bad length"));
        if (length > MaxRequest) return (null, headers, LocalApiResponse.Error(413, "too large"));
        while (buffer.Length - end - 4 < length)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0) return (null, headers, LocalApiResponse.Error(400, "body cut short"));
            buffer.Write(chunk, 0, read);
        }
        var body = Encoding.UTF8.GetString(buffer.GetBuffer(), end + 4, length);
        return (new LocalApiRequest(start[0].ToUpperInvariant(), start[1].Split('?')[0], body), headers, null);
    }

    /// <summary>The request names this computer itself: localhost, 127.0.0.1 or [::1], with or without the port.</summary>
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
