using System.Xml;
using System.Xml.Linq;
using Equipment;
using Grpc.Core;

public static class Availability
{
    static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";
    static readonly XNamespace Ns = "urn:equipment";

    static IResult Reply(XElement content, int status = 200) => Results.Text(
        new XElement(Soap+"Envelope", new XAttribute(XNamespace.Xmlns+"s", Soap),
            new XElement(Soap+"Body", content)).ToString(), "text/xml", statusCode:status);

    static IResult Fault(string message, bool server = false) => Reply(new XElement(Soap+"Fault",
        new XElement("faultcode", server ? "s:Server" : "s:Client"), new XElement("faultstring", message)), 500);

    public static async Task<IResult> Query(HttpRequest request, Credits.CreditsClient client)
    {
        try
        {
            using var reader = XmlReader.Create(request.Body, new XmlReaderSettings
                { Async = true, MaxCharactersInDocument = 16384, DtdProcessing = DtdProcessing.Prohibit });
            var xml = await XDocument.LoadAsync(reader, LoadOptions.None, request.HttpContext.RequestAborted);
            var id = xml.Element(Soap+"Envelope")?.Element(Soap+"Body")?.Element(Ns+"GetAvailability")?.Element(Ns+"resourceId")?.Value;
            if (string.IsNullOrWhiteSpace(id)) return Fault("Expected GetAvailability and resourceId");
            var balance = await client.GetAvailabilityAsync(new Resource { ResourceId = id }, deadline:DateTime.UtcNow.AddSeconds(3));
            return Reply(new XElement(Ns+"GetAvailabilityResponse", new XElement(Ns+"availableCredits", balance.Remaining)));
        }
        catch (XmlException) { return Fault("Malformed XML"); }
        catch (RpcException e) when (e.StatusCode == StatusCode.NotFound) { return Fault("Unknown equipment"); }
        catch (RpcException) { return Fault("Credits unavailable", true); }
    }
}
