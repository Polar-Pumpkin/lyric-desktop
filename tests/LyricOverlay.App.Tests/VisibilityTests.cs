using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using LyricOverlay.App.Overlay;
using LyricOverlay.App.Overlay.Renderers;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Layout;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.Playback;
using LyricOverlay.Core.Presentation;
using LyricOverlay.Core.Theming;
using Xunit;

namespace LyricOverlay.App.Tests;

public class SmartVisibilityTests
{
    private const long WsExTransparent = 0x20;

    [Fact]
    public void HoverDim_LowersElementOpacity_AndKeepsClickThrough()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            var config = DefaultConfig.Create();
            var window = new OverlayWindow(RendererRegistry.CreateDefault(new CoverImageCache(new HttpClient())));
            try
            {
                window.Place(new DisplayInfo(@"\\.\DISPLAY1", new LayoutRect(0, 0, 1920, 1080), new LayoutRect(0, 0, 1920, 1040), true));
                window.Apply(config.ActiveLayout!, new RenderStyle(ThemeCatalog.Resolve(config, config.ActiveLayout!), config.General));
                var hwnd = new WindowInteropHelper(window).EnsureHandle();

                var lyrics = new LyricsDocument { Lines = new[] { new LyricLine(0, "line", null) } };
                var playback = new TrackSnapshot(true, "t", "x", "http://c", 5, 200, lyrics);
                var frame = new OverlayClock().Next(1, editing: false, playback, default, config.Dynamics);

                var host = window.Hosts.First(h => h.Renderer.HasContent(frame));
                host.Tick(frame, 0);
                var full = host.View.Opacity;

                host.SmartOpacity = 0.2;
                host.Tick(frame, 0);

                Assert.Equal(full * 0.2, host.View.Opacity, 3);
                Assert.Equal(Visibility.Visible, host.View.Visibility);
                Assert.True(window.ClickThrough);
                Assert.NotEqual(0, GetWindowLongPtr(hwnd, -20).ToInt64() & WsExTransparent);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Editing_IgnoresSmartOpacity()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            var config = DefaultConfig.Create();
            var window = new OverlayWindow(RendererRegistry.CreateDefault(new CoverImageCache(new HttpClient())));
            try
            {
                window.Place(new DisplayInfo(@"\\.\DISPLAY1", new LayoutRect(0, 0, 1920, 1080), new LayoutRect(0, 0, 1920, 1040), true));
                window.Apply(config.ActiveLayout!, new RenderStyle(ThemeCatalog.Resolve(config, config.ActiveLayout!), config.General));
                var frame = new OverlayClock().Next(1, editing: true, TrackSnapshot.None, default, config.Dynamics);
                var host = window.Hosts.First(h => h.Element.Visible);

                host.Tick(frame, 0);
                var full = host.View.Opacity;
                host.SmartOpacity = 0;
                host.Tick(frame, 0);

                Assert.Equal(full, host.View.Opacity, 3);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);
}
