using System;

namespace CopyAndSimulateKeyboard.Core
{
    /// <summary>One low-level event: a physical key (scan code) or a Unicode UTF-16 unit.</summary>
    public readonly struct KeyEvent : IEquatable<KeyEvent>
    {
        public readonly ushort Code;
        public readonly bool Up;
        public readonly bool Extended;
        public readonly bool Unicode;

        public KeyEvent(ushort code, bool up, bool extended = false, bool unicode = false)
        {
            Code = code; Up = up; Extended = extended; Unicode = unicode;
        }

        public bool Equals(KeyEvent o) => Code == o.Code && Up == o.Up && Extended == o.Extended && Unicode == o.Unicode;
        public override bool Equals(object? obj) => obj is KeyEvent e && Equals(e);
        public override int GetHashCode() => Code | (Up ? 1 << 16 : 0) | (Extended ? 1 << 17 : 0) | (Unicode ? 1 << 18 : 0);
        public override string ToString() => (Unicode ? "U" : Extended ? "E" : "") + Code.ToString("X2") + (Up ? "^" : "v");
    }

    public static class Scan
    {
        public const ushort Tab = 0x0F, Enter = 0x1C, Space = 0x39;
        public const ushort LeftCtrl = 0x1D, LeftShift = 0x2A, RightShift = 0x36, Alt = 0x38, CapsLock = 0x3A;
    }

    /// <summary>A key pressed and released, with the modifiers it needs.</summary>
    public readonly struct Stroke : IEquatable<Stroke>
    {
        public readonly ushort Code;
        public readonly bool Shift;
        public readonly bool AltGr;
        public readonly bool Unicode;

        public Stroke(ushort code, bool shift = false, bool altGr = false, bool unicode = false)
        {
            Code = code; Shift = shift; AltGr = altGr; Unicode = unicode;
        }

        public bool IsEnter => !Unicode && Code == Scan.Enter;

        public KeyEvent[] Down()
        {
            var events = new KeyEvent[1 + (Shift ? 1 : 0) + (AltGr ? 1 : 0)];
            int i = 0;
            if (Shift) events[i++] = new KeyEvent(Scan.LeftShift, false);
            if (AltGr) events[i++] = new KeyEvent(Scan.Alt, false, extended: true);
            events[i] = new KeyEvent(Code, false, unicode: Unicode);
            return events;
        }

        public KeyEvent[] Up()
        {
            var events = Down();
            Array.Reverse(events);
            for (int i = 0; i < events.Length; i++)
                events[i] = new KeyEvent(events[i].Code, true, events[i].Extended, events[i].Unicode);
            return events;
        }

        public bool Equals(Stroke o) => Code == o.Code && Shift == o.Shift && AltGr == o.AltGr && Unicode == o.Unicode;
        public override bool Equals(object? obj) => obj is Stroke s && Equals(s);
        public override int GetHashCode() => Code | (Shift ? 1 << 16 : 0) | (AltGr ? 1 << 17 : 0) | (Unicode ? 1 << 18 : 0);
        public override string ToString() => (Shift ? "Shift+" : "") + (AltGr ? "AltGr+" : "") + (Unicode ? "U" : "") + Code.ToString("X2");
    }
}
