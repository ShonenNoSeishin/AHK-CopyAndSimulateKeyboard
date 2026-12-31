using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CopyAndSimulateKeyboard.Core
{
    public sealed class Hotkey : IEquatable<Hotkey>
    {
        public static readonly Hotkey Default = new Hotkey(true, true, false, "V");
        public static readonly Hotkey Fallback = new Hotkey(true, false, true, "V");
        public static readonly string[] KeyNames = Enumerable.Range('A', 26).Select(c => ((char)c).ToString())
            .Concat(Enumerable.Range(0, 10).Select(i => i.ToString()))
            .Concat(Enumerable.Range(1, 11).Select(i => "F" + i)).ToArray(); // F12 is reserved by Windows

        public bool Ctrl { get; }
        public bool Shift { get; }
        public bool Alt { get; }
        public string Key { get; }

        public Hotkey(bool ctrl, bool shift, bool alt, string key) { Ctrl = ctrl; Shift = shift; Alt = alt; Key = key; }

        private bool IsFunctionKey => Key.Length > 1;
        public bool IsValid => KeyNames.Contains(Key) && (Ctrl || Alt || IsFunctionKey);
        /// <summary>Windows virtual-key code.</summary>
        public int VirtualKey => IsFunctionKey ? 0x6F + int.Parse(Key.Substring(1)) : Key[0];

        public static Hotkey? Parse(string text)
        {
            var parts = text.Split('+').Select(p => p.Trim()).ToArray();
            var modifiers = parts.Take(parts.Length - 1).Select(p => p.ToLowerInvariant()).ToArray();
            if (modifiers.Any(m => m != "ctrl" && m != "shift" && m != "alt")) return null;
            var hotkey = new Hotkey(modifiers.Contains("ctrl"), modifiers.Contains("shift"), modifiers.Contains("alt"),
                parts.Last().ToUpperInvariant());
            return hotkey.IsValid ? hotkey : null;
        }

        public override string ToString() => (Ctrl ? "Ctrl+" : "") + (Alt ? "Alt+" : "") + (Shift ? "Shift+" : "") + Key;
        public bool Equals(Hotkey? o) => o != null && ToString() == o.ToString();
        public override bool Equals(object? obj) => Equals(obj as Hotkey);
        public override int GetHashCode() => ToString().GetHashCode();
    }

    public sealed class Profile
    {
        public string Layout = "fr-be";
        public TypingMode Mode = TypingMode.Physical;
        public Speed Speed = Speed.Normal;
        public Profile Clone() => (Profile)MemberwiseClone();
    }

    /// <summary>User settings, stored as a small INI file. Unknown or damaged values fall back to the default.</summary>
    public sealed class Settings
    {
        public Hotkey Hotkey = Hotkey.Default;
        public string Language = ""; // "" = follow Windows
        public bool ConfirmEnter = true;
        public int ConfirmLength = 500; // 0 = never
        public bool DropFinalEnter;
        public Profile Default = new Profile();
        /// <summary>Per-application settings, by lower-case executable name.</summary>
        public SortedDictionary<string, Profile> Apps = new SortedDictionary<string, Profile>(StringComparer.Ordinal);

        public Profile For(string? exe) => exe != null && Apps.TryGetValue(exe.ToLowerInvariant(), out var p) ? p : Default;

        public Settings Clone() => Parse(Serialize());

        public string Serialize()
        {
            var sb = new StringBuilder();
            sb.AppendLine("[general]").AppendLine("hotkey=" + Hotkey).AppendLine("language=" + Language)
              .AppendLine("confirmEnter=" + ConfirmEnter).AppendLine("confirmLength=" + ConfirmLength)
              .AppendLine("dropFinalEnter=" + DropFinalEnter);
            Write(sb, Default);
            foreach (var app in Apps) { sb.AppendLine("[" + app.Key + "]"); Write(sb, app.Value); }
            return sb.ToString();
        }

        private static void Write(StringBuilder sb, Profile p) =>
            sb.AppendLine("layout=" + p.Layout).AppendLine("mode=" + p.Mode).AppendLine("speed=" + p.Speed);

        public static Settings Parse(string text)
        {
            var s = new Settings();
            var profile = s.Default;
            bool general = true;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("[") && line.EndsWith("]") && line.Length > 2)
                {
                    string name = line.Substring(1, line.Length - 2).ToLowerInvariant();
                    general = name == "general";
                    profile = general ? s.Default : s.Apps[name] = s.Default.Clone();
                    continue;
                }
                int eq = line.IndexOf('=');
                if (eq < 0) continue;
                string key = line.Substring(0, eq).Trim(), value = line.Substring(eq + 1).Trim();
                switch (key)
                {
                    case "layout": if (KeyboardLayout.All.Any(l => l.Id == value)) profile.Layout = value; break;
                    case "mode": Read(value, ref profile.Mode); break;
                    case "speed": Read(value, ref profile.Speed); break;
                    case "hotkey" when general: s.Hotkey = Hotkey.Parse(value) ?? s.Hotkey; break;
                    case "language" when general: if (value == "fr" || value == "en") s.Language = value; break;
                    case "confirmEnter" when general: if (bool.TryParse(value, out var b)) s.ConfirmEnter = b; break;
                    case "dropFinalEnter" when general: if (bool.TryParse(value, out var d)) s.DropFinalEnter = d; break;
                    case "confirmLength" when general: if (int.TryParse(value, out var n) && n >= 0 && n <= 1000000) s.ConfirmLength = n; break;
                }
            }
            return s;
        }

        private static void Read<T>(string value, ref T target) where T : struct
        {
            if (Enum.TryParse(value, true, out T parsed) && Enum.IsDefined(typeof(T), parsed)) target = parsed;
        }

        public static Settings Load(string path)
        {
            try { return File.Exists(path) ? Parse(File.ReadAllText(path)) : new Settings(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return new Settings(); }
        }

        /// <summary>Writes a temporary file then swaps it in, so a crash cannot leave a half-written file.</summary>
        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path + ".tmp";
            File.WriteAllText(temp, Serialize());
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }
}
