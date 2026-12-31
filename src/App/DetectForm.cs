using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using CopyAndSimulateKeyboard.Core;

namespace CopyAndSimulateKeyboard
{
    /// <summary>Types four keys on the target and deduces its layout from what the user sees.</summary>
    internal sealed class DetectForm : Form
    {
        private readonly Func<Task<bool>> _type;
        private readonly Func<string?> _exe;
        private readonly Action<string, string?> _apply;
        private readonly FlowLayoutPanel _panel = Ui.Flow(FlowDirection.TopDown);

        public DetectForm(Func<Task<bool>> type, Func<string?> exe, Action<string, string?> apply)
        {
            _type = type; _exe = exe; _apply = apply;
            Ui.Dialog(this, L.T("Détecter la disposition de la cible", "Detect the target's layout"));
            TopMost = true;
            Controls.Add(_panel);
            Start(null);
        }

        private void Show(params Control[] controls)
        {
            AcceptButton = null;
            while (_panel.Controls.Count > 0) _panel.Controls[0].Dispose();
            _panel.Controls.AddRange(controls);
        }

        private void Start(string? message)
        {
            if (message != null) Show(Ui.Text(message, 460));
            else Show();
            _panel.Controls.Add(Ui.Text(L.T(
                "1. Ouvrez un champ de texte ou un terminal dans la machine cible (pas un champ de mot de passe).\n"
                + "2. Pressez Démarrer, puis cliquez dans ce champ avant la fin du compte à rebours.\n"
                + "3. Quatre caractères y seront tapés, sans Entrée. Vous indiquerez ce qui s'affiche.",
                "1. Open a text field or a terminal in the target machine (not a password field).\n"
                + "2. Press Start, then click into that field before the countdown ends.\n"
                + "3. Four characters will be typed, without Enter. You then pick what is displayed."), 460));
            var start = Ui.Button(L.T("Démarrer", "Start"), Countdown);
            _panel.Controls.Add(Ui.Right(Ui.Button(L.T("Fermer", "Close"), Close), start));
            AcceptButton = start;
            ActiveControl = start;
        }

        private async void Countdown()
        {
            try
            {
                var label = Ui.Text("", 460);
                Show(label);
                for (int s = 5; s > 0; s--)
                {
                    label.Text = L.T($"Cliquez dans la machine cible… {s}", $"Click into the target machine… {s}");
                    await Task.Delay(1000);
                    if (IsDisposed) return;
                }
                bool typed = await _type();
                if (IsDisposed) return;
                if (typed) Ask();
                else Start(L.T("⚠ Rien n'a été tapé : la fenêtre cible n'était pas active.", "⚠ Nothing was typed: the target window was not active."));
                Activate();
            }
            catch (Exception e) { if (!IsDisposed) Start("⚠ " + e.Message); }
        }

        private void Ask()
        {
            string? exe = _exe();
            Show(Ui.Text(L.T("Que voyez-vous dans la machine cible ?", "What do you see in the target machine?"), 460));
            var onlyApp = new CheckBox
            {
                AutoSize = true, Enabled = exe != null,
                Text = exe == null ? L.T("Seulement pour cette application", "Only for this application") : L.T($"Seulement pour {exe}", $"Only for {exe}"),
            };
            foreach (var layout in KeyboardLayout.All)
            {
                var b = Ui.Button(layout.Probe + "     " + L.Name(layout), () => { _apply(layout.Id, onlyApp.Checked ? exe : null); Close(); });
                b.UseMnemonic = false;
                b.MinimumSize = new Size(440, 0);
                b.TextAlign = ContentAlignment.MiddleLeft;
                _panel.Controls.Add(b);
            }
            _panel.Controls.Add(onlyApp);
            _panel.Controls.Add(Ui.Text(L.T(
                "Autre chose, ou rien ? Essayez la vitesse Lente, ou le mode Caractères, dans les paramètres.",
                "Something else, or nothing? Try the Slow speed, or the Characters mode, in the settings."), 460));
            _panel.Controls.Add(Ui.Right(Ui.Button(L.T("Fermer", "Close"), Close), Ui.Button(L.T("Recommencer", "Try again"), () => Start(null))));
        }
    }
}
