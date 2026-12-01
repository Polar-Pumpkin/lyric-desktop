using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Playback;

namespace LyricOverlay.App.Overlay.Renderers;

/// <summary>Album cover with rounded corners; a ♪ placeholder while loading or without a cover.</summary>
public sealed class CoverRenderer : IElementRenderer
{
    private const double DefaultSize = 220;

    private static readonly Brush PlaceholderBrush = RenderKit.Brush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF));
    private static readonly Brush FrameBackground = RenderKit.Brush(Color.FromArgb(0x2E, 0x00, 0x00, 0x00));

    private readonly CoverImageCache _cache;
    private readonly Border _frame;
    private readonly Image _image;
    private readonly TextBlock _placeholder;
    private int _generation;
    private string? _url;

    public CoverRenderer(CoverImageCache cache)
    {
        _cache = cache;
        _image = new Image { Stretch = Stretch.UniformToFill, Visibility = Visibility.Collapsed };
        _placeholder = new TextBlock
        {
            Text = "♪",
            FontSize = 48,
            Foreground = PlaceholderBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var content = new Grid();
        content.Children.Add(_image);
        content.Children.Add(_placeholder);
        _frame = new Border { Background = FrameBackground, ClipToBounds = true, Child = content };
    }

    public FrameworkElement View => _frame;

    public void Apply(Element element, RenderStyle style)
    {
        var props = element.Props as CoverProps ?? new CoverProps();
        _frame.Width = element.Frame.Width > 0 ? element.Frame.Width : DefaultSize;
        _frame.Height = element.Frame.Height > 0 ? element.Frame.Height : DefaultSize;
        _frame.CornerRadius = new CornerRadius(Math.Max(0, props.CornerRadius));
        var outline = style.OutlineEnabled;
        _frame.BorderBrush = outline ? style.OutlineBrush : null;
        _frame.BorderThickness = new Thickness(outline ? style.General.OutlineThickness : 0);
    }

    public bool HasContent(FrameContext frame) => true;

    public void Tick(FrameContext frame)
    {
        var url = frame.CoverUrl;
        if (url == _url)
        {
            return;
        }

        _url = url;
        var generation = ++_generation;
        _image.Source = null;
        _image.Visibility = Visibility.Collapsed;
        _placeholder.Visibility = Visibility.Visible;
        if (!string.IsNullOrEmpty(url))
        {
            _ = LoadAsync(url, generation);
        }
    }

    private async Task LoadAsync(string url, int generation)
    {
        byte[]? bytes;
        try
        {
            bytes = await _cache.GetBytesAsync(url, CancellationToken.None);
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or System.Net.Http.HttpRequestException)
        {
            return;
        }

        if (generation != _generation || bytes is null)
        {
            return;
        }

        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            using (var stream = new MemoryStream(bytes))
            {
                bitmap.StreamSource = stream;
                bitmap.EndInit();
            }

            bitmap.Freeze();
            if (generation != _generation)
            {
                return;
            }

            _image.Source = bitmap;
            _image.Visibility = Visibility.Visible;
            _placeholder.Visibility = Visibility.Collapsed;
        }
        catch (Exception e) when (e is IOException or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            // Malformed image bytes: keep the placeholder.
        }
    }
}
