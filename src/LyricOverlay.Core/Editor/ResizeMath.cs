using LyricOverlay.Core.Config;
using LyricOverlay.Core.Layout;

namespace LyricOverlay.Core.Editor;

/// <summary>The eight resize grips around a selected element.</summary>
[Flags]
public enum ResizeHandle
{
    None = 0,
    Left = 1,
    Top = 2,
    Right = 4,
    Bottom = 8,
    TopLeft = Left | Top,
    TopRight = Right | Top,
    BottomLeft = Left | Bottom,
    BottomRight = Right | Bottom,
}

/// <summary>Which grips an element type offers, and its resize constraints.</summary>
public static class ResizePolicy
{
    /// <summary>Smallest width/height in design units.</summary>
    public const double MinDesignSize = 24;

    public static readonly IReadOnlyList<ResizeHandle> All = new[]
    {
        ResizeHandle.TopLeft, ResizeHandle.Top, ResizeHandle.TopRight, ResizeHandle.Right,
        ResizeHandle.BottomRight, ResizeHandle.Bottom, ResizeHandle.BottomLeft, ResizeHandle.Left,
    };

    /// <summary>The cover stays square, so it only offers corner grips.</summary>
    public static bool KeepsAspect(ElementType type) => type == ElementType.Cover;

    /// <summary>Auto-height types only take a width; the cover only corners; the rest all eight.</summary>
    public static bool Allows(ElementType type, ResizeHandle handle)
    {
        var corner = (handle & (ResizeHandle.Left | ResizeHandle.Right)) != 0
            && (handle & (ResizeHandle.Top | ResizeHandle.Bottom)) != 0;
        if (ElementCatalog.AutoHeight(type))
        {
            return handle is ResizeHandle.Left or ResizeHandle.Right;
        }

        return KeepsAspect(type) ? corner : true;
    }
}

/// <summary>Pure rectangle math behind the resize grips.</summary>
public static class ResizeMath
{
    /// <summary>
    /// New rectangle after dragging <paramref name="handle"/> by (<paramref name="dx"/>, <paramref name="dy"/>).
    /// The opposite edges stay put; the size never drops below the minimum. With
    /// <paramref name="keepAspect"/> the start ratio is kept and the opposite corner stays fixed.
    /// </summary>
    public static LayoutRect Resize(LayoutRect start, ResizeHandle handle, double dx, double dy, double minWidth, double minHeight, bool keepAspect = false)
    {
        double left = start.Left, right = start.Right, top = start.Top, bottom = start.Bottom;
        if (handle.HasFlag(ResizeHandle.Left))
        {
            left = Math.Min(left + dx, right - minWidth);
        }

        if (handle.HasFlag(ResizeHandle.Right))
        {
            right = Math.Max(right + dx, left + minWidth);
        }

        if (handle.HasFlag(ResizeHandle.Top))
        {
            top = Math.Min(top + dy, bottom - minHeight);
        }

        if (handle.HasFlag(ResizeHandle.Bottom))
        {
            bottom = Math.Max(bottom + dy, top + minHeight);
        }

        if (keepAspect && start.Width > 0 && start.Height > 0)
        {
            var scale = Math.Max((right - left) / start.Width, (bottom - top) / start.Height);
            scale = Math.Max(scale, Math.Max(minWidth / start.Width, minHeight / start.Height));
            var width = start.Width * scale;
            var height = start.Height * scale;
            left = handle.HasFlag(ResizeHandle.Left) ? start.Right - width : start.Left;
            top = handle.HasFlag(ResizeHandle.Top) ? start.Bottom - height : start.Top;
            return new LayoutRect(left, top, width, height);
        }

        return new LayoutRect(left, top, right - left, bottom - top);
    }
}
