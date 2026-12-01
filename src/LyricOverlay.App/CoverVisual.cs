using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Playback;

namespace LyricOverlay.App;

/// <summary>
/// Album cover element: rounded-corner image loaded from the current track's picUrl through
/// the shared in-memory cache. A placeholder renders while loading, when the track has no art,
/// or when the download/decode fails — the element never crashes. A stale-load guard discards
/// images that arrive after the track has already changed.
/// </summary>
public sealed class CoverVisual : OverlayVisual<CoverConfig>
{
    public const double DefaultSize = CoverConfig.DefaultCoverSize;
    private const double CornerRadius = 12;

    private readonly CoverImageCache _cache;
    private readonly Border _frame;
    private readonly Image _image;
    private readonly TextBlock _placeholder;
    private int _loadGeneration;
    private string? _currentUrl;

    public CoverVisual(CoverConfig config, Canvas canvas, Action onLayoutChanged, CoverImageCache cache)
        : base(config, canvas, onLayoutChanged)
    {
        _cache = cache;
        _image = new Image
        {
            Stretch = Stretch.UniformToFill,
            Visibility = Visibility.Collapsed,
        };
        _placeholder = new TextBlock
        {
            Text = "♪",
            FontSize = 48,
            Foreground = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var content = new Grid();
        content.Children.Add(_image);
        content.Children.Add(_placeholder);
        _frame = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x2E, 0x00, 0x00, 0x00)),
            CornerRadius = new CornerRadius(CornerRadius),
            ClipToBounds = true,
            Child = content,
        };
        AttachContent(_frame);
    }

    public override string DisplayName => DisplayNameOf("封面", Config);

    public override bool HasContent => true;

    /// <summary>Starts (re)loading the cover for the given picUrl; null or empty shows the placeholder.</summary>
    public void SetCoverUrl(string? url)
    {
        if (url == _currentUrl && _image.Source is not null)
        {
            return;
        }

        _currentUrl = url;
        var generation = ++_loadGeneration;
        ShowPlaceholder();
        if (string.IsNullOrEmpty(url))
        {
            return;
        }

        _ = LoadAsync(url, generation);
    }

    public override void ApplyConfig()
    {
        base.ApplyConfig();
        var width = Config.Width > 0 ? Config.Width : DefaultSize;
        var height = Config.Height > 0 ? Config.Height : DefaultSize;
        _frame.Width = width;
        _frame.Height = height;
        if (GlobalShowOutline && OutlineThickness > 0)
        {
            _frame.BorderBrush = new SolidColorBrush(OutlineColor);
            _frame.BorderThickness = new Thickness(OutlineThickness);
        }
        else
        {
            _frame.BorderBrush = null;
            _frame.BorderThickness = new Thickness(0);
        }
    }

    private async Task LoadAsync(string url, int generation)
    {
        byte[]? bytes;
        try
        {
            bytes = await _cache.GetBytesAsync(url, CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (generation != _loadGeneration || bytes is null)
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
            if (generation != _loadGeneration)
            {
                return;
            }

            _image.Source = bitmap;
            _image.Visibility = Visibility.Visible;
            _placeholder.Visibility = Visibility.Collapsed;
        }
        catch (Exception e) when (e is IOException or NotSupportedException or InvalidOperationException)
        {
            // Malformed image bytes: keep the placeholder.
        }
    }

    private void ShowPlaceholder()
    {
        _image.Source = null;
        _image.Visibility = Visibility.Collapsed;
        _placeholder.Visibility = Visibility.Visible;
    }
}
