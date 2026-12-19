using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Equipment;

class Checks(string user, string admin)
{
    readonly HttpClient http = new() { BaseAddress = new Uri("http://127.0.0.1:5019"), Timeout = TimeSpan.FromSeconds(9) };
    const string R = "4019-R1";
    public static void Assert(bool ok, string context)
    {
        if (!ok) throw new Exception("Failed: " + context);
    }

    public async Task Ready()
    {
        for (int i = 0; i < 50; i++)
        {
            try { if ((await http.GetAsync("/ready")).IsSuccessStatusCode) return; }
            catch (HttpRequestException) { }
            await Task.Delay(400);
        }
        throw new Exception("Service pair unavailable");
    }

    async Task<JsonNode> Rest(string verb, int expected, string id = "", object? body = null, string? jwt = null)
    {
        using var req = new HttpRequestMessage(new HttpMethod(verb), "/rentals" + (id == "" ? "" : "/" + id));
        if (jwt != "") req.Headers.Authorization = new("Bearer", jwt ?? user);
        if (body != null) req.Content = JsonContent.Create(body);
        using var res = await http.SendAsync(req);
        var raw = await res.Content.ReadAsStringAsync();
        Console.WriteLine($"REST {verb} {id} {(int)res.StatusCode} {body}");
        Assert((int)res.StatusCode == expected, $"Expected {expected}, got {res.StatusCode}");
        return JsonNode.Parse(raw)!;
    }

    async Task Soap(int expected, string resource = R, bool show = false)
    {
        var xml = File.ReadAllText("clients/query.xml").Replace(R, resource);
        using var content = new StringContent(xml, Encoding.UTF8, "text/xml");
        content.Headers.Add("SOAPAction", "\"urn:equipment/GetAvailability\"");
        using var response = await http.PostAsync("/soap", content);
        string raw = await response.Content.ReadAsStringAsync();
        XNamespace s = "http://schemas.xmlsoap.org/soap/envelope/", n = "urn:equipment";
        var body = XDocument.Parse(raw).Element(s+"Envelope")!.Element(s+"Body")!;
        Assert(response.Version == new Version(1,1) && response.Content.Headers.ContentType?.MediaType == "text/xml","SOAP transport");
        if (show || expected < 0) Console.WriteLine(raw);
        if (expected < 0)
        {
            var fault = body.Element(s+"Fault")!;
            Assert((int)response.StatusCode == 500 && fault.Element("faultcode")!.Value == "s:Client"
                && fault.Element("faultstring")!.Value == "Unknown equipment","SOAP Fault");
        }
        else Assert(response.IsSuccessStatusCode && (int)body.Element(n+"GetAvailabilityResponse")!.Element(n+"availableCredits")! == expected,"SOAP balance");
        Console.WriteLine($"SOAP {resource} verified " + (expected < 0 ? "Fault" : expected));
    }

    static object Input(object q, object d, string resource = R) => new { resourceId=resource, quantity=q, rentalDays=d };

    public async Task Security(string[] invalid)
    {
        int i = 0;
        foreach (string jwt in invalid)
        {
            Console.WriteLine("JWT " + new[]{"missing","malformed","expired","wrong signature","wrong issuer","wrong audience"}[i++]);
            await Rest("POST",401,body:Input(1,1),jwt:jwt);
            using var denied = await StreamClient.Connect(jwt,true);
            Console.WriteLine("WS rejected " + denied.Status);
            await Soap(4039);
        }
    }

    public async Task Exercise()
    {
        var rules = Rules.Load();
        var start = rules.Resources[R];
        await Soap(start);
        await Rest("POST",400,body:Input(1,rules.MaxDays+1));
        await Soap(start);
        var row = await Rest("POST",201,body:Input(1,rules.MaxDays));
        await Soap(start-rules.MaxDays);
        await Rest("DELETE",200,row["transactionId"]!.ToString(),jwt:admin);
        await Soap(start);
    }

