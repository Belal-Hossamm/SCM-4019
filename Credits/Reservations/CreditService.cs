using Equipment;
using Grpc.Core;

public class CreditService(Ledger ledger) : Credits.CreditsBase
{
    public override Task<Balance> GetAvailability(Resource r, ServerCallContext c) => Task.FromResult(ledger.Read(r.ResourceId));
    public override Task<Balance> ReserveCredits(Change r, ServerCallContext c) => Task.FromResult(ledger.Apply("reserve", r));
    public override Task<Balance> AdjustCredits(Change r, ServerCallContext c) => Task.FromResult(ledger.Apply("adjust", r));
    public override Task<Balance> ReleaseCredits(Change r, ServerCallContext c) => Task.FromResult(ledger.Apply("release", r));
    public override Task<Balance> ResolveOperation(Change r, ServerCallContext c) => Task.FromResult(ledger.Resolve(r));
}
