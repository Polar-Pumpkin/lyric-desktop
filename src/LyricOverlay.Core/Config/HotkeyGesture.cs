using System.Globalization;

namespace LyricOverlay.Core.Config;

/// <summary>Modifier flags with the same values as Win32 <c>MOD_ALT</c>/<c>MOD_CONTROL</c>/<c>MOD_SHIFT</c>/<c>MOD_WIN</c>.</summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 0x1,
    Ctrl = 0x2,
    Shift = 0x4,
    Win = 0x8,
}

/// <summary>
/// A global hotkey: modifiers plus a Win32 virtual-key code. The text form is <c>Ctrl+Alt+Shift+Win+Key</c>
/// (modifiers in that order); parsing accepts any order, any case and the aliases Control/Windows/Meta.
/// </summary>
public readonly record struct HotkeyGesture(HotkeyModifiers Modifiers, int VirtualKey)
{
    private static readonly (int Vk, string Name)[] NamedKeys =
    {
        (0x08, "Backspace"), (0x09, "Tab"), (0x0D, "Enter"), (0x13, "Pause"), (0x20, "Space"),
        (0x21, "PageUp"), (0x22, "PageDown"), (0x23, "End"), (0x24, "Home"),
        (0x25, "Left"), (0x26, "Up"), (0x27, "Right"), (0x28, "Down"),
        (0x2C, "PrintScreen"), (0x2D, "Insert"), (0x2E, "Delete"),
        (0x6A, "NumMultiply"), (0x6B, "NumAdd"), (0x6D, "NumSubtract"), (0x6E, "NumDecimal"), (0x6F, "NumDivide"),
        (0xBA, ";"), (0xBB, "="), (0xBC, ","), (0xBD, "-"), (0xBE, "."), (0xBF, "/"), (0xC0, "`"),
        (0xDB, "["), (0xDC, "\\"), (0xDD, "]"), (0xDE, "'"),
    };

    /// <summary>Whether the gesture can be registered: a known key, and at least Ctrl, Alt or Win unless it is F1–F24.</summary>
    public bool IsValid
        => KeyName(VirtualKey) is not null
           && ((Modifiers & (HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Win)) != 0 || IsFunctionKey(VirtualKey));

    public override string ToString()
    {
        var parts = new List<string>(5);
        if (Modifiers.HasFlag(HotkeyModifiers.Ctrl))
        {
            parts.Add("Ctrl");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Win))
        {
            parts.Add("Win");
        }

        parts.Add(KeyName(VirtualKey) ?? $"0x{VirtualKey:X2}");
        return string.Join("+", parts);
    }

    /// <summary>Parses a gesture string. Returns false for empty text, unknown names or a missing/duplicated key.</summary>
    public static bool TryParse(string? text, out HotkeyGesture gesture)
    {
        gesture = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var modifiers = HotkeyModifiers.None;
        int? key = null;
        foreach (var part in text.Split('+').Select(p => p.Trim()))
        {
            if (part.Length == 0)
            {
                return false;
            }

            var modifier = ModifierFromName(part);
            if (modifier != HotkeyModifiers.None)
            {
                if (key is not null)
                {
                    return false;
                }

                modifiers |= modifier;
                continue;
            }

            if (key is not null || KeyFromName(part) is not { } vk)
            {
                return false;
            }

            key = vk;
        }

        if (key is null)
        {
            return false;
        }

        gesture = new HotkeyGesture(modifiers, key.Value);
        return true;
    }

    /// <summary>The canonical text for <paramref name="text"/> when it parses, else the trimmed input (empty stays empty).</summary>
    public static string Canonical(string? text)
        => TryParse(text, out var gesture) ? gesture.ToString() : text?.Trim() ?? "";

    /// <summary>The display name of a virtual key, or null when hotkeys do not support it.</summary>
    public static string? KeyName(int vk)
    {
        if (vk is >= 0x41 and <= 0x5A or >= 0x30 and <= 0x39)
        {
            return ((char)vk).ToString();
        }

        if (IsFunctionKey(vk))
        {
            return "F" + (vk - 0x70 + 1).ToString(CultureInfo.InvariantCulture);
        }

        if (vk is >= 0x60 and <= 0x69)
        {
            return "Num" + (vk - 0x60).ToString(CultureInfo.InvariantCulture);
        }

        foreach (var (code, name) in NamedKeys)
        {
            if (code == vk)
            {
                return name;
            }
        }

        return null;
    }

    private static int? KeyFromName(string name)
    {
        if (name.Length == 1 && char.IsAsciiLetterOrDigit(name[0]))
        {
            return char.ToUpperInvariant(name[0]);
        }

        if (name.Length is 2 or 3 && (name[0] is 'F' or 'f')
            && int.TryParse(name.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var f) && f is >= 1 and <= 24)
        {
            return 0x70 + f - 1;
        }

        if (name.Length == 4 && name.StartsWith("Num", StringComparison.OrdinalIgnoreCase) && char.IsAsciiDigit(name[3]))
        {
            return 0x60 + (name[3] - '0');
        }

        foreach (var (code, keyName) in NamedKeys)
        {
            if (string.Equals(keyName, name, StringComparison.OrdinalIgnoreCase))
            {
                return code;
            }
        }

        return name.ToLowerInvariant() switch
        {
            "esc" or "escape" => null,
            "return" => 0x0D,
            "del" => 0x2E,
            "ins" => 0x2D,
            "pgup" => 0x21,
            "pgdn" => 0x22,
            _ => null,
        };
    }

    private static HotkeyModifiers ModifierFromName(string name) => name.ToLowerInvariant() switch
    {
        "ctrl" or "control" => HotkeyModifiers.Ctrl,
        "alt" => HotkeyModifiers.Alt,
        "shift" => HotkeyModifiers.Shift,
        "win" or "windows" or "meta" => HotkeyModifiers.Win,
        _ => HotkeyModifiers.None,
    };

    private static bool IsFunctionKey(int vk) => vk is >= 0x70 and <= 0x87;
}
