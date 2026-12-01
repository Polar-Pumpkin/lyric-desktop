using System.Windows;
using Microsoft.Win32;

namespace LyricOverlay.App.Platform;

/// <summary>
/// Windows app light/dark mode. Used to style surfaces (tray menu) with the matching Fluent
/// dictionary while v2 windows still run without Application.ThemeMode.
/// </summary>
internal static class SystemTheme
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public static bool AppsUseLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("AppsUseLightTheme") is not int value || value != 0;
        }
        catch
        {
            return true;
        }
    }

    /// <summary>The Fluent theme dictionary for the given mode (built into PresentationFramework.Fluent).</summary>
    public static ResourceDictionary FluentDictionary(bool light)
    {
        // LoadComponent resolves the component URI without needing pack://application registered
        // (so it also works before an Application exists, e.g. in tests).
        return (ResourceDictionary)Application.LoadComponent(new Uri(
            $"/PresentationFramework.Fluent;component/Themes/Fluent.{(light ? "Light" : "Dark")}.xaml",
            UriKind.Relative));
    }
}
