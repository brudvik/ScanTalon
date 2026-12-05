using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Infrastructure.Wsd;

/// <summary>
/// A very small HTTP server that receives the scanner's events: the scanner posts a SOAP message to it
/// when the user picks this computer on its panel.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="HttpListener"/> would need an administrator to reserve a URL that other machines can
/// reach, so this reads the few requests itself from a <see cref="TcpListener"/>: one POST per event,
/// with a Content-Length (or chunked) body, answered with 202 Accepted and closed.
/// </para>
/// <para>
/// It listens on a port Windows picks, on the address the scanner is reached from. Windows Defender
/// Firewall asks once whether ScanTalon may accept connections; without that, the events do not arrive.
/// </para>
/// </remarks>
internal sealed class WsdEventServer : IDisposable
{
    /// <summary>A body larger than this is not an event and is not read.</summary>
    private const int MaxBody = 256 * 1024;

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly Func<XDocument, Task> _received;
    private readonly ILogger _logger;

    /// <summary>Starts listening on <paramref name="address"/>.</summary>
    /// <param name="address">The local address the scanner reaches this computer on.</param>
    /// <param name="received">Called with each message received.</param>
    /// <param name="logger">For messages that could not be read.</param>
    public WsdEventServer(IPAddress address, Func<XDocument, Task> received, ILogger logger)
    {
        _received = received;
        _logger = logger;
        _listener = new TcpListener(address, 0);
        _listener.Start();
        Endpoint = (IPEndPoint)_listener.LocalEndpoint;
        _ = AcceptAsync();
    }

    /// <summary>Where the server listens.</summary>
    public IPEndPoint Endpoint { get; }

    /// <summary>Stops listening.</summary>
    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        _stop.Dispose();
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                return;
            }
            _ = ServeAsync(client);
        }
    }

    /// <summary>Reads one request, answers it and passes its body on.</summary>
    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                var stream = client.GetStream();
                var body = await ReadRequestAsync(stream, timeout.Token);
                await stream.WriteAsync("HTTP/1.1 202 Accepted\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(), timeout.Token);
                if (body is not null) await _received(XDocument.Parse(body));
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or XmlException or SocketException or FormatException)
            {
                _logger.LogWarning(ex, "Could not read a message from the scanner");
            }
        }
    }

    /// <summary>The body of the request, or null when there is none.</summary>
    private static async Task<string?> ReadRequestAsync(Stream stream, CancellationToken cancellationToken)
    {
        var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int headerEnd;
        while ((headerEnd = IndexOf(buffer, "\r\n\r\n"u8)) < 0)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0 || buffer.Length > MaxBody) return null;
            buffer.Write(chunk, 0, read);
        }

        var headers = Encoding.ASCII.GetString(buffer.GetBuffer(), 0, headerEnd).Split("\r\n");
        var length = headers.Select(h => h.Split(':', 2)).Where(h => h.Length == 2 && h[0].Trim().Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
            .Select(h => int.Parse(h[1].Trim(), System.Globalization.CultureInfo.InvariantCulture)).FirstOrDefault(-1);
        var chunked = headers.Any(h => h.StartsWith("Transfer-Encoding:", StringComparison.OrdinalIgnoreCase) && h.Contains("chunked", StringComparison.OrdinalIgnoreCase));

        var bodyStart = headerEnd + 4;
        if (length > MaxBody) return null;
        // Read until the whole body is there: the length given, or the closing 0-chunk.
        while (length >= 0 ? buffer.Length - bodyStart < length : chunked && IndexOf(buffer, "\r\n0\r\n"u8, bodyStart) < 0)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0 || buffer.Length > MaxBody) break;
            buffer.Write(chunk, 0, read);
        }

        var raw = buffer.GetBuffer().AsSpan(bodyStart, (int)buffer.Length - bodyStart);
        var text = Encoding.UTF8.GetString(length >= 0 ? raw[..Math.Min(length, raw.Length)] : raw);
        if (chunked) text = Unchunk(text);
        return text.Length == 0 ? null : text;
    }

    /// <summary>Joins the parts of a chunked body.</summary>
    private static string Unchunk(string text)
    {
        var result = new StringBuilder();
        var at = 0;
        while (at < text.Length)
        {
            var lineEnd = text.IndexOf("\r\n", at, StringComparison.Ordinal);
            if (lineEnd < 0) break;
            var size = Convert.ToInt32(text[at..lineEnd].Split(';')[0].Trim(), 16);
            if (size == 0) break;
            result.Append(text, lineEnd + 2, Math.Min(size, text.Length - lineEnd - 2));
            at = lineEnd + 2 + size + 2;
        }
        return result.ToString();
    }

    private static int IndexOf(MemoryStream buffer, ReadOnlySpan<byte> pattern, int from = 0) =>
        buffer.Length <= from ? -1 : buffer.GetBuffer().AsSpan(from, (int)buffer.Length - from).IndexOf(pattern) is var i and >= 0 ? i + from : -1;
}
