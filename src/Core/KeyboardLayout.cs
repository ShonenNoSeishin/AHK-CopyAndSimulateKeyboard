using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CopyAndSimulateKeyboard.Core
{
    /// <summary>
    /// Which physical keys produce which characters on the TARGET machine.
    /// Scan codes are positions on the keyboard, so nothing here depends on the host layout.
    /// </summary>
    public sealed class KeyboardLayout
    {
        private const char None = '\u25A1'; // "□" marks an empty level in the tables below

        private readonly Dictionary<char, Stroke[]> _map = new Dictionary<char, Stroke[]>();

        public string Id { get; }
        public string NameFr { get; }
        public string NameEn { get; }
        /// <summary>What the detection wizard's four keys display with this layout.</summary>
        public string Probe { get; }

        /// <summary>Four plain keys (no Enter, no dead key) which tell the supported layouts apart.</summary>
        public static readonly Stroke[] ProbeStrokes =
            { new Stroke(0x10), new Stroke(0x07), new Stroke(0x2B), new Stroke(0x35) };

        public IEnumerable<char> Characters => _map.Keys;

        public bool TryGet(char c, out Stroke[] strokes) => _map.TryGetValue(c, out strokes!);

        private KeyboardLayout(string id, string fr, string en, string letters, (int code, string levels)[] keys,
            (char spacing, char combining, int code, int level)[] dead)
        {
            Id = id; NameFr = fr; NameEn = en;

            // letters: three rows of physical keys starting at 0x10, 0x1E and 0x2C ("□" = not a letter)
            int[] rows = { 0x10, 0x1E, 0x2C };
            string[] letterRows = letters.Split(' ');
            for (int r = 0; r < 3; r++)
                for (int i = 0; i < letterRows[r].Length; i++)
                    if (letterRows[r][i] != None)
                    {
                        Add(letterRows[r][i], rows[r] + i, 0);
                        Add(char.ToUpperInvariant(letterRows[r][i]), rows[r] + i, 1);
                    }

            foreach (var (code, levels) in keys)
                for (int level = 0; level < levels.Length; level++)
                    if (levels[level] != None) Add(levels[level], code, level);

            var space = new Stroke(Scan.Space);
            _map[' '] = new[] { space };
            _map['\n'] = new[] { new Stroke(Scan.Enter) };
            _map['\t'] = new[] { new Stroke(Scan.Tab) };

            foreach (var (spacing, combining, code, level) in dead)
            {
                var key = At(code, level);
                // Dead acute/diaeresis + space gives ´ ¨ on Windows but ' " on Linux: leave those two unsupported.
                if (spacing != '\u00B4' && spacing != '\u00A8' && !_map.ContainsKey(spacing))
                    _map[spacing] = new[] { key, space };
                foreach (char letter in Composable(combining))
                {
                    string composed = new string(new[] { letter, combining }).Normalize(NormalizationForm.FormC);
                    if (composed.Length == 1 && !_map.ContainsKey(composed[0]))
                        _map[composed[0]] = new[] { key, _map[letter][0] };
                }
            }
            Probe = new string(ProbeStrokes.Select(s => _map.First(p => p.Value.Length == 1 && p.Value[0].Equals(s)).Key).ToArray());
        }

        private static string Composable(char combining)
        {
            switch (combining)
            {
                case '\u0303': return "anoANO";
                case '\u0308': return "aeiouyAEIOU";
                default: return "aeiouAEIOU";
            }
        }

        private static Stroke At(int code, int level) => new Stroke((ushort)code, level == 1, level == 2);

        private void Add(char c, int code, int level)
        {
            if (!_map.ContainsKey(c)) _map[c] = new[] { At(code, level) };
        }

        private const string Azerty = "azertyuiop qsdfghjklm wxcvbn";
        private const string Qwerty = "qwertyuiop asdfghjkl zxcvbnm";

        private static (int, string)[] FrenchKeys(bool linux) => new[]
        {
            (0x29, "²"), (0x02, "&1"), (0x03, linux ? "é2~" : "é2"), (0x04, "\"3#"), (0x05, "'4{"), (0x06, "(5["),
            (0x07, "-6|"), (0x08, linux ? "è7`" : "è7"), (0x09, "_8\\"), (0x0A, "ç9^"), (0x0B, "à0@"), (0x0C, ")°]"),
            (0x0D, "=+}"), (0x12, "eE€"), (0x1B, "$£¤"), (0x28, "ù%"), (0x2B, "*µ"), (0x56, "<>"),
            (0x32, ",?"), (0x33, ";."), (0x34, ":/"), (0x35, "!§"),
        };

        public static readonly IReadOnlyList<KeyboardLayout> All = new[]
        {
            new KeyboardLayout("fr-be", "Belge AZERTY (FR-BE)", "Belgian AZERTY (FR-BE)", Azerty, new[]
            {
                (0x29, "²³"), (0x02, "&1|"), (0x03, "é2@"), (0x04, "\"3#"), (0x05, "'4"), (0x06, "(5"), (0x07, "§6"),
                (0x08, "è7"), (0x09, "!8"), (0x0A, "ç9{"), (0x0B, "à0}"), (0x0C, ")°"), (0x0D, "-_"), (0x12, "eE€"),
                (0x1A, "□□["), (0x1B, "$*]"), (0x28, "ù%"), (0x2B, "µ£"), (0x56, "<>\\"),
                (0x32, ",?"), (0x33, ";."), (0x34, ":/"), (0x35, "=+"),
            }, new[]
            {
                ('^', '\u0302', 0x1A, 0), ('\u00A8', '\u0308', 0x1A, 1), ('\u00B4', '\u0301', 0x28, 2),
                ('`', '\u0300', 0x2B, 2), ('~', '\u0303', 0x35, 2),
            }),
            new KeyboardLayout("fr", "Français AZERTY – cible Windows", "French AZERTY – Windows target", Azerty, FrenchKeys(false), new[]
            {
                ('^', '\u0302', 0x1A, 0), ('\u00A8', '\u0308', 0x1A, 1), ('~', '\u0303', 0x03, 2), ('`', '\u0300', 0x08, 2),
            }),
            // Same keys, but ~ and ` are direct on Linux and dead keys on Windows.
            new KeyboardLayout("fr-linux", "Français AZERTY – cible Linux", "French AZERTY – Linux target", Azerty, FrenchKeys(true), new[]
            {
                ('^', '\u0302', 0x1A, 0), ('\u00A8', '\u0308', 0x1A, 1),
            }),
            new KeyboardLayout("us", "Américain QWERTY (US)", "US QWERTY", Qwerty, new[]
            {
                (0x29, "`~"), (0x02, "1!"), (0x03, "2@"), (0x04, "3#"), (0x05, "4$"), (0x06, "5%"), (0x07, "6^"),
                (0x08, "7&"), (0x09, "8*"), (0x0A, "9("), (0x0B, "0)"), (0x0C, "-_"), (0x0D, "=+"), (0x1A, "[{"),
                (0x1B, "]}"), (0x27, ";:"), (0x28, "'\""), (0x2B, "\\|"), (0x33, ",<"), (0x34, ".>"), (0x35, "/?"),
            }, new (char, char, int, int)[0]),
            new KeyboardLayout("uk", "Britannique QWERTY (UK)", "UK QWERTY", Qwerty, new[]
            {
                (0x29, "`¬"), (0x02, "1!"), (0x03, "2\""), (0x04, "3£"), (0x05, "4$€"), (0x06, "5%"), (0x07, "6^"),
                (0x08, "7&"), (0x09, "8*"), (0x0A, "9("), (0x0B, "0)"), (0x0C, "-_"), (0x0D, "=+"), (0x1A, "[{"),
                (0x1B, "]}"), (0x27, ";:"), (0x28, "'@"), (0x2B, "#~"), (0x56, "\\|"), (0x33, ",<"), (0x34, ".>"), (0x35, "/?"),
            }, new (char, char, int, int)[0]),
        };

        public static KeyboardLayout Get(string? id) => All.FirstOrDefault(l => l.Id == id) ?? All[0];
    }
}
