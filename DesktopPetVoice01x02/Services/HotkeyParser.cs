using System.Windows.Input;
using DesktopPetVoice.Interop;

namespace DesktopPetVoice.Services;

/// <summary>热键文本（如 F9、Ctrl+Alt+Space）与 Win32 修饰键/虚拟键之间的转换。</summary>
public static class HotkeyParser
{
    public static bool TryFormat(ModifierKeys modifiers, Key key, out string text)
    {
        text = "";
        if (!TryKeyToken(key, out var token)) return false;

        // 不带修饰键的普通字母/数字/空格会劫持日常输入，只允许无修饰键的功能键。
        if (modifiers == ModifierKeys.None && !isFunctionKey(key)) return false;

        var parts = new List<string>(5);
        if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(token);
        text = string.Join('+', parts);
        return true;
    }

    public static bool TryParse(string? text, out uint modifiers, out uint vk)
    {
        modifiers = 0;
        vk = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || parts.Any(string.IsNullOrEmpty)) return false;

        for (var i = 0; i < parts.Length - 1; i++)
        {
            switch (parts[i].ToLowerInvariant())
            {
                case "ctrl":
                case "control":
                    modifiers |= NativeMethods.MOD_CONTROL;
                    break;
                case "alt":
                    modifiers |= NativeMethods.MOD_ALT;
                    break;
                case "shift":
                    modifiers |= NativeMethods.MOD_SHIFT;
                    break;
                case "win":
                case "windows":
                    modifiers |= NativeMethods.MOD_WIN;
                    break;
                default:
                    return false;
            }
        }

        var token = parts[^1];
        if (!TryParseKeyToken(token, out vk)) return false;

        if (modifiers == 0 && !(vk >= 0x70 && vk <= 0x87)) return false;
        return true;
    }

    private static bool isFunctionKey(Key key)
    {
        return key >= Key.F1 && key <= Key.F24;
    }

    private static bool TryKeyToken(Key key, out string token)
    {
        token = "";
        if (key >= Key.F1 && key <= Key.F24)
        {
            token = "F" + ((int)key - (int)Key.F1 + 1);
            return true;
        }

        if (key >= Key.A && key <= Key.Z)
        {
            token = ((char)('A' + (int)key - (int)Key.A)).ToString();
            return true;
        }

        if (key >= Key.D0 && key <= Key.D9)
        {
            token = ((char)('0' + (int)key - (int)Key.D0)).ToString();
            return true;
        }

        if (key == Key.Space)
        {
            token = "Space";
            return true;
        }

        return false;
    }

    private static bool TryParseKeyToken(string token, out uint vk)
    {
        vk = 0;
        if (token.Equals("Space", StringComparison.OrdinalIgnoreCase))
        {
            vk = 0x20;
            return true;
        }

        if (token.Length == 1 && char.IsLetterOrDigit(token[0]))
        {
            var c = char.ToUpperInvariant(token[0]);
            if (c is >= 'A' and <= 'Z') vk = (uint)('A' + c - 'A');
            else if (c is >= '0' and <= '9') vk = (uint)('0' + c - '0');
            else return false;
            return true;
        }

        if (token.Length is >= 2 and <= 3 && (token[0] == 'F' || token[0] == 'f'))
        {
            if (int.TryParse(token.AsSpan(1), out var number) && number is >= 1 and <= 24)
            {
                vk = (uint)(0x70 + number - 1);
                return true;
            }
        }

        return false;
    }
}
