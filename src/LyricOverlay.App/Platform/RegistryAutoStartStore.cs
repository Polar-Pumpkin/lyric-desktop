using LyricOverlay.Core.Startup;
using Microsoft.Win32;

namespace LyricOverlay.App.Platform;

/// <summary>
/// Real per-user auto-start store backed by the HKCU Run registry key.
/// </summary>
internal sealed class RegistryAutoStartStore : IAutoStartStore
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public string? Read(string name)
        => Registry.CurrentUser.OpenSubKey(RunKeyPath)?.GetValue(name) as string;

    public void Write(string name, string command)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
        key.SetValue(name, command);
    }

    public void Remove(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
    }
}