    public async Task Scenario(LocalPair? pair)
    {
        pair?.Check();
        var spec = JsonNode.Parse(await http.GetStringAsync("/openapi.json"))!;
        Assert(spec["paths"]!["/rentals/{id}"]!["put"] != null,"OpenAPI");
        Assert(XDocument.Parse(await http.GetStringAsync("/soap?wsdl")).Root!.Name.LocalName=="definitions","WSDL");
        using var ws = await StreamClient.Connect(user);
        await ws.Subscribe("invalid");
        Assert(JsonNode.Parse((await ws.Next())!)!["error"] != null,"invalid subscription");
        await ws.Subscribe(R);
        var ack = JsonNode.Parse((await ws.Next())!)!;
        Assert(ack["action"]!.ToString()=="subscribed" && ack["resourceId"]!.ToString()==R,"ack");
        Console.WriteLine("WS validation and acknowledgement passed");
        string id = "";
        async Task Check(int balance, string? kind=null, bool show=false)
        {
            await Soap(balance,R,show);
            var raw = await ws.Next(kind==null ? 200 : 3000);
            Console.WriteLine("WS " + (raw ?? "quiet"));
            if (kind == null) { Assert(raw==null,"unexpected notification"); return; }
            var ev = JsonNode.Parse(raw!)!;
            Assert(ev["resourceId"]!.ToString()==R && ev["transactionId"]!.ToString()==id &&
                ev["eventType"]!.ToString()==kind && (int)ev["remainingCapacity"]! == balance,"event");
        }
        async Task Same(JsonNode row, int balance)
        {
            Assert(JsonNode.DeepEquals(row,await Rest("GET",200,id)),"unchanged rental");
            await Check(balance);
        }
        await Check(4039,show:true);
        var row = await Rest("POST",201,body:Input(3,2));
        id = row["transactionId"]!.ToString();
        Assert(Guid.TryParse(id,out _) && (int)row["quantity"]! == 3 && (int)row["rentalDays"]! == 2 &&
            (int)row["consumedCredits"]! == 6 && row["resourceId"]!.ToString()==R,"create");
        await Check(4033,"created",true);
        await Same(row,4033);
        row = await Rest("PUT",200,id,Input(3,4),admin);
        Assert((int)row["consumedCredits"]! == 12,"increase");
        await Check(4027,"updated");
        await Rest("PUT",400,id,Input(3,5),admin);
        await Same(row,4027);
        row = await Rest("PUT",200,id,Input(2,1),admin);
        await Check(4037,"updated");
        await Rest("POST",409,body:Input(1010,4));
        await Same(row,4037);
        await Rest("DELETE",403,id);
        await Same(row,4037);
        row = await Rest("DELETE",200,id,jwt:admin);
        Assert(row["status"]!.ToString()=="cancelled","cancelled");
        await Check(4039,"cancelled");
        await Rest("DELETE",409,id,jwt:admin);
        await Same(row,4039);
        await Soap(-1,"invalid");

        row = await Rest("POST",201,body:Input(1,2));
        id = row["transactionId"]!.ToString();
        await Check(4037,"created");
        row = await Rest("PUT",200,id,Input(2,1),admin);
        await Check(4037,"updated");
        foreach (var bad in new[]{Input(0,1),Input(-1,1),Input(1.5,1),Input(1,0),Input(1,-1),Input(1,5),Input(1,1.5),Input(long.MaxValue,1)})
        {
            await Rest("POST",400,body:bad);
            await Same(row,4037);
            await Rest("PUT",400,id,bad,admin);
            await Same(row,4037);
        }
        await Rest("PUT",403,id,Input(1,1));
        await Same(row,4037);
        await Rest("PUT",400,id,Input(1,1,"4019-R2"),admin);
        await Same(row,4037);
        await Rest("PUT",409,id,Input(4040,1),admin);
        await Same(row,4037);
        await Rest("POST",409,body:Input(int.MaxValue,4));
        await Same(row,4037);
        await Rest("POST",404,body:Input(1,1,"missing"));
        await Same(row,4037);
        await Rest("GET",404,Guid.NewGuid().ToString());
        await Same(row,4037);
        var other = await Rest("POST",201,body:Input(1,1,"4019-R2"));
        await Soap(4043,"4019-R2");
        await Check(4037);
        await Rest("DELETE",200,other["transactionId"]!.ToString(),jwt:admin);
        await Soap(4044,"4019-R2");
        await Check(4037);
        if (pair != null)
        {
            pair.Disconnect();
            try { await Rest("PUT",503,id,Input(5,2),admin); }
            finally { pair.Restore(); }
            await Ready();
            await Same(row,4037);
            Console.WriteLine("gRPC transport outage recovered without process reset");
        }
        await Rest("DELETE",200,id,jwt:admin);
        await Check(4039,"cancelled");
        await Rest("POST",409,body:Input(4040,1));
        await Check(4039);
        var exact = await Rest("POST",201,body:new { resourceId=R,quantity=4039,rentalDays=1,consumedCredits=0 });
        id = exact["transactionId"]!.ToString();
        Assert((int)exact["consumedCredits"]! == 4039,"server calculated");
        await Check(0,"created");
        await Rest("DELETE",200,id,jwt:admin);
        await Check(4039,"cancelled");
        await Check(4039);
    }
}
