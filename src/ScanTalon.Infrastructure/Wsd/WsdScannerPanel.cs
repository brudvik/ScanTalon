using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using ScanTalon.Application.Abstractions;
using ScanTalon.Domain;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Infrastructure.Wsd;

/// <summary>
/// Puts ScanTalon on a network scanner's panel with WS-Scan, the same "Scan to computer" Windows itself
/// uses: the scanner lists every subscribed computer by name, and sends an event to the one picked.
/// </summary>
/// <remarks>
/// <para>
/// The steps: a WS-Discovery probe sent straight to the scanner gives the address of its device
/// endpoint; its metadata (WS-Transfer Get) gives the address of the scan service; a WS-Eventing
/// subscription to ScanAvailableEvent with a destination name puts the computer on the panel. The
/// subscription lasts an hour and is renewed every 40 minutes; disposing the handle unsubscribes.
/// </para>
/// <para>
/// When the event arrives, ScanTalon scans through eSCL as for any other scan, with the settings chosen
/// in the app; the WS-Scan job the scanner offers with the event is not used.
/// </para>
/// </remarks>
internal sealed class WsdScannerPanel(IHttpClientFactory httpFactory, ILogger<WsdScannerPanel> logger) : IScannerPanel
{
    /// <summary>The name of the HTTP client for WSD requests: short timeouts, as the device is on the local network.</summary>
    public const string HttpClientName = "wsd";

    private const string Expires = "PT1H";
    private static readonly TimeSpan RenewEvery = TimeSpan.FromMinutes(40);

