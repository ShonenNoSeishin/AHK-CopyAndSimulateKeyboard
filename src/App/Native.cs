using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace CopyAndSimulateKeyboard
{
    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public UIntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public UIntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Explicit)]
        public struct InputUnion { [FieldOffset(0)] public KEYBDINPUT ki; [FieldOffset(0)] public MOUSEINPUT mi; }
        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT { public uint type; public InputUnion u; }

        public const uint KEYEVENTF_EXTENDEDKEY = 1, KEYEVENTF_KEYUP = 2, KEYEVENTF_UNICODE = 4, KEYEVENTF_SCANCODE = 8;
        public const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_CAPITAL = 0x14, VK_ESCAPE = 0x1B, VK_LWIN = 0x5B, VK_RWIN = 0x5C;
        public const int WM_HOTKEY = 0x312;
        public const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_NOREPEAT = 0x4000;

        [DllImport("user32", SetLastError = true)] public static extern uint SendInput(uint count, INPUT[] inputs, int size);
        [DllImport("user32", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);
        [DllImport("user32")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32")] public static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(IntPtr hwnd, StringBuilder text, int size);
        [DllImport("user32")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32")] public static extern short GetKeyState(int vk);
        [DllImport("user32")] public static extern IntPtr SendMessageTimeoutW(IntPtr hwnd, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32")] public static extern bool DestroyIcon(IntPtr icon);
        [DllImport("winmm")] public static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm")] public static extern uint timeEndPeriod(uint ms);
        [DllImport("kernel32", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageNameW(IntPtr process, uint flags, StringBuilder name, ref int size);
        [DllImport("kernel32")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("advapi32", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
        [DllImport("advapi32")] private static extern bool GetTokenInformation(IntPtr token, int kind, out int value, int size, out int needed);

        public static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

        public static uint ProcessId(IntPtr hwnd) { GetWindowThreadProcessId(hwnd, out uint pid); return pid; }

        public static string Title(IntPtr hwnd)
        {
            var sb = new StringBuilder(256);
            GetWindowTextW(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }

        /// <summary>Lower-case executable name of the process owning a window, or null.</summary>
        public static string? ExeName(IntPtr hwnd) => WithProcess(hwnd, p =>
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return QueryFullProcessImageNameW(p, 0, sb, ref size) ? System.IO.Path.GetFileName(sb.ToString()).ToLowerInvariant() : null;
        }, null);

        /// <summary>Windows silently drops simulated input sent to a program running as administrator, unless we are one too.</summary>
        public static bool IsMoreElevatedThanUs(IntPtr hwnd)
        {
            using (var me = Process.GetCurrentProcess())
                if (Elevated(me.Handle)) return false;
            return WithProcess(hwnd, Elevated, false);
        }

        private static bool Elevated(IntPtr process)
        {
            if (!OpenProcessToken(process, 8 /* TOKEN_QUERY */, out var token))
                return Marshal.GetLastWin32Error() == 5; // access denied: a more privileged process
            try { return GetTokenInformation(token, 20 /* TokenElevation */, out int on, 4, out _) && on != 0; }
            finally { CloseHandle(token); }
        }

        private static T WithProcess<T>(IntPtr hwnd, Func<IntPtr, T> read, T otherwise)
        {
            IntPtr process = OpenProcess(0x1000 /* QUERY_LIMITED_INFORMATION */, false, ProcessId(hwnd));
            if (process == IntPtr.Zero) return otherwise;
            try { return read(process); }
            finally { CloseHandle(process); }
        }
    }
}
