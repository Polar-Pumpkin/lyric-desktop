using System.Runtime.InteropServices;
using LyricOverlay.Core.Config;

namespace LyricOverlay.App.Platform;

/// <summary>Physical modifier state for the 按住修饰键可点 click mode; works while the overlay is not focused.</summary>
internal static class KeyState
{
    private const int VkShift = 0x10;
    private const int VkControl = 0x11;
    private const int VkMenu = 0x12;

    public static bool IsDown(ClickModifier modifier)
    {
        var key = modifier switch
        {
            ClickModifier.Alt => VkMenu,
            ClickModifier.Shift => VkShift,
            _ => VkControl,
        };

        return (GetAsyncKeyState(key) & 0x8000) != 0;
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);
}
