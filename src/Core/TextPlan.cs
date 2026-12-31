using System.Collections.Generic;
using System.Text;

namespace CopyAndSimulateKeyboard.Core
{
    public enum TypingMode { Physical, Character }

    /// <summary>A character the target cannot receive, with its replacement (empty = left out).</summary>
    public sealed class Problem
    {
        public string Text { get; }
        public string Replacement { get; }
        public int Count { get; internal set; }
        internal Problem(string text, string replacement) { Text = text; Replacement = replacement; }
    }

    /// <summary>The clipboard text converted to key strokes, one entry per typed character.</summary>
    public sealed class TextPlan
    {
        private static readonly Dictionary<string, string> Equivalents = new Dictionary<string, string>
        {
            ["\u2018"] = "'", ["\u2019"] = "'", ["\u201A"] = "'", ["\u201C"] = "\"", ["\u201D"] = "\"", ["\u201E"] = "\"",
            ["\u00AB"] = "\"", ["\u00BB"] = "\"", ["\u2010"] = "-", ["\u2011"] = "-", ["\u2012"] = "-", ["\u2013"] = "-",
            ["\u2014"] = "-", ["\u2212"] = "-", ["\u2026"] = "...", ["\u00A0"] = " ", ["\u202F"] = " ", ["\u2009"] = " ",
            ["\u2022"] = "*", ["\u0153"] = "oe", ["\u0152"] = "OE", ["\u00E6"] = "ae", ["\u00C6"] = "AE",
        };

        private readonly Dictionary<string, Problem> _problems = new Dictionary<string, Problem>();

        public List<Stroke[]> Characters { get; } = new List<Stroke[]>();
        public int EnterCount { get; private set; }
        public int StrokeCount { get; private set; }
        public IReadOnlyCollection<Problem> Problems => _problems.Values;

        public static TextPlan Create(string text, KeyboardLayout layout, TypingMode mode, bool dropFinalEnter = false)
        {
            var plan = new TextPlan();
            text = text.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\u2028', '\n').Replace('\u2029', '\n');
            if (dropFinalEnter) text = text.TrimEnd('\n');
            if (mode == TypingMode.Physical) text = Compose(text);

            for (int i = 0; i < text.Length; i++)
            {
                string unit = char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])
                    ? text.Substring(i++, 2) : text[i].ToString();
                if (plan.TryAdd(unit, layout, mode)) continue;

                if (!plan._problems.TryGetValue(unit, out var problem))
                {
                    Equivalents.TryGetValue(unit, out var replacement);
                    plan._problems[unit] = problem = new Problem(unit, replacement ?? "");
                }
                problem.Count++;
                foreach (char c in problem.Replacement) plan.TryAdd(c.ToString(), layout, mode);
            }
            return plan;
        }

        private static string Compose(string text)
        {
            try { return text.Normalize(NormalizationForm.FormC); }
            catch (System.ArgumentException) { return text; } // broken surrogate pair: reported as a problem later
        }

        private bool TryAdd(string unit, KeyboardLayout layout, TypingMode mode)
        {
            char c = unit[0];
            Stroke[] strokes;
            if (mode == TypingMode.Character && c != '\n' && c != '\t')
            {
                if (char.IsControl(c) || (unit.Length == 1 && char.IsSurrogate(c))) return false;
                strokes = new Stroke[unit.Length];
                for (int i = 0; i < unit.Length; i++) strokes[i] = new Stroke(unit[i], unicode: true);
            }
            else if (unit.Length != 1 || !layout.TryGet(c, out strokes)) return false;

            Characters.Add(strokes);
            StrokeCount += strokes.Length;
            if (c == '\n') EnterCount++;
            return true;
        }
    }
}
