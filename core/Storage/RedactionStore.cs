using System.Text.Json;

namespace LocalLeaf.Core;

public sealed record Replacement(string Find, string Replace, bool Enabled = true);

public interface IRedactionStore
{
    Replacement[] Read();
    void Save(Replacement[] rules);
}

public sealed class RedactionStore(string folder) : IRedactionStore
{
    private readonly string path = Path.Combine(folder, "redaction-rules.json");

    public Replacement[] Read()
    {
        if (!File.Exists(path))
        {
            return [];
        }

        var rules = JsonSerializer.Deserialize<Replacement[]>(File.ReadAllBytes(path));
        if (rules == null || rules.Any(r => r == null || string.IsNullOrWhiteSpace(r.Find) || r.Replace == null)
            || rules.DistinctBy(r => r.Find).Count() != rules.Length)
        {
            throw new InvalidDataException();
        }

        return rules;
    }

    public void Save(Replacement[] rules)
    {
        Directory.CreateDirectory(folder);
        AtomicFile.Save(path, JsonSerializer.SerializeToUtf8Bytes(rules,
            new JsonSerializerOptions { WriteIndented = true }), ".json");
    }
}
