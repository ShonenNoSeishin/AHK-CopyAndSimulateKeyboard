using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using CopyAndSimulateKeyboard.Core;

namespace CopyAndSimulateKeyboard
{
    internal static class Ui
    {
        public static readonly Font Font = new Font("Segoe UI", 9.75f);

        public static void Dialog(Form form, string title)
        {
            form.Text = title;
            form.Font = Font;
            form.FormBorderStyle = FormBorderStyle.FixedDialog;
            form.MaximizeBox = form.MinimizeBox = false;
            form.StartPosition = FormStartPosition.CenterScreen;
            form.AutoSize = true;
            form.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            form.Padding = new Padding(14);
        }

        public static Label Text(string text, int width = 0) => new Label
        {
            Text = text, AutoSize = true, MaximumSize = new Size(width, 0), Margin = new Padding(3, 6, 3, 6), UseMnemonic = false,
        };

        public static Button Button(string text, Action? click = null, DialogResult result = DialogResult.None)
        {
            var b = new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(10, 3, 10, 3), DialogResult = result };
            if (click != null) b.Click += (s, e) => click();
            return b;
        }

        public static FlowLayoutPanel Flow(FlowDirection direction, params Control[] controls)
        {
            var p = new FlowLayoutPanel { FlowDirection = direction, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty };
            p.Controls.AddRange(controls);
            return p;
        }

        public static FlowLayoutPanel Right(params Control[] controls)
        {
            var p = Flow(FlowDirection.RightToLeft, controls);
            p.Anchor = AnchorStyles.Right;
            p.Margin = new Padding(0, 12, 0, 0);
            return p;
        }

        public static string Duration(TimeSpan t) => t.TotalSeconds < 1 ? L.T("moins d'une seconde", "less than a second")
            : t.TotalSeconds < 60 ? $"{Math.Ceiling(t.TotalSeconds):0} s" : $"{(int)t.TotalMinutes} min {t.Seconds:00} s";
    }

    /// <summary>An entry of a drop-down list: a value and its label.</summary>
    internal sealed class Choice<T>
    {
        public T Value { get; }
        public string Label { get; }
        public Choice(T value, string label) { Value = value; Label = label; }
        public override string ToString() => Label;

        public static ComboBox Combo(T selected, int width, params Choice<T>[] choices)
        {
            var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width };
            c.Items.AddRange(choices);
            c.SelectedIndex = Math.Max(0, Array.FindIndex(choices, x => Equals(x.Value, selected)));
            return c;
        }

        public static T Of(ComboBox combo) => ((Choice<T>)combo.SelectedItem!).Value;
    }

    /// <summary>Small progress window which never takes the focus away from the target.</summary>
    internal sealed class ProgressForm : Form
    {
        private readonly ProgressBar _bar;
        private readonly Label _label;
        private readonly int _total;
        private string _hint = "";

        public ProgressForm(int total)
        {
            _total = total;
            Font = Ui.Font;
            FormBorderStyle = FormBorderStyle.None;
            BackColor = Color.FromArgb(32, 36, 44);
            ForeColor = Color.White;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(Font.Height * 20, Font.Height * 4);
            _label = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter };
            _bar = new ProgressBar { Dock = DockStyle.Bottom, Height = Font.Height / 2, Maximum = Math.Max(1, total) };
            Controls.Add(_label);
            Controls.Add(_bar);
            var area = Screen.FromHandle(Native.GetForegroundWindow()).WorkingArea;
            Location = new Point(area.Right - Width - 16, area.Bottom - Height - 16);
            Report(0);
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x08000000 | 0x80 | 0x8; // NOACTIVATE, TOOLWINDOW, TOPMOST
                return p;
            }
        }

        public void EscapeAvailable(bool available)
        {
            _hint = available ? L.T("Échap pour arrêter", "Esc to stop") : L.T("Changez de fenêtre pour arrêter", "Switch window to stop");
            Report(_bar.Value);
        }

        public void Report(int typed)
        {
            _bar.Value = Math.Min(typed, _bar.Maximum);
            _label.Text = $"{typed} / {_total}\n{_hint}";
        }
    }

    internal sealed class ConfirmForm : Form
    {
        public ConfirmForm(TextPlan plan, Profile profile, string window, TimeSpan estimate)
        {
            Ui.Dialog(this, Program.Name);
            TopMost = true;
            var layout = KeyboardLayout.Get(profile.Layout);
            // Counts only: the clipboard often holds a password, so its content is not displayed.
            string text = L.T($"Écrire {plan.Characters.Count} caractère(s) dans « {window} » ?", $"Type {plan.Characters.Count} character(s) into \"{window}\"?")
                + "\n" + (profile.Mode == TypingMode.Physical ? L.T("Disposition de la cible : ", "Target layout: ") + L.Name(layout) + "\n" : "")
                + L.T("Durée estimée : ", "Estimated time: ") + Ui.Duration(estimate);
            var panel = Ui.Flow(FlowDirection.TopDown, Ui.Text(text, 520));
            if (plan.EnterCount > 0)
                panel.Controls.Add(Ui.Text(L.T(
                    $"⚠ La touche Entrée sera pressée {plan.EnterCount} fois. Dans un terminal, chaque ligne peut être exécutée.",
                    $"⚠ The Enter key will be pressed {plan.EnterCount} time(s). In a terminal, each line may be executed."), 520));
            if (plan.Problems.Count > 0)
            {
                var lines = plan.Problems.Take(10).Select(p => "    " + Show(p.Text) + "  →  "
                    + (p.Replacement == "" ? L.T("omis", "left out") : p.Replacement == " " ? L.T("espace", "space") : p.Replacement)
                    + (p.Count > 1 ? $"   (× {p.Count})" : ""));
                panel.Controls.Add(Ui.Text(L.T("⚠ Caractères impossibles à taper avec cette disposition :", "⚠ Characters that cannot be typed with this layout:")
                    + "\n" + string.Join("\n", lines) + (plan.Problems.Count > 10 ? "\n    …" : ""), 520));
            }
            var ok = Ui.Button(L.T("Écrire", "Type"), null, DialogResult.OK);
            ok.Enabled = plan.Characters.Count > 0;
            var cancel = Ui.Button(L.T("Annuler", "Cancel"), null, DialogResult.Cancel);
            panel.Controls.Add(Ui.Right(cancel, ok));
            Controls.Add(panel);
            AcceptButton = ok;
            CancelButton = cancel;
            ActiveControl = ok;
            Shown += (s, e) => { Native.SetForegroundWindow(Handle); Activate(); };
        }

        private static string Show(string s) => s.Length == 1 && (char.IsControl(s[0]) || char.IsWhiteSpace(s[0]) || char.IsSurrogate(s[0])
            || char.GetUnicodeCategory(s[0]) == System.Globalization.UnicodeCategory.Format) ? $"U+{(int)s[0]:X4}" : s;
    }
}