    /// <inheritdoc />
    public async Task<IAsyncDisposable> OfferAsync(string host, IReadOnlyList<PanelDestination> destinations, Func<string, Task> pressed, CancellationToken cancellationToken)
    {
        if (destinations.Count == 0) throw new ArgumentException("At least one destination is needed.", nameof(destinations));
        var http = httpFactory.CreateClient(HttpClientName);
        var address = await ResolveAsync(host, cancellationToken);
        var (device, xaddr) = await ProbeAsync(address, host, cancellationToken);
        var (service, serviceHeaders) = await FindScanServiceAsync(http, xaddr, device, host, cancellationToken);

        // One context per entry, unique to this offer, so an event for another computer (or an older offer) is ignored.
        var prefix = "ScanTalon-" + Guid.NewGuid().ToString("N") + "-";
        var contexts = destinations.Select((d, i) => (d.DisplayName, Context: prefix + i)).ToList();
        var identifier = "urn:uuid:" + Guid.NewGuid();
        var server = new WsdEventServer(LocalAddressFor(address), message => OnEventAsync(message, prefix, destinations, pressed), logger);
        try
        {
            var notifyTo = $"http://{server.Endpoint}/{Guid.NewGuid():N}";
            var answer = await WsdSoap.PostAsync(http, service, WsdSoap.Subscribe(service.ToString(), serviceHeaders, notifyTo, identifier, contexts, Expires), cancellationToken);
            var (managerAddress, managerHeaders) = SubscriptionManager(answer, service);
            logger.LogInformation("On the panel of {Host} as {Names}, events to {NotifyTo}", host, string.Join(", ", contexts.Select(c => c.DisplayName)), notifyTo);
            return new Offer(http, server, managerAddress, managerHeaders, logger);
        }
        catch (Exception ex) when (ex is HttpRequestException or XmlException or UriFormatException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            server.Dispose();
            logger.LogWarning(ex, "{Host} refused the Scan to computer subscription", host);
            throw new DomainException(ErrorCode.ScannerPanelNotSupported, host);
        }
        catch
        {
            server.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Where to renew and end the subscription, and the headers that name it, from the answer to Subscribe.
    /// </summary>
    /// <remarks>
    /// The address is taken with the scan service's host: a scanner may name an address of an internal
    /// network of its own there (one answers with 192.168.223.1), which this computer cannot reach.
    /// Devices put the identifier in ReferenceProperties (the older form) or ReferenceParameters.
    /// </remarks>
    /// <param name="answer">The SubscribeResponse.</param>
    /// <param name="service">The scan service the subscription was made with.</param>
    internal static (Uri Address, string Headers) SubscriptionManager(XDocument answer, Uri service)
    {
        var manager = WsdSoap.Find(answer, "SubscriptionManager");
        var address = Uri.TryCreate(manager is null ? null : WsdSoap.Find(manager, "Address")?.Value.Trim(), UriKind.Absolute, out var given)
            ? new UriBuilder(given) { Host = service.Host }.Uri
            : service;
        var reference = manager?.Elements().FirstOrDefault(e => e.Name.LocalName is "ReferenceProperties" or "ReferenceParameters");
        return (address, WsdSoap.Headers(reference));
    }

    /// <summary>A ScanAvailableEvent for one of this computer's entries: tells the app which, and it starts the scan.</summary>
    private async Task OnEventAsync(XDocument message, string prefix, IReadOnlyList<PanelDestination> destinations, Func<string, Task> pressed)
    {
        var scanEvent = WsdSoap.Find(message, "ScanAvailableEvent");
        var context = scanEvent is null ? null : WsdSoap.Find(scanEvent, "ClientContext")?.Value.Trim();
        if (context is null || !context.StartsWith(prefix, StringComparison.Ordinal)
            || !int.TryParse(context[prefix.Length..], System.Globalization.CultureInfo.InvariantCulture, out var index) || index < 0 || index >= destinations.Count)
            return;
        logger.LogInformation("{Name} was picked on the scanner's panel", destinations[index].DisplayName);
        await pressed(destinations[index].Key);
    }

    private static async Task<IPAddress> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        if (IPAddress.TryParse(host.Trim('[', ']'), out var ip)) return ip;
        var addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
        return addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? addresses.FirstOrDefault()
               ?? throw new DomainException(ErrorCode.ScannerUnreachable, host);
    }

    /// <summary>The local address the scanner is reached from (the right one when the computer has several networks).</summary>
    private static IPAddress LocalAddressFor(IPAddress scanner)
    {
        using var socket = new Socket(scanner.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
        socket.Connect(scanner, 3702); // UDP: no packet is sent, the route is only looked up
        return ((IPEndPoint)socket.LocalEndPoint!).Address;
    }

    /// <summary>Asks the scanner itself (port 3702) for its WSD endpoint and service address.</summary>
    private static async Task<(string Device, Uri XAddr)> ProbeAsync(IPAddress address, string host, CancellationToken cancellationToken)
    {
        using var udp = new UdpClient(address.AddressFamily);
        var probe = Encoding.UTF8.GetBytes(WsdSoap.Probe());
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            // UDP may lose a packet; ask twice before giving up.
            for (var attempt = 0; attempt < 2; attempt++)
            {
                await udp.SendAsync(probe, new IPEndPoint(address, 3702), timeout.Token);
                using var wait = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
                wait.CancelAfter(TimeSpan.FromSeconds(2));
                try
                {
                    var reply = await udp.ReceiveAsync(wait.Token);
                    var doc = XDocument.Parse(Encoding.UTF8.GetString(reply.Buffer));
                    if (WsdSoap.Find(doc, "Types")?.Value.Contains("ScanDeviceType", StringComparison.Ordinal) != true) break;
                    var device = WsdSoap.Find(doc, "Address")?.Value;
                    var xaddr = WsdSoap.Find(doc, "XAddrs")?.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                        .FirstOrDefault(x => Uri.TryCreate(x, UriKind.Absolute, out var u) && u.HostNameType != UriHostNameType.IPv6);
                    if (device is not null && xaddr is not null) return (device, new Uri(xaddr));
                }
                catch (OperationCanceledException) when (!timeout.IsCancellationRequested)
                {
                    // No answer within two seconds: ask once more.
                }
            }
        }
        catch (Exception ex) when (ex is SocketException or XmlException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // Falls through to "not supported": a scanner without WSD does not answer the probe.
        }
        throw new DomainException(ErrorCode.ScannerPanelNotSupported, host);
    }

    /// <summary>Reads the device's metadata and returns the scan service's address and the headers it wants echoed.</summary>
    private static async Task<(Uri Address, string Headers)> FindScanServiceAsync(HttpClient http, Uri xaddr, string device, string host, CancellationToken cancellationToken)
    {
        try
        {
            var metadata = await WsdSoap.PostAsync(http, xaddr, WsdSoap.GetMetadata(device), cancellationToken);
            var hosted = metadata.Descendants().Where(e => e.Name.LocalName == "Hosted")
                .FirstOrDefault(h => WsdSoap.Find(h, "Types")?.Value.Contains("ScannerServiceType", StringComparison.Ordinal) == true);
            var endpoint = hosted is null ? null : WsdSoap.Find(hosted, "EndpointReference");
            if (endpoint is not null && Uri.TryCreate(WsdSoap.Find(endpoint, "Address")?.Value.Trim(), UriKind.Absolute, out var address))
            {
                var reference = endpoint.Elements().FirstOrDefault(e => e.Name.LocalName is "ReferenceProperties" or "ReferenceParameters");
                return (address, WsdSoap.Headers(reference));
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or XmlException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // Falls through to "not supported".
        }
        throw new DomainException(ErrorCode.ScannerPanelNotSupported, host);
    }

    /// <summary>A subscription: renewed in the background, ended on dispose.</summary>
    private sealed class Offer : IAsyncDisposable
    {
        private readonly HttpClient _http;
        private readonly WsdEventServer _server;
        private readonly Uri _manager;
        private readonly string _headers;
        private readonly ILogger _logger;
        private readonly CancellationTokenSource _stop = new();

        /// <summary>Starts renewing the subscription in the background.</summary>
        public Offer(HttpClient http, WsdEventServer server, Uri manager, string headers, ILogger logger)
        {
            (_http, _server, _manager, _headers, _logger) = (http, server, manager, headers, logger);
            _ = RenewAsync();
        }

        private async Task RenewAsync()
        {
            try
            {
                while (true)
                {
                    await Task.Delay(RenewEvery, _stop.Token);
                    try
                    {
                        await WsdSoap.PostAsync(_http, _manager, WsdSoap.Renew(_manager.ToString(), _headers, Expires), _stop.Token);
                    }
                    catch (Exception ex) when (ex is HttpRequestException or XmlException or TaskCanceledException && !_stop.IsCancellationRequested)
                    {
                        // The scanner may have restarted; the app offers again when the scanner is chosen anew.
                        _logger.LogWarning(ex, "Renewing the Scan to computer subscription failed");
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Disposed.
            }
        }

        /// <summary>Takes ScanTalon off the panel; a scanner that does not answer drops it when the subscription expires.</summary>
        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                await WsdSoap.PostAsync(_http, _manager, WsdSoap.Unsubscribe(_manager.ToString(), _headers), timeout.Token);
            }
            catch (Exception ex) when (ex is HttpRequestException or XmlException or OperationCanceledException)
            {
                _logger.LogInformation(ex, "Unsubscribing from the scanner's panel failed; it expires by itself");
            }
            _server.Dispose();
            _stop.Dispose();
        }
    }
}
