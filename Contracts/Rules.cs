using System.Text.Json;

namespace Equipment;

public record Rules(Dictionary<string,int> Resources, int MinDays, int MaxDays)
{
    public static Rules Load() => JsonSerializer.Deserialize<Rules>(
        File.ReadAllText(Environment.GetEnvironmentVariable("RULES_FILE")
            ?? Path.Combine(AppContext.BaseDirectory, "assignment-config.json")), JsonSerializerOptions.Web)!;

    public bool Valid(int quantity, int days) =>
        quantity > 0 && days >= MinDays && days <= MaxDays;
    public static long Cost(int quantity, int days) => (long)quantity * days;
}
