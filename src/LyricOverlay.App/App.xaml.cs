using System.IO;
using System.Windows;
using System.Diagnostics;
using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Playback;
using LyricOverlay.Core.Infrastructure;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.App.Platform;
using LyricOverlay.App.Shell;
using LyricOverlay.Core.Startup;
using LyricOverlay.Core.Volume;
using LyricOverlay.Core.Playback.Mcp;
namespace LyricOverlay.App;

/// <summary>
/// Application bootstrap: single-instance guard, tray icon, config and dependency wiring.
/// </summary>
public partial class App : Application
{
    private const string AutoStartValueName = "LyricOverlay";

    private SingleInstance? _instance;
    private TrayIcon? _trayIcon;
    private MainWindow? _window;
    private bool _editing;
    private bool _autoStart;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _instance = SingleInstance.TryAcquire();
        if (_instance is null)
        {
            Shutdown();
            return;
        }

        _instance.Woken += (_, _) => Dispatcher.BeginInvoke(OnWoken);

        var configStore = new ConfigStore(ConfigPath);
        var config = configStore.Load();

        var autoStartManager = new AutoStartManager(new RegistryAutoStartStore(), () =>
        {
            var path = Environment.ProcessPath;
            return string.IsNullOrEmpty(path) ? "" : $"\"{path}\"";
        });
        if (config.AutoStart)
        {
            autoStartManager.Apply(AutoStartValueName, true);
        }

        var http = HttpClientFactory.Create(PlayerApiClient.DefaultBaseAddress);
        var mcpHttp = HttpClientFactory.Create(new McpConnectionSettings().HealthUri);
        var mcpClient = new YesPlayMusicMcpClient(
            mcpHttp,
            () => new McpConnectionSettings(config.YesPlayMusicMcpPort, config.YesPlayMusicMcpToken));
        var source = new AutoPlayerPollSource(
            new PlayerApiClient(http),
            new McpPlayerPollSource(mcpClient),
            mcpClient,
            () => config.YesPlayMusicMode,
            SystemClock.Instance);
        var tracker = new ProgressTracker(SystemClock.Instance, PlayerApiScales.PositionToSecondsScale);
        var lyricsResolver = new LyricsResolver(
            new LyricCache(LyricCachePath, LyricCacheTtl),
            new NeteaseLyricsClient(http),
            new LrclibLyricsClient(http),
            new YesPlayMusicMcpLyricsClient(mcpClient));

        _window = new MainWindow(
            config,
            configStore,
            source,
            tracker,
            lyricsResolver,
            SystemClock.Instance,
            mcpClient,
            new CoverImageCache(http),
            autoStartManager,
            AutoStartValueName,
            new CoreAudioVolumeProvider(),
            new WasapiLoopbackSource());
        _window.BalloonRequested += (_, message) => _trayIcon?.ShowBalloon(message);
        _window.EditModeChanged += (_, enabled) => _editing = enabled;
        _window.AutoStartChanged += (_, enabled) => _autoStart = enabled;
        _autoStart = config.AutoStart;

        _trayIcon = new TrayIcon(TrayState);
        _trayIcon.Invoked += (_, e) => OnTrayCommand(e.Command, e.Argument);
        _window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _window?.DisposePolling();
        _window?.SaveConfigNow();
        _trayIcon?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }

    private static string ConfigPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "LyricOverlay",
            "config.json");

    private static string LyricCachePath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "LyricOverlay",
            "lyric-cache");

    private static readonly TimeSpan LyricCacheTtl = TimeSpan.FromDays(30);

    private void OnWoken()
    {
        _window?.WakeUp();
        _trayIcon?.ShowBalloon("已在运行，窗口已前置", 2000);
    }

    // v2 has a single canvas and no global hotkeys yet, so the menu shows no layouts or gestures.
    private TrayMenuState TrayState() => new(
        _window?.IsVisible == true,
        _editing,
        Array.Empty<(string, string)>(),
        "",
        _autoStart,
        new LyricOverlay.Core.Config.HotkeyConfig { ToggleOverlay = "", ToggleEditor = "", NextLayout = "", ToggleClickThroughHover = "" });

    private void OnTrayCommand(TrayCommand command, string? argument)
    {
        switch (command)
        {
            case TrayCommand.ToggleOverlay when _window is not null:
                if (_window.IsVisible)
                {
                    _window.Hide();
                }
                else
                {
                    _window.Show();
                    _window.WakeUp();
                }

                break;
            case TrayCommand.ToggleEditor:
                _window?.SetEditMode(!_editing);
                break;
            case TrayCommand.ToggleAutoStart:
                _window?.SetAutoStart(!_autoStart);
                break;
            case TrayCommand.OpenConfigFolder:
                Process.Start(new ProcessStartInfo(Path.GetDirectoryName(ConfigPath)!) { UseShellExecute = true });
                break;
            case TrayCommand.Exit:
                Shutdown();
                break;
        }
    }
}
