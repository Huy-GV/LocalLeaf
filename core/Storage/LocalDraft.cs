using System.Text.Json;
using System.Text.RegularExpressions;

namespace LocalLeaf.Core;

// Older sessions stored only the toggle. A missing delay uses the configured default.
public sealed record Session(string Text, string? Source, bool Modified, bool AutoRender, int Caret,
    int? RenderDelaySeconds = null);

public interface ISessionStore
{
    string Folder
    {
        get;
    }

    string FileName
    {
        get;
    }

    Session? Read();
    bool Matches(Session state);
    void Save(Session state);
}

public sealed class LocalDraft(string folder) : ISessionStore
{
    public string Folder { get; } = folder;
    public string FileName { get; } = Path.Combine(folder, "latest.json");

    private Session? saved;

    public Session? Read()
    {
        if (File.Exists(FileName))
        {
            var state = JsonSerializer.Deserialize<Session>(File.ReadAllBytes(FileName));
            if (state?.Text == null)
            {
                throw new InvalidDataException(Messages.MissingEditorText);
            }

            saved = state;
            return state;
        }

        // The previous release wrote timestamped .tex drafts. Only consider its filename pattern.
        if (!Directory.Exists(Folder))
        {
            return null;
        }

        var legacy = new DirectoryInfo(Folder)
            .EnumerateFiles("*.tex")
            .Where(f => Regex.IsMatch(f.Name, @" - \d{4}-\d{2}-\d{2} \d{2}-\d{2}-\d{2} - [a-f0-9]{8}\.tex$"))
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .FirstOrDefault();
        return legacy == null ? null : new Session(File.ReadAllText(legacy.FullName), null, true, false, 0);
    }

    public bool Matches(Session state) => saved == state && File.Exists(FileName);
    public void Save(Session state)
    {
        if (Matches(state))
        {
            return;
        }

        Directory.CreateDirectory(Folder);
        // Write to a sibling temporary file and replace the previous session atomically.
        AtomicFile.Save(FileName, JsonSerializer.SerializeToUtf8Bytes(state), ".json");
        saved = state;
    }
}
