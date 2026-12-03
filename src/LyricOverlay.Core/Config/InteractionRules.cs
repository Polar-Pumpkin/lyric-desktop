namespace LyricOverlay.Core.Config;

/// <summary>When interactive elements accept clicks outside edit mode (ADR 0006).</summary>
public enum ClickMode
{
    Hover,
    Modifier,
}

public enum ClickModifier
{
    Ctrl,
    Alt,
    Shift,
}

public sealed class InteractionRules
{
    public ClickMode Mode { get; set; } = ClickMode.Hover;

    public ClickModifier Modifier { get; set; } = ClickModifier.Ctrl;
}
