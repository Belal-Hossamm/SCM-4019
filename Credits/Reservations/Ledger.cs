using Equipment;
using Grpc.Core;

public class Ledger
{
    readonly Rules rules = Rules.Load();
    readonly Dictionary<string,int> reserved = new();
    readonly Dictionary<string,string> owners = new();
    readonly Dictionary<string,(string Kind, Change Input, Balance Output)> receipts = new();
    readonly HashSet<string> fenced = new();
    readonly object gate = new();

    static RpcException Error(StatusCode code, string message) => new(new Status(code, message));

    public Balance Read(string id)
    {
        lock (gate)
            return rules.Resources.TryGetValue(id, out var value)
                ? new Balance { Remaining = value }
                : throw Error(StatusCode.NotFound, "Unknown equipment");
    }

    // Resolve a lost reply. Block a delayed original call if it has not committed.
    public Balance Resolve(Change input)
    {
        lock (gate)
        {
            if (receipts.TryGetValue(input.OperationId, out var receipt))
                return receipt.Output;
            fenced.Add(input.OperationId);
            throw Error(StatusCode.NotFound, "Operation did not commit");
        }
    }

    public Balance Apply(string kind, Change input)
    {
        lock (gate)
        {
            var id = input.TransactionId;
            var key = input.OperationId;
            var resource = input.ResourceId;
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(key))
                throw Error(StatusCode.InvalidArgument, "Identifiers required");
            if (fenced.Contains(key)) throw Error(StatusCode.Aborted, "Operation closed");
            if (receipts.TryGetValue(key, out var previous))
                return previous.Kind == kind && previous.Input.Equals(input) ? previous.Output
                    : throw Error(StatusCode.AlreadyExists, "Operation ID reused");

            var available = Read(resource).Remaining;
            if (kind == "reserve" && owners.ContainsKey(id))
                throw Error(StatusCode.AlreadyExists, "Transaction already used");
            if (kind != "reserve" && (owners.GetValueOrDefault(id) != resource || !reserved.ContainsKey(id)))
                throw Error(StatusCode.FailedPrecondition, "No matching active reservation");
            if (kind != "release" && !rules.Valid(input.Quantity, input.RentalDays))
                throw Error(StatusCode.InvalidArgument, "Invalid quantity or duration");

            long target = kind == "release" ? 0 : Rules.Cost(input.Quantity, input.RentalDays);
            long delta = target - reserved.GetValueOrDefault(id);
            if (delta > available) throw Error(StatusCode.ResourceExhausted, "Insufficient credits");

            owners[id] = resource;
            if (target == 0) reserved.Remove(id);
            else reserved[id] = (int)target;
            rules.Resources[resource] = available - (int)delta;
            var result = Read(resource);
            receipts.Add(key, (kind, input, result));
            return result;
        }
    }
}
