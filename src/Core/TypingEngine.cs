using System;
using System.Collections.Generic;
using System.Threading;

namespace CopyAndSimulateKeyboard.Core
{
    public enum Speed { Fast, Normal, Slow }

    public enum StopReason { Completed, Cancelled, FocusLost, NotResponding, KeysHeld, SendFailed }

    public sealed class Pace
    {
        public readonly int Hold, Gap, AfterEnter;
        private Pace(int hold, int gap, int afterEnter) { Hold = hold; Gap = gap; AfterEnter = afterEnter; }

        public static Pace For(Speed speed)
        {
            switch (speed)
            {
                case Speed.Fast: return new Pace(1, 3, 10);
                case Speed.Slow: return new Pace(20, 30, 200);
                default: return new Pace(5, 10, 40);
            }
        }

        public TimeSpan Estimate(TextPlan plan) =>
            TimeSpan.FromMilliseconds((double)plan.StrokeCount * (Hold + Gap + 1) + (double)plan.EnterCount * AfterEnter);
    }

    /// <summary>What the engine needs from the operating system.</summary>
    public interface ITypingHost
    {
        /// <summary>Sends every event or throws.</summary>
        void Send(KeyEvent[] events);
        void Sleep(int milliseconds);
        bool TargetHasFocus();
        /// <summary>True while the user physically holds Ctrl, Alt, Shift or Win.</summary>
        bool UserHoldsModifier();
        /// <summary>Waits until the target has consumed what it received; false if it is hung.</summary>
        bool WaitForTarget();
    }

    public readonly struct TypingResult
    {
        public readonly StopReason Reason;
        public readonly int Typed;
        public TypingResult(StopReason reason, int typed) { Reason = reason; Typed = typed; }
    }

    /// <summary>
    /// Types a plan one stroke at a time. Input is never sent in one big block: consoles have small key queues,
    /// and when they overflow they lose key releases, which leaves Ctrl or Shift stuck on the target.
    /// </summary>
    public sealed class TypingEngine
    {
        private const int StrokesBetweenChecks = 16;
        private const int HeldKeysTimeout = 10000, HeldKeysPoll = 20;

        private readonly ITypingHost _host;
        private readonly Pace _pace;

        public TypingEngine(ITypingHost host, Pace pace) { _host = host; _pace = pace; }

        public TypingResult Run(IReadOnlyList<Stroke[]> characters, CancellationToken cancel, Action<int>? progress = null)
        {
            int typed = 0, strokes = 0;
            var reason = StopReason.Completed;
            try
            {
                foreach (var character in characters)
                {
                    foreach (var stroke in character)
                    {
                        var stop = Check(cancel, strokes++ % StrokesBetweenChecks == 0);
                        if (stop != null) { reason = stop.Value; return new TypingResult(reason, typed); }
                        Press(stroke);
                    }
                    typed++;
                    progress?.Invoke(typed);
                }
            }
            catch (InvalidOperationException) { reason = StopReason.SendFailed; }
            finally { ReleaseModifiers(_host, reason != StopReason.FocusLost); }
            return new TypingResult(reason, typed);
        }

        private StopReason? Check(CancellationToken cancel, bool full)
        {
            if (cancel.IsCancellationRequested) return StopReason.Cancelled;
            // A modifier held by the user would turn our letters into shortcuts: wait for it to be released.
            for (int waited = 0; _host.UserHoldsModifier(); waited += HeldKeysPoll)
            {
                if (cancel.IsCancellationRequested) return StopReason.Cancelled;
                if (waited >= HeldKeysTimeout) return StopReason.KeysHeld;
                _host.Sleep(HeldKeysPoll);
            }
            if (!_host.TargetHasFocus()) return StopReason.FocusLost;
            if (full && !_host.WaitForTarget()) return StopReason.NotResponding;
            // The wait above can be long: look again just before typing.
            if (cancel.IsCancellationRequested) return StopReason.Cancelled;
            return _host.TargetHasFocus() ? (StopReason?)null : StopReason.FocusLost;
        }

        private void Press(Stroke stroke)
        {
            try
            {
                _host.Send(stroke.Down());
                _host.Sleep(_pace.Hold);
            }
            finally { Release(stroke.Up()); }
            _host.Sleep(_pace.Gap + (stroke.IsEnter ? _pace.AfterEnter : 0));
        }

        /// <summary>A key left down would repeat forever: a refused release is tried once more.</summary>
        private void Release(KeyEvent[] events)
        {
            try { _host.Send(events); }
            catch (InvalidOperationException)
            {
                _host.Sleep(20);
                _host.Send(events);
                throw;
            }
        }

        /// <summary>
        /// Leaves no modifier down. With <paramref name="tap"/>, Shift, Ctrl and AltGr are also pressed again first:
        /// some consoles ignore the release of a key they already believe to be up.
        /// </summary>
        public static void ReleaseModifiers(ITypingHost host, bool tap)
        {
            KeyEvent Key(ushort code, bool up, bool ext = false) => new KeyEvent(code, up, ext);
            try
            {
                if (tap)
                {
                    host.Sleep(30);
                    // One at a time: Ctrl+Shift or Alt+Shift together could switch the keyboard layout.
                    host.Send(new[] { Key(Scan.LeftShift, false), Key(Scan.LeftShift, true) });
                    host.Sleep(10);
                    // AltGr inside Ctrl, so that Alt alone does not open the window's menu.
                    host.Send(new[]
                    {
                        Key(Scan.LeftCtrl, false), Key(Scan.Alt, false, true), Key(Scan.Alt, true, true), Key(Scan.LeftCtrl, true),
                    });
                    host.Sleep(10);
                }
                host.Send(new[]
                {
                    Key(Scan.LeftShift, true), Key(Scan.RightShift, true), Key(Scan.LeftCtrl, true),
                    Key(Scan.LeftCtrl, true, true), Key(Scan.Alt, true), Key(Scan.Alt, true, true),
                });
            }
            catch (InvalidOperationException) { } // nothing more can be done, and the caller already reports the failure
        }
    }
}
