using System.Windows;

namespace LyricOverlay.App.Overlay;

/// <summary>
/// A renderer of an 交互元素 (ADR 0006). The controller owns hit-testing and input; the renderer only
/// says where its action spot is (e.g. the volume icon) and draws hover/press feedback.
/// </summary>
public interface IInteractiveRenderer : IElementRenderer
{
    /// <summary>Whether <paramref name="pointInView"/> (in <see cref="IElementRenderer.View"/> coordinates) is on the click action.</summary>
    bool HitAction(Point pointInView);

    /// <summary>Pointer feedback, refreshed every frame outside edit mode; all false when not clickable.</summary>
    void SetPointer(bool hovered, bool overAction, bool pressed);
}
