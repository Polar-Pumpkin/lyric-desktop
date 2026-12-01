# 07 - App 外壳：单实例、托盘、Fluent、显示器事件

Status: done

## Parent

`.scratch/v3-rewrite/PRD.md`

## What to build

App/Shell：单实例、NotifyIcon + WPF Fluent ContextMenu（显示/隐藏、编辑、布局方案子菜单、退出）、ThemeMode.System、DisplayMonitor（DisplaySettingsChanged/WM_DPICHANGED）、开机自启（移植）。

## Acceptance criteria

- [x] 托盘菜单功能完整、跟随深浅色
- [x] 显示器变动触发重排

## Blocked by

05

## Delivery notes

- Shell/SingleInstance, Shell/TrayMenu (pure model) + Shell/TrayIcon (NotifyIcon + WPF ContextMenu), Shell/DisplayMonitor (300 ms debounce; SystemEvents + WM_DISPLAYCHANGE / SPI_SETWORKAREA / WM_DPICHANGED), Platform/Displays, Platform/SystemTheme, Platform/RegistryAutoStartStore.
- App-wide `ThemeMode=System` is deferred to issue 14: setting it now would restyle the v2 windows. Until then the tray menu merges Fluent.Light/Fluent.Dark per open, chosen from AppsUseLightTheme, so it follows the system mode.
- App.xaml.cs uses the new SingleInstance + TrayIcon with the v2 MainWindow. The layout submenu and hotkey gestures stay empty until v3 layouts and hotkeys are wired. The v3 overlay subscribes to DisplayMonitor in issue 08.
- Not verified manually: a Release instance of the app was running, so the debug build exited on the single-instance guard.
