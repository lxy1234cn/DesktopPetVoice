using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using DesktopPetVoice.Interop;
using DesktopPetVoice.Models;

namespace DesktopPetVoice.Services;

/// <summary>把识别文字放进当前焦点控件：剪贴板粘贴或 Unicode 直接输入。</summary>
public sealed class TextInserter
{
    // 底层虚拟键：VK_CONTROL / V。
    private const ushort VkControl = 0x11;
    private const ushort VkV = 0x56;

    public Task<bool> InsertAsync(string text, InsertMode mode)
    {
        if (string.IsNullOrEmpty(text)) return Task.FromResult(false);
        return mode == InsertMode.Direct ? TypeUnicodeAsync(text) : PasteAsync(text);
    }

    /// <summary>模拟按一次 Enter。是否被目标程序当作“发送”由目标程序决定。</summary>
    public bool SendEnter()
    {
        var inputs = new[]
        {
            KeyInput((ushort)NativeMethods.VK_RETURN, false),
            KeyInput((ushort)NativeMethods.VK_RETURN, true),
        };
        return NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.INPUT>()) == inputs.Length;
    }

    public bool TrySetClipboard(string text)
    {
        try
        {
            Clipboard.SetText(text);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<bool> PasteAsync(string text)
    {
        var previous = SnapshotClipboard();

        try
        {
            Clipboard.SetText(text);
        }
        catch
        {
            return false;
        }

        var sent = SendCtrlV();
        await Task.Delay(200);

        if (previous != null)
        {
            try
            {
                Clipboard.SetDataObject(previous, true);
            }
            catch
            {
                // 快照格式可能无法完整还原；转写文字保留在剪贴板中，不影响流程。
            }
        }

        return sent;
    }

    /// <summary>
    /// 在覆盖剪贴板前把常见格式的数据实体读出来，避免 OLE 延迟渲染的快照在恢复时失效。
    /// 仅保留常见格式；其它格式会被放弃。
    /// </summary>
    private static IDataObject? SnapshotClipboard()
    {
        try
        {
            var source = Clipboard.GetDataObject();
            if (source == null) return null;

            var snapshot = new DataObject();
            CopyString(source, snapshot, DataFormats.UnicodeText);
            CopyString(source, snapshot, DataFormats.Text);
            CopyString(source, snapshot, DataFormats.Html);
            CopyString(source, snapshot, DataFormats.Rtf);
            CopyString(source, snapshot, DataFormats.CommaSeparatedValue);

            try
            {
                var image = source.GetData(DataFormats.Bitmap, true);
                if (image != null) snapshot.SetData(DataFormats.Bitmap, image);
            }
            catch
            {
            }

            try
            {
                if (source.GetData(DataFormats.FileDrop, true) is string[] files)
                {
                    snapshot.SetData(DataFormats.FileDrop, files);
                }
            }
            catch
            {
            }

            try
            {
                var audio = source.GetData(DataFormats.WaveAudio, true);
                if (audio != null) snapshot.SetData(DataFormats.WaveAudio, audio);
            }
            catch
            {
            }

            return snapshot;
        }
        catch
        {
            return null;
        }
    }

    private static void CopyString(IDataObject source, DataObject target, string format)
    {
        try
        {
            if (source.GetData(format, true) is string value)
            {
                target.SetData(format, value);
            }
        }
        catch
        {
        }
    }

    private static bool SendCtrlV()
    {
        var inputs = new[]
        {
            KeyInput(VkControl, false),
            KeyInput(VkV, false),
            KeyInput(VkV, true),
            KeyInput(VkControl, true),
        };
        return NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.INPUT>()) == inputs.Length;
    }

    private static async Task<bool> TypeUnicodeAsync(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (ch is '\r' or '\n' or '\t') builder.Append(' ');
            else if (!char.IsControl(ch)) builder.Append(ch);
        }

        var clean = builder.ToString().Trim();
        if (clean.Length == 0) return false;

        const int chunkSize = 64;
        for (var offset = 0; offset < clean.Length; offset += chunkSize)
        {
            var length = Math.Min(chunkSize, clean.Length - offset);
            var inputs = new NativeMethods.INPUT[length * 2];
            for (var i = 0; i < length; i++)
            {
                var ch = clean[offset + i];
                inputs[i * 2] = UnicodeInput(ch, false);
                inputs[i * 2 + 1] = UnicodeInput(ch, true);
            }

            var sent = NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.INPUT>());
            if (sent != inputs.Length) return false;
            await Task.Delay(5);
        }

        return true;
    }

    private static NativeMethods.INPUT KeyInput(ushort vk, bool keyUp)
    {
        return new NativeMethods.INPUT
        {
            type = NativeMethods.INPUT_KEYBOARD,
            U = new NativeMethods.InputUnion
            {
                ki = new NativeMethods.KEYBDINPUT
                {
                    wVk = vk,
                    wScan = 0,
                    dwFlags = keyUp ? NativeMethods.KEYEVENTF_KEYUP : 0,
                    time = 0,
                    dwExtraInfo = IntPtr.Zero,
                },
            },
        };
    }

    private static NativeMethods.INPUT UnicodeInput(char ch, bool keyUp)
    {
        return new NativeMethods.INPUT
        {
            type = NativeMethods.INPUT_KEYBOARD,
            U = new NativeMethods.InputUnion
            {
                ki = new NativeMethods.KEYBDINPUT
                {
                    wVk = 0,
                    wScan = ch,
                    dwFlags = NativeMethods.KEYEVENTF_UNICODE | (keyUp ? NativeMethods.KEYEVENTF_KEYUP : 0),
                    time = 0,
                    dwExtraInfo = IntPtr.Zero,
                },
            },
        };
    }
}
