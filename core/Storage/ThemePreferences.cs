using System.Text.Json;

namespace LocalLeaf.Core;

public enum Appearance
{
    System,
    Light,
    Dark
}

public sealed class ThemePreferences(string folder)
{
    private readonly string path = Path.Combine(folder, "appearance.json");

    public Appearance Read()
    {
        try
        {
            if (File.Exists(path) &&
                Enum.TryParse<Appearance>(JsonSerializer.Deserialize<string>(File.ReadAllBytes(path)), out var result) &&
                Enum.IsDefined(result))
            {
                return result;
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // A damaged preference must never block recovery of the document.
        }

        return Appearance.System;
    }

    public void Save(Appearance value)
    {
        Directory.CreateDirectory(folder);
        AtomicFile.Save(path, JsonSerializer.SerializeToUtf8Bytes(value.ToString()), ".json");
    }
}
