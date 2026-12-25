namespace LocalLeaf.Core;

public sealed record RenderDelay(int Seconds, string Label)
{
    public const int None = -1;
    public const int Maximum = 5;

    public static IReadOnlyList<RenderDelay> Choices
    {
        get;
    } =
    [
        new(0, Messages.Immediate),
        .. Enumerable.Range(1, Maximum).Select(seconds => new RenderDelay(seconds, string.Format(Messages.Seconds, seconds))),
        new(None, Messages.NoAutoRender)
    ];
}
