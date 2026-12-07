using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LaptopSpeedMeter
{
    internal static class NativeWin32
    {
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern bool DestroyIcon(IntPtr handle);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MINMAXINFO
        {
            public POINT ptReserved;
            public POINT ptMaxSize;
            public POINT ptMaxPosition;
            public POINT ptMinTrackSize;
            public POINT ptMaxTrackSize;
        }

        public static void EnableRoundedCorners(IntPtr hwnd)
        {
            try
            {
                int pref = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(hwnd, 33, ref pref, sizeof(int));
            }
            catch { }
        }
    }

    public static class StartupIntegration
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "LaptopInternetSpeedMeter";

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    return key != null && key.GetValue(ValueName) != null;
                }
            }
            catch { return false; }
        }

        public static bool SetAutoStart(bool enable, string vbsLauncherPath)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return false;
                    if (enable)
                    {
                        key.SetValue(ValueName, "wscript.exe \"" + vbsLauncherPath + "\"");
                    }
                    else
                    {
                        key.DeleteValue(ValueName, false);
                    }
                }
                return true;
            }
            catch { return false; }
        }

        public static string CreateDesktopShortcut(string rootDir, string vbsLauncherPath)
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string lnkPath = Path.Combine(desktop, "Internet Speed Meter.lnk");
            string icoPath = Path.Combine(rootDir, @"assets\speedmeter.ico");
            string iconLine = File.Exists(icoPath) ? "$s.IconLocation='" + icoPath.Replace("'", "''") + ",0';" : "";
            string ps = "$s=(New-Object -ComObject WScript.Shell).CreateShortcut('" + lnkPath.Replace("'", "''") + "');" +
                        "$s.TargetPath='wscript.exe';" +
                        "$s.Arguments='\"" + vbsLauncherPath.Replace("'", "''") + "\"';" +
                        "$s.WorkingDirectory='" + rootDir.Replace("'", "''") + "';" +
                        iconLine +
                        "$s.Description='Laptop Internet Speed Meter (Offline Top-Right Widget)';" +
                        "$s.Save()";
            var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + ps + "\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            };
            using (var p = Process.Start(psi))
            {
                p.WaitForExit(5000);
            }
            return lnkPath;
        }
    }

    public sealed class CornerTileForm : Form
    {
        private readonly SpeedMeterContext _ctx;
        private readonly ToolTip _tip = new ToolTip();
        private TelemetrySnapshot _snap;
        private Point _mouseDownScreen;
        private Point _formStartLocation;
        private bool _dragging;
        private bool _movedEnough;
        private string _lastTip = "";

        public CornerTileForm(SpeedMeterContext ctx)
        {
            _ctx = ctx;
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            MinimumSize = new Size(1, 1);
            TopMost = true;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Cursor = Cursors.Hand;

            ApplyModeAndPosition(false);

            Shown += (s, e) => NativeWin32.EnableRoundedCorners(Handle);
            MouseDown += OnTileMouseDown;
            MouseMove += OnTileMouseMove;
            MouseUp += OnTileMouseUp;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW (keeps out of Alt+Tab)
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x0024) // WM_GETMINMAXINFO: allow exact 55x55 window width below OS SM_CXMINTRACK
            {
                var mmi = (NativeWin32.MINMAXINFO)Marshal.PtrToStructure(m.LParam, typeof(NativeWin32.MINMAXINFO));
                mmi.ptMinTrackSize.X = 1;
                mmi.ptMinTrackSize.Y = 1;
                Marshal.StructureToPtr(mmi, m.LParam, false);
            }
        }

        public void ApplyModeAndPosition(bool forceSnap)
        {
            var s = _ctx.Store.Settings;
            Opacity = Math.Max(0.55, Math.Min(1.0, s.Opacity));
            BackColor = s.DarkTheme ? Color.FromArgb(13, 20, 35) : Color.FromArgb(245, 249, 255);

            if (s.TileMode == "pill210") Size = new Size(218, 46);
            else if (s.TileMode == "tile78") Size = new Size(82, 64);
            else if (s.TileMode == "micro55") Size = new Size(55, 55);
            else Size = new Size(160, 55);

            var wa = Screen.PrimaryScreen.WorkingArea;
            if (forceSnap || s.TileX < 0 || s.TileY < 0)
            {
                s.TileX = wa.Right - Width - 12;
                s.TileY = wa.Top + 12;
                _ctx.Store.SaveSettings();
            }

            int x = Math.Max(wa.Left, Math.Min(wa.Right - Width, s.TileX));
            int y = Math.Max(wa.Top, Math.Min(wa.Bottom - Height, s.TileY));
            StartPosition = FormStartPosition.Manual;
            Location = new Point(x, y);

            if (IsHandleCreated) NativeWin32.EnableRoundedCorners(Handle);
            Invalidate();
        }

        public void UpdateSnapshot(TelemetrySnapshot snap)
        {
            _snap = snap;
            if (snap != null)
            {
                var unit = _ctx.Store.Settings.Unit;
                var dl = SpeedUnits.FormatSpeed(snap.RxBytesPerSec, unit);
                var ul = SpeedUnits.FormatSpeed(snap.TxBytesPerSec, unit);
                string ping = snap.InternetPingMs >= 0 ? snap.InternetPingMs.ToString("0") + " ms" : "Offline";
                string today = SpeedUnits.FormatDataVolume(_ctx.Store.GetTodayUsage().RxBytes + _ctx.Store.GetTodayUsage().TxBytes);
                string tip = "Down: " + dl.FullText + " | Up: " + ul.FullText + "\nPing: " + ping + " | Today: " + today + "\nClick to toggle Speed Meter panel";
                if (tip != _lastTip)
                {
                    _lastTip = tip;
                    _tip.SetToolTip(this, tip);
                }
            }
            Invalidate();
        }

        private void OnTileMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                _movedEnough = false;
                _mouseDownScreen = Control.MousePosition;
                _formStartLocation = Location;
            }
        }

        private void OnTileMouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            Point cur = Control.MousePosition;
            int dx = cur.X - _mouseDownScreen.X;
            int dy = cur.Y - _mouseDownScreen.Y;
            if (!_movedEnough && (Math.Abs(dx) > 4 || Math.Abs(dy) > 4))
            {
                _movedEnough = true;
            }
            if (_movedEnough)
            {
                Location = new Point(_formStartLocation.X + dx, _formStartLocation.Y + dy);
            }
        }

        private void OnTileMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _dragging = false;
            if (_movedEnough)
            {
                _ctx.Store.Settings.TileX = Location.X;
                _ctx.Store.Settings.TileY = Location.Y;
                _ctx.Store.SaveSettings();
                _ctx.RepositionFlyout();
            }
            else
            {
                _ctx.ToggleFlyout();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            var s = _ctx.Store.Settings;
            var th = ThemeColors.ForMode(s.DarkTheme);
            g.Clear(th.BgWindow);

            double rxBps = _snap != null ? _snap.RxBytesPerSec : 0;
            double txBps = _snap != null ? _snap.TxBytesPerSec : 0;
            bool online = _snap != null && _snap.Online;
            double pingMs = _snap != null ? _snap.InternetPingMs : -1;

            double dlMbps = SpeedUnits.ConvertFromBytesPerSec(rxBps, "Mbps");
            double scaleMbps = (_snap != null && _snap.ActiveAdapter != null && _snap.ActiveAdapter.LinkSpeedBps > 0)
                ? Math.Max(50.0, _snap.ActiveAdapter.LinkSpeedBps / 1000000.0)
                : 100.0;
            float loadRatio = (float)Math.Min(1.0, dlMbps / scaleMbps);

            Color statusColor = !online ? th.DangerAccent : (pingMs > s.HighPingAlertMs ? th.WarnAccent : th.OkAccent);

            // Outer border
            using (var borderPen = new Pen(Color.FromArgb(130, th.DlAccent), 1.3f))
            {
                g.DrawRectangle(borderPen, 0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            }

            if (s.TileMode == "pill210")
            {
                var dl = SpeedUnits.FormatSpeed(rxBps, s.Unit);
                var ul = SpeedUnits.FormatSpeed(txBps, s.Unit);
                string pingStr = online ? pingMs.ToString("0") + " ms" : "Off";

                using (var fMain = new Font("Segoe UI Semibold", 8.5f))
                using (var fMeta = new Font("Segoe UI", 7.5f))
                using (var bDl = new SolidBrush(th.DlAccent))
                using (var bUl = new SolidBrush(th.UlAccent))
                using (var bSt = new SolidBrush(statusColor))
                {
                    g.DrawString("\u2193 " + dl.FullText, fMain, bDl, 8, 7);
                    g.DrawString("\u2191 " + ul.FullText, fMain, bUl, 108, 7);
                    g.DrawString("Ping: " + pingStr, fMeta, bSt, 8, 26);

                    using (var bgBar = new SolidBrush(Color.FromArgb(45, th.TextMuted)))
                    {
                        g.FillRectangle(bgBar, 92, 30, 114, 5);
                        g.FillRectangle(bDl, 92, 30, Math.Max(3, (int)(loadRatio * 114)), 5);
                    }
                }
                return;
            }

            if (s.TileMode == "tile78")
            {
                var dl = SpeedUnits.FormatSpeed(rxBps, s.Unit);
                var ul = SpeedUnits.FormatSpeed(txBps, s.Unit);
                string pingStr = online ? pingMs.ToString("0") + "ms" : "OFF";

                using (var fSpd = new Font("Segoe UI Semibold", 8.2f))
                using (var fUnit = new Font("Segoe UI", 6.8f, FontStyle.Bold))
                using (var bDl = new SolidBrush(th.DlAccent))
                using (var bUl = new SolidBrush(th.UlAccent))
                using (var bSt = new SolidBrush(statusColor))
                {
                    g.DrawString("\u2193 " + SpeedUnits.FormatCompactNumber(dl.NumericValue), fSpd, bDl, 6, 6);
                    g.DrawString("\u2191 " + SpeedUnits.FormatCompactNumber(ul.NumericValue), fSpd, bUl, 6, 23);
                    g.DrawString(dl.UnitText + " \u00B7 " + pingStr, fUnit, bSt, 6, 42);
                    using (var bgBar = new SolidBrush(Color.FromArgb(45, th.TextMuted)))
                    {
                        g.FillRectangle(bgBar, 6, 56, Width - 12, 3);
                        g.FillRectangle(bDl, 6, 56, Math.Max(3, (int)(loadRatio * (Width - 12))), 3);
                    }
                }
                return;
            }

            if (s.TileMode != "micro55" && s.TileMode != "tile78" && s.TileMode != "pill210")
            {
                // Default: 160 x 55 Top-Right Compact Widget
                var dl = SpeedUnits.FormatSpeed(rxBps, s.Unit);
                var ul = SpeedUnits.FormatSpeed(txBps, s.Unit);
                string pingStr = online ? pingMs.ToString("0") + "ms" : "OFF";

                using (var fDl = new Font("Segoe UI Semibold", 8.2f))
                using (var fUl = new Font("Segoe UI Semibold", 7.8f))
                using (var fPing = new Font("Segoe UI", 7.2f, FontStyle.Bold))
                using (var bDl = new SolidBrush(th.DlAccent))
                using (var bUl = new SolidBrush(th.UlAccent))
                using (var bSt = new SolidBrush(statusColor))
                using (var bgBar = new SolidBrush(Color.FromArgb(45, th.TextMuted)))
                {
                    g.DrawString("\u2193 " + dl.FullText, fDl, bDl, 7, 6);
                    g.DrawString("\u2191 " + ul.FullText, fUl, bUl, 7, 23);

                    g.FillEllipse(bSt, Width - 48, 10, 6, 6);
                    g.DrawString(pingStr, fPing, bSt, Width - 39, 7);

                    g.FillRectangle(bgBar, 7, Height - 9, Width - 14, 4);
                    g.FillRectangle(bDl, 7, Height - 9, Math.Max(3, (int)(loadRatio * (Width - 14))), 4);
                }
                return;
            }

            // 55 x 55 Micro Square Toggle
            using (var ringBg = new Pen(Color.FromArgb(45, th.TextMuted), 2.2f))
            using (var ringDl = new Pen(th.DlAccent, 2.4f))
            {
                ringDl.StartCap = LineCap.Round;
                ringDl.EndCap = LineCap.Round;
                g.DrawRectangle(ringBg, 2, 2, Width - 5, Height - 5);
                if (loadRatio > 0.005f)
                {
                    // Top horizontal progress bar integrated neatly into top edge of 55x55 square
                    g.DrawLine(ringDl, 3, 2.5f, 3 + Math.Max(4f, loadRatio * (Width - 6)), 2.5f);
                }
            }

            var dlFmt = SpeedUnits.FormatSpeed(rxBps, s.Unit);
            var ulFmt = SpeedUnits.FormatSpeed(txBps, s.Unit);
            string dlStr = "\u2193" + SpeedUnits.FormatCompactNumber(dlFmt.NumericValue);
            string ulStr = "\u2191" + SpeedUnits.FormatCompactNumber(ulFmt.NumericValue);

            using (var fVal = new Font("Segoe UI", 7.6f, FontStyle.Bold))
            using (var fUnit = new Font("Segoe UI", 6.2f, FontStyle.Bold))
            using (var bDl = new SolidBrush(th.DlAccent))
            using (var bUl = new SolidBrush(th.UlAccent))
            using (var bUnit = new SolidBrush(th.TextMuted))
            using (var bDot = new SolidBrush(statusColor))
            {
                g.DrawString(dlStr, fVal, bDl, 4, 6);
                g.DrawString(ulStr, fVal, bUl, 4, 21);
                g.DrawString(dlFmt.UnitText, fUnit, bUnit, 4, 38);
                g.FillEllipse(bDot, Width - 11, Height - 12, 6, 6);
            }
        }
    }

    public sealed class FlyoutDashboardForm : Form
    {
        private readonly SpeedMeterContext _ctx;
        private readonly List<Button> _tabButtons = new List<Button>();
        private readonly List<Panel> _tabPages = new List<Panel>();
        private int _activeTab = 0;

        private Label _lblTitle;
        private Label _lblStatus;
        private ComboBox _cbUnit;
        private Button _btnPause;

        // Tab 0: Live
        private AnimatedGaugeControl _gauge;
        private OscilloscopeControl _scope;
        private Label[] _matrixDl = new Label[6];
        private Label[] _matrixUl = new Label[6];
        private Label _lblPing;
        private Label _lblGwPing;
        private Label _lblJitter;
        private Label _lblLoss;
        private Label _lblSession;
        private Label _lblToday;
        private Label _lblEta1G;
        private Label _lblWorkloads;

        // Tab 1: Speed Test
        private Button _btnRunTest;
        private Button _btnAbortTest;
        private ProgressBar _pbTest;
        private Label _lblTestPhase;
        private Label _lblStDl;
        private Label _lblStUl;
        private Label _lblStPing;
        private Label _lblStBloat;
        private ListBox _lstSpeedHistory;

        // Tab 2: Converter & ETA
        private TextBox _txtConvVal;
        private ComboBox _cbConvUnit;
        private Label _lblConvOut;
        private TextBox _txtEtaSize;
        private ComboBox _cbEtaUnit;
        private Label _lblEtaResult;

        // Tab 3: Apps & Usage
        private ListView _lvApps;
        private Label _lblUsageSummary;

        // Tab 4: Motion & System
        private ComboBox _cbTileMode;
        private ComboBox _cbAdapter;
        private ComboBox _cbPreset;
        private ComboBox _cbWaveStyle;
        private CheckBox _chkParticles;
        private CheckBox _chkSpring;
        private CheckBox _chkDark;
        private TrackBar _tbOpacity;
        private Button _btnAutoStart;
        private Label _lblSystemNote;

        private TelemetrySnapshot _lastSnap;

        public FlyoutDashboardForm(SpeedMeterContext ctx)
        {
            _ctx = ctx;
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            Size = new Size(480, 675);
            TopMost = true;
            ShowInTaskbar = false;
            KeyPreview = true;
            DoubleBuffered = true;

            BuildUi();
            ApplyTheme();

            Shown += (s, e) => NativeWin32.EnableRoundedCorners(Handle);
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Hide(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW (keeps flyout out of Alt+Tab)
                return cp;
            }
        }

        private void BuildUi()
        {
            // Header Bar
            var header = new Panel { Dock = DockStyle.Top, Height = 58, Padding = new Padding(10, 8, 10, 6) };
            _lblTitle = new Label { Text = "Laptop Internet Speed Meter", Font = new Font("Segoe UI", 10f, FontStyle.Bold), Location = new Point(10, 6), Size = new Size(210, 20) };
            _lblStatus = new Label { Text = "Initializing...", Font = new Font("Segoe UI", 7.8f), Location = new Point(10, 28), Size = new Size(210, 18) };

            _cbUnit = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(224, 14), Size = new Size(78, 24), Font = new Font("Segoe UI", 8.2f) };
            _cbUnit.Items.AddRange(SpeedUnits.AllUnits);
            _cbUnit.SelectedItem = _ctx.Store.Settings.Unit;
            _cbUnit.SelectedIndexChanged += (s, e) =>
            {
                if (_cbUnit.SelectedItem != null)
                {
                    _ctx.Store.Settings.Unit = _cbUnit.SelectedItem.ToString();
                    _ctx.Store.SaveSettings();
                    _ctx.RefreshAll();
                }
            };

            _btnPause = new Button { Text = "Pause", FlatStyle = FlatStyle.Flat, Location = new Point(308, 13), Size = new Size(64, 26), Font = new Font("Segoe UI", 8f, FontStyle.Bold) };
            _btnPause.Click += (s, e) =>
            {
                _ctx.Store.Settings.MotionPaused = !_ctx.Store.Settings.MotionPaused;
                _ctx.Store.SaveSettings();
                UpdatePauseButton();
            };

            var btnTestQuick = new Button { Text = "Test", FlatStyle = FlatStyle.Flat, Location = new Point(376, 13), Size = new Size(54, 26), Font = new Font("Segoe UI", 8f, FontStyle.Bold) };
            btnTestQuick.Click += (s, e) => { SwitchTab(1); StartSpeedTest(); };

            var btnClose = new Button { Text = "X", FlatStyle = FlatStyle.Flat, Location = new Point(436, 13), Size = new Size(32, 26), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) };
            btnClose.Click += (s, e) => Hide();

            header.Controls.AddRange(new Control[] { _lblTitle, _lblStatus, _cbUnit, _btnPause, btnTestQuick, btnClose });

            // Flat Tab Bar
            var tabBar = new Panel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(8, 2, 8, 4) };
            string[] names = { "Live Meter", "Speed Test", "Units & ETA", "Apps & Log", "Motion & App" };
            int x = 8;
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                var b = new Button
                {
                    Text = names[i],
                    FlatStyle = FlatStyle.Flat,
                    Location = new Point(x, 4),
                    Size = new Size(90, 28),
                    Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
                    Cursor = Cursors.Hand
                };
                b.FlatAppearance.BorderSize = 1;
                b.Click += (s, e) => SwitchTab(idx);
                _tabButtons.Add(b);
                tabBar.Controls.Add(b);
                x += 93;
            }

            var contentHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 10) };

            BuildLiveTab(contentHost);
            BuildSpeedTestTab(contentHost);
            BuildConverterTab(contentHost);
            BuildUsageTab(contentHost);
            BuildMotionSettingsTab(contentHost);

            Controls.Add(contentHost);
            Controls.Add(tabBar);
            Controls.Add(header);

            SwitchTab(0);
            UpdatePauseButton();
        }

        private Panel NewTabPage(Panel host)
        {
            var p = new Panel { Dock = DockStyle.Fill, Visible = false, AutoScroll = true };
            _tabPages.Add(p);
            host.Controls.Add(p);
            return p;
        }

        private void BuildLiveTab(Panel host)
        {
            var p = NewTabPage(host);

            _gauge = new AnimatedGaugeControl { Location = new Point(0, 0), Size = new Size(458, 210) };
            _scope = new OscilloscopeControl { Location = new Point(0, 218), Size = new Size(458, 122) };

            var matrixBox = new Panel { Location = new Point(0, 348), Size = new Size(458, 134) };
            string[] units = { "Mbps", "Kbps", "MB/s", "KB/s", "MiB/s", "KiB/s" };
            var hdr = new Label { Text = "Unit             Download             Upload", Location = new Point(8, 4), Size = new Size(440, 18), Font = new Font("Segoe UI", 7.8f, FontStyle.Bold) };
            matrixBox.Controls.Add(hdr);

            for (int i = 0; i < units.Length; i++)
            {
                int rowY = 24 + i * 18;
                var lName = new Label { Text = units[i], Location = new Point(8, rowY), Size = new Size(76, 16), Font = new Font("Segoe UI", 8f, FontStyle.Bold) };
                var lDl = new Label { Text = "0.00", Location = new Point(110, rowY), Size = new Size(135, 16), Font = new Font("Cascadia Code", 8.2f) };
                var lUl = new Label { Text = "0.00", Location = new Point(265, rowY), Size = new Size(145, 16), Font = new Font("Cascadia Code", 8.2f) };
                _matrixDl[i] = lDl;
                _matrixUl[i] = lUl;
                matrixBox.Controls.AddRange(new Control[] { lName, lDl, lUl });
            }

            var statsBox = new Panel { Location = new Point(0, 488), Size = new Size(458, 86) };
            _lblPing = new Label { Location = new Point(8, 6), Size = new Size(140, 18), Font = new Font("Segoe UI", 8f) };
            _lblGwPing = new Label { Location = new Point(156, 6), Size = new Size(145, 18), Font = new Font("Segoe UI", 8f) };
            _lblJitter = new Label { Location = new Point(310, 6), Size = new Size(140, 18), Font = new Font("Segoe UI", 8f) };
            _lblLoss = new Label { Location = new Point(8, 26), Size = new Size(140, 18), Font = new Font("Segoe UI", 8f) };
            _lblSession = new Label { Location = new Point(156, 26), Size = new Size(145, 18), Font = new Font("Segoe UI", 8f) };
            _lblToday = new Label { Location = new Point(310, 26), Size = new Size(140, 18), Font = new Font("Segoe UI", 8f) };
            _lblEta1G = new Label { Location = new Point(8, 46), Size = new Size(440, 18), Font = new Font("Segoe UI", 8f, FontStyle.Bold) };
            _lblWorkloads = new Label { Location = new Point(8, 65), Size = new Size(442, 18), Font = new Font("Segoe UI", 7.8f) };
            statsBox.Controls.AddRange(new Control[] { _lblPing, _lblGwPing, _lblJitter, _lblLoss, _lblSession, _lblToday, _lblEta1G, _lblWorkloads });

            p.Controls.AddRange(new Control[] { _gauge, _scope, matrixBox, statsBox });
        }

        private void BuildSpeedTestTab(Panel host)
        {
            var p = NewTabPage(host);

            var desc = new Label
            {
                Text = "Native multi-stream HTTPS throughput + Bufferbloat (loaded latency) benchmark against Cloudflare Edge.",
                Location = new Point(4, 4),
                Size = new Size(450, 34),
                Font = new Font("Segoe UI", 8.5f)
            };

            _btnRunTest = new Button { Text = "Run Full Speed Test", FlatStyle = FlatStyle.Flat, Location = new Point(4, 44), Size = new Size(165, 32), Font = new Font("Segoe UI", 8.8f, FontStyle.Bold) };
            _btnRunTest.Click += (s, e) => StartSpeedTest();

            _btnAbortTest = new Button { Text = "Abort", FlatStyle = FlatStyle.Flat, Location = new Point(176, 44), Size = new Size(80, 32), Enabled = false, Font = new Font("Segoe UI", 8.5f) };
            _btnAbortTest.Click += (s, e) => _ctx.Monitor.AbortSpeedTest();

            _lblTestPhase = new Label { Text = "Ready", Location = new Point(4, 84), Size = new Size(450, 20), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) };
            _pbTest = new ProgressBar { Location = new Point(4, 108), Size = new Size(450, 16), Minimum = 0, Maximum = 100 };

            _lblStDl = new Label { Text = "Download: -- Mbps", Location = new Point(4, 138), Size = new Size(220, 40), Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
            _lblStUl = new Label { Text = "Upload: -- Mbps", Location = new Point(232, 138), Size = new Size(220, 40), Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
            _lblStPing = new Label { Text = "Idle Ping: -- ms", Location = new Point(4, 184), Size = new Size(220, 40), Font = new Font("Segoe UI", 9f) };
            _lblStBloat = new Label { Text = "Bufferbloat: --", Location = new Point(232, 184), Size = new Size(220, 40), Font = new Font("Segoe UI", 9f) };

            var histLbl = new Label { Text = "Recent Benchmarks (Saved Locally)", Location = new Point(4, 236), Size = new Size(300, 20), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) };
            _lstSpeedHistory = new ListBox { Location = new Point(4, 260), Size = new Size(450, 290), Font = new Font("Cascadia Code", 8f), BorderStyle = BorderStyle.FixedSingle };

            p.Controls.AddRange(new Control[] { desc, _btnRunTest, _btnAbortTest, _lblTestPhase, _pbTest, _lblStDl, _lblStUl, _lblStPing, _lblStBloat, histLbl, _lstSpeedHistory });
            RefreshSpeedHistoryList();
        }

        private void BuildConverterTab(Panel host)
        {
            var p = NewTabPage(host);
            var h1 = new Label { Text = "Interactive Multifunctional Unit Converter", Location = new Point(4, 6), Size = new Size(440, 22), Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
            _txtConvVal = new TextBox { Text = "100", Location = new Point(4, 34), Size = new Size(120, 26), Font = new Font("Segoe UI", 9.5f) };
            _cbConvUnit = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(132, 34), Size = new Size(110, 26) };
            _cbConvUnit.Items.AddRange(new[] { "Mbps", "Kbps", "Gbps", "bps", "MB/s", "KB/s", "MiB/s", "KiB/s" });
            _cbConvUnit.SelectedItem = "Mbps";

            var btnUseLive = new Button { Text = "Use Live Speed", FlatStyle = FlatStyle.Flat, Location = new Point(250, 33), Size = new Size(120, 28), Font = new Font("Segoe UI", 8.2f, FontStyle.Bold) };
            btnUseLive.Click += (s, e) =>
            {
                if (_lastSnap != null)
                {
                    var f = SpeedUnits.FormatSpeed(_lastSnap.RxBytesPerSec, _cbConvUnit.SelectedItem.ToString());
                    _txtConvVal.Text = f.NumberText;
                }
            };

            _lblConvOut = new Label { Location = new Point(4, 70), Size = new Size(450, 200), Font = new Font("Cascadia Code", 9f) };

            var h2 = new Label { Text = "Realistic File Download ETA Calculator", Location = new Point(4, 282), Size = new Size(440, 22), Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
            _txtEtaSize = new TextBox { Text = "4.7", Location = new Point(4, 310), Size = new Size(120, 26), Font = new Font("Segoe UI", 9.5f) };
            _cbEtaUnit = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(132, 310), Size = new Size(110, 26) };
            _cbEtaUnit.Items.AddRange(new[] { "GB", "GiB", "MB", "MiB" });
            _cbEtaUnit.SelectedItem = "GiB";

            _lblEtaResult = new Label { Location = new Point(4, 348), Size = new Size(450, 120), Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };

            EventHandler recalc = (s, e) => UpdateConverterText();
            _txtConvVal.TextChanged += recalc;
            _cbConvUnit.SelectedIndexChanged += recalc;
            _txtEtaSize.TextChanged += recalc;
            _cbEtaUnit.SelectedIndexChanged += recalc;

            p.Controls.AddRange(new Control[] { h1, _txtConvVal, _cbConvUnit, btnUseLive, _lblConvOut, h2, _txtEtaSize, _cbEtaUnit, _lblEtaResult });
            UpdateConverterText();
        }

        private void BuildUsageTab(Panel host)
        {
            var p = NewTabPage(host);

            var h1 = new Label { Text = "Active Laptop Apps (Open TCP Sockets)", Location = new Point(4, 4), Size = new Size(340, 20), Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
            _lvApps = new ListView
            {
                Location = new Point(4, 28),
                Size = new Size(450, 290),
                View = View.Details,
                FullRowSelect = true,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 8.2f)
            };
            _lvApps.Columns.Add("Process", 120);
            _lvApps.Columns.Add("PID", 55);
            _lvApps.Columns.Add("Sockets", 60);
            _lvApps.Columns.Add("Remote Endpoints", 205);

            _lblUsageSummary = new Label { Location = new Point(4, 330), Size = new Size(450, 140), Font = new Font("Segoe UI", 8.8f) };

            var btnReset = new Button { Text = "Reset Session", FlatStyle = FlatStyle.Flat, Location = new Point(4, 480), Size = new Size(120, 30), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) };
            btnReset.Click += (s, e) => { _ctx.Monitor.ResetSession(); _ctx.RefreshAll(); };

            var btnCsv = new Button { Text = "Export CSV", FlatStyle = FlatStyle.Flat, Location = new Point(134, 480), Size = new Size(120, 30), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) };
            btnCsv.Click += (s, e) => ExportCsv();

            p.Controls.AddRange(new Control[] { h1, _lvApps, _lblUsageSummary, btnReset, btnCsv });
        }

        private void BuildMotionSettingsTab(Panel host)
        {
            var p = NewTabPage(host);
            var st = _ctx.Store.Settings;

            int y = 6;
            p.Controls.Add(new Label { Text = "Top-Right Widget Size", Location = new Point(4, y), Size = new Size(180, 20), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) });
            _cbTileMode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(190, y - 2), Size = new Size(260, 24) };
            _cbTileMode.Items.AddRange(new[] { "160x55 Corner Widget (Default)", "55x55 Micro Square", "82x64 Corner Badge", "218x46 Wide Top-Right Pill" });
            _cbTileMode.SelectedIndex = st.TileMode == "micro55" ? 1 : st.TileMode == "tile78" ? 2 : st.TileMode == "pill210" ? 3 : 0;
            _cbTileMode.SelectedIndexChanged += (s, e) =>
            {
                st.TileMode = _cbTileMode.SelectedIndex == 1 ? "micro55" : _cbTileMode.SelectedIndex == 2 ? "tile78" : _cbTileMode.SelectedIndex == 3 ? "pill210" : "tile160";
                _ctx.Store.SaveSettings();
                _ctx.Tile.ApplyModeAndPosition(true);
                _ctx.RepositionFlyout();
            };
            p.Controls.Add(_cbTileMode);

            y += 34;
            var btnSnap = new Button { Text = "Snap Widget to Top-Right", FlatStyle = FlatStyle.Flat, Location = new Point(4, y), Size = new Size(210, 28), Font = new Font("Segoe UI", 8.3f, FontStyle.Bold) };
            btnSnap.Click += (s, e) => { _ctx.Tile.ApplyModeAndPosition(true); _ctx.RepositionFlyout(); };
            p.Controls.Add(btnSnap);

            y += 38;
            p.Controls.Add(new Label { Text = "Network Adapter", Location = new Point(4, y), Size = new Size(180, 20), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) });
            _cbAdapter = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(190, y - 2), Size = new Size(260, 24) };
            _cbAdapter.Items.Add("auto (Primary Active NIC)");
            _cbAdapter.SelectedIndex = 0;
            _cbAdapter.SelectedIndexChanged += (s, e) =>
            {
                string val = _cbAdapter.SelectedItem != null ? _cbAdapter.SelectedItem.ToString() : "auto";
                st.AdapterPreference = val.StartsWith("auto") ? "auto" : val.Split('|')[0].Trim();
                _ctx.Store.SaveSettings();
            };
            p.Controls.Add(_cbAdapter);

            y += 36;
            p.Controls.Add(new Label { Text = "Animation Preset", Location = new Point(4, y), Size = new Size(180, 20), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) });
            _cbPreset = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(190, y - 2), Size = new Size(260, 24) };
            _cbPreset.Items.AddRange(new[] { "HyperKinetic", "FluidGlass", "TelemetryScope", "Static" });
            _cbPreset.SelectedItem = st.MotionPreset;
            _cbPreset.SelectedIndexChanged += (s, e) =>
            {
                string pr = _cbPreset.SelectedItem.ToString();
                st.MotionPreset = pr;
                if (pr == "HyperKinetic") { st.ParticlesEnabled = true; st.SpringPhysicsEnabled = true; st.WaveformStyle = "Spline"; st.MotionPaused = false; }
                else if (pr == "FluidGlass") { st.ParticlesEnabled = true; st.SpringPhysicsEnabled = true; st.WaveformStyle = "Spline"; st.MotionPaused = false; }
                else if (pr == "TelemetryScope") { st.ParticlesEnabled = false; st.SpringPhysicsEnabled = true; st.WaveformStyle = "Stepped"; st.MotionPaused = false; }
                else { st.ParticlesEnabled = false; st.SpringPhysicsEnabled = false; st.MotionPaused = true; }
                _ctx.Store.SaveSettings();
                SyncMotionControls();
            };
            p.Controls.Add(_cbPreset);

            y += 36;
            p.Controls.Add(new Label { Text = "Waveform Chart Style", Location = new Point(4, y), Size = new Size(180, 20), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) });
            _cbWaveStyle = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(190, y - 2), Size = new Size(260, 24) };
            _cbWaveStyle.Items.AddRange(new[] { "Spline", "Stepped", "Bars" });
            _cbWaveStyle.SelectedItem = st.WaveformStyle;
            _cbWaveStyle.SelectedIndexChanged += (s, e) => { st.WaveformStyle = _cbWaveStyle.SelectedItem.ToString(); _ctx.Store.SaveSettings(); };
            p.Controls.Add(_cbWaveStyle);

            y += 34;
            _chkParticles = new CheckBox { Text = "Fiber Packet Flow Particles", Location = new Point(4, y), Size = new Size(220, 24), Checked = st.ParticlesEnabled };
            _chkParticles.CheckedChanged += (s, e) => { st.ParticlesEnabled = _chkParticles.Checked; _ctx.Store.SaveSettings(); };
            _chkSpring = new CheckBox { Text = "Spring Needle Physics", Location = new Point(230, y), Size = new Size(210, 24), Checked = st.SpringPhysicsEnabled };
            _chkSpring.CheckedChanged += (s, e) => { st.SpringPhysicsEnabled = _chkSpring.Checked; _ctx.Store.SaveSettings(); };
            p.Controls.AddRange(new Control[] { _chkParticles, _chkSpring });

            y += 30;
            _chkDark = new CheckBox { Text = "Obsidian Dark Theme", Location = new Point(4, y), Size = new Size(220, 24), Checked = st.DarkTheme };
            _chkDark.CheckedChanged += (s, e) => { st.DarkTheme = _chkDark.Checked; _ctx.Store.SaveSettings(); ApplyTheme(); _ctx.Tile.ApplyModeAndPosition(false); };
            p.Controls.Add(_chkDark);

            y += 34;
            p.Controls.Add(new Label { Text = "Widget Opacity", Location = new Point(4, y), Size = new Size(140, 20), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) });
            _tbOpacity = new TrackBar { Minimum = 55, Maximum = 100, Value = (int)Math.Round(st.Opacity * 100), TickFrequency = 10, Location = new Point(186, y - 4), Size = new Size(260, 36) };
            _tbOpacity.ValueChanged += (s, e) => { st.Opacity = _tbOpacity.Value / 100.0; _ctx.Tile.Opacity = st.Opacity; _ctx.Store.SaveSettings(); };
            p.Controls.Add(_tbOpacity);

            y += 46;
            _btnAutoStart = new Button { FlatStyle = FlatStyle.Flat, Location = new Point(4, y), Size = new Size(240, 32), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) };
            _btnAutoStart.Click += (s, e) =>
            {
                bool next = !StartupIntegration.IsAutoStartEnabled();
                StartupIntegration.SetAutoStart(next, _ctx.VbsLauncherPath);
                UpdateAutoStartButton();
            };
            var btnShortcut = new Button { Text = "Create Desktop Shortcut", FlatStyle = FlatStyle.Flat, Location = new Point(252, y), Size = new Size(198, 32), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) };
            btnShortcut.Click += (s, e) =>
            {
                string lnk = StartupIntegration.CreateDesktopShortcut(_ctx.RootDir, _ctx.VbsLauncherPath);
                _lblSystemNote.Text = "Shortcut created: " + lnk;
            };
            p.Controls.AddRange(new Control[] { _btnAutoStart, btnShortcut });

            y += 40;
            var btnExit = new Button { Text = "Quit Speed Meter Completely", FlatStyle = FlatStyle.Flat, Location = new Point(4, y), Size = new Size(240, 30), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) };
            btnExit.Click += (s, e) => _ctx.ExitApp();
            p.Controls.Add(btnExit);

            y += 38;
            _lblSystemNote = new Label { Location = new Point(4, y), Size = new Size(446, 36), Font = new Font("Segoe UI", 8f) };
            p.Controls.Add(_lblSystemNote);

            UpdateAutoStartButton();
        }

        private void SyncMotionControls()
        {
            var st = _ctx.Store.Settings;
            _chkParticles.Checked = st.ParticlesEnabled;
            _chkSpring.Checked = st.SpringPhysicsEnabled;
            _cbWaveStyle.SelectedItem = st.WaveformStyle;
            UpdatePauseButton();
        }

        private void UpdatePauseButton()
        {
            _btnPause.Text = _ctx.Store.Settings.MotionPaused ? "Resume" : "Pause";
        }

        private void UpdateAutoStartButton()
        {
            bool enabled = StartupIntegration.IsAutoStartEnabled();
            _btnAutoStart.Text = enabled ? "Windows Auto-Start: ON (Click Off)" : "Windows Auto-Start: OFF (Click On)";
            _lblSystemNote.Text = enabled
                ? "Auto-starts automatically when your Windows laptop boots."
                : "Runs on demand. Click above to start automatically with Windows.";
        }

        private void SwitchTab(int idx)
        {
            _activeTab = idx;
            for (int i = 0; i < _tabPages.Count; i++)
            {
                _tabPages[i].Visible = (i == idx);
            }
            ApplyTheme();
        }

        public void ApplyTheme()
        {
            var th = ThemeColors.ForMode(_ctx.Store.Settings.DarkTheme);
            BackColor = th.BgWindow;
            ForeColor = th.TextPrimary;
            ApplyControlColors(this, th);

            for (int i = 0; i < _tabButtons.Count; i++)
            {
                var b = _tabButtons[i];
                bool sel = (i == _activeTab);
                b.BackColor = sel ? th.DlAccent : th.BgCard;
                b.ForeColor = sel ? (_ctx.Store.Settings.DarkTheme ? Color.FromArgb(6, 15, 28) : Color.White) : th.TextMuted;
                b.FlatAppearance.BorderColor = sel ? th.DlAccent : th.Border;
            }
        }

        private static void ApplyControlColors(Control parent, ThemeColors th)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is AnimatedGaugeControl || c is OscilloscopeControl) continue;
                if (c is Button)
                {
                    var b = (Button)c;
                    b.BackColor = th.BgCard;
                    b.ForeColor = th.TextPrimary;
                    b.FlatAppearance.BorderColor = th.Border;
                }
                else if (c is TextBox || c is ComboBox || c is ListBox || c is ListView)
                {
                    c.BackColor = th.BgCard;
                    c.ForeColor = th.TextPrimary;
                }
                else if (c is Panel)
                {
                    c.BackColor = (c.Parent is Panel && c.Width == 458) ? th.BgCard : th.BgWindow;
                    c.ForeColor = th.TextPrimary;
                }
                else
                {
                    c.ForeColor = th.TextPrimary;
                }
                if (c.HasChildren) ApplyControlColors(c, th);
            }
        }

        private async void StartSpeedTest()
        {
            _btnRunTest.Enabled = false;
            _btnAbortTest.Enabled = true;
            _lblTestPhase.Text = "Starting benchmark...";

            await _ctx.Monitor.RunSpeedTestAsync(st =>
            {
                if (IsDisposed) return;
                BeginInvoke((Action)(() =>
                {
                    _lblTestPhase.Text = st.Error != null ? "Error: " + st.Error : st.Phase;
                    _pbTest.Value = Math.Max(0, Math.Min(100, st.ProgressPct));
                    if (st.DownloadMbps > 0) _lblStDl.Text = "Download: " + st.DownloadMbps.ToString("0.00") + " Mbps\n(" + (st.DownloadMbps / 8.0).ToString("0.00") + " MB/s)";
                    else if (st.Phase.Contains("Download")) _lblStDl.Text = "Download: " + st.LiveMbps.ToString("0.00") + " Mbps...";

                    if (st.UploadMbps > 0) _lblStUl.Text = "Upload: " + st.UploadMbps.ToString("0.00") + " Mbps\n(" + (st.UploadMbps / 8.0).ToString("0.00") + " MB/s)";
                    else if (st.Phase.Contains("Upload")) _lblStUl.Text = "Upload: " + st.LiveMbps.ToString("0.00") + " Mbps...";

                    if (st.IdlePingMs > 0) _lblStPing.Text = "Idle Ping: " + st.IdlePingMs + " ms\nJitter: " + st.IdleJitterMs + " ms";
                    if (st.BufferbloatGrade != "--") _lblStBloat.Text = "Bufferbloat: Grade " + st.BufferbloatGrade + "\n(+" + st.BufferbloatDeltaMs + " ms loaded)";

                    if (!st.Running)
                    {
                        _btnRunTest.Enabled = true;
                        _btnAbortTest.Enabled = false;
                        RefreshSpeedHistoryList();
                    }
                }));
            });
        }

        private void RefreshSpeedHistoryList()
        {
            _lstSpeedHistory.Items.Clear();
            foreach (var r in _ctx.Store.SpeedTests)
            {
                _lstSpeedHistory.Items.Add(string.Format("{0} | DL {1:0.0} Mbps | UL {2:0.0} Mbps | Ping {3:0}ms | Bloat {4}",
                    r.TimestampIso, r.DownloadMbps, r.UploadMbps, r.IdlePingMs, r.BufferbloatGrade));
            }
            if (_lstSpeedHistory.Items.Count == 0)
            {
                _lstSpeedHistory.Items.Add("No benchmarks run yet. Click 'Run Full Speed Test'.");
            }
        }

        private void UpdateConverterText()
        {
            double val;
            double.TryParse(_txtConvVal.Text, out val);
            string unit = _cbConvUnit.SelectedItem != null ? _cbConvUnit.SelectedItem.ToString() : "Mbps";
            double bps = SpeedUnits.ToBytesPerSec(val, unit);

            var sb = new StringBuilder();
            sb.AppendLine(string.Format("Mbps (ISP Megabits):     {0:0.00} Mbps", SpeedUnits.ConvertFromBytesPerSec(bps, "Mbps")));
            sb.AppendLine(string.Format("Kbps (Kilobits/sec):     {0:0.0} Kbps", SpeedUnits.ConvertFromBytesPerSec(bps, "Kbps")));
            sb.AppendLine(string.Format("Gbps (Gigabits/sec):     {0:0.000} Gbps", SpeedUnits.ConvertFromBytesPerSec(bps, "Gbps")));
            sb.AppendLine(string.Format("MB/s (Megabytes SI):     {0:0.00} MB/s", SpeedUnits.ConvertFromBytesPerSec(bps, "MB/s")));
            sb.AppendLine(string.Format("KB/s (Kilobytes SI):     {0:0.0} KB/s", SpeedUnits.ConvertFromBytesPerSec(bps, "KB/s")));
            sb.AppendLine(string.Format("MiB/s (Windows Binary):  {0:0.00} MiB/s", SpeedUnits.ConvertFromBytesPerSec(bps, "MiB/s")));
            sb.AppendLine(string.Format("KiB/s (Binary KB/s):     {0:0.0} KiB/s", SpeedUnits.ConvertFromBytesPerSec(bps, "KiB/s")));
            sb.AppendLine(string.Format("Bytes/sec:               {0:N0} B/s", Math.Round(bps)));
            _lblConvOut.Text = sb.ToString();

            double fsz;
            double.TryParse(_txtEtaSize.Text, out fsz);
            string fu = _cbEtaUnit.SelectedItem != null ? _cbEtaUnit.SelectedItem.ToString() : "GiB";
            double totalBytes = fsz * (fu == "MB" ? 1e6 : fu == "GB" ? 1e9 : fu == "MiB" ? 1048576.0 : 1073741824.0);
            string etaConv = SpeedUnits.FormatEta(totalBytes, bps);
            string etaLive = (_lastSnap != null && _lastSnap.RxBytesPerSec > 512)
                ? SpeedUnits.FormatEta(totalBytes, _lastSnap.RxBytesPerSec)
                : "Idle";
            _lblEtaResult.Text = "At Converter Speed (" + val + " " + unit + "):  " + etaConv +
                                 "\nAt Current Live Speed:  " + etaLive;
        }

        private void ExportCsv()
        {
            string exportDir = Path.Combine(_ctx.RootDir, "data", "exports");
            Directory.CreateDirectory(exportDir);
            string file = Path.Combine(exportDir, "telemetry-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".csv");
            var sb = new StringBuilder();
            sb.AppendLine("timestamp,rx_bytes_per_sec,tx_bytes_per_sec,download_mbps,upload_mbps,ping_ms");
            foreach (var s in _ctx.Monitor.GetHistoryCopy(600))
            {
                sb.AppendLine(string.Format("{0:yyyy-MM-dd HH:mm:ss},{1:0.##},{2:0.##},{3:0.###},{4:0.###},{5}",
                    s.Timestamp, s.RxBytesPerSec, s.TxBytesPerSec,
                    SpeedUnits.ConvertFromBytesPerSec(s.RxBytesPerSec, "Mbps"),
                    SpeedUnits.ConvertFromBytesPerSec(s.TxBytesPerSec, "Mbps"),
                    s.PingMs >= 0 ? s.PingMs.ToString("0.0") : ""));
            }
            File.WriteAllText(file, sb.ToString());
            MessageBox.Show("Saved CSV log to:\n" + file, "Laptop Internet Speed Meter", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        public void UpdateSnapshot(TelemetrySnapshot snap)
        {
            if (snap == null) return;
            _lastSnap = snap;
            var st = _ctx.Store.Settings;

            if (_cbUnit.SelectedItem == null || _cbUnit.SelectedItem.ToString() != st.Unit)
                _cbUnit.SelectedItem = st.Unit;

            string nicName = snap.ActiveAdapter != null ? snap.ActiveAdapter.Name : "No NIC";
            double linkMbps = snap.ActiveAdapter != null && snap.ActiveAdapter.LinkSpeedBps > 0
                ? Math.Round(snap.ActiveAdapter.LinkSpeedBps / 1000000.0, 0) : 0;
            _lblTitle.Text = snap.Hostname + " \u00B7 " + nicName + (linkMbps > 0 ? " (" + linkMbps + " Mbps)" : "");
            _lblStatus.Text = (snap.Online ? "Online" : "Offline") + (snap.VpnActive ? " \u00B7 VPN Active" : "") +
                              (snap.InternetPingMs >= 0 ? " \u00B7 Ping " + snap.InternetPingMs + " ms" : "");

            // Update Adapter combo cleanly
            if (_cbAdapter.Items.Count <= 1 && snap.Adapters.Count > 0)
            {
                foreach (var a in snap.Adapters)
                {
                    _cbAdapter.Items.Add(a.Name + " | " + a.Status);
                }
            }

            _gauge.UpdateTelemetry(snap.RxBytesPerSec, snap.TxBytesPerSec, linkMbps, st.Unit,
                st.DarkTheme, st.ParticlesEnabled, st.SpringPhysicsEnabled, st.MotionPaused);
            _scope.SetData(_ctx.Monitor.GetHistoryCopy(80), st.Unit, st.WaveformStyle, st.DarkTheme);

            string[] units = { "Mbps", "Kbps", "MB/s", "KB/s", "MiB/s", "KiB/s" };
            for (int i = 0; i < units.Length; i++)
            {
                _matrixDl[i].Text = SpeedUnits.FormatSpeed(snap.RxBytesPerSec, units[i]).FullText;
                _matrixUl[i].Text = SpeedUnits.FormatSpeed(snap.TxBytesPerSec, units[i]).FullText;
            }

            _lblPing.Text = "Internet Ping: " + (snap.InternetPingMs >= 0 ? snap.InternetPingMs + " ms" : "--");
            _lblGwPing.Text = "Router Ping: " + (snap.GatewayPingMs >= 0 ? snap.GatewayPingMs + " ms" : "--");
            _lblJitter.Text = "Jitter: " + snap.JitterMs + " ms";
            _lblLoss.Text = "Loss: " + snap.PacketLossPct + "%";

            var today = _ctx.Store.GetTodayUsage();
            _lblSession.Text = "Session: " + SpeedUnits.FormatDataVolume(snap.SessionRxBytes + snap.SessionTxBytes);
            _lblToday.Text = "Today: " + SpeedUnits.FormatDataVolume(today.RxBytes + today.TxBytes);
            _lblEta1G.Text = "1 GB File ETA (Live): " + SpeedUnits.FormatEta(1000000000.0, snap.RxBytesPerSec) +
                             "  |  Peak \u2193 " + SpeedUnits.FormatSpeed(snap.SessionPeakRxBps, st.Unit).FullText;

            double dlMbps = SpeedUnits.ConvertFromBytesPerSec(snap.RxBytesPerSec, "Mbps");
            if (_ctx.Store.SpeedTests.Count > 0 && dlMbps < 0.2) dlMbps = _ctx.Store.SpeedTests[0].DownloadMbps;
            string w4k = !snap.Online ? "4K: Off" : (dlMbps >= 25 ? "4K: Ready" : "4K: Low");
            string wCall = !snap.Online ? "Calls: Off" : (snap.InternetPingMs < 95 ? "Calls: Clear" : "Calls: Lag");
            string wGame = !snap.Online ? "Gaming: Off" : (snap.InternetPingMs <= 55 && snap.JitterMs <= 12 ? "Gaming: Fast" : "Gaming: Fair");
            _lblWorkloads.Text = w4k + "   \u00B7   " + wCall + "   \u00B7   " + wGame;

            if (_activeTab == 3)
            {
                _lvApps.BeginUpdate();
                _lvApps.Items.Clear();
                foreach (var app in snap.ActiveApps)
                {
                    var item = new ListViewItem(app.ProcessName);
                    item.SubItems.Add(app.Pid.ToString());
                    item.SubItems.Add(app.SocketCount.ToString());
                    item.SubItems.Add(app.Endpoints);
                    _lvApps.Items.Add(item);
                }
                _lvApps.EndUpdate();

                _lblUsageSummary.Text =
                    "This Session:  \u2193 " + SpeedUnits.FormatDataVolume(snap.SessionRxBytes) +
                    "   \u2191 " + SpeedUnits.FormatDataVolume(snap.SessionTxBytes) +
                    "\nToday Total:   \u2193 " + SpeedUnits.FormatDataVolume(today.RxBytes) +
                    "   \u2191 " + SpeedUnits.FormatDataVolume(today.TxBytes) +
                    "\nSession Peak:  \u2193 " + SpeedUnits.FormatSpeed(snap.SessionPeakRxBps, st.Unit).FullText +
                    "   \u2191 " + SpeedUnits.FormatSpeed(snap.SessionPeakTxBps, st.Unit).FullText;
            }
        }

        public void StepVisuals()
        {
            if (Visible && _activeTab == 0)
            {
                _gauge.StepAnimationFrame();
            }
        }
    }

    public sealed class SpeedMeterContext : ApplicationContext
    {
        public string RootDir { get; private set; }
        public string VbsLauncherPath { get; private set; }
        public LocalDataStore Store { get; private set; }
        public NetworkMonitor Monitor { get; private set; }
        public CornerTileForm Tile { get; private set; }
        public FlyoutDashboardForm Flyout { get; private set; }

        private readonly NotifyIcon _tray;
        private readonly System.Windows.Forms.Timer _sampleTimer;
        private readonly System.Windows.Forms.Timer _animTimer;
        private string _lastTrayMode = "";
        private int _saveCounter = 0;

        public SpeedMeterContext(string rootDir)
        {
            RootDir = rootDir;
            VbsLauncherPath = Path.Combine(rootDir, "Launch-SpeedMeter.vbs");
            Store = new LocalDataStore(Path.Combine(rootDir, "data"));
            Monitor = new NetworkMonitor(Store);

            Tile = new CornerTileForm(this);
            Flyout = new FlyoutDashboardForm(this);

            _tray = new NotifyIcon
            {
                Icon = BuildTrayIcon("idle"),
                Text = "Laptop Internet Speed Meter",
                Visible = true
            };
            _tray.ContextMenuStrip = BuildTrayMenu();
            _tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ToggleFlyout(); };
            Tile.ContextMenuStrip = _tray.ContextMenuStrip;

            _sampleTimer = new System.Windows.Forms.Timer { Interval = Math.Max(250, Store.Settings.SampleIntervalMs) };
            _sampleTimer.Tick += (s, e) => RefreshAll();

            _animTimer = new System.Windows.Forms.Timer { Interval = 33 };
            _animTimer.Tick += (s, e) => Flyout.StepVisuals();

            RefreshAll();
            _sampleTimer.Start();
            _animTimer.Start();
            Tile.Show();
        }

        private ContextMenuStrip BuildTrayMenu()
        {
            var menu = new ContextMenuStrip();
            var mOpen = new ToolStripMenuItem("Toggle Live Speed Panel");
            mOpen.Click += (s, e) => ToggleFlyout();
            menu.Items.Add(mOpen);

            var mSnap = new ToolStripMenuItem("Snap Tile to Top-Right");
            mSnap.Click += (s, e) => { Tile.ApplyModeAndPosition(true); RepositionFlyout(); };
            menu.Items.Add(mSnap);

            var mSize = new ToolStripMenuItem("Tile Size");
            var s160 = new ToolStripMenuItem("160x55 Corner Widget");
            s160.Click += (s, e) => { Store.Settings.TileMode = "tile160"; Store.SaveSettings(); Tile.ApplyModeAndPosition(true); RepositionFlyout(); };
            var s55 = new ToolStripMenuItem("55x55 Micro Square");
            s55.Click += (s, e) => { Store.Settings.TileMode = "micro55"; Store.SaveSettings(); Tile.ApplyModeAndPosition(true); RepositionFlyout(); };
            var s78 = new ToolStripMenuItem("82x64 Corner Tile");
            s78.Click += (s, e) => { Store.Settings.TileMode = "tile78"; Store.SaveSettings(); Tile.ApplyModeAndPosition(true); RepositionFlyout(); };
            var s210 = new ToolStripMenuItem("218x46 Top-Right Pill");
            s210.Click += (s, e) => { Store.Settings.TileMode = "pill210"; Store.SaveSettings(); Tile.ApplyModeAndPosition(true); RepositionFlyout(); };
            mSize.DropDownItems.AddRange(new ToolStripItem[] { s160, s55, s78, s210 });
            menu.Items.Add(mSize);

            var mUnits = new ToolStripMenuItem("Speed Unit");
            foreach (string u in SpeedUnits.AllUnits)
            {
                string unitVal = u;
                var ui = new ToolStripMenuItem(u);
                ui.Click += (s, e) => { Store.Settings.Unit = unitVal; Store.SaveSettings(); RefreshAll(); };
                mUnits.DropDownItems.Add(ui);
            }
            menu.Items.Add(mUnits);

            var mToggleTile = new ToolStripMenuItem("Show / Hide Top-Right Tile");
            mToggleTile.Click += (s, e) => { if (Tile.Visible) Tile.Hide(); else Tile.Show(); };
            menu.Items.Add(mToggleTile);

            var mStartup = new ToolStripMenuItem("Toggle Windows Login Auto-Start");
            mStartup.Click += (s, e) =>
            {
                bool next = !StartupIntegration.IsAutoStartEnabled();
                StartupIntegration.SetAutoStart(next, VbsLauncherPath);
                _tray.ShowBalloonTip(2000, "Laptop Speed Meter", next ? "Auto-Start enabled on Windows boot." : "Auto-Start disabled.", ToolTipIcon.Info);
            };
            menu.Items.Add(mStartup);

            menu.Items.Add(new ToolStripSeparator());
            var mExit = new ToolStripMenuItem("Exit Speed Meter");
            mExit.Click += (s, e) => ExitApp();
            menu.Items.Add(mExit);
            return menu;
        }

        public void ToggleFlyout()
        {
            if (Flyout.Visible)
            {
                Flyout.Hide();
            }
            else
            {
                RepositionFlyout();
                Flyout.Show();
                Flyout.Activate();
            }
        }

        public void RepositionFlyout()
        {
            var wa = Screen.FromControl(Tile).WorkingArea;
            int fx = Math.Max(wa.Left + 8, Math.Min(wa.Right - Flyout.Width - 8, Tile.Right - Flyout.Width));
            int fy = Tile.Bottom + 8;
            if (fy + Flyout.Height > wa.Bottom - 8)
            {
                fy = Math.Max(wa.Top + 8, Tile.Top - Flyout.Height - 8);
            }
            Flyout.Location = new Point(fx, fy);
        }

        public void RefreshAll()
        {
            var snap = Monitor.Sample();
            Tile.UpdateSnapshot(snap);
            Flyout.UpdateSnapshot(snap);

            var dl = SpeedUnits.FormatSpeed(snap.RxBytesPerSec, Store.Settings.Unit);
            var ul = SpeedUnits.FormatSpeed(snap.TxBytesPerSec, Store.Settings.Unit);
            string ping = snap.InternetPingMs >= 0 ? snap.InternetPingMs + "ms" : "Off";
            string tip = "\u2193 " + dl.FullText + " | \u2191 " + ul.FullText + " | " + ping;
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            _tray.Text = tip;

            string mode = !snap.Online ? "offline" : (snap.RxBytesPerSec > 32768 ? "active" : "idle");
            if (mode != _lastTrayMode)
            {
                var old = _tray.Icon;
                _tray.Icon = BuildTrayIcon(mode);
                if (old != null) old.Dispose();
                _lastTrayMode = mode;
            }

            if (++_saveCounter >= 20)
            {
                _saveCounter = 0;
                Store.SaveUsage();
            }
        }

        private static Icon BuildTrayIcon(string mode)
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (var bg = new SolidBrush(Color.FromArgb(245, 13, 21, 37)))
                    g.FillEllipse(bg, 1, 1, 30, 30);

                Color c = mode == "offline"
                    ? Color.FromArgb(248, 113, 113)
                    : mode == "active" ? Color.FromArgb(56, 189, 248) : Color.FromArgb(52, 211, 153);
                using (var pen = new Pen(c, 3.2f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawArc(pen, 6, 6, 20, 20, 135, 270);
                }
                using (var np = new Pen(Color.White, 2.2f))
                {
                    np.EndCap = LineCap.Round;
                    g.DrawLine(np, 16, 16, 23, 10);
                }

                IntPtr hIcon = bmp.GetHicon();
                Icon cloned = (Icon)Icon.FromHandle(hIcon).Clone();
                NativeWin32.DestroyIcon(hIcon);
                return cloned;
            }
        }

        public void ExitApp()
        {
            _sampleTimer.Stop();
            _animTimer.Stop();
            Store.SaveUsage();
            Store.SaveSettings();
            _tray.Visible = false;
            _tray.Dispose();
            Flyout.Close();
            Tile.Close();
            ExitThread();
        }
    }

    public static class ProgramEntry
    {
        [STAThread]
        public static void Run(string rootDir)
        {
            bool created;
            using (var mutex = new Mutex(true, @"Local\LaptopOfflineSpeedMeterApp", out created))
            {
                if (!created) return;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var ctx = new SpeedMeterContext(rootDir);
                Application.Run(ctx);
            }
        }
    }
}
