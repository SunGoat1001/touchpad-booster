using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace TouchpadBooster
{
    internal sealed class MainForm : Form
    {
        private const int HotkeyId = 0xB005;

        private readonly Settings settings;
        private readonly Booster booster;
        private bool allowShow;
        private bool exiting;
        private bool loading = true;
        private bool hotkeyRegistered;
        private bool touchpadPresent;
        private int statusTicks;

        private readonly Icon iconOn;
        private readonly Icon iconOff;
        private readonly NotifyIcon tray;
        private readonly ToolStripMenuItem trayEnabled;

        private CheckBox chkEnabled;
        private Label lblHotkey;
        private TrackBar trackBoost;
        private Label lblBoostValue;
        private TrackBar trackPrecision;
        private Label lblPrecisionValue;
        private RadioButton radTouchpad;
        private RadioButton radAll;
        private Label lblStatusDot;
        private Label lblStatus;
        private CheckBox chkStartup;
        private readonly Timer statusTimer;

        public MainForm(Settings settings, Booster booster, bool startHidden)
        {
            this.settings = settings;
            this.booster = booster;
            allowShow = !startHidden;

            iconOn = LoadIcon(SystemInformation.SmallIconSize);
            iconOff = MakeGrayIcon(iconOn);

            BuildUi();

            touchpadPresent = Booster.PrecisionTouchpadPresent();
            if (settings.FirstRun && !touchpadPresent)
                settings.TouchpadOnly = false; // no precision touchpad to tell apart: boost everything

            chkEnabled.Checked = settings.Enabled;
            trackBoost.Value = Clamp((int)Math.Round(settings.Boost * 10), trackBoost.Minimum, trackBoost.Maximum);
            trackPrecision.Value = Clamp(settings.Precision, 0, 10);
            radTouchpad.Checked = settings.TouchpadOnly;
            radAll.Checked = !settings.TouchpadOnly;
            chkStartup.Checked = Startup.IsEnabled();
            Startup.RefreshPath();
            loading = false;

            var menu = new ContextMenuStrip();
            menu.Items.Add("Open Touchpad Booster", null, delegate { ShowFromTray(); });
            trayEnabled = new ToolStripMenuItem("Boost enabled", null, delegate { chkEnabled.Checked = !chkEnabled.Checked; });
            menu.Items.Add(trayEnabled);
            menu.Items.Add(new ToolStripSeparator());
            foreach (var preset in new[] { 1.5, 2.0, 2.5, 3.0, 4.0 })
            {
                double p = preset;
                menu.Items.Add("Boost " + p.ToString("0.0", CultureInfo.InvariantCulture) + "×", null, delegate { trackBoost.Value = (int)Math.Round(p * 10); });
            }
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, delegate { ExitApp(); });
            menu.Items[0].Font = new Font(menu.Font, FontStyle.Bold);

            tray = new NotifyIcon();
            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowFromTray(); };
            tray.Visible = true;

            ApplySettings(false);

            statusTimer = new Timer();
            statusTimer.Interval = 250;
            statusTimer.Tick += delegate { UpdateStatus(); };
            statusTimer.Start();
            UpdateStatus();
        }

        // ---------- layout ----------

        private void BuildUi()
        {
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.None; // layout is scaled by hand with P()/Z()
            Font = new Font("Segoe UI", 9F);
            Text = "Touchpad Booster";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = Z(440, 470);
            BackColor = Color.White;
            Icon = LoadIcon(Z(32, 32));

            var muted = Color.FromArgb(96, 96, 96);
            var accent = Color.FromArgb(37, 99, 235);

            var title = new Label { Text = "Touchpad Booster", Font = new Font("Segoe UI Semibold", 15F), AutoSize = true, Location = P(14, 12) };
            var subtitle = new Label { Text = "Moves your touchpad cursor faster than the Windows maximum.", ForeColor = muted, AutoSize = true, Location = P(17, 46) };

            chkEnabled = new CheckBox { Text = "Boost enabled", Font = new Font("Segoe UI Semibold", 10F), AutoSize = true, Location = P(18, 82) };
            chkEnabled.CheckedChanged += delegate { OnChanged(); };
            lblHotkey = new Label { Text = "Ctrl+Alt+B toggles", ForeColor = muted, AutoSize = false, TextAlign = ContentAlignment.MiddleRight, Location = P(220, 84), Size = Z(202, 20) };

            var lblBoost = new Label { Text = "Speed boost", Font = new Font("Segoe UI Semibold", 9.5F), AutoSize = true, Location = P(17, 124) };
            lblBoostValue = new Label { Font = new Font("Segoe UI Semibold", 11F), ForeColor = accent, AutoSize = false, TextAlign = ContentAlignment.MiddleRight, Location = P(302, 120), Size = Z(120, 24) };
            trackBoost = new TrackBar { Minimum = 10, Maximum = 80, TickFrequency = 5, SmallChange = 1, LargeChange = 5, Location = P(10, 146), Size = Z(420, 34), AutoSize = false };
            trackBoost.ValueChanged += delegate { OnChanged(); };
            var boostScale = new Label { Text = "1× = Windows max", ForeColor = muted, AutoSize = false, Location = P(17, 182), Size = Z(200, 18) };
            var boostScaleMax = new Label { Text = "8×", ForeColor = muted, AutoSize = false, TextAlign = ContentAlignment.TopRight, Location = P(322, 182), Size = Z(100, 18) };

            var lblPrecision = new Label { Text = "Slow-movement precision", Font = new Font("Segoe UI Semibold", 9.5F), AutoSize = true, Location = P(17, 212) };
            lblPrecisionValue = new Label { Font = new Font("Segoe UI Semibold", 10F), ForeColor = accent, AutoSize = false, TextAlign = ContentAlignment.MiddleRight, Location = P(262, 209), Size = Z(160, 22) };
            trackPrecision = new TrackBar { Minimum = 0, Maximum = 10, TickFrequency = 1, SmallChange = 1, LargeChange = 2, Location = P(10, 236), Size = Z(420, 34), AutoSize = false };
            trackPrecision.ValueChanged += delegate { OnChanged(); };
            var precisionNote = new Label
            {
                Text = "Small, slow finger movements get less boost so you can still hit small targets; fast swipes get the full boost. Off = the same boost at every speed.",
                ForeColor = muted,
                AutoSize = false,
                Location = P(17, 274),
                Size = Z(410, 36)
            };

            var lblApply = new Label { Text = "Apply boost to", Font = new Font("Segoe UI Semibold", 9.5F), AutoSize = true, Location = P(17, 322) };
            radTouchpad = new RadioButton { Text = "Touchpad only", AutoSize = true, Location = P(20, 346) };
            radAll = new RadioButton { Text = "All pointing devices (incl. mouse)", AutoSize = true, Location = P(160, 346) };
            radTouchpad.CheckedChanged += delegate { OnChanged(); };
            radAll.CheckedChanged += delegate { OnChanged(); };

            var line = new Label { BorderStyle = BorderStyle.Fixed3D, AutoSize = false, Location = P(17, 380), Size = Z(406, 2) };

            lblStatusDot = new Label { Text = "●", Font = new Font("Segoe UI", 11F), AutoSize = true, Location = P(14, 388) };
            lblStatus = new Label { AutoSize = false, Location = P(34, 390), Size = Z(392, 36), ForeColor = Color.FromArgb(40, 40, 40) };

            chkStartup = new CheckBox { Text = "Start with Windows", AutoSize = true, Location = P(18, 436) };
            chkStartup.CheckedChanged += delegate { if (!loading) Startup.SetEnabled(chkStartup.Checked); };

            var btnHide = new Button { Text = "Hide to tray", Location = P(238, 431), Size = Z(94, 28), FlatStyle = FlatStyle.System };
            btnHide.Click += delegate { Hide(); };
            var btnExit = new Button { Text = "Exit", Location = P(338, 431), Size = Z(86, 28), FlatStyle = FlatStyle.System };
            btnExit.Click += delegate { ExitApp(); };

            Controls.AddRange(new Control[] {
                title, subtitle, chkEnabled, lblHotkey,
                lblBoost, lblBoostValue, boostScale, boostScaleMax,
                lblPrecision, lblPrecisionValue, precisionNote,
                lblApply, radTouchpad, radAll, line,
                lblStatusDot, lblStatus, chkStartup, btnHide, btnExit,
                trackBoost, trackPrecision // added last so they sit behind the labels
            });
            AcceptButton = btnHide;
            ResumeLayout(false);
            PerformLayout();
        }

        // ---------- behaviour ----------

        private void OnChanged()
        {
            if (loading) return;
            settings.Enabled = chkEnabled.Checked;
            settings.Boost = trackBoost.Value / 10.0;
            settings.Precision = trackPrecision.Value;
            settings.TouchpadOnly = radTouchpad.Checked;
            ApplySettings(true);
        }

        private void ApplySettings(bool save)
        {
            booster.Apply(settings.ToConfig());
            if (save) settings.Save();

            string boostText = settings.Boost.ToString("0.0", CultureInfo.InvariantCulture) + "×";
            lblBoostValue.Text = boostText;
            lblPrecisionValue.Text = PrecisionName(settings.Precision);
            trackBoost.Enabled = trackPrecision.Enabled = settings.Enabled;

            trayEnabled.Checked = settings.Enabled;
            tray.Icon = settings.Enabled ? iconOn : iconOff;
            tray.Text = "Touchpad Booster – " + (settings.Enabled ? boostText : "off");
        }

        private static string PrecisionName(int p)
        {
            if (p <= 0) return "Off";
            if (p <= 3) return "Low (" + p + ")";
            if (p <= 6) return "Medium (" + p + ")";
            return "High (" + p + ")";
        }

        private void UpdateStatus()
        {
            if (!Visible) return;
            if (++statusTicks % 20 == 0) touchpadPresent = Booster.PrecisionTouchpadPresent();

            Color dot;
            string text;
            if (!booster.HookInstalled)
            {
                dot = Color.FromArgb(220, 38, 38);
                text = "The speed engine could not start. Try restarting the app.";
            }
            else if (!settings.Enabled)
            {
                dot = Color.FromArgb(160, 160, 160);
                text = "Boost is off. The cursor moves at normal Windows speed.";
            }
            else if (!touchpadPresent && !booster.TouchpadEverSeen)
            {
                dot = Color.FromArgb(217, 119, 6);
                text = settings.TouchpadOnly
                    ? "No Precision Touchpad found, so “Touchpad only” cannot tell it apart. Choose “All pointing devices”."
                    : "Boosting all pointing devices.";
            }
            else if (booster.TouchpadActive)
            {
                dot = Color.FromArgb(22, 163, 74);
                text = "Touchpad in use – boosting " + lblBoostValue.Text;
            }
            else
            {
                dot = Color.FromArgb(37, 99, 235);
                text = settings.TouchpadOnly
                    ? "Precision Touchpad ready. Touch it to see the boost."
                    : "Ready. Boosting touchpad and mouse.";
            }
            lblStatusDot.ForeColor = dot;
            if (lblStatus.Text != text) lblStatus.Text = text;
        }

        private void ToggleFromHotkey()
        {
            chkEnabled.Checked = !chkEnabled.Checked;
            tray.ShowBalloonTip(1500, "Touchpad Booster",
                settings.Enabled ? "Boost on (" + lblBoostValue.Text + ")" : "Boost off", ToolTipIcon.None);
        }

        public void ShowFromTray()
        {
            allowShow = true;
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            UpdateStatus();
        }

        private void ExitApp()
        {
            exiting = true;
            tray.Visible = false;
            Close();
        }

        protected override void SetVisibleCore(bool value)
        {
            if (!allowShow)
            {
                value = false;
                if (!IsHandleCreated) CreateHandle();
            }
            base.SetVisibleCore(value);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            hotkeyRegistered = Native.RegisterHotKey(Handle, HotkeyId, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, (uint)Keys.B);
            if (!hotkeyRegistered) lblHotkey.Text = "Ctrl+Alt+B is taken";
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
            {
                ToggleFromHotkey();
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            statusTimer.Stop();
            if (hotkeyRegistered) Native.UnregisterHotKey(Handle, HotkeyId);
            tray.Visible = false;
            tray.Dispose();
            base.OnFormClosed(e);
        }

        // ---------- icons ----------

        private static Icon LoadIcon(Size size)
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("TouchpadBooster.icon.ico"))
                {
                    if (s != null) return new Icon(s, size);
                }
            }
            catch (Exception) { }
            return SystemIcons.Application;
        }

        private static Icon MakeGrayIcon(Icon source)
        {
            try
            {
                using (var src = source.ToBitmap())
                using (var bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        var cm = new ColorMatrix(new[]
                        {
                            new[] { 0.30f, 0.30f, 0.30f, 0f, 0f },
                            new[] { 0.59f, 0.59f, 0.59f, 0f, 0f },
                            new[] { 0.11f, 0.11f, 0.11f, 0f, 0f },
                            new[] { 0f, 0f, 0f, 0.55f, 0f },
                            new[] { 0f, 0f, 0f, 0f, 1f }
                        });
                        using (var ia = new ImageAttributes())
                        {
                            ia.SetColorMatrix(cm);
                            g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                        }
                    }
                    IntPtr h = bmp.GetHicon();
                    var icon = (Icon)Icon.FromHandle(h).Clone();
                    Native.DestroyIcon(h);
                    return icon;
                }
            }
            catch (Exception) { return source; }
        }

        private static readonly float UiScale = GetUiScale();

        private static float GetUiScale()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f;
        }

        private static Point P(int x, int y) { return new Point((int)Math.Round(x * UiScale), (int)Math.Round(y * UiScale)); }
        private static Size Z(int w, int h) { return new Size((int)Math.Round(w * UiScale), (int)Math.Round(h * UiScale)); }

        private static int Clamp(int v, int lo, int hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }
    }
}
