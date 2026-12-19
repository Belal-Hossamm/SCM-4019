using Equipment;
using Grpc.Core;

public record RentalInput(string? ResourceId, int Quantity, int RentalDays);
public record Rental(Guid TransactionId, string ResourceId, int Quantity, int RentalDays,
    long ConsumedCredits, string Status, DateTime CreatedAt, DateTime UpdatedAt);

public class RentalBook(Credits.CreditsClient client, Subscriptions subscriptions)
{
    readonly Rules rules = Rules.Load();
    readonly Dictionary<Guid,Rental> rentals = new();
    readonly SemaphoreSlim gate = new(1);
    record Pending(Change Request, Rental Next, string Event);
    Pending? uncertain;
    static DateTime Deadline => DateTime.UtcNow.AddSeconds(3);

    async Task Commit(Pending op, Balance result)
    {
        rentals[op.Next.TransactionId] = op.Next;
        uncertain = null;
        await subscriptions.Publish(op.Next, op.Event, result.Remaining);
    }

    async Task Resolve()
    {
        if (uncertain is not { } op) return;
        try { await Commit(op, await client.ResolveOperationAsync(op.Request, deadline:Deadline)); }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound) { uncertain = null; }
    }

    public async Task<IResult> Run(string action, Guid id, RentalInput? input = null)
    {
        await gate.WaitAsync();
        try
        {
            await Resolve();
            var old = rentals.GetValueOrDefault(id);
            if (action != "created" && old is null) return Results.Problem(statusCode:404);
            if (action == "read") return Results.Ok(old);
            if (old?.Status == "cancelled") return Results.Problem("Rental already cancelled", statusCode:409);
            string? resource = input?.ResourceId ?? old?.ResourceId;
            if (string.IsNullOrWhiteSpace(resource) || (old != null && old.ResourceId != resource))
                return Results.Problem("Provide the original equipment ID", statusCode:400);
            var now = DateTime.UtcNow;
            if (input != null && !rules.Valid(input.Quantity, input.RentalDays))
                return Results.Problem($"Positive quantity and {rules.MinDays} to {rules.MaxDays} days required", statusCode:400);

            var next = input == null ? old! with { Status = "cancelled", UpdatedAt = now }
                : new Rental(id, resource, input.Quantity, input.RentalDays, Rules.Cost(input.Quantity, input.RentalDays),
                    "active", old?.CreatedAt ?? now, now);
            var request = new Change { TransactionId = id.ToString(), ResourceId = resource,
                Quantity = next.Quantity, RentalDays = next.RentalDays, OperationId = Guid.NewGuid().ToString() };
            var op = new Pending(request, next, action);
            Balance balance;
            try
            {
                balance = action switch
                {
                    "created" => await client.ReserveCreditsAsync(request, deadline:Deadline),
                    "updated" => await client.AdjustCreditsAsync(request, deadline:Deadline),
                    _ => await client.ReleaseCreditsAsync(request, deadline:Deadline)
                };
            }
            catch (RpcException ex) when (ex.StatusCode is StatusCode.DeadlineExceeded or StatusCode.Unavailable
                or StatusCode.Cancelled or StatusCode.Internal or StatusCode.Unknown)
            {
                uncertain = op;
                return Results.Problem($"Unconfirmed change for {id}. Check GET after recovery before retrying.", statusCode:503);
            }
            await Commit(op, balance);
            return old == null ? Results.Created($"/rentals/{id}", next) : Results.Ok(next);
        }
        finally { gate.Release(); }
    }
}
