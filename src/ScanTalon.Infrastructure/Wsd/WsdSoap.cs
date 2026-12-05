using System.Net.Http;
using System.Security;
using System.Text;
using System.Xml.Linq;

namespace ScanTalon.Infrastructure.Wsd;

/// <summary>
/// The SOAP messages of Web Services on Devices (WSD) that ScanTalon needs to appear on a scanner's
/// panel: WS-Discovery to find the device, WS-Transfer Get to find its scan service, and WS-Eventing to
/// subscribe to "Scan to computer" (WS-Scan's ScanAvailableEvent).
/// </summary>
/// <remarks>
/// The messages are written as text, as the few that are needed are short and fixed. Every namespace is
/// declared on the envelope, never on an inner element: scanners read these messages with simple parsers,
/// and at least one ignores a probe whose prefixes are declared further in. Answers are read with LINQ to
/// XML by local name, as devices differ in the prefixes they use.
/// </remarks>
internal static class WsdSoap
{
    /// <summary>WS-Addressing, as WSD uses it (the 2004 draft).</summary>
    public const string Addressing = "http://schemas.xmlsoap.org/ws/2004/08/addressing";
    /// <summary>WS-Eventing (the 2004 draft).</summary>
    public const string Eventing = "http://schemas.xmlsoap.org/ws/2004/08/eventing";
    /// <summary>WS-Scan, Microsoft's scan service for WSD.</summary>
    public const string Scan = "http://schemas.microsoft.com/windows/2006/08/wdp/scan";
    /// <summary>"Answer on the same connection".</summary>
    public const string Anonymous = "http://schemas.xmlsoap.org/ws/2004/08/addressing/role/anonymous";
    /// <summary>The event a scanner sends when the user picks a computer on its panel.</summary>
    public const string ScanAvailableEvent = Scan + "/ScanAvailableEvent";

    /// <summary>A WS-Discovery probe for scanners, sent straight to the device (not by multicast).</summary>
    public static string Probe() => Envelope("urn:schemas-xmlsoap-org:ws:2005:04:discovery",
        "http://schemas.xmlsoap.org/ws/2005/04/discovery/Probe", "",
        """<wsd:Probe><wsd:Types>wscn:ScanDeviceType</wsd:Types></wsd:Probe>""");

    /// <summary>Asks a device for its metadata, which lists its services and their addresses.</summary>
    public static string GetMetadata(string device) =>
        Envelope(device, "http://schemas.xmlsoap.org/ws/2004/09/transfer/Get", "", "");

    /// <summary>Subscribes to "Scan to computer" for the destinations on the panel.</summary>
    /// <param name="service">The scan service's address.</param>
    /// <param name="referenceHeaders">The service's reference properties, echoed as headers.</param>
    /// <param name="notifyTo">Where the scanner sends the event.</param>
    /// <param name="identifier">Ties the events and the subscription to this computer.</param>
    /// <param name="destinations">The names on the panel, each with the context sent back in its event, to recognise it.</param>
    /// <param name="expires">How long the subscription lasts, e.g. PT1H.</param>
    public static string Subscribe(string service, string referenceHeaders, string notifyTo, string identifier,
        IEnumerable<(string Name, string Context)> destinations, string expires) =>
        Envelope(service, Eventing + "/Subscribe", referenceHeaders,
            $"""<wse:Subscribe><wse:EndTo><wsa:Address>{Escape(notifyTo)}</wsa:Address><wsa:ReferenceParameters><wse:Identifier>{identifier}</wse:Identifier></wsa:ReferenceParameters></wse:EndTo><wse:Delivery Mode="{Eventing}/DeliveryModes/Push"><wse:NotifyTo><wsa:Address>{Escape(notifyTo)}</wsa:Address><wsa:ReferenceParameters><wse:Identifier>{identifier}</wse:Identifier></wsa:ReferenceParameters></wse:NotifyTo></wse:Delivery><wse:Expires>{expires}</wse:Expires><wse:Filter Dialect="http://schemas.xmlsoap.org/ws/2006/02/devprof/Action">{ScanAvailableEvent}</wse:Filter><sca:ScanDestinations>{string.Concat(destinations.Select(d => $"<sca:ScanDestination><sca:ClientDisplayName>{Escape(d.Name)}</sca:ClientDisplayName><sca:ClientContext>{Escape(d.Context)}</sca:ClientContext></sca:ScanDestination>"))}</sca:ScanDestinations></wse:Subscribe>""");

    /// <summary>Extends a subscription.</summary>
    public static string Renew(string manager, string managerHeaders, string expires) =>
        Envelope(manager, Eventing + "/Renew", managerHeaders, $"""<wse:Renew><wse:Expires>{expires}</wse:Expires></wse:Renew>""");

    /// <summary>Ends a subscription, which takes the destination off the panel.</summary>
    public static string Unsubscribe(string manager, string managerHeaders) =>
        Envelope(manager, Eventing + "/Unsubscribe", managerHeaders, $"""<wse:Unsubscribe/>""");

    /// <summary>Posts a message and returns the parsed answer.</summary>
    /// <exception cref="HttpRequestException">The device did not answer or answered with an error.</exception>
    public static async Task<XDocument> PostAsync(HttpClient http, Uri address, string message, CancellationToken cancellationToken)
    {
        using var content = new StringContent(message, Encoding.UTF8, "application/soap+xml");
        using var response = await http.PostAsync(address, content, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        // A SOAP fault comes with status 400 or 500 and says why; keep it for the log.
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"{(int)response.StatusCode}: {Shorten(body)}");
        return XDocument.Parse(body);
    }

    /// <summary>The first element with <paramref name="localName"/> anywhere below <paramref name="node"/>, ignoring its namespace.</summary>
    public static XElement? Find(XContainer node, string localName) =>
        node.Descendants().FirstOrDefault(e => e.Name.LocalName == localName);

    /// <summary>The children of a reference properties or parameters element, as header XML to echo back.</summary>
    public static string Headers(XElement? reference) =>
        reference is null ? "" : string.Concat(reference.Elements().Select(e => e.ToString(SaveOptions.DisableFormatting)));

    /// <summary>Text made safe to put inside an XML element.</summary>
    public static string Escape(string text) => SecurityElement.Escape(text) ?? "";

    private static string Shorten(string text) => text.Length <= 300 ? text : text[..300];

    private static string Envelope(string to, string action, string headers, string body) =>
        $"""<?xml version="1.0" encoding="utf-8"?><soap:Envelope xmlns:soap="http://www.w3.org/2003/05/soap-envelope" xmlns:wsa="{Addressing}" xmlns:wsd="http://schemas.xmlsoap.org/ws/2005/04/discovery" xmlns:wse="{Eventing}" xmlns:wscn="{Scan}" xmlns:sca="{Scan}"><soap:Header><wsa:To>{Escape(to)}</wsa:To><wsa:Action>{action}</wsa:Action><wsa:MessageID>urn:uuid:{Guid.NewGuid()}</wsa:MessageID><wsa:ReplyTo><wsa:Address>{Anonymous}</wsa:Address></wsa:ReplyTo>{headers}</soap:Header><soap:Body>{body}</soap:Body></soap:Envelope>""";
}
