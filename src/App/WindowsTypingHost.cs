using System;
using System.Runtime.InteropServices;
using System.Threading;
using CopyAndSimulateKeyboard.Core;

namespace CopyAndSimulateKeyboard
{
    internal sealed class WindowsTypingHost : ITypingHost
    {
        private const int TargetTimeout = 10000;
        private static readonly int InputSize = Marshal.SizeOf(typeof(Native.INPUT));
        private readonly IntPtr _target;

        public WindowsTypingHost(IntPtr target) { _target = target; }

        public void Send(KeyEvent[] events)
        {
            var inputs = new Native.INPUT[events.Length];
            for (int i = 0; i < events.Length; i++)
            {
                inputs[i].type = 1; // keyboard
                inputs[i].u.ki.wScan = events[i].Code;
                inputs[i].u.ki.dwFlags = (events[i].Unicode ? Native.KEYEVENTF_UNICODE : Native.KEYEVENTF_SCANCODE)
                    | (events[i].Extended ? Native.KEYEVENTF_EXTENDEDKEY : 0) | (events[i].Up ? Native.KEYEVENTF_KEYUP : 0);
            }
            if (Native.SendInput((uint)inputs.Length, inputs, InputSize) != inputs.Length)
                throw new InvalidOperationException("SendInput: " + Marshal.GetLastWin32Error());
        }

        public void Sleep(int milliseconds) => Thread.Sleep(milliseconds);

        public bool TargetHasFocus() => Native.GetForegroundWindow() == _target;

        public bool UserHoldsModifier() => Native.IsDown(Native.VK_CONTROL) || Native.IsDown(Native.VK_SHIFT)
            || Native.IsDown(Native.VK_MENU) || Native.IsDown(Native.VK_LWIN) || Native.IsDown(Native.VK_RWIN);

        public bool WaitForTarget() =>
            Native.SendMessageTimeoutW(_target, 0 /* WM_NULL */, IntPtr.Zero, IntPtr.Zero, 0, TargetTimeout, out _) != IntPtr.Zero;

        public void PressCapsLock()
        {
            Send(new[] { new KeyEvent(Scan.CapsLock, false) });
            Sleep(20);
            Send(new[] { new KeyEvent(Scan.CapsLock, true) });
            Sleep(20);
        }
    }
}
