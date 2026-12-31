using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using CopyAndSimulateKeyboard.Core;
using Microsoft.Win32;

namespace CopyAndSimulateKeyboard
{
    internal sealed class SettingsForm : Form
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        private readonly Settings _settings;
        private readonly ComboBox _layout, _mode, _speed, _key, _language;
        private readonly CheckBox _ctrl, _alt, _shift, _confirmEnter, _dropEnter, _startup;
        private readonly NumericUpDown _length;
        private readonly DataGridView _apps;

        public SettingsForm(Settings settings, string? lastExe, Action<Settings> save)
        {
            _settings = settings;
            Ui.Dialog(this, L.T("Paramètres", "Settings") + " – " + Program.Name);

            var layouts = KeyboardLayout.All.Select(l => new Choice<string>(l.Id, L.Name(l))).ToArray();
            var modes = new[] { TypingMode.Physical, TypingMode.Character }.Select(m => new Choice<TypingMode>(m, L.Name(m))).ToArray();
            var speeds = new[] { Speed.Fast, Speed.Normal, Speed.Slow }.Select(s => new Choice<Speed>(s, L.Name(s))).ToArray();
            _layout = Choice<string>.Combo(settings.Default.Layout, 330, layouts);
            _mode = Choice<TypingMode>.Combo(settings.Default.Mode, 330, modes);
            _speed = Choice<Speed>.Combo(settings.Default.Speed, 330, speeds);
            _key = Choice<string>.Combo(settings.Hotkey.Key, 60, Hotkey.KeyNames.Select(k => new Choice<string>(k, k)).ToArray());
            _language = Choice<string>.Combo(settings.Language, 200, new Choice<string>("", L.T("Celle de Windows", "Same as Windows")),
                new Choice<string>("fr", "Français"), new Choice<string>("en", "English"));
            _ctrl = Check("Ctrl", settings.Hotkey.Ctrl);
            _alt = Check("Alt", settings.Hotkey.Alt);
            _shift = Check(L.T("Maj", "Shift"), settings.Hotkey.Shift);
            _confirmEnter = Check(L.T("Demander confirmation si le texte contient des retours à la ligne", "Ask for confirmation if the text contains line breaks"), settings.ConfirmEnter);
            _length = new NumericUpDown { Maximum = 1000000, Increment = 100, Value = settings.ConfirmLength, Width = 90 };
            _dropEnter = Check(L.T("Ne pas taper les retours à la ligne en fin de texte", "Do not type line breaks at the end of the text"), settings.DropFinalEnter);
            _startup = Check(L.T("Démarrer avec Windows", "Start with Windows"), RunsAtStartup());

            _apps = new DataGridView
            {
                Width = 640, Height = 120, AllowUserToAddRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = SystemColors.Window,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, EditMode = DataGridViewEditMode.EditOnEnter,
            };
            _apps.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Application", ReadOnly = true, FillWeight = 70 });
            _apps.Columns.Add(Column(L.T("Disposition", "Layout"), layouts.Select(c => c.Label).ToArray()));
            _apps.Columns.Add(Column("Mode", modes.Select(c => c.Label).ToArray()));
            _apps.Columns.Add(Column(L.T("Vitesse", "Speed"), speeds.Select(c => c.Label).ToArray()));
            _apps.DataError += (s, e) => e.ThrowException = false;
            foreach (var app in settings.Apps) AddApp(app.Key, app.Value);

            var exe = new TextBox { Width = 180, Text = lastExe ?? "" };
            var add = Ui.Button(L.T("Ajouter", "Add"), () =>
            {
                string name = exe.Text.Trim().ToLowerInvariant();
                if (name == "" || name == "general" || name.IndexOfAny(new[] { '[', ']', '\\', '/' }) >= 0) return;
                if (!name.EndsWith(".exe")) name += ".exe";
                if (!_apps.Rows.Cast<DataGridViewRow>().Any(r => (string)r.Cells[0].Value == name)) AddApp(name, Read());
            });
            var remove = Ui.Button(L.T("Retirer", "Remove"), () =>
            {
                foreach (DataGridViewRow row in _apps.SelectedRows.Cast<DataGridViewRow>().ToArray()) _apps.Rows.Remove(row);
            });

            var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            void Row(string label, Control control)
            {
                var l = Ui.Text(label);
                l.Anchor = AnchorStyles.Left;
                control.Anchor = AnchorStyles.Left;
                grid.Controls.Add(l);
                grid.Controls.Add(control);
            }
            void Wide(Control control) { grid.Controls.Add(control); grid.SetColumnSpan(control, 2); }

            Wide(Ui.Text(L.T(
                "Copiez du texte, cliquez dans la machine distante, puis pressez le raccourci : le texte y est tapé au clavier.",
                "Copy some text, click into the remote machine, then press the hotkey: the text is typed there."), 640));
            Row(L.T("Raccourci", "Hotkey"), Ui.Flow(FlowDirection.LeftToRight, _ctrl, _alt, _shift, _key));
            Row(L.T("Clavier de la machine cible", "Target machine's keyboard"), _layout);
            Row(L.T("Mode d'envoi", "Sending mode"), _mode);
            Row(L.T("Vitesse", "Speed"), _speed);
            Row(L.T("Confirmer au-delà de (0 = jamais)", "Confirm above (0 = never)"), Ui.Flow(FlowDirection.LeftToRight, _length, Ui.Text(L.T("caractères", "characters"))));
            Wide(_confirmEnter);
            Wide(_dropEnter);
            Wide(_startup);
            Row(L.T("Langue", "Language"), _language);
            Wide(Ui.Text(L.T("Réglages propres à certaines applications (remplacent ceux ci-dessus) :", "Settings for specific applications (override those above):")));
            Wide(_apps);
            Wide(Ui.Flow(FlowDirection.LeftToRight, exe, add, remove));

            var ok = Ui.Button(L.T("Enregistrer", "Save"), () => { if (Collect()) { save(_settings); Close(); } });
            var cancel = Ui.Button(L.T("Annuler", "Cancel"), Close);
            Wide(Ui.Right(cancel, ok));
            Controls.Add(grid);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        private static CheckBox Check(string text, bool value) => new CheckBox { Text = text, Checked = value, AutoSize = true };

        private static DataGridViewComboBoxColumn Column(string title, string[] items)
        {
            var c = new DataGridViewComboBoxColumn { HeaderText = title, FlatStyle = FlatStyle.Flat };
            c.Items.AddRange(items);
            return c;
        }

        private void AddApp(string exe, Profile p) =>
            _apps.Rows.Add(exe, L.Name(KeyboardLayout.Get(p.Layout)), L.Name(p.Mode), L.Name(p.Speed));

        private Profile Read() => new Profile
        {
            Layout = Choice<string>.Of(_layout), Mode = Choice<TypingMode>.Of(_mode), Speed = Choice<Speed>.Of(_speed),
        };

        private bool Collect()
        {
            var hotkey = new Hotkey(_ctrl.Checked, _shift.Checked, _alt.Checked, Choice<string>.Of(_key));
            if (!hotkey.IsValid)
            {
                MessageBox.Show(this, L.T("Le raccourci doit contenir Ctrl ou Alt.", "The hotkey must include Ctrl or Alt."), Program.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            _apps.EndEdit();
            _settings.Hotkey = hotkey;
            _settings.Default = Read();
            _settings.Language = Choice<string>.Of(_language);
            _settings.ConfirmEnter = _confirmEnter.Checked;
            _settings.ConfirmLength = (int)_length.Value;
            _settings.DropFinalEnter = _dropEnter.Checked;
            _settings.Apps.Clear();
            foreach (DataGridViewRow row in _apps.Rows)
                _settings.Apps[(string)row.Cells[0].Value] = new Profile
                {
                    Layout = KeyboardLayout.All.First(l => L.Name(l) == (string)row.Cells[1].Value).Id,
                    Mode = new[] { TypingMode.Physical, TypingMode.Character }.First(m => L.Name(m) == (string)row.Cells[2].Value),
                    Speed = new[] { Speed.Fast, Speed.Normal, Speed.Slow }.First(s => L.Name(s) == (string)row.Cells[3].Value),
                };
            try { SetStartup(_startup.Checked); }
            catch (Exception e) when (e is UnauthorizedAccessException || e is System.Security.SecurityException || e is System.IO.IOException)
            {
                MessageBox.Show(this, L.T("Démarrage avec Windows non modifié : ", "Start with Windows not changed: ") + e.Message, Program.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            return true;
        }

        private static bool RunsAtStartup()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey)) return key?.GetValue(Program.Name) != null;
        }

        private static void SetStartup(bool on)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                if (on) key.SetValue(Program.Name, "\"" + Application.ExecutablePath + "\"");
                else key.DeleteValue(Program.Name, false);
        }
    }
}
