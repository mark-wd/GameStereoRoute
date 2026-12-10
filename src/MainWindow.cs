// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace GameStereoRoute
{
    internal sealed class MainWindow : Form
    {
        readonly DarkComboBox game = new DarkComboBox(), chat = new DarkComboBox(), mic = new DarkComboBox();
        readonly Label badge = new Label(), note = new Label();
        readonly PictureBox logo = new PictureBox();
        readonly DarkButton refresh = new DarkButton(false), action = new DarkButton(true);
        readonly System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer { Interval = 500 };
        Devices devices;
        Routing routing;
        Process guard;
        Mutex lifetime;
        bool filling;     // the pickers are being repopulated, so their change events are ignored
        bool stopping;    // the guard was told to restore and has not exited yet
        bool exiting;     // the window closes once the guard exits
        bool confirmed;   // Windows reported the routed defaults at least once in this session

        enum Tone { Neutral, Active, Error }

        internal MainWindow()
        {
            SuspendLayout();
            Text = "GameStereoRoute";
            Icon = AppIcon(0);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(540, 512);
            BackColor = Palette.Window;
            ForeColor = Palette.Ink;
            Font = new Font("Segoe UI", 10);
            Place(logo, 26, 24, 46, 46);
            Caption("GameStereoRoute", 84, 15, 300, 37, 18, Palette.Ink, true);
            Caption("Separate game audio from voice chat", 86, 51, 310, 23, 9.5f, Palette.Muted, false);
            badge.TextAlign = ContentAlignment.MiddleCenter;
            badge.Font = new Font("Segoe UI", 9, FontStyle.Bold);
            Place(badge, 404, 29, 110, 30);
            Rule(91);
            Picker(game, "Game audio", "Main playback", 107, 0);
            Picker(chat, "Chat output", "Communications playback", 188, 1);
            Picker(mic, "Chat microphone", "Communications recording", 269, 2);
            note.TextAlign = ContentAlignment.MiddleLeft;
            note.Padding = new Padding(13, 2, 13, 2);
            note.Font = new Font("Segoe UI", 9.5f);
            Place(note, 26, 355, 488, 69);
            Rule(441);
            SetButton(refresh, "Refresh", 26, 112, 3);
            SetButton(action, "Start routing", 334, 180, 4);
            game.SelectedIndexChanged += delegate
            {
                if (!filling && devices != null) FillChat(Selected(chat), Selected(mic));
            };
            chat.SelectedIndexChanged += delegate { if (!filling) Check(); };
            mic.SelectedIndexChanged += delegate { if (!filling) Check(); };
            refresh.Click += delegate { Reload(); };
            action.Click += delegate { if (guard == null) Start(); else Stop(false); };
            poll.Tick += delegate { Poll(); };
            ResumeLayout(false);
        }

        void Place(Control c, int x, int y, int w, int h)
        {
            c.SetBounds(x, y, w, h);
            Controls.Add(c);
        }
        void Rule(int y) { Place(new Panel { BackColor = Palette.Line }, 26, y, 488, 1); }
        void Caption(string text, int x, int y, int w, int h, float size, Color color, bool bold)
        {
            Place(new Label { Text = text, UseMnemonic = false, ForeColor = color,
                Font = new Font(bold ? "Segoe UI Semibold" : "Segoe UI", size),
                TextAlign = ContentAlignment.MiddleLeft }, x, y, w, h);
        }
        void Picker(ComboBox picker, string title, string role, int y, int index)
        {
            Caption(title, 24, y, 218, 24, 10.5f, Palette.Ink, true);
            Place(new Label { Text = role, TextAlign = ContentAlignment.MiddleRight,
                Font = new Font("Segoe UI", 9), ForeColor = Palette.Muted }, 242, y, 274, 24);
            picker.AccessibleName = title;
            picker.DisplayMember = "";
            picker.Font = new Font("Segoe UI", 11);
            picker.TabIndex = index;
            picker.IntegralHeight = true;
            picker.MaxDropDownItems = 10;
            Place(picker, 26, y + 30, 488, 30);
        }
        void SetButton(Button b, string text, int x, int width, int index)
        {
            b.Text = text;
            b.Font = new Font("Segoe UI Semibold", 10);
            b.TabIndex = index;
            b.Cursor = Cursors.Hand;
            Place(b, x, 457, width, 39);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTitleBar.Apply(Handle, Palette.Window);
        }

        // build.cmd embeds the icon file so every size is available, not only the 32-pixel shell icon.
        // Size 0 loads the icon with all of its sizes. Any other value loads the single closest size.
        static Icon AppIcon(int size)
        {
            using (var stream = typeof(MainWindow).Assembly.GetManifestResourceStream("GameStereoRoute.ico"))
                return size == 0 ? new Icon(stream) : new Icon(stream, size, size);
        }

        static Bitmap Logo(int size)
        {
            using (var icon = AppIcon(256))
            using (var source = icon.ToBitmap())
            {
                var bitmap = new Bitmap(size, size);
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    g.DrawImage(source, 0, 0, size, size);
                }
                return bitmap;
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            logo.Image = Logo(logo.ClientSize.Width);
            Reload();
        }

        static string Selected(ComboBox box)
        {
            var endpoint = box.SelectedItem as Endpoint;
            return endpoint == null ? "" : endpoint.Id;
        }
        // Selects the first preferred id that is among the options, or else the first option.
        static void Fill(ComboBox box, IEnumerable<Endpoint> options, params string[] preferences)
        {
            var list = options.ToList();
            box.BeginUpdate();
            try
            {
                box.Items.Clear();
                foreach (var item in list) box.Items.Add(item);
                foreach (string id in preferences)
                {
                    var item = Devices.Find(list, id);
                    if (item != null) { box.SelectedItem = item; return; }
                }
                if (list.Count != 0) box.SelectedIndex = 0;
            }
            finally { box.EndUpdate(); }
        }

        void Reload()
        {
            filling = true;
            action.Enabled = false;
            try
            {
                if (!Session.Recover()) { Problem(Session.Describe(GuardExit.RestorePending)); return; }
                Choices saved = Choices.Load();
                string output = Selected(chat), input = Selected(mic);
                devices = new Devices();
                Fill(game, devices.GameOutputs, Selected(game), saved.Game, Audio.Default(Flow.Playback, Role.Multimedia));
                FillChat(output == "" ? saved.Chat : output, input == "" ? saved.Mic : input);
            }
            catch (Exception ex) { Problem(ex.Message); }
            finally { filling = false; }
        }

        void FillChat(string output, string input)
        {
            filling = true;
            try
            {
                var selected = game.SelectedItem as Endpoint;
                // Hands-free endpoints go last, and speakers lead the chat outputs.
                var alternatives = Devices.Separate(devices.Outputs, selected)
                    .OrderBy(e => e.HandsFree).ThenByDescending(e => e.IsSpeakers);
                var inputs = Devices.Separate(devices.Inputs, selected).OrderBy(e => e.HandsFree);
                Fill(chat, alternatives, output, Audio.Default(Flow.Playback, Role.Communications));
                Fill(mic, inputs, input, Audio.Default(Flow.Recording, Role.Communications), Audio.Default(Flow.Recording, Role.Console));
                if (devices.Inputs.Count == 0)
                {
                    mic.Items.Add("No connected microphone");
                    mic.SelectedIndex = 0;
                }
                mic.Enabled = devices.Inputs.Count != 0;
                Check();
            }
            catch (Exception ex) { Problem(ex.Message); }
            finally { filling = false; }
        }

        Choices CurrentChoices()
        {
            return new Choices { Game = Selected(game), Chat = Selected(chat), Mic = Selected(mic) };
        }

        void Check()
        {
            if (guard != null) return;
            if (File.Exists(Storage.RecoveryFile)) { Problem(Session.Describe(GuardExit.RestorePending)); return; }
            if (Selected(game) == "") { Problem("Connect a playback device and click Refresh."); return; }
            if (Selected(chat) == "") { Problem("Chat needs a separate output. Connect speakers, a monitor or a USB audio device, then click Refresh."); return; }
            if (!devices.Valid(CurrentChoices())) { Problem("Choose a separate microphone, such as a laptop or USB mic. Connect it and click Refresh."); return; }
            action.Enabled = true;
            Status("Ready", "Routing changes Windows defaults for all apps. Calls may use the selected chat speakers and microphone. Close this window to restore your defaults.", Tone.Neutral);
        }

        void Status(string state, string message, Tone tone)
        {
            badge.Text = state;
            note.Text = message;
            switch (tone)
            {
                case Tone.Error:
                    badge.ForeColor = Color.FromArgb(255, 196, 122);
                    badge.BackColor = Color.FromArgb(74, 46, 12);
                    note.ForeColor = Color.FromArgb(240, 205, 158);
                    note.BackColor = Color.FromArgb(43, 32, 16);
                    break;
                case Tone.Active:
                    badge.ForeColor = Palette.Accent;
                    badge.BackColor = Color.FromArgb(24, 56, 20);
                    note.ForeColor = Color.FromArgb(180, 238, 168);
                    note.BackColor = Color.FromArgb(17, 38, 15);
                    break;
                default:
                    badge.ForeColor = Color.FromArgb(181, 194, 203);
                    badge.BackColor = Color.FromArgb(37, 45, 51);
                    note.ForeColor = Color.FromArgb(172, 185, 194);
                    note.BackColor = Palette.Field;
                    break;
            }
        }
        void Problem(string message)
        {
            action.Enabled = false;
            Status("Check setup", message, Tone.Error);
        }
        void LockPickers(bool locked)
        {
            game.Enabled = chat.Enabled = refresh.Enabled = !locked;
            mic.Enabled = !locked && devices != null && devices.Inputs.Count > 0;
        }

        void Start()
        {
            try
            {
                Choices choices = CurrentChoices();
                if (!new Devices().Valid(choices)) { Problem(Session.Describe(GuardExit.DeviceUnavailable)); return; }
                if (File.Exists(Storage.RecoveryFile)) { Problem(Session.Describe(GuardExit.RestorePending)); return; }
                choices.Save();
                routing = new Routing(choices);
                var id = Guid.NewGuid();
                lifetime = new Mutex(true, Session.LifetimeName(id));
                guard = Session.StartGuard(id);
                LockPickers(true);
                action.Text = "Stop and restore";
                confirmed = stopping = exiting = false;
                Status("Starting", "Checking that Windows applied the selected audio devices.", Tone.Neutral);
                poll.Start();
            }
            catch (Exception ex) { ReleaseLifetime(); Problem(ex.Message); }
        }

        // Giving up the lifetime mutex is the signal for the guard to restore the defaults and exit.
        void ReleaseLifetime()
        {
            if (lifetime == null) return;
            lifetime.ReleaseMutex();
            lifetime.Dispose();
            lifetime = null;
        }

        void Stop(bool exit)
        {
            exiting |= exit;
            stopping = true;
            action.Enabled = false;
            Status("Restoring", "Restoring the previous Windows defaults. Keep your devices connected.", Tone.Neutral);
            ReleaseLifetime();
        }

        void Poll()
        {
            if (guard.HasExited)
            {
                var exit = (GuardExit)guard.ExitCode;
                poll.Stop();
                ReleaseLifetime();
                guard.Dispose();
                guard = null;
                action.Text = "Start routing";
                LockPickers(false);
                // The guard failed, or it ended without being asked to.
                if (exit != GuardExit.Ok || !stopping)
                {
                    Problem(Session.Describe(exit));
                    WindowState = FormWindowState.Normal;
                }
                else if (exiting) Close();
                else Reload();
                return;
            }
            if (stopping) return;
            try
            {
                if (routing.Matches())
                {
                    confirmed = true;
                    Status("Active", "Start your game and leave GameStereoRoute open or minimized. Calls and voice chat can use the selected chat output and microphone.", Tone.Active);
                }
                else if (confirmed)
                    Status("Changed", "An audio default changed. Stop routing, reconnect your devices if needed and click Refresh before starting again.", Tone.Error);
            }
            catch (COMException) { Status("Unavailable", "Windows Audio is unavailable. Stop routing and check the connected devices.", Tone.Error); }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (guard == null) return;
            Stop(true);
            if (e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ReleaseLifetime();
                poll.Dispose();
                if (guard != null) guard.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
