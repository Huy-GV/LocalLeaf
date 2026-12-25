using System.Text.Json;

namespace LocalLeaf.Core;

public sealed record DeskSettings
{
    public required int AutosaveDelayMs
    {
        get; init;
    }
    public required int FoldingDelayMs
    {
        get; init;
    }
    public required int RenderDelaySeconds
    {
        get; init;
    }
    public required int ProcessTimeoutSeconds
    {
        get; init;
    }
    public required int LogCharacterLimit
    {
        get; init;
    }
    public required int PreviewPixels
    {
        get; init;
    }
    public required double MinZoom
    {
        get; init;
    }
    public required double MaxZoom
    {
        get; init;
    }
    public required double ZoomStep
    {
        get; init;
    }
    public required double EditorFontSize
    {
        get; init;
    }
    public required int IndentationSize
    {
        get; init;
    }
    public required int InitialWidth
    {
        get; init;
    }
    public required int InitialHeight
    {
        get; init;
    }

    public static DeskSettings Load(string home)
    {
        var path = Path.Combine(home, "settings.json");
        var settings = JsonSerializer.Deserialize<DeskSettings>(File.ReadAllBytes(path));
        if (settings is not
            {
                AutosaveDelayMs: >= 1 and <= 60000,
                RenderDelaySeconds: >= RenderDelay.None and <= RenderDelay.Maximum,
                FoldingDelayMs: >= 1 and <= 10000,
                ProcessTimeoutSeconds: >= 1 and <= 3600,
                LogCharacterLimit: >= 1000 and <= 10000000,
                PreviewPixels: >= 256 and <= 8192,
                MinZoom: > 0 and <= 1,
                MaxZoom: >= 1 and <= 20,
                ZoomStep: > 1 and <= 5,
                EditorFontSize: >= 8 and <= 72,
                IndentationSize: >= 1 and <= 16,
                InitialWidth: > 0,
                InitialHeight: > 0
            })
        {
            throw new InvalidDataException(Messages.InvalidSettings);
        }

        return settings;
    }
}
