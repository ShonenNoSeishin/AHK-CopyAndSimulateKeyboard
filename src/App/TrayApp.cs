using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using CopyAndSimulateKeyboard.Core;

namespace CopyAndSimulateKeyboard
{
    internal sealed class TrayApp : ApplicationContext
    {
        private const int PasteId = 1;
        private static readonly Pace ProbePace = Pace.For(Speed.Slow);

        private readonly string _path;
        private readonly HotkeyWindow _hotkeys = new HotkeyWindow();
        private readonly Typist _typist;
        private readonly NotifyIcon _tray;
        private readonly Icon _icon, _pausedIcon;
        private readonly SynchronizationContext _ui;
        private readonly RegisteredWaitHandle _showWait;
        private Settings _settings;
        private Hotkey? _active;
        private bool _paused, _inPaste;
        private IntPtr _lastTarget;
        private string? _lastExe;
        private Form? _openForm;

        public TrayApp(Settings settings, string path, EventWaitHandle show, bool firstRun)
        {
            _settings = settings;
            _path = path;
            _typist = new Typist(_hotkeys);
            _icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
            _pausedIcon = Gray(_icon);
            _tray = new NotifyIcon { Icon = _icon, Visible = true, ContextMenuStrip = new ContextMenuStrip() };
            _tray.ContextMenuStrip.Opening += (s, e) => { e.Cancel = false; BuildMenu(); };
            _tray.DoubleClick += (s, e) => OpenSettings();
            BuildMenu();
            _hotkeys.Pressed += async id => { if (id == PasteId) await Guarded(Paste); };
            _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            _showWait = ThreadPool.RegisterWaitForSingleObject(show, (s, t) => _ui.Post(_ => OpenSettings(), null), null, -1, false);
            RegisterHotkey();
            if (firstRun) _ui.Post(_ => OpenSettings(), null);
        }

