using System.Diagnostics;
using System.IO;
using System.Windows;
using LyricOverlay.App.Editor;
using LyricOverlay.App.Overlay;
using LyricOverlay.App.Platform;
using LyricOverlay.App.Shell;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Editor;
using LyricOverlay.Core.Infrastructure;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.Playback;
using LyricOverlay.Core.Playback.Mcp;
using LyricOverlay.Core.Spectrum;
using LyricOverlay.Core.Startup;
using LyricOverlay.Core.Theming;
using LyricOverlay.Core.Volume;

namespace LyricOverlay.App;

/// <summary>
/// Application bootstrap: single-instance guard, config load (with v2 migration),
/// dependency wiring, the tray icon and the overlay controller.
/// </summary>
public partial class App : Application
{
    private const string AutoStartValueName = "LyricOverlay";
    private static readonly TimeSpan LyricCacheTtl = TimeSpan.FromDays(30);

    private SingleInstance? _instance;
    private TrayIcon? _trayIcon;
    private ConfigStore? _configStore;
    private AutoStartManager? _autoStart;
    private DisplayMonitor? _displays;
    private OverlayController? _overlay;
    private EditorController? _editor;
    private EditorToolbarWindow? _toolbar;
    private InspectorWindow? _inspector;
    private HotkeyService? _hotkeys;
    private ForegroundMonitor? _foreground;
    private Platform.SmtcMediaSession? _media;
    private Platform.BuiltinSystemMetricsSource? _systemMetrics;
    private Platform.HwinfoSharedMemorySource? _hwinfo;

    private static string DataFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LyricOverlay");

    private static string ConfigPath => Path.Combine(DataFolder, "config.json");

    private static string LyricCachePath => Path.Combine(DataFolder, "lyric-cache");

    private AppConfig Config => _overlay!.Config;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        _instance = SingleInstance.TryAcquire();
        if (_instance is null)
        {
            Shutdown();
            return;
        }

        _instance.Woken += (_, _) => Dispatcher.BeginInvoke(OnWoken);

        _configStore = new ConfigStore(ConfigPath);
        var loaded = _configStore.Load(ConfigMigrator.CreateLegacyReader(ConfigPath));
        var config = loaded.Config;

        _autoStart = new AutoStartManager(new RegistryAutoStartStore(), () =>
        {
            var path = Environment.ProcessPath;
            return string.IsNullOrEmpty(path) ? "" : $"\"{path}\"";
        });
        if (config.General.AutoStart)
        {
            _autoStart.Apply(AutoStartValueName, true);
        }

        var clock = SystemClock.Instance;
        var http = HttpClientFactory.Create(PlayerApiClient.DefaultBaseAddress);
        var mcpHttp = HttpClientFactory.Create(new McpConnectionSettings().HealthUri);
        var mcpClient = new YesPlayMusicMcpClient(
            mcpHttp,
            () => new McpConnectionSettings(Config.Connection.McpPort, Config.Connection.McpToken));
        var source = new AutoPlayerPollSource(
            new PlayerApiClient(http),
            new McpPlayerPollSource(mcpClient),
            mcpClient,
            () => ToPlayerMode(Config.Connection.Mode),
            clock);
        var orchestrator = new PollOrchestrator(
            source,
            new ProgressTracker(clock, PlayerApiScales.PositionToSecondsScale),
            new LyricsResolver(
                new LyricCache(LyricCachePath, LyricCacheTtl),
                new NeteaseLyricsClient(http),
                new LrclibLyricsClient(http),
                new YesPlayMusicMcpLyricsClient(mcpClient)),
            clock);

        _displays = new DisplayMonitor(Displays.GetAll);
        _displays.Start();

        var foreground = _foreground = new ForegroundMonitor();
        foreground.Start();

