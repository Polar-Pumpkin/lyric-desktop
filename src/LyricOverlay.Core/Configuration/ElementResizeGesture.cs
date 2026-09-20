namespace LyricOverlay.Core.Configuration;

using LyricOverlay.Core.Infrastructure;

/// <summary>
/// Stateful corner-resize gesture. <see cref="Start"/> freezes the element's size
/// fields (as a config snapshot), its drag-start position and the rendered reference
/// sizes once; every mouse-move then feeds <see cref="Update"/> the pointer delta
/// accumulated from the drag start (corner already applied), and the config update is
/// a pure function of that cumulative delta. Idempotent per event by construction, so
/// the dragged corner tracks the pointer no matter how many events fire along the way
/// — replaying a drag through this class is the regression seam for the amplified
/// resize bug. Returns the unclamped config position; the caller clamps against the
/// live canvas bounds.
/// </summary>
public sealed class ElementResizeGesture
{
    private ElementConfig? _baseline;
    private ResizeCorner _corner;
    private bool _anchorsToAlignment;
    private double _anchorFraction;
    private double _originX;
    private double _originY;
    private double _referenceHeight;
    private double _referenceWidth;

    /// <param name="config">The live config; snapshotted so later events cannot compound.</param>
    /// <param name="anchorsToAlignment">Whether Config.X is an alignment anchor (aligned text types).</param>
    /// <param name="anchorFraction">Anchor position as a width fraction: 0 left, 0.5 center, 1 right.</param>
    /// <param name="originX">Config.X at drag start.</param>
    /// <param name="originY">Config.Y at drag start.</param>
    /// <param name="referenceHeight">Rendered height at drag start (font scaling base).</param>
    /// <param name="referenceWidth">Rendered width at drag start (fit-content width base).</param>
    public void Start(
        ElementConfig config,
        ResizeCorner corner,
        bool anchorsToAlignment,
        double anchorFraction,
        double originX,
        double originY,
        double referenceHeight,
        double referenceWidth)
    {
        _baseline = ConfigJson.CloneElement(config);
        _corner = corner;
        _anchorsToAlignment = anchorsToAlignment;
        _anchorFraction = anchorFraction;
        _originX = originX;
        _originY = originY;
        _referenceHeight = referenceHeight;
        _referenceWidth = referenceWidth;
    }

    /// <summary>
    /// Applies the cumulative pointer delta to <paramref name="config"/> and returns the
    /// element's config position for this delta: drag-start origin plus the total shift
    /// the resize policy reports, so repeated calls with the same delta agree.
    /// </summary>
    public (double X, double Y) Update(ElementConfig config, double deltaWidth, double deltaHeight)
    {
        if (_baseline is null)
        {
            throw new InvalidOperationException("Update called before Start.");
        }

        double shiftX;
        double shiftY;
        if (_anchorsToAlignment)
        {
            // The anchor point must stay put while the dragged edge follows the pointer:
            // widening by dw moves the anchor by dw·anchor, so width grows by dw/anchor
            // to cancel it (edge anchors need no compensation).
            var isLeft = _corner is ResizeCorner.TopLeft or ResizeCorner.BottomLeft;
            var scale = (_anchorFraction == 0 && isLeft) || (_anchorFraction == 1 && !isLeft)
                ? 1.0
                : isLeft
                    ? 1.0 / _anchorFraction
                    : 1.0 / (1.0 - _anchorFraction);
            var (sx, sy) = ElementResizePolicy.ApplyResize(
                _baseline, config, _corner, deltaWidth * scale, deltaHeight, _referenceHeight, _referenceWidth);
            shiftX = _anchorFraction == 0 && isLeft
                ? sx
                : _anchorFraction == 1 && !isLeft
                    ? deltaWidth
                    : 0;
            shiftY = sy;
        }
        else
        {
            (shiftX, shiftY) = ElementResizePolicy.ApplyResize(
                _baseline, config, _corner, deltaWidth, deltaHeight, _referenceHeight, _referenceWidth);
        }

        return (_originX + shiftX, _originY + shiftY);
    }
}
