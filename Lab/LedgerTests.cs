using Grpc.Core;
using Grpc.Net.Client;
using Equipment;
using static Checks;

static class LedgerTests
{
    static async Task Fails(AsyncUnaryCall<Balance> call, StatusCode code)
    {
        try { await call; throw new Exception("gRPC accepted invalid change"); }
        catch (RpcException e) when (e.StatusCode == code) { Console.WriteLine("gRPC " + code); }
    }

    public static async Task Run()
    {
        using var channel = GrpcChannel.ForAddress("http://127.0.0.1:5419");
        var client = new Credits.CreditsClient(channel);
        Change New() => new() { TransactionId=Guid.NewGuid().ToString(), OperationId=Guid.NewGuid().ToString(),
            ResourceId="4019-R3", Quantity=3000, RentalDays=1 };
        var first = New();
        await Fails(client.ResolveOperationAsync(first),StatusCode.NotFound);
        await Fails(client.ReserveCreditsAsync(first),StatusCode.Aborted);
        var tasks = Enumerable.Range(0,12).Select(async i =>
        {
            var req = New();
            try { await client.ReserveCreditsAsync(req); return req; }
            catch (RpcException ex) when (ex.StatusCode==StatusCode.ResourceExhausted) { return null; }
        });
        var winner = (await Task.WhenAll(tasks)).Single(x => x != null)!;
        Assert((await client.ResolveOperationAsync(winner)).Remaining==1049,"receipt");
        Assert((await client.ReserveCreditsAsync(winner)).Remaining==1049,"idempotent reserve");
        winner.OperationId = Guid.NewGuid().ToString();
        Assert((await client.ReleaseCreditsAsync(winner)).Remaining==4049,"release");
        Assert((await client.ReleaseCreditsAsync(winner)).Remaining==4049,"replay release");
        winner.OperationId = Guid.NewGuid().ToString();
        await Fails(client.ReleaseCreditsAsync(winner),StatusCode.FailedPrecondition);
        winner = New();
        winner.Quantity=0;
        await Fails(client.ReserveCreditsAsync(winner),StatusCode.InvalidArgument);
        Assert((await client.GetAvailabilityAsync(new Resource{ResourceId="4019-R3"})).Remaining==4049,"final credits");
        Console.WriteLine("gRPC concurrency: 1 of 12 reserved, retries and resolution verified, R3 restored to 4049");
    }
}