        private static async Task Guarded(Func<Task> action)
        {
            try { await action(); }
            catch (Exception e) { MessageBox.Show(e.Message, Program.Name, MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        // ---- Hotkey -------------------------------------------------------------------------------------------

        private void RegisterHotkey()
        {
            _hotkeys.Unregister(PasteId);
            _active = null;
            if (!_paused)
            {
                var wanted = _settings.Hotkey;
                foreach (var h in new[] { wanted, Hotkey.Fallback })
                    if (_hotkeys.Register(PasteId, h)) { _active = h; break; }
                if (_active == null)
                    Notify(L.T($"{wanted} et {Hotkey.Fallback} sont déjà pris par un autre programme. Choisissez un autre raccourci.",
                        $"{wanted} and {Hotkey.Fallback} are already used by another program. Choose another hotkey."), ToolTipIcon.Error);
                else if (!_active.Equals(wanted))
                    Notify(L.T($"{wanted} est déjà pris par un autre programme{OldVersion()} : utilisez {_active}.",
                        $"{wanted} is already used by another program{OldVersion()}: use {_active}."), ToolTipIcon.Warning);
            }
            _tray.Icon = _paused ? _pausedIcon : _icon;
            _tray.Text = Program.Name + "\n" + (_paused ? L.T("En pause", "Paused")
                : _active == null ? L.T("Aucun raccourci", "No hotkey") : _active.ToString());
        }

        private static string OldVersion()
        {
            foreach (var name in new[] { "Paste-QWERTY", "Paste-AZERTY-BE" })
            {
                var found = Process.GetProcessesByName(name);
                foreach (var p in found) p.Dispose();
                if (found.Length > 0) return L.T($" (l'ancien {name}.exe tourne encore)", $" (the old {name}.exe is still running)");
            }
            return "";
        }

        // ---- Pasting ------------------------------------------------------------------------------------------

        private async Task Paste()
        {
            if (_typist.Busy) { _typist.Stop(); return; }
            if (_inPaste) return;
            _inPaste = true;
            try
            {
                IntPtr target = Native.GetForegroundWindow();
                if (target == IntPtr.Zero || Native.ProcessId(target) == (uint)Process.GetCurrentProcess().Id) return;
                _lastTarget = target;
                _lastExe = Native.ExeName(target);

                string? text = await ReadClipboard();
                if (string.IsNullOrEmpty(text))
                {
                    Notify(L.T("Le presse-papiers ne contient pas de texte.", "The clipboard contains no text."), ToolTipIcon.Info);
                    return;
                }
                if (Native.IsMoreElevatedThanUs(target))
                {
                    Notify(L.T("Cette fenêtre tourne en administrateur : relancez CopyAndSimulateKeyboard en administrateur pour y écrire.",
                        "This window runs as administrator: restart CopyAndSimulateKeyboard as administrator to type into it."), ToolTipIcon.Warning);
                    return;
                }

                var profile = _settings.For(_lastExe);
                var plan = TextPlan.Create(text!, KeyboardLayout.Get(profile.Layout), profile.Mode, _settings.DropFinalEnter);
                var pace = Pace.For(profile.Speed);
                var estimate = pace.Estimate(plan);
                bool ask = plan.Problems.Count > 0 || (_settings.ConfirmEnter && plan.EnterCount > 0)
                    || (_settings.ConfirmLength > 0 && plan.Characters.Count > _settings.ConfirmLength);
                if (ask)
                {
                    using (var form = new ConfirmForm(plan, profile, Native.Title(target), estimate))
                    {
                        if (form.ShowDialog() != DialogResult.OK) { Native.SetForegroundWindow(target); return; }
                    }
                    if (!await Focus(target)) { Report(new TypingResult(StopReason.FocusLost, 0), plan.Characters.Count); return; }
                }
                if (plan.Characters.Count == 0) return;
                Report(await _typist.Type(target, plan.Characters, pace, estimate), plan.Characters.Count);
            }
            finally { _inPaste = false; }
        }

        /// <summary>Only reads: the clipboard is never modified. Null when it holds no text.</summary>
        private static async Task<string?> ReadClipboard()
        {
            for (int attempt = 0; ; attempt++)
            {
                try { return Clipboard.ContainsText() ? Clipboard.GetText(TextDataFormat.UnicodeText) : null; }
                catch (ExternalException) when (attempt < 10) { } // another program is holding it
                await Task.Delay(50);
            }
        }

        private static async Task<bool> Focus(IntPtr target)
        {
            for (int i = 0; i < 20; i++)
            {
                if (Native.GetForegroundWindow() == target) { await Task.Delay(150); return true; }
                Native.SetForegroundWindow(target);
                await Task.Delay(50);
            }
            return false;
        }

        private void Report(TypingResult result, int total)
        {
            string? why = null;
            switch (result.Reason)
            {
                case StopReason.Completed: return;
                case StopReason.Cancelled: why = L.T("Frappe arrêtée.", "Typing stopped."); break;
                case StopReason.FocusLost: why = L.T("Arrêt : la fenêtre active a changé.", "Stopped: the active window changed."); break;
                case StopReason.NotResponding: why = L.T("Arrêt : la fenêtre cible ne répond plus.", "Stopped: the target window is not responding."); break;
                case StopReason.KeysHeld: why = L.T("Arrêt : une touche Ctrl, Alt, Maj ou Windows est restée enfoncée.", "Stopped: a Ctrl, Alt, Shift or Windows key is being held."); break;
                case StopReason.SendFailed: why = L.T("Arrêt : Windows a refusé la frappe.", "Stopped: Windows refused the input."); break;
            }
            Notify(why + " " + L.T($"{result.Typed} caractère(s) sur {total}.", $"{result.Typed} of {total} character(s)."), ToolTipIcon.Warning);
        }

        private async Task UnlockTarget()
        {
            if (_typist.Busy || !Native.IsWindow(_lastTarget) || !await Focus(_lastTarget)) return;
            var host = new WindowsTypingHost(_lastTarget);
            await Task.Run(() => TypingEngine.ReleaseModifiers(host, true));
        }

        /// <summary>Used by the detection wizard: types the four probe keys in the window the user has just selected.</summary>
        internal async Task<bool> TypeProbe()
        {
            IntPtr target = Native.GetForegroundWindow();
            if (_typist.Busy || target == IntPtr.Zero || Native.ProcessId(target) == (uint)Process.GetCurrentProcess().Id) return false;
            _lastTarget = target;
            _lastExe = Native.ExeName(target);
            var strokes = KeyboardLayout.ProbeStrokes.Select(s => new[] { s }).ToList();
            return (await _typist.Type(target, strokes, ProbePace, TimeSpan.Zero)).Reason == StopReason.Completed;
        }

        // ---- Tray menu ----------------------------------------------------------------------------------------

        private void BuildMenu()
        {
            var items = _tray.ContextMenuStrip.Items;
            while (items.Count > 0) items[0].Dispose();

            items.Add(new ToolStripMenuItem(_paused ? L.T("En pause", "Paused")
                : _active == null ? L.T("Aucun raccourci actif", "No active hotkey")
                : L.T($"{_active} : écrire le presse-papiers", $"{_active}: type the clipboard")) { Enabled = false });
            items.Add(new ToolStripSeparator());
            foreach (var layout in KeyboardLayout.All)
                items.Add(new ToolStripMenuItem(L.Name(layout), null, (s, e) => Change(p => p.Layout = layout.Id)) { Checked = _settings.Default.Layout == layout.Id });
            items.Add(new ToolStripSeparator());
            var speed = new ToolStripMenuItem(L.T("Vitesse", "Speed"));
            foreach (Speed v in Enum.GetValues(typeof(Speed)))
                speed.DropDownItems.Add(new ToolStripMenuItem(L.Name(v), null, (s, e) => Change(p => p.Speed = v)) { Checked = _settings.Default.Speed == v });
            items.Add(speed);
            items.Add(L.T("Détecter la disposition de la cible…", "Detect the target's layout…"), null, (s, e) => OpenDetection());
            items.Add(new ToolStripMenuItem(L.T("Débloquer le clavier de la cible", "Unlock the target's keyboard"), null,
                async (s, e) => await Guarded(UnlockTarget)) { Enabled = Native.IsWindow(_lastTarget) });
            items.Add(new ToolStripSeparator());
            items.Add(L.T("Paramètres…", "Settings…"), null, (s, e) => OpenSettings());
            items.Add(new ToolStripMenuItem(L.T("Pause", "Pause"), null, (s, e) => { _paused = !_paused; _typist.Stop(); RegisterHotkey(); }) { Checked = _paused });
            items.Add(L.T("Quitter", "Quit"), null, (s, e) => ExitThread());
        }

        private void Change(Action<Profile> change)
        {
            change(_settings.Default);
            Save();
        }

        private void Save()
        {
            try { _settings.Save(_path); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Notify(L.T("Paramètres non enregistrés : ", "Settings not saved: ") + e.Message, ToolTipIcon.Error);
            }
        }

        private void OpenSettings() => Open(() => new SettingsForm(_settings.Clone(), _lastExe, updated =>
        {
            _settings = updated;
            L.Set(updated.Language);
            Save();
            RegisterHotkey();
        }));

        private void OpenDetection() => Open(() => new DetectForm(TypeProbe, () => _lastExe, (layout, exe) =>
        {
            if (exe == null) _settings.Default.Layout = layout;
            else
            {
                if (!_settings.Apps.TryGetValue(exe, out var profile)) _settings.Apps[exe] = profile = _settings.Default.Clone();
                profile.Layout = layout;
            }
            Save();
        }));

        private void Open(Func<Form> create)
        {
            if (_openForm == null)
            {
                _openForm = create();
                _openForm.Icon = _icon;
                _openForm.FormClosed += (s, e) => _openForm = null;
                _openForm.Show();
            }
            _openForm.Activate();
        }

        private void Notify(string text, ToolTipIcon icon) => _tray.ShowBalloonTip(5000, Program.Name, text, icon);

        private static Icon Gray(Icon icon)
        {
            using (var source = icon.ToBitmap())
            using (var gray = new Bitmap(source.Width, source.Height))
            {
                using (var g = Graphics.FromImage(gray)) ControlPaint.DrawImageDisabled(g, source, 0, 0, Color.Transparent);
                IntPtr handle = gray.GetHicon();
                try { using (var temporary = Icon.FromHandle(handle)) return (Icon)temporary.Clone(); }
                finally { Native.DestroyIcon(handle); }
            }
        }

        protected override void ExitThreadCore()
        {
            _typist.Stop();
            _showWait.Unregister(null);
            _tray.Visible = false;
            _tray.Dispose();
            _hotkeys.Dispose();
            base.ExitThreadCore();
        }
    }
}
