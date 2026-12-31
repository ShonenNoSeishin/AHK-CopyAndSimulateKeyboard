using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using CopyAndSimulateKeyboard.Core;
using Xunit;

/// <summary>On Windows only (GitHub Actions): checks every table entry against Microsoft's own keyboard layouts.</summary>
public class WindowsLayoutTests
{
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr LoadKeyboardLayoutW(string id, uint flags);
    [DllImport("user32")] static extern uint MapVirtualKeyExW(uint code, uint type, IntPtr hkl);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, [Out] StringBuilder text, int size, uint flags, IntPtr hkl);

    [Theory]
    [InlineData("fr-be", "0000080C"), InlineData("fr", "0000040C"), InlineData("us", "00000409"), InlineData("uk", "00000809")]
    public void Tables_match_windows(string id, string klid)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return;
        IntPtr hkl = LoadKeyboardLayoutW(klid, 0x80 /* KLF_NOTELLSHELL */);
        Assert.Equal(Convert.ToInt64(klid, 16) & 0xFFFF, hkl.ToInt64() & 0xFFFF);
        var layout = KeyboardLayout.Get(id);
        var wrong = layout.Characters.Where(c => c != '\n').Select(c => (c, got: Decode(layout, c, hkl))).Where(x => x.got != x.c.ToString()).ToList();
        Assert.True(wrong.Count == 0, string.Join("; ", wrong.Select(x => $"'{x.c}' -> '{x.got}'")));
    }

    private static string Decode(KeyboardLayout layout, char c, IntPtr hkl)
    {
        layout.TryGet(c, out var strokes);
        string result = "";
        foreach (var s in strokes)
        {
            var state = new byte[256];
            if (s.Shift) state[0x10] = 0x80;
            if (s.AltGr) state[0x11] = state[0x12] = 0x80;
            uint vk = MapVirtualKeyExW(s.Code, 3, hkl);
            var sb = new StringBuilder(8);
            int n = ToUnicodeEx(vk, s.Code, state, sb, 8, 0, hkl);
            if (n > 0) result += sb.ToString(0, n);
        }
        return result;
    }
}