        var volumeProvider = new CoreAudioVolumeProvider();
        var media = _media = new Platform.SmtcMediaSession(Dispatcher);
        _ = media.StartAsync();
        var systemMetrics = _systemMetrics = new Platform.BuiltinSystemMetricsSource();
        var hwinfo = _hwinfo = new Platform.HwinfoSharedMemorySource();
        _overlay = new OverlayController(
            config,
            orchestrator,
            clock,
            new SpectrumMonitor(new WasapiLoopbackSource(), clock),
            new VolumeMonitor(volumeProvider, clock),
            _displays,
            RendererRegistry.CreateDefault(new CoverImageCache(http), media),
            Displays.CursorPosition,
            () => (foreground.ProcessName, foreground.IsFullscreen),
            volumeProvider,
            media,
            new Core.SystemStatus.SystemMetricsMonitor(systemMetrics, clock, hwinfo: hwinfo));

        _trayIcon = new TrayIcon(TrayState);
        _trayIcon.Invoked += (_, args) => OnTrayCommand(args.Command, args.Argument);
        _overlay.BalloonRequested += (_, message) => _trayIcon?.ShowBalloon(message);

        _hotkeys = new HotkeyService();
        _hotkeys.Pressed += (_, action) => OnHotkey(action);

        _overlay.Start();
        if (loaded.Error is { } error)
        {
            _trayIcon.ShowBalloon(error, 6000);
        }

        // A config-load error balloon takes priority; hotkey problems still show red on the settings page.
        ApplyHotkeys(notify: loaded.Error is null);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        EndEditing();
        if (_overlay is not null)
        {
            SaveConfig();
            _overlay.Dispose();
        }

