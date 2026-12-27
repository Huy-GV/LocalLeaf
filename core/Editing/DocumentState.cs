namespace LocalLeaf.Core;

public sealed class DocumentState(DeskSettings settings)
{
    public string Text { get; internal set; } = "";
    public string? Source
    {
        get; internal set;
    }
    public int RenderDelaySeconds { get; internal set; } = settings.RenderDelaySeconds;
    public bool AutoRender => RenderDelaySeconds != RenderDelay.None;
}
