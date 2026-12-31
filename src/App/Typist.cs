using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using CopyAndSimulateKeyboard.Core;

namespace CopyAndSimulateKeyboard
{
    /// <summary>Runs the engine on a background thread, with progress window and Escape to stop. UI thread only.</summary>
    internal sealed class Typist
    {
        private const int EscapeId = 2;
        private readonly HotkeyWindow _hotkeys;
        private CancellationTokenSource? _cancel;

        public Typist(HotkeyWindow hotkeys)
        {
            _hotkeys = hotkeys;
            _hotkeys.Pressed += id => { if (id == EscapeId) Stop(); };
        }

        public bool Busy => _cancel != null;

        public void Stop() => _cancel?.Cancel();

        public async Task<TypingResult> Type(IntPtr target, IReadOnlyList<Stroke[]> characters, Pace pace, TimeSpan estimate)
        {
            if (Busy) return new TypingResult(StopReason.Cancelled, 0);
            using (var cancel = _cancel = new CancellationTokenSource())
            {
                // The target's Caps Lock follows ours, and would swap upper and lower case: turn it off meanwhile.
                bool caps = (Native.GetKeyState(Native.VK_CAPITAL) & 1) != 0;
                int typed = 0;
                ProgressForm? window = null;
                var timer = new System.Windows.Forms.Timer { Interval = 100 };
                timer.Tick += (s, e) => window?.Report(Volatile.Read(ref typed));
                try
                {
                    if (estimate.TotalMilliseconds > 700)
                    {
                        window = new ProgressForm(characters.Count);
                        window.Show();
                        timer.Start();
                    }
                    bool escape = _hotkeys.Register(EscapeId, 0, Native.VK_ESCAPE);
                    window?.EscapeAvailable(escape);
                    return await Task.Run(() => Run(target, characters, pace, caps, cancel.Token, n => Volatile.Write(ref typed, n)));
                }
                finally
                {
                    _hotkeys.Unregister(EscapeId);
                    timer.Dispose();
                    window?.Dispose();
                    _cancel = null;
                }
            }
        }

        private static TypingResult Run(IntPtr target, IReadOnlyList<Stroke[]> characters, Pace pace, bool caps,
            CancellationToken cancel, Action<int> progress)
        {
            var host = new WindowsTypingHost(target);
            Native.timeBeginPeriod(1); // otherwise a 5 ms pause lasts 15 ms
            try
            {
                for (int waited = 0; host.UserHoldsModifier() && waited < 10000 && !cancel.IsCancellationRequested; waited += 10) host.Sleep(10);
                caps = caps && !host.UserHoldsModifier() && host.TargetHasFocus();
                if (caps) host.PressCapsLock();
                try { return new TypingEngine(host, pace).Run(characters, cancel, progress); }
                finally { if (caps) host.PressCapsLock(); }
            }
            catch (InvalidOperationException) { return new TypingResult(StopReason.SendFailed, 0); }
            finally { Native.timeEndPeriod(1); }
        }
    }

    /// <summary>Invisible window receiving global hotkeys.</summary>
    internal sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        public event Action<int>? Pressed;

        public HotkeyWindow() { CreateHandle(new CreateParams()); }

        public bool Register(int id, uint modifiers, int key)
        {
            Unregister(id);
            return Native.RegisterHotKey(Handle, id, modifiers | Native.MOD_NOREPEAT, (uint)key);
        }

        public bool Register(int id, Hotkey h) => Register(id,
            (h.Ctrl ? Native.MOD_CONTROL : 0) | (h.Shift ? Native.MOD_SHIFT : 0) | (h.Alt ? Native.MOD_ALT : 0), h.VirtualKey);

        public void Unregister(int id) => Native.UnregisterHotKey(Handle, id);

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY) Pressed?.Invoke(m.WParam.ToInt32());
            base.WndProc(ref m);
        }

        public void Dispose() => DestroyHandle();
    }
}