        _displays?.Dispose();
        _foreground?.Dispose();
        _media?.Dispose();
        _systemMetrics?.Dispose();
        _hotkeys?.Dispose();
        _trayIcon?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }

    internal static YesPlayMusicMode ToPlayerMode(ConnectionMode mode) => mode switch
    {
        ConnectionMode.LegacyApi => YesPlayMusicMode.Legacy,
        ConnectionMode.Mcp => YesPlayMusicMode.Mcp,
        _ => YesPlayMusicMode.Auto,
    };

    private void SaveConfig()
    {
        try
        {
            _configStore?.Save(Config);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _trayIcon?.ShowBalloon($"保存配置失败：{ex.Message}");
        }
    }

    /// <summary>Makes the overlay interactive and opens the canvas editor with its floating toolbar.</summary>
    private void BeginEditing()
    {
        if (_overlay is null || _editor is not null)
        {
            return;
        }

        var overlay = _overlay;
        overlay.SetEditing(true);
        var document = new EditorDocument(() => Config.ActiveLayout, SystemClock.Instance);
        _editor = new EditorController(overlay.Window, document, () => overlay.ApplyConfig(Config));
        _editor.ExitRequested += () => Dispatcher.BeginInvoke(EndEditing);
        var layouts = new LayoutActions(Config, document, SaveConfig, new WpfLayoutDialogs(overlay.Window));
        _toolbar = new EditorToolbarWindow(overlay.Window, _editor, () => Dispatcher.BeginInvoke(EndEditing), layouts);
        _toolbar.Show();
        // Editing always runs against an existing layout; a config with none cannot reach this point.
        _inspector = new InspectorWindow(
            overlay.Window,
            _editor,
            () => ThemeCatalog.Resolve(Config, Config.ActiveLayout!),
            Config,
            OnGlobalParamChanged,
            () => _toolbar?.ToggleThemeEditor(),
            new HotkeyBridge(
                () => _hotkeys?.Problems ?? new Dictionary<HotkeyAction, HotkeyProblem>(),
                () =>
                {
                    SaveConfig();
                    return ApplyHotkeys(notify: false);
                },
                recording => _hotkeys?.SetSuspended(recording, Config.Hotkeys)),
            new HwinfoBridge(() => Config.SystemStatus.HwinfoEnabled, () => _hwinfo?.Read()));
        _inspector.Show();
    }

    /// <summary>Re-registers the configured hotkeys; problems never throw and optionally raise one balloon.</summary>
    private IReadOnlyDictionary<HotkeyAction, HotkeyProblem> ApplyHotkeys(bool notify)
    {
        if (_hotkeys is null)
        {
            return new Dictionary<HotkeyAction, HotkeyProblem>();
        }

        var problems = _hotkeys.Apply(Config.Hotkeys);
        if (notify && problems.Count > 0)
        {
            var lines = problems.Select(p => $"{HotkeyBindings.Label(p.Key)} {HotkeyBindings.Get(Config.Hotkeys, p.Key)}：{HotkeyBindings.Describe(p.Value)}");
            _trayIcon?.ShowBalloon("部分热键不可用，可在编辑模式「全局 → 热键」中修改\n" + string.Join("\n", lines), 6000);
        }

        return problems;
    }

    private void OnHotkey(HotkeyAction action)
    {
        if (_overlay is null)
        {
            return;
        }

        switch (action)
        {
            case HotkeyAction.ToggleOverlay:
                OnTrayCommand(TrayCommand.ToggleOverlay, null);
                break;
            case HotkeyAction.ToggleEditor:
                OnTrayCommand(TrayCommand.ToggleEditor, null);
                break;
            case HotkeyAction.NextLayout when LayoutSchemes.Next(Config) is { } next:
                OnTrayCommand(TrayCommand.SwitchLayout, next.Id);
                _trayIcon?.ShowBalloon($"布局方案：{next.Name}", 1500);
                break;
            case HotkeyAction.ToggleClickThroughHover:
                _overlay.SetDimmed(!_overlay.Dimmed);
                break;
        }
    }

    /// <summary>A canvas/global inspector edit: re-applies the config to the overlay, syncs auto-start and persists.</summary>
    private void OnGlobalParamChanged(ParamSpec spec)
    {
        if (spec.Path == "General.AutoStart")
        {
            _autoStart?.Apply(AutoStartValueName, Config.General.AutoStart);
        }

        _overlay?.ApplyConfig(Config);
        SaveConfig();
    }

    /// <summary>Closes the editor, returns the overlay to click-through and persists the edited layout.</summary>
    private void EndEditing()
    {
        if (_editor is null)
        {
            return;
        }

        _inspector?.Close();
        _inspector = null;
        _toolbar?.Close();
        _toolbar = null;
        _editor.Dispose();
        _editor = null;
        _overlay?.SetEditing(false);
        SaveConfig();
    }

    private void OnWoken()
    {
        _overlay?.BringToTop();
        _trayIcon?.ShowBalloon("已在运行，窗口已前置", 2000);
    }

    private TrayMenuState TrayState() => new(
        _overlay?.Visible == true,
        _overlay?.Editing == true,
        Config.Layouts.Select(l => (l.Id, l.Name)).ToList(),
        Config.ActiveLayout?.Id ?? "",
        Config.General.AutoStart,
        Config.Hotkeys);

    private void OnTrayCommand(TrayCommand command, string? argument)
    {
        if (_overlay is null)
        {
            return;
        }

        switch (command)
        {
            case TrayCommand.ToggleOverlay:
                _overlay.SetVisible(!_overlay.Visible);
                break;
            case TrayCommand.ToggleEditor:
                if (_editor is null)
                {
                    BeginEditing();
                }
                else
                {
                    EndEditing();
                }

                break;
            case TrayCommand.SwitchLayout when argument is not null:
                EndEditing();
                _overlay.SwitchLayout(argument);
                SaveConfig();
                break;
            case TrayCommand.ToggleAutoStart:
                Config.General.AutoStart = !Config.General.AutoStart;
                _autoStart?.Apply(AutoStartValueName, Config.General.AutoStart);
                SaveConfig();
                break;
            case TrayCommand.OpenConfigFolder:
                Process.Start(new ProcessStartInfo(DataFolder) { UseShellExecute = true });
                break;
            case TrayCommand.Exit:
                Shutdown();
                break;
        }
    }
}
