using System.Net;
using System.Net.Sockets;
using System.Text;
using ScanTalon.Infrastructure.Remote;
using Microsoft.Extensions.Logging.Abstractions;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// The local API's door: only with the key, only for "localhost" (against DNS rebinding), only bodies it can
/// read; and it never starts beside another program that holds one of its addresses.
/// </summary>
public sealed class LocalApiServerTests : IDisposable
{
    private const string Key = "testkey";

    private readonly List<LocalApiRequest> _received = [];
    private readonly LocalApiServer _server;

    /// <summary>Starts a server on a free port that answers 200 with the body it got.</summary>
    public LocalApiServerTests()
    {
        _server = new LocalApiServer(FreePort(), Key, request =>
        {
            lock (_received) _received.Add(request);
            return Task.FromResult(LocalApiResponse.Json(200, $$"""{"got":"{{request.Method}} {{request.Path}}"}"""));
        }, NullLogger.Instance);
    }

    [Fact]
    public async Task A_request_with_the_key_reaches_the_handler_with_its_body()
    {
        var answer = await SendAsync($"POST /scan?x=1 HTTP/1.1\r\nHost: localhost:{_server.Port}\r\nAuthorization: Bearer {Key}\r\nContent-Length: 7\r\n\r\n{{\"a\":1}}");
        Assert.StartsWith("HTTP/1.1 200", answer);
        Assert.Contains("POST /scan", answer);
        Assert.Equal("{\"a\":1}", Assert.Single(_received).Body);
    }

    [Theory]
    [InlineData("Authorization: Bearer wrong\r\n", "401")]
    [InlineData("", "401")]
    [InlineData("X-ScanTalon-Key: testkey\r\n", "200")]
    public async Task Only_the_key_opens(string auth, string status)
    {
        var answer = await SendAsync($"GET /status HTTP/1.1\r\nHost: 127.0.0.1\r\n{auth}\r\n");
        Assert.StartsWith($"HTTP/1.1 {status}", answer);
    }

    [Theory]
    [InlineData("evil.example")]
    [InlineData("localhost.evil.example")]
    [InlineData("")]
    public async Task A_page_that_rebinds_its_own_name_to_this_computer_is_refused(string host)
    {
        var answer = await SendAsync($"GET /status HTTP/1.1\r\nHost: {host}\r\nX-ScanTalon-Key: {Key}\r\n\r\n");
        Assert.StartsWith("HTTP/1.1 403", answer);
        Assert.Empty(_received);
    }

    [Theory]
    [InlineData("Transfer-Encoding: chunked\r\n", "411")]
    [InlineData("Content-Length: abc\r\n", "400")]
    [InlineData("Content-Length: -5\r\n", "400")]
    [InlineData("Content-Length: 999999999\r\n", "413")]
    public async Task A_body_it_cannot_read_is_refused_rather_than_read_as_empty(string header, string status)
    {
        var answer = await SendAsync($"POST /scan HTTP/1.1\r\nHost: localhost\r\nX-ScanTalon-Key: {Key}\r\n{header}\r\n");
        Assert.StartsWith($"HTTP/1.1 {status}", answer);
        Assert.Empty(_received);
    }

    [Fact]
    public void It_does_not_start_beside_another_program_on_the_ipv6_loopback()
    {
        var port = FreePort();
        using var squatter = new Socket(AddressFamily.InterNetworkV6, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            squatter.Bind(new IPEndPoint(IPAddress.IPv6Loopback, port));
        }
        catch (SocketException)
        {
            return; // No IPv6 on this computer: nothing to squat.
        }
        squatter.Listen();
        Assert.Throws<SocketException>(() => new LocalApiServer(port, Key, _ => Task.FromResult(LocalApiResponse.Json(200, "{}")), NullLogger.Instance));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(70000)]
    public void A_port_outside_the_range_is_refused(int port) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new LocalApiServer(port, Key, _ => Task.FromResult(LocalApiResponse.Json(200, "{}")), NullLogger.Instance));

    /// <inheritdoc />
    public void Dispose() => _server.Dispose();

    private async Task<string> SendAsync(string request)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, _server.Port);
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(request));
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(15));
    }

    /// <summary>A port free on both loopback addresses right now.</summary>
    private static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }
}
