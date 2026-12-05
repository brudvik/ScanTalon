using System.Xml.Linq;
using ScanTalon.Infrastructure.Wsd;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// "Scan to computer" (WS-Scan): the messages ScanTalon sends, and reading a real scanner's answer to
/// a subscription, which names an address of the scanner's own internal network.
/// </summary>
public class WsdTests
{
    /// <summary>The answer of a real network MFP to Subscribe, shortened.</summary>
    private const string SubscribeResponse = """
        <SOAP-ENV:Envelope xmlns:SOAP-ENV="http://www.w3.org/2003/05/soap-envelope" xmlns:addressing="http://schemas.xmlsoap.org/ws/2004/08/addressing" xmlns:UNS1="http://www.microsoft.com/windows/test/testdevice/11/2005" xmlns:wse="http://schemas.xmlsoap.org/ws/2004/08/eventing" xmlns:wscn="http://schemas.microsoft.com/windows/2006/08/wdp/scan">
          <SOAP-ENV:Header><addressing:Action>http://schemas.xmlsoap.org/ws/2004/08/eventing/SubscribeResponse</addressing:Action></SOAP-ENV:Header>
          <SOAP-ENV:Body><wse:SubscribeResponse>
            <wse:SubscriptionManager>
              <addressing:Address>http://192.168.223.1:53048</addressing:Address>
              <addressing:ReferenceProperties>
                <UNS1:ServiceIdentifier>uri:scan</UNS1:ServiceIdentifier>
                <wse:Identifier>urn:uuid:64906e77-a083-4a2a-aa81-4fb5ca473caf</wse:Identifier>
              </addressing:ReferenceProperties>
            </wse:SubscriptionManager>
            <wse:Expires>PT1H</wse:Expires>
            <wscn:DestinationResponses><wscn:DestinationResponse>
              <wscn:ClientContext>ScanTalon-1</wscn:ClientContext><wscn:DestinationToken>Token1</wscn:DestinationToken>
            </wscn:DestinationResponse></wscn:DestinationResponses>
          </wse:SubscribeResponse></SOAP-ENV:Body>
        </SOAP-ENV:Envelope>
        """;

    [Fact]
    public void The_subscription_is_managed_at_the_scanners_own_host_with_its_reference_properties()
    {
        var (address, headers) = WsdScannerPanel.SubscriptionManager(XDocument.Parse(SubscribeResponse), new Uri("http://192.168.1.119:53048/"));

        Assert.Equal(new Uri("http://192.168.1.119:53048/"), address);
        Assert.Contains("uri:scan</UNS1:ServiceIdentifier>", headers);
        Assert.Contains("urn:uuid:64906e77-a083-4a2a-aa81-4fb5ca473caf</wse:Identifier>", headers);
    }

    [Fact]
    public void Every_namespace_is_declared_on_the_envelope_and_the_messages_are_valid_xml()
    {
        // One scanner ignores a probe whose prefixes are declared on an inner element.
        foreach (var message in new[]
                 {
                     WsdSoap.Probe(),
                     WsdSoap.Subscribe("http://s/", "", "http://pc:5000/x", "urn:uuid:1", [("ScanTalon (PC & co)", "ctx"), ("Receipt", "ctx2")], "PT1H"),
                     WsdSoap.Renew("http://s/", "", "PT1H"),
                     WsdSoap.Unsubscribe("http://s/", "")
                 })
        {
            var doc = XDocument.Parse(message);
            Assert.All(doc.Root!.Descendants(), e => Assert.DoesNotContain(e.Attributes(), a => a.IsNamespaceDeclaration));
        }
    }

    [Fact]
    public void The_destination_name_is_escaped() =>
        Assert.Contains("<sca:ClientDisplayName>A &amp; B</sca:ClientDisplayName>",
            WsdSoap.Subscribe("http://s/", "", "http://pc/", "urn:uuid:1", [("A & B", "c")], "PT1H"));
}
