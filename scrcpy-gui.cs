// ============================================================
//  scrcpy GUI v1.0.20 - user interface wrapper for scrcpy
//    Free and opensource. Idea and implementation by Jacques Sabah.
//  Target: .NET Framework 4.5+
//  Compile: build-gui.bat (uses %WINDIR% csc.exe, no SDK needed)
//
//  The full manager engine is native C# application:
//  - Dependency bootstrap: missing/broken scrcpy or adb:
//    fetch latest release tag from GitHub, download, extract.
//  - Serial-addressed adb throughout.
//    Connect ladder:
//    ping -> connect+probe -> (adb server restart if no scrcpy
//    runs) -> retry. Distinct unreachable / refused messages.
//  - USB promote: tcpip 5555
//    -> IP detect
//    (wlan0 scope-global, wlan0, tun0; 8 polls)
//    -> ladder -> optional bookmark.
//  - Launch:
//    hidden console via CreateNoWindow (VBS retired),
//    window-title registry "[label] Mirror|VD1..3", 3 VD max.
//  - Sessions read from live scrcpy process titles.
//  - Portable bookmarks.txt and scrcpy-settings.ini
// ============================================================
using System;
using System.Reflection;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("scrcpy GUI")]
[assembly: AssemblyDescription("User interface wrapper for scrcpy. Idea and implementation by Jacques Sabah.")]
[assembly: AssemblyCompany("Jacques Sabah")]
[assembly: AssemblyProduct("scrcpy GUI")]
[assembly: AssemblyCopyright("Copyright (c) 2026 Jacques Sabah. Free and open source.")]
[assembly: AssemblyVersion("1.0.20.0")]
[assembly: AssemblyFileVersion("1.0.20.0")]

namespace ScrcpyGui
{
    // Small always-on-top progress window for the first-run download.
    public class ProgressForm : Form
    {
        Label lbl;
        ProgressBar bar;

        public ProgressForm()
        {
            Text = "scrcpy GUI - first run setup";
            Width = 420;
            Height = 130;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MinimizeBox = false;
            MaximizeBox = false;
            ControlBox = false;
            TopMost = true;
            lbl = new Label { Text = "Preparing...", Left = 12, Top = 12, Width = 380 };
            bar = new ProgressBar { Left = 12, Top = 42, Width = 380, Height = 22, Style = ProgressBarStyle.Marquee };
            Controls.Add(lbl);
            Controls.Add(bar);
        }

        // pct: 0-100 = determinate, -1 = marquee spinner
        public void Report(string msg, int pct)
        {
            lbl.Text = msg;
            if (pct < 0)
            {
                if (bar.Style != ProgressBarStyle.Marquee) bar.Style = ProgressBarStyle.Marquee;
            }
            else
            {
                if (bar.Style != ProgressBarStyle.Continuous) bar.Style = ProgressBarStyle.Continuous;
                bar.Value = Math.Min(100, Math.Max(0, pct));
            }
        }
    }

    public class MainForm : Form
    {
        // Versioning: 1.0.x, last digit increments on every delivery.
        const string GuiVersion = "1.0.20";
        const string PrefFile = "pref.ini";
        readonly object prefLock = new object();
        // cached pref values - safe to read from background threads
        string prefUseConsole = "0", prefRes = "1920x1080", prefDpi = "160", prefMode = "default", prefAutostart = "0", prefAudio = "1";
        volatile bool audioOnCached = true;
        const string BmFile = "bookmarks.txt";
        const string FallbackVer = "v3.3.4";
        const int Port = 5555;
        const string NtArg = "--screen-off-timeout=2147483";
        const int LeftWidth = 700;
        const int SideWidth = 340;

        ListView lvDevices, lvBookmarks, lvSessions;
        TextBox txtOutput;
        Button btnRefresh, btnMirror, btnVd, btnKillSel, btnKillDev, btnKillAll, btnBookmarkDev, btnSaveGeom;
        Button btnConnect, btnConnectAll, btnBmAdd, btnBmRemove;
        TextBox bmEditBox;
        ListViewItem bmEditItem;
        int bmEditCol;
        CheckBox chkConsole, chkAutostart, chkAudio;
        CheckBox tgConsole;
        GroupBox gbOutRef;
        TableLayoutPanel leftPanelRef;
        ComboBox cmbResolution, cmbMode;
        Button btnSaveSettings;
        CheckBox tgSide;
        Panel sidePanel;
        GroupBox gbBm, gbSet;
        Label lblStatus, lblAdb;
        Button btnLast;
        string lastLabel, lastIp;
        System.Windows.Forms.Timer statusTimer;
        string baseDir, adbPath, scrcpyPath;
        volatile bool depsReady;
        volatile bool useConsoleCached;

        // --- Win32 for reading live scrcpy window titles (MainWindowTitle is
        //     unreliable when the console is hidden) and reading geometry ---
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
        static extern IntPtr FindWindow(string lpClassName, string lpWindowName);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
        static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder lpString, int nMaxCount);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern int GetWindowTextLength(IntPtr hWnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr hWnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }

        // Per-device saved mirror geometry (label -> scrcpy --window-* flags).
        Dictionary<string, string> mirrorGeom = new Dictionary<string, string>();

        [STAThread]
        public static void Main()
        {
            bool createdNew;
            using (var mtx = new Mutex(true, "scrcpy-gui-single-instance", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("scrcpy GUI is already running.\nIf this is the first launch it may still be downloading scrcpy - give it a moment.",
                        "scrcpy GUI", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
        }

        public MainForm()
        {
            baseDir = AppDomain.CurrentDomain.BaseDirectory;
            adbPath = Path.Combine(baseDir, "adb.exe");
            scrcpyPath = Path.Combine(baseDir, "scrcpy.exe");
            Text = "scrcpy Manager GUI v" + GuiVersion;
            MinimumSize = new Size(520, 420);
            Width = LeftWidth + 20;
            Height = 620;
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            BuildUi();
            Load += OnFormLoad;
        }

        // ==================================================== UI
        void BuildUi()
        {
            var toolbar = new Panel();
            toolbar.Dock = DockStyle.Top;
            toolbar.Height = 32;
            toolbar.Padding = new Padding(0, 3, 8, 3);
            lblAdb = new Label { Text = "ADB: ...", AutoSize = true, Location = new Point(8, 9) };
            btnLast = new Button
            {
                Text = "Reconnect last", AutoSize = true, Location = new Point(150, 4),
                Visible = false
            };
            btnLast.Click += delegate { ReconnectLast(); };
            tgSide = new CheckBox
            {
                Text = ">>", Appearance = Appearance.Button,
                AutoSize = false, Width = 42, Dock = DockStyle.Right,
                TextAlign = ContentAlignment.MiddleCenter
            };
            tgConsole = new CheckBox
            {
                Text = "Console", Appearance = Appearance.Button,
                AutoSize = false, Width = 68, Dock = DockStyle.Right,
                TextAlign = ContentAlignment.MiddleCenter, Checked = true
            };
            tgConsole.CheckedChanged += delegate { UpdateConsoleVisibility(); };
            toolbar.Controls.Add(lblAdb);
            toolbar.Controls.Add(btnLast);
            toolbar.Controls.Add(tgConsole);
            toolbar.Controls.Add(tgSide);

            lblStatus = new Label { Dock = DockStyle.Bottom, Height = 18, Text = "Ready" };

            var leftPanel = new TableLayoutPanel();
            leftPanel.Dock = DockStyle.Fill;
            leftPanel.ColumnCount = 1;
            leftPanel.RowCount = 3;
            leftPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 42));
            leftPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 30));
            leftPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 28));

            var gbDev = MakeGroup("Devices  (drag a row onto Bookmarks to save it)");
            lvDevices = MakeList(new string[] { "Type", "Serial", "Model", "IP", "Comment" }, new int[] { 45, 130, 110, 95, 250 });
            lvDevices.ItemDrag += OnDeviceItemDrag;
            lvDevices.MouseDoubleClick += delegate (object sn, MouseEventArgs ev)
            {
                var h = lvDevices.HitTest(ev.Location);
                if (h.Item == null) return;
                h.Item.Selected = true;
                LaunchSelected("Mirror");
            };
            var devButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 34 };
            btnRefresh = MakeBtn("Refresh", devButtons);
            btnMirror = MakeBtn("Mirror", devButtons);
            btnVd = MakeBtn("DeX display", devButtons);
            btnBookmarkDev = MakeBtn("Bookmark", devButtons);
            gbDev.Controls.Add(lvDevices);
            gbDev.Controls.Add(devButtons);
            leftPanel.Controls.Add(gbDev, 0, 0);

            var gbSess = MakeGroup("Sessions  (running scrcpy windows)");
            lvSessions = MakeList(new string[] { "Device", "Role" }, new int[] { 220, 90 });
            var sessButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 66 };
            btnSaveGeom = MakeBtn("Save window pos", sessButtons);
            btnKillSel = MakeBtn("Kill selected", sessButtons);
            btnKillDev = MakeBtn("Kill device", sessButtons);
            btnKillAll = MakeBtn("Kill all", sessButtons);
            gbSess.Controls.Add(lvSessions);
            gbSess.Controls.Add(sessButtons);
            leftPanel.Controls.Add(gbSess, 0, 1);

            var gbOut = MakeGroup("Console");
            gbOutRef = gbOut;
            txtOutput = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                Dock = DockStyle.Fill, Font = new Font(FontFamily.GenericMonospace, 8.5f)
            };
            gbOut.Controls.Add(txtOutput);
            var conStrip = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 30 };
            var btnClearCon = new Button { Text = "Clear", AutoSize = true };
            btnClearCon.Click += delegate { txtOutput.Clear(); };
            conStrip.Controls.Add(btnClearCon);
            gbOut.Controls.Add(conStrip);
            leftPanel.Controls.Add(gbOut, 0, 2);
            leftPanelRef = leftPanel;

            sidePanel = new Panel { Dock = DockStyle.Right, Width = SideWidth, Visible = false };

            gbBm = MakeGroup("Bookmarks");
            gbBm.Dock = DockStyle.Fill;
            lvBookmarks = MakeList(new string[] { "Name", "IP", "Model" }, new int[] { 110, 95, 110 });
            lvBookmarks.AllowDrop = true;
            lvBookmarks.DragEnter += OnBmDragEnter;
            lvBookmarks.DragOver += OnBmDragEnter;
            lvBookmarks.DragDrop += OnBmDragDrop;
            lvBookmarks.MouseDoubleClick += OnBmMouseDoubleClick;
            BuildBmContextMenu();
            bmEditBox = new TextBox { Visible = false };
            bmEditBox.KeyDown += OnBmEditKey;
            bmEditBox.LostFocus += delegate { BmEditCommit(); };
            lvBookmarks.Controls.Add(bmEditBox);
            gbBm.AllowDrop = true;
            gbBm.DragEnter += OnBmDragEnter;
            gbBm.DragOver += OnBmDragEnter;
            gbBm.DragDrop += OnBmDragDrop;
            sidePanel.AllowDrop = true;
            sidePanel.DragEnter += OnBmDragEnter;
            sidePanel.DragOver += OnBmDragEnter;
            sidePanel.DragDrop += OnBmDragDrop;
            var bmButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 66 };
            btnConnect = MakeBtn("Connect", bmButtons);
            btnConnectAll = MakeBtn("Connect all", bmButtons);
            btnBmAdd = MakeBtn("Add", bmButtons);
            btnBmRemove = MakeBtn("Remove", bmButtons);
            gbBm.Controls.Add(lvBookmarks);
            gbBm.Controls.Add(bmButtons);

            gbSet = MakeGroup("Settings (scrcpy-settings.ini)");
            gbSet.Dock = DockStyle.Bottom;
            gbSet.Height = 190;
            var setPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4 };
            setPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
            setPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));
            chkConsole = new CheckBox { Text = "Show scrcpy console", Dock = DockStyle.Fill };
            chkAutostart = new CheckBox { Text = "Dashboard autostart", Dock = DockStyle.Fill };
            cmbResolution = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown };
            cmbResolution.Items.AddRange(new object[] { "1920x1080/160", "2560x1440/200", "3840x2160/320" });
            cmbMode = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
            cmbMode.Items.AddRange(new object[] { "default", "no-timeout", "screen-off" });
            btnSaveSettings = new Button { Text = "Save settings", AutoSize = true };
            setPanel.Controls.Add(chkConsole, 0, 0);
            setPanel.Controls.Add(chkAutostart, 1, 0);
            setPanel.Controls.Add(new Label { Text = "DeX resolution/dpi:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 1);
            setPanel.Controls.Add(cmbResolution, 1, 1);
            setPanel.Controls.Add(new Label { Text = "Session mode:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 2);
            setPanel.Controls.Add(cmbMode, 1, 2);
            chkAudio = new CheckBox { Text = "Route audio to PC", Dock = DockStyle.Fill };
            setPanel.Controls.Add(btnSaveSettings, 0, 3);
            setPanel.Controls.Add(chkAudio, 1, 3);
            gbSet.Controls.Add(setPanel);

            sidePanel.Controls.Add(gbBm);
            sidePanel.Controls.Add(gbSet);

            Controls.Add(leftPanel);
            Controls.Add(sidePanel);
            Controls.Add(toolbar);
            Controls.Add(lblStatus);

            tgSide.CheckedChanged += delegate { UpdateSidePanel(); };
            btnRefresh.Click += delegate { RefreshAll(); };
            btnMirror.Click += delegate { LaunchSelected("Mirror"); };
            btnVd.Click += delegate { LaunchSelected("VD"); };
            btnBookmarkDev.Click += OnBookmarkDevice;
            btnSaveGeom.Click += delegate { SaveSelectedGeometry(); };
            btnKillSel.Click += OnKillSelectedSession;
            btnKillDev.Click += OnKillDevice;
            btnKillAll.Click += delegate
            {
                if (ScrcpyProcs().Length > 1 &&
                    MessageBox.Show("Close every scrcpy window on all devices?", "Kill all",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                RunBg("kill all", delegate { KillAll(); return "KILLED all"; }, true);
            };
            btnConnect.Click += OnConnect;
            btnConnectAll.Click += OnConnectAll;
            btnBmAdd.Click += OnBmAdd;
            btnBmRemove.Click += OnBmRemove;
            btnSaveSettings.Click += OnSaveSettings;

            statusTimer = new System.Windows.Forms.Timer();
            statusTimer.Interval = 5000;
            statusTimer.Tick += delegate { UpdateAdbStatus(); };
        }

        void UpdateSidePanel()
        {
            if (tgSide.Checked && !sidePanel.Visible)
            {
                sidePanel.Visible = true;
                Width = Width + SideWidth;
                tgSide.Text = "<<";
            }
            else if (!tgSide.Checked && sidePanel.Visible)
            {
                sidePanel.Visible = false;
                Width = Width - SideWidth;
                tgSide.Text = ">>";
            }
        }

        GroupBox MakeGroup(string title)
        {
            return new GroupBox { Text = title, Dock = DockStyle.Fill, Padding = new Padding(6) };
        }

        ListView MakeList(string[] cols, int[] widths)
        {
            var lv = new ListView
            {
                View = View.Details, FullRowSelect = true, MultiSelect = false,
                Dock = DockStyle.Fill, HideSelection = false
            };
            for (int i = 0; i < cols.Length; i++) lv.Columns.Add(cols[i], widths[i]);
            return lv;
        }

        Button MakeBtn(string text, Control parent)
        {
            var b = new Button { Text = text, AutoSize = true };
            parent.Controls.Add(b);
            return b;
        }


        void UpdateConsoleVisibility()
        {
            bool show = tgConsole.Checked;
            gbOutRef.Visible = show;
            leftPanelRef.RowStyles[0].Height = show ? 42 : 58;
            leftPanelRef.RowStyles[1].Height = show ? 30 : 42;
            leftPanelRef.RowStyles[2].Height = show ? 28 : 0;
        }

        // ==================================================== Startup
        void OnFormLoad(object sender, EventArgs e)
        {
            AppendOutput("scrcpy GUI v" + GuiVersion + " - by Jacques Sabah (free & open source)\r\n");
            bool firstRun = !File.Exists(Path.Combine(baseDir, PrefFile))
                         && !File.Exists(Path.Combine(baseDir, "scrcpy-settings.ini"));
            LoadPref();
            if (firstRun)
            {
                tgSide.Checked = true;
                AppendOutput("First run: review Settings, then Save. Defaults are active until saved.\r\n");
            }
            SetBusy(true, "checking scrcpy/adb");
            var t = new Thread(delegate ()
            {
                bool need = DepsNeeded();
                ProgressForm pf = null;
                if (need)
                {
                    // Modal-looking progress window so the user sees activity.
                    var ready = new ManualResetEvent(false);
                    BeginInvoke(new Action(delegate ()
                    {
                        pf = new ProgressForm();
                        pf.Show(this);
                        Enabled = false;
                        ready.Set();
                    }));
                    ready.WaitOne();
                }
                string msg;
                bool ok = need
                    ? DownloadDeps(delegate (string m, int pct)
                        {
                            BeginInvoke(new Action(delegate () { if (pf != null) pf.Report(m, pct); }));
                        }, out msg)
                    : CheckOnly(out msg);
                depsReady = ok;
                BeginInvoke(new Action(delegate ()
                {
                    if (pf != null) { pf.Close(); pf.Dispose(); Enabled = true; Activate(); }
                    if (msg.Length > 0) AppendOutput(msg);
                    SetBusy(false, "");
                    if (!ok)
                    {
                        MessageBox.Show("scrcpy/adb unavailable and download failed.\nCheck internet access, then restart.",
                            "scrcpy GUI", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    statusTimer.Start();
                    UpdateAdbStatus();
                    LogPcSubnets();
                    RefreshAll();
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        // ==================================================== Dependency bootstrap
        bool DepsNeeded()
        {
            if (!File.Exists(scrcpyPath) || !File.Exists(adbPath)) return true;
            string v = RunTool(scrcpyPath, "--version", 8000);
            return v == null || v.Trim().Length == 0;
        }

        bool CheckOnly(out string log) { log = ""; return true; }

        bool DownloadDeps(Action<string, int> progress, out string log)
        {
            var sb = new StringBuilder();
            sb.AppendLine("scrcpy/adb missing or not working. Downloading latest release...");
            progress("Checking latest scrcpy version...", -1);
            string ver = FetchLatestTag();
            if (ver == null) { ver = FallbackVer; sb.AppendLine("GitHub API unavailable - using fallback " + FallbackVer + "."); }
            string arch = Environment.Is64BitOperatingSystem ? "win64" : "win32";
            string url = "https://github.com/Genymobile/scrcpy/releases/download/" + ver + "/scrcpy-" + arch + "-" + ver + ".zip";
            string zip = Path.Combine(baseDir, "scrcpy-auto.zip");
            sb.AppendLine("Downloading " + ver + " (" + arch + ") ...");
            progress("Downloading scrcpy " + ver + " ...", 0);
            try
            {
                using (var wc = new WebClient())
                using (var done = new ManualResetEvent(false))
                {
                    wc.Headers.Add("User-Agent", "scrcpy-gui");
                    Exception dlErr = null;
                    wc.DownloadProgressChanged += delegate (object s, DownloadProgressChangedEventArgs a)
                    {
                        progress("Downloading scrcpy " + ver + " ... " + a.ProgressPercentage + "%", a.ProgressPercentage);
                    };
                    wc.DownloadFileCompleted += delegate (object s, System.ComponentModel.AsyncCompletedEventArgs a)
                    {
                        dlErr = a.Error;
                        done.Set();
                    };
                    wc.DownloadFileAsync(new Uri(url), zip);
                    done.WaitOne();
                    if (dlErr != null) throw dlErr;
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine("Download failed: " + ex.Message);
                sb.AppendLine("URL: " + url);
                log = sb.ToString().Replace("\n", "\r\n");
                return false;
            }
            sb.AppendLine("Extracting...");
            progress("Extracting...", -1);
            try
            {
                foreach (var p in Process.GetProcessesByName("scrcpy")) { try { p.Kill(); } catch { } }
                string tmp = Path.Combine(baseDir, "temp_extract_" + new Random().Next(10000, 99999));
                if (!ExtractZip(zip, tmp)) throw new Exception("PowerShell extraction failed.");
                foreach (string dir in Directory.GetDirectories(tmp))
                {
                    if (File.Exists(Path.Combine(dir, "scrcpy.exe")))
                    {
                        foreach (string f in Directory.GetFiles(dir))
                            File.Copy(f, Path.Combine(baseDir, Path.GetFileName(f)), true);
                    }
                }
                Directory.Delete(tmp, true);
                File.Delete(zip);
            }
            catch (Exception ex)
            {
                sb.AppendLine("Extract failed: " + ex.Message);
                log = sb.ToString().Replace("\n", "\r\n");
                return false;
            }
            bool okNow = File.Exists(scrcpyPath) && File.Exists(adbPath);
            sb.AppendLine(okNow ? "Install complete: " + ver : "Install failed - scrcpy.exe/adb.exe still missing.");
            progress(okNow ? "Install complete." : "Install failed.", 100);
            log = sb.ToString().Replace("\n", "\r\n");
            return okNow;
        }

        // Zip extraction via PowerShell - avoids referencing
        // System.IO.Compression.FileSystem.dll at compile time,
        // so any csc invocation builds this file.
        bool ExtractZip(string zip, string destDir)
        {
            string z = zip.Replace("'", "''");
            string d = destDir.Replace("'", "''");
            string cmd = "-NoProfile -ExecutionPolicy Bypass -Command \"Add-Type -AssemblyName System.IO.Compression.FileSystem; " +
                "[System.IO.Compression.ZipFile]::ExtractToDirectory('" + z + "','" + d + "'); Write-Output 'EXTRACT-OK'\"";
            string outp = RunTool("powershell.exe", cmd, 120000);
            return outp != null && outp.Contains("EXTRACT-OK");
        }

        string FetchLatestTag()
        {
            try
            {
                using (var wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "scrcpy-gui");
                    string json = wc.DownloadString("https://api.github.com/repos/Genymobile/scrcpy/releases/latest");
                    int i = json.IndexOf("\"tag_name\"");
                    if (i < 0) return null;
                    int q1 = json.IndexOf('"', json.IndexOf(':', i) + 1);
                    int q2 = json.IndexOf('"', q1 + 1);
                    if (q1 < 0 || q2 < 0) return null;
                    string tag = json.Substring(q1 + 1, q2 - q1 - 1);
                    return tag.Length > 0 ? tag : null;
                }
            }
            catch { return null; }
        }

        // ==================================================== Process helpers
        // Run a console tool hidden, capture stdout+stderr. null on failure/timeout.
        string RunTool(string exe, string args, int timeoutMs)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = exe, Arguments = args, WorkingDirectory = baseDir,
                    UseShellExecute = false, RedirectStandardOutput = true,
                    RedirectStandardError = true, CreateNoWindow = true
                };
                using (var p = Process.Start(psi))
                {
                    var so = new StringBuilder();
                    var se = new StringBuilder();
                    p.OutputDataReceived += delegate (object s, DataReceivedEventArgs d) { if (d.Data != null) so.AppendLine(d.Data); };
                    p.ErrorDataReceived += delegate (object s, DataReceivedEventArgs d) { if (d.Data != null) se.AppendLine(d.Data); };
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return null; }
                    p.WaitForExit();
                    string outp = so.ToString();
                    if (se.Length > 0) outp = outp + "\n" + se.ToString();
                    LogTool(Path.GetFileName(exe) + " " + args, outp);
                    return outp;
                }
            }
            catch { return null; }
        }

        // Marshaled raw CLI echo into the Console box.
        void LogTool(string cmd, string outp)
        {
            if (!IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(delegate ()
                {
                    AppendOutput("$ " + cmd + "\r\n");
                    if (outp != null && outp.Trim().Length > 0)
                        AppendOutput(outp.Trim().Replace("\r\n", "\n").Replace("\n", "\r\n") + "\r\n");
                }));
            }
            catch { }
        }

        string Adb(string args) { return RunTool(adbPath, args, 15000); }

        // ==================================================== Engine - native port of the bat
        // Enumerate devices. Wifi serial contains ':'. Both types carry model;
        // USB entries also carry the wlan IP detected over the cable.
        void ListDevices(List<string[]> usb, List<string[]> wifi)
        {
            string outp = Adb("devices") ?? "";
            foreach (string raw in outp.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("List of devices")) continue;
                string[] tok = line.Split(new char[] { '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (tok.Length < 2 || tok[1] != "device") continue;
                string model = (Adb("-s " + tok[0] + " shell getprop ro.product.model") ?? "unknown").Trim();
                if (model.Length == 0) model = "unknown";
                if (tok[0].Contains(":")) wifi.Add(new string[] { tok[0], model });
                else
                {
                    string ip = DetectIp(tok[0]) ?? "";
                    usb.Add(new string[] { tok[0], model, ip });
                }
            }
        }

        // Same-network test.
        bool Reachable(string ip)
        {
            try
            {
                using (var ping = new Ping())
                {
                    var r = ping.Send(ip, 1500);
                    return r != null && r.Status == IPStatus.Success;
                }
            }
            catch { return false; }
        }

        // Is the device IP inside any of this PC's local subnets (mask-accurate)?
        bool SameSubnet(string ip)
        {
            System.Net.IPAddress dev;
            if (!System.Net.IPAddress.TryParse(ip, out dev)) return false;
            byte[] d = dev.GetAddressBytes();
            if (d.Length != 4) return false;
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) continue;
                        byte[] a = ua.Address.GetAddressBytes();
                        byte[] m;
                        try { m = ua.IPv4Mask.GetAddressBytes(); }
                        catch { m = new byte[] { 255, 255, 255, 0 }; }
                        bool same = true;
                        for (int i = 0; i < 4; i++)
                            if ((a[i] & m[i]) != (d[i] & m[i])) { same = false; break; }
                        if (same) return true;
                    }
                }
            }
            catch { }
            return false;
        }

        // Connect + probe one endpoint.
        bool TcpConnect(string ipPort)
        {
            string c = Adb("connect " + ipPort) ?? "";
            if (!c.Contains("connected to")) return false;
            string probe = Adb("-s " + ipPort + " shell echo ok") ?? "";
            if (!probe.Contains("ok")) { Adb("disconnect " + ipPort); return false; }
            return true;
        }

        // Connect ladder. 0 connected, 3 unreachable, 4 reachable but ADB refused.
        int Acquire(string ip)
        {
            if (!Reachable(ip)) return 3;
            if (TcpConnect(ip + ":" + Port)) return 0;
            if (ScrcpyProcs().Length == 0)
            {
                Adb("kill-server");
                Adb("start-server");
                if (TcpConnect(ip + ":" + Port)) return 0;
            }
            return 4;
        }

        string ExplainAcquire(int code, string target)
        {
            if (code == 0) return "CONNECTED " + target;
            if (code == 3) return "UNREACHABLE " + target + " - this PC cannot ping the device.\n" +
                "Different network, or the access point isolates clients (common on office/guest WiFi) -\n" +
                "no app can cross that. Wireless will not work here - use the USB cable or another network.";
            return "ADB REFUSED " + target + " - reachable but not listening on port " + Port + ".\n" +
                "TCP/IP mode is off. Plug USB once - connect will auto-enable it.";
        }

        // Acquire with USB assist: on "refused", if a USB device whose
        // detected IP matches is attached, promote through the cable and retry.
        int AcquireSmart(string ip, StringBuilder log)
        {
            int code = Acquire(ip);
            if (code != 4) return code;
            var usb = new List<string[]>();
            var wifi = new List<string[]>();
            ListDevices(usb, wifi);
            foreach (var u in usb)
            {
                if (u[2] == ip)
                {
                    if (log != null) log.AppendLine("TCP mode off - USB " + u[0] + " matches " + ip + ", promoting through the cable...");
                    string msg;
                    string got = Promote(u[0], out msg);
                    if (log != null) log.AppendLine(msg.Split('\n')[0]);
                    return got != null ? 0 : 4;
                }
            }
            return 4;
        }

        // Detect device IP over USB: wlan0 scope-global, wlan0 any, tun0.
        string DetectIp(string serial)
        {
            string[] tries = new string[] {
                "-s " + serial + " shell ip addr show wlan0",
                "-s " + serial + " shell ip addr show tun0" };
            for (int t = 0; t < tries.Length; t++)
            {
                string outp = Adb(tries[t]) ?? "";
                string any = null;
                foreach (string raw in outp.Split('\n'))
                {
                    string line = raw.Trim();
                    if (!line.StartsWith("inet ") || line.StartsWith("inet6")) continue;
                    string[] tok = line.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (tok.Length < 2) continue;
                    string ip = tok[1].Split('/')[0];
                    if (line.Contains("scope global")) return ip;
                    if (any == null) any = ip;
                }
                if (any != null) return any;
            }
            return null;
        }

        // USB -> wireless. Returns ip or null; msg carries the diagnosis.
        string Promote(string serial, out string msg)
        {
            Adb("-s " + serial + " tcpip " + Port);
            string ip = null;
            for (int i = 0; i < 8; i++)
            {
                ip = DetectIp(serial);
                if (ip != null) break;
                Thread.Sleep(1000);
            }
            if (ip == null) { msg = "Could not detect the device IP over USB."; return null; }
            if (!Reachable(ip)) { msg = ExplainAcquire(3, ip); return null; }
            if (!TcpConnect(ip + ":" + Port)) { msg = ExplainAcquire(4, ip); return null; }
            msg = "PROMOTED " + serial + " -> " + ip + ":" + Port + ". USB cable can be removed.";
            return ip;
        }

        // Launch scrcpy. Hidden console unless use_console=1 (VBS retired).
        // Mirror windows apply the target's saved geometry (if any) as flags.
        void LaunchScrcpy(string serial, string label, string role, string extraArgs)
        {
            string title = "[" + label + "] " + role;
            string geomFlags = "";
            if (role == "Mirror" && mirrorGeom.ContainsKey(label))
                geomFlags = mirrorGeom[label] + " ";
            string audioFlag = audioOnCached ? "" : "--no-audio ";
            string args = "-s \"" + serial + "\" \"--window-title=" + title + "\" " + geomFlags + audioFlag + (extraArgs ?? "");
            var psi = new ProcessStartInfo
            {
                FileName = scrcpyPath, Arguments = args.Trim(), WorkingDirectory = baseDir
            };
            if (useConsoleCached) { psi.UseShellExecute = true; }
            else { psi.UseShellExecute = false; psi.CreateNoWindow = true; }
            Process.Start(psi);
        }

        // Read the live geometry of the selected Mirror session's window and
        // save it for that device. Window is alive - one GetWindowRect, no hook.
        void SaveSelectedGeometry()
        {
            if (lvSessions.SelectedItems.Count == 0)
            {
                MessageBox.Show("Select a mirror session first.", "scrcpy GUI");
                return;
            }
            string label = lvSessions.SelectedItems[0].SubItems[0].Text;
            string role = lvSessions.SelectedItems[0].SubItems[1].Text;
            if (role != "Mirror")
            {
                AppendOutput("Window geometry is saved for Mirror sessions only.\r\n");
                return;
            }
            string title = "[" + label + "] Mirror";
            IntPtr hwnd = FindWindow(null, title);
            RECT r;
            if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out r))
            {
                AppendOutput("Could not read the window for [" + label + "].\r\n");
                return;
            }
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            if (w < 100 || h < 100) { AppendOutput("Window looks minimized - restore it first.\r\n"); return; }
            mirrorGeom[label] = "--window-x=" + r.Left + " --window-y=" + r.Top +
                                " --window-width=" + w + " --window-height=" + h;
            WritePref();
            AppendOutput("Saved window position/size for [" + label + "]: " + w + "x" + h + " at " + r.Left + "," + r.Top + ".\r\n");
        }

        Process[] ScrcpyProcs() { return Process.GetProcessesByName("scrcpy"); }

        // Sessions from live window titles "[label] Role".
        // Enumerate scrcpy windows by their top-level titles "[label] Role".
        // Uses EnumWindows (not Process.MainWindowTitle, which returns empty for
        // hidden-console launches). Only windows owned by a scrcpy.exe count.
        List<string[]> Sessions()
        {
            var list = new List<string[]>();
            var scrcpyPids = new HashSet<uint>();
            foreach (var p in ScrcpyProcs()) { try { scrcpyPids.Add((uint)p.Id); } catch { } }
            EnumWindows(delegate (IntPtr hwnd, IntPtr lp)
            {
                if (!IsWindowVisible(hwnd)) return true;
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (!scrcpyPids.Contains(pid)) return true;
                string t = WinText(hwnd);
                if (t.Length == 0 || t[0] != '[') return true;
                int rb = t.IndexOf(']');
                if (rb <= 0) return true;
                list.Add(new string[] { t.Substring(1, rb - 1), t.Substring(rb + 1).Trim() });
                return true;
            }, IntPtr.Zero);
            return list;
        }

        string WinText(IntPtr hwnd)
        {
            int len = GetWindowTextLength(hwnd);
            if (len <= 0) return "";
            var sb = new StringBuilder(len + 1);
            GetWindowText(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }

        int VdFreeSlot(string label)
        {
            var used = new HashSet<string>();
            foreach (var s in Sessions())
                if (s[0] == label && s[1].StartsWith("VD")) used.Add(s[1]);
            for (int i = 1; i <= 3; i++)
                if (!used.Contains("VD" + i)) return i;
            return 0;
        }

        // Kill the PID that owns a window whose title matches predicate.
        void KillByTitle(Func<string, bool> match)
        {
            var kill = new HashSet<uint>();
            EnumWindows(delegate (IntPtr hwnd, IntPtr lp)
            {
                string t = WinText(hwnd);
                if (t.Length > 0 && match(t))
                {
                    uint pid;
                    GetWindowThreadProcessId(hwnd, out pid);
                    kill.Add(pid);
                }
                return true;
            }, IntPtr.Zero);
            foreach (var p in ScrcpyProcs())
                if (kill.Contains((uint)p.Id)) { try { p.Kill(); } catch { } }
        }

        // Kill the single window matching "[label] role" exactly.
        void KillSession(string label, string role)
        {
            string target = "[" + label + "] " + role;
            KillByTitle(delegate (string t) { return t.Trim() == target; });
        }

        void KillLabel(string label)
        {
            string prefix = "[" + label + "]";
            KillByTitle(delegate (string t) { return t.StartsWith(prefix); });
        }

        void KillAll()
        {
            foreach (var p in ScrcpyProcs()) { try { p.Kill(); } catch { } }
        }

        // ==================================================== Bookmarks (bookmarks.txt, name|ip)
        // bookmarks.txt lines: name|ip[|model]  (model optional - the bat
        // reads only the first two fields, both formats coexist)
        List<string[]> BmLoad()
        {
            var list = new List<string[]>();
            string path = Path.Combine(baseDir, BmFile);
            if (!File.Exists(path)) return list;
            foreach (string raw in File.ReadAllLines(path))
            {
                string[] p = raw.Trim().Split('|');
                if (p.Length >= 2 && p[0].Length > 0 && p[1].Length > 0)
                    list.Add(new string[] { p[0], p[1], p.Length >= 3 ? p[2] : "" });
            }
            return list;
        }

        void BmSave(List<string[]> list)
        {
            var sb = new StringBuilder();
            foreach (var e in list)
                sb.AppendLine(e[0] + "|" + e[1] + (e[2].Length > 0 ? "|" + e[2] : ""));
            File.WriteAllText(Path.Combine(baseDir, BmFile), sb.ToString());
        }

        // Letters, digits, dash and spaces. '|' is the file delimiter and
        // stays forbidden; leading/trailing spaces are trimmed by callers.
        bool BmNameValid(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Trim().Length == 0) return false;
            foreach (char c in name)
                if (!char.IsLetterOrDigit(c) && c != '-' && c != ' ') return false;
            return true;
        }

        string BmAdd(string name, string ip) { return BmAdd(name, ip, ""); }

        string BmAdd(string name, string ip, string model)
        {
            if (!BmNameValid(name)) return "FAILED-NAME " + name + " (letters, digits, dash, spaces)";
            var list = BmLoad();
            foreach (var e in list)
                if (string.Equals(e[0], name, StringComparison.OrdinalIgnoreCase)) return "FAILED-EXISTS " + name;
            list.Add(new string[] { name, ip.Split(':')[0], model == "unknown" ? "" : (model ?? "") });
            BmSave(list);
            return "ADDED " + name + " " + ip.Split(':')[0];
        }

        string BmLabelForIp(string ip)
        {
            foreach (var e in BmLoad())
                if (e[1] == ip) return e[0];
            return ip;
        }

        // ==================================================== Background op wrapper
        void RunBg(string what, Func<string> work, bool refreshAfter)
        {
            if (!depsReady) { AppendOutput("Dependencies not ready.\r\n"); return; }
            SetBusy(true, what);
            var t = new Thread(delegate ()
            {
                string msg;
                try { msg = work(); }
                catch (Exception ex) { msg = "ERROR: " + ex.Message; }
                // launch/connect ops spawn a window that takes a moment to appear;
                // let it register before the refresh enumerates windows.
                bool isLaunch = what.StartsWith("mirror") || what.StartsWith("vd") ||
                                what.StartsWith("connect+mirror") || what.StartsWith("reconnect");
                if (refreshAfter && isLaunch) Thread.Sleep(700);
                BeginInvoke(new Action(delegate ()
                {
                    AppendOutput("> " + what + "\r\n" + msg.Replace("\n", "\r\n").Trim() + "\r\n");
                    SetBusy(false, "");
                    if (refreshAfter) RefreshAll();
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        void SetBusy(bool busy, string what)
        {
            lblStatus.Text = busy ? "Running: " + what : "Ready";
            UseWaitCursor = busy;
        }

        void AppendOutput(string s)
        {
            txtOutput.AppendText(s.Replace("\r\r", "\r"));
        }

        // One-time console dump of this PC's IPv4 addresses/masks - reference
        // for judging the green/red IP verdicts in the device list.
        void LogPcSubnets()
        {
            var sb = new StringBuilder();
            sb.Append("PC IPv4: ");
            bool first = true;
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) continue;
                        string mask;
                        try { mask = ua.IPv4Mask.ToString(); } catch { mask = "?"; }
                        if (!first) sb.Append(", ");
                        sb.Append(ua.Address + "/" + mask + " (" + ni.Name + ")");
                        first = false;
                    }
                }
            }
            catch { }
            AppendOutput(sb.ToString() + "\r\n");
        }

        void UpdateAdbStatus()
        {
            bool up = Process.GetProcessesByName("adb").Length > 0;
            lblAdb.Text = "ADB: " + (up ? "running" : "stopped") + "    scrcpy: " + ScrcpyProcs().Length;
            lblAdb.ForeColor = up ? Color.Green : Color.Firebrick;
        }

        // ==================================================== Refresh
        void RefreshAll()
        {
            if (!depsReady) return;
            SetBusy(true, "refresh");
            var t = new Thread(delegate ()
            {
                var usb = new List<string[]>();
                var wifi = new List<string[]>();
                List<string[]> bms, sess;
                try { ListDevices(usb, wifi); } catch { }
                bms = BmLoad();
                // Fill-only write-through: a live device on a bookmarked IP
                // supplies the model ONLY when the stored field is empty.
                // A non-empty model (auto or operator-edited) is never touched.
                bool bmDirty = false;
                foreach (var b in bms)
                {
                    if (b[2].Length > 0) continue;
                    string liveModel = null;
                    foreach (var u in usb) if (u[2] == b[1]) liveModel = u[1];
                    foreach (var w in wifi) if (w[0].Split(':')[0] == b[1]) liveModel = w[1];
                    if (liveModel != null && liveModel != "unknown") { b[2] = liveModel; bmDirty = true; }
                }
                if (bmDirty) BmSave(bms);
                sess = Sessions();
                var usbOk = new List<bool>();
                foreach (var u in usb) usbOk.Add(u[2].Length > 0 && (SameSubnet(u[2]) || Reachable(u[2])));
                var wifiOk = new List<bool>();
                foreach (var w in wifi) wifiOk.Add(SameSubnet(w[0].Split(':')[0]) || Reachable(w[0].Split(':')[0]));
                BeginInvoke(new Action(delegate ()
                {
                    lvDevices.Items.Clear();
                    for (int i = 0; i < usb.Count; i++)
                    {
                        string cmt = usb[i][2].Length == 0
                            ? "no IP - device WiFi off or no network"
                            : (usbOk[i] ? "wireless possible" : "wireless not possible - switch to the same network as the PC");
                        var it = new ListViewItem(new string[] { "USB", usb[i][0], usb[i][1], usb[i][2], cmt });
                        it.UseItemStyleForSubItems = false;
                        Color c = usb[i][2].Length == 0 ? Color.Gray : (usbOk[i] ? Color.Green : Color.Firebrick);
                        it.SubItems[3].ForeColor = c;
                        it.SubItems[4].ForeColor = c;
                        lvDevices.Items.Add(it);
                    }
                    for (int i = 0; i < wifi.Count; i++)
                    {
                        string cmt = wifiOk[i] ? "wireless possible" : "wireless not possible - switch to the same network as the PC";
                        var it = new ListViewItem(new string[] { "WIFI", wifi[i][0], wifi[i][1], wifi[i][0].Split(':')[0], cmt });
                        it.UseItemStyleForSubItems = false;
                        Color c = wifiOk[i] ? Color.Green : Color.Firebrick;
                        it.SubItems[3].ForeColor = c;
                        it.SubItems[4].ForeColor = c;
                        lvDevices.Items.Add(it);
                    }
                    lvBookmarks.Items.Clear();
                    foreach (var b in bms) lvBookmarks.Items.Add(new ListViewItem(new string[] { b[0], b[1], b[2] }));
                    lvSessions.Items.Clear();
                    foreach (var s in sess) lvSessions.Items.Add(new ListViewItem(new string[] { s[0], s[1] }));
                    UpdateAdbStatus();
                    SetBusy(false, "");
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        // ==================================================== Actions
        string ModeArgs()
        {
            string m = (string)cmbMode.SelectedItem;
            if (m == "no-timeout") return NtArg;
            if (m == "screen-off") return NtArg + " --turn-screen-off";
            return "";
        }

        string DexArgs()
        {
            string resDpi = cmbResolution.Text.Trim();
            return "--new-display=" + resDpi;
        }

        void LaunchSelected(string kind)
        {
            string serial = null, label = null, acquireIp = null, usbIp = "";
            if (lvDevices.SelectedItems.Count > 0)
            {
                serial = lvDevices.SelectedItems[0].SubItems[1].Text;
                label = serial.Contains(":") ? BmLabelForIp(serial.Split(':')[0]) : serial;
                if (!serial.Contains(":"))
                {
                    usbIp = lvDevices.SelectedItems[0].SubItems[3].Text;
                    if (usbIp.Length > 0)
                    {
                        string bl = BmLabelForIp(usbIp);
                        if (bl != usbIp) label = bl;   // bookmarked device: one identity everywhere
                    }
                }
            }
            else
            {
                // Nothing selected: offer everything connectable instead of refusing.
                string[] pick = PickTarget(kind);
                if (pick == null) return;
                if (pick[0] == "D")
                {
                    serial = pick[1];
                    label = serial.Contains(":") ? BmLabelForIp(serial.Split(':')[0]) : serial;
                }
                else
                {
                    acquireIp = pick[1];
                    label = pick[2];
                    serial = pick[1] + ":" + Port;
                }
            }
            string mode = ModeArgs();
            string dex = DexArgs();
            string resText = cmbResolution.Text;
            RunBg((kind == "Mirror" ? "mirror " : "vd ") + label, delegate
            {
                var log = new StringBuilder();
                string launchSerial = serial;
                if (acquireIp != null)
                {
                    launchSerial = ResolveLaunchSerial(label, acquireIp, log);
                    if (launchSerial == null) return log.ToString();
                }
                else if (!serial.Contains(":") && usbIp.Length > 0
                         && (SameSubnet(usbIp) || Reachable(usbIp)))
                {
                    // USB device, wireless viable: promote through the cable so
                    // it can be unplugged. Any failure falls back to USB.
                    string pm;
                    string got = Promote(serial, out pm);
                    log.AppendLine(pm.Split('\n')[0]);
                    if (got != null) launchSerial = got + ":" + Port;
                    else log.AppendLine("Falling back to the USB cable.");
                }
                if (kind == "Mirror")
                {
                    LaunchScrcpy(launchSerial, label, "Mirror", mode);
                    RecordLast(label, acquireIp != null ? acquireIp : (serial.Contains(":") ? serial.Split(':')[0] : ""));
                    log.AppendLine("Launched mirror for [" + label + "]" + (launchSerial.Contains(":") ? "" : " over USB") + ".");
                }
                else
                {
                    int slot = VdFreeSlot(label);
                    if (slot == 0) log.AppendLine("[" + label + "] already runs 3 virtual displays. Close one first.");
                    else
                    {
                        LaunchScrcpy(launchSerial, label, "VD" + slot, dex + " " + mode);
                        log.AppendLine("Launched VD" + slot + " for [" + label + "] (" + resText + ").");
                    }
                }
                return log.ToString();
            }, true);
        }

        // Modal picker: current devices + bookmarks. Returns
        // ["D", serial, label] or ["B", ip, name] or null on cancel.
        string[] PickTarget(string kind)
        {
            using (var f = new Form())
            {
                f.Text = "Where to " + (kind == "Mirror" ? "mirror" : "open the DeX display") + "?";
                f.Width = 460;
                f.Height = 340;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterParent;
                f.MinimizeBox = false;
                f.MaximizeBox = false;
                var lv = new ListView
                {
                    View = View.Details, FullRowSelect = true, MultiSelect = false,
                    Left = 10, Top = 10, Width = 424, Height = 230, HideSelection = false
                };
                lv.Columns.Add("Kind", 80);
                lv.Columns.Add("Target", 130);
                lv.Columns.Add("Label / model", 190);
                foreach (ListViewItem d in lvDevices.Items)
                {
                    var it = new ListViewItem(new string[] { d.SubItems[0].Text, d.SubItems[1].Text, d.SubItems[2].Text });
                    it.Tag = new string[] { "D", d.SubItems[1].Text, d.SubItems[1].Text };
                    lv.Items.Add(it);
                }
                foreach (ListViewItem b in lvBookmarks.Items)
                {
                    var it = new ListViewItem(new string[] { "BOOKMARK", b.SubItems[1].Text, b.SubItems[0].Text });
                    it.Tag = new string[] { "B", b.SubItems[1].Text, b.SubItems[0].Text };
                    lv.Items.Add(it);
                }
                var ok = new Button { Text = "Connect", Left = 268, Top = 250, Width = 80, DialogResult = DialogResult.OK };
                var cancel = new Button { Text = "Cancel", Left = 354, Top = 250, Width = 80, DialogResult = DialogResult.Cancel };
                lv.MouseDoubleClick += delegate (object sn, MouseEventArgs ev)
                {
                    if (lv.HitTest(ev.Location).Item != null) { f.DialogResult = DialogResult.OK; f.Close(); }
                };
                f.Controls.Add(lv);
                f.Controls.Add(ok);
                f.Controls.Add(cancel);
                f.AcceptButton = ok;
                f.CancelButton = cancel;
                if (lv.Items.Count == 0)
                {
                    AppendOutput("Nothing to connect to - no devices detected and no bookmarks saved.\r\n");
                    return null;
                }
                lv.Items[0].Selected = true;
                if (f.ShowDialog(this) != DialogResult.OK || lv.SelectedItems.Count == 0) return null;
                return (string[])lv.SelectedItems[0].Tag;
            }
        }

        // Kill one scrcpy window: the exact selected session (label + role).
        void OnKillSelectedSession(object sender, EventArgs e)
        {
            if (lvSessions.SelectedItems.Count == 0)
            {
                MessageBox.Show("Select a session row.", "scrcpy GUI");
                return;
            }
            string label = lvSessions.SelectedItems[0].SubItems[0].Text;
            string role = lvSessions.SelectedItems[0].SubItems[1].Text;
            RunBg("kill " + label + " " + role, delegate { KillSession(label, role); return "KILLED [" + label + "] " + role; }, true);
        }

        // Kill every window for the selected session's device.
        void OnKillDevice(object sender, EventArgs e)
        {
            if (lvSessions.SelectedItems.Count == 0)
            {
                MessageBox.Show("Select a session row.", "scrcpy GUI");
                return;
            }
            string label = lvSessions.SelectedItems[0].SubItems[0].Text;
            RunBg("kill device " + label, delegate { KillLabel(label); return "KILLED all windows for [" + label + "]"; }, true);
        }

        void OnConnect(object sender, EventArgs e)
        {
            if (lvBookmarks.SelectedItems.Count == 0)
            {
                MessageBox.Show("Select a bookmark.", "scrcpy GUI");
                return;
            }
            string name = lvBookmarks.SelectedItems[0].SubItems[0].Text;
            string ip = lvBookmarks.SelectedItems[0].SubItems[1].Text;
            RunBg("connect " + name, delegate
            {
                var log = new StringBuilder();
                int code = AcquireSmart(ip, log);
                log.AppendLine(ExplainAcquire(code, name));
                return log.ToString();
            }, true);
        }

        void OnConnectAll(object sender, EventArgs e)
        {
            var bms = BmLoad();
            if (bms.Count == 0) { AppendOutput("No bookmarks.\r\n"); return; }
            RunBg("connect-all", delegate
            {
                var sb = new StringBuilder();
                foreach (var b in bms)
                {
                    var log = new StringBuilder();
                    int code = AcquireSmart(b[1], log);
                    if (log.Length > 0) sb.Append(log.ToString());
                    sb.AppendLine(ExplainAcquire(code, b[0]).Split('\n')[0]);
                }
                return sb.ToString();
            }, true);
        }

        void OnBmAdd(object sender, EventArgs e)
        {
            string name = Prompt("Bookmark name (letters, digits, spaces):");
            if (string.IsNullOrEmpty(name)) return;
            string ip = Prompt("Device IP:");
            if (string.IsNullOrEmpty(ip)) return;
            AppendOutput(BmAdd(name, ip) + "\r\n");
            RefreshAll();
        }

        // ==================================================== Bookmark context menu + actions
        void BuildBmContextMenu()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("Connect", null, delegate (object s, EventArgs a) { OnConnect(s, a); });
            menu.Items.Add("Connect + mirror", null, delegate (object s, EventArgs a) { OnBmConnectMirror(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Edit name", null, delegate (object s, EventArgs a) { BmBeginEdit(0); });
            menu.Items.Add("Edit IP", null, delegate (object s, EventArgs a) { BmBeginEdit(1); });
            menu.Items.Add("Edit model", null, delegate (object s, EventArgs a) { BmBeginEdit(2); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Delete", null, delegate (object s, EventArgs a) { OnBmRemove(s, a); });
            menu.Opening += delegate (object s, System.ComponentModel.CancelEventArgs a)
            {
                if (lvBookmarks.SelectedItems.Count == 0) a.Cancel = true;
            };
            lvBookmarks.ContextMenuStrip = menu;
        }

        void OnBmMouseDoubleClick(object sender, MouseEventArgs e)
        {
            var hit = lvBookmarks.HitTest(e.Location);
            if (hit.Item == null) { AppendOutput("Double-click: no bookmark row under cursor.\r\n"); return; }
            hit.Item.Selected = true;
            AppendOutput("Double-click: connect + mirror '" + hit.Item.SubItems[0].Text + "'\r\n");
            OnBmConnectMirror();
        }

        // Decide which serial to launch on for a bookmark:
        // 1. wireless endpoint already connected  2. fresh wireless acquire
        // (only if pingable)  3. USB cable, matched by IP  4. USB cable,
        // matched by model - also heals a stale bookmark IP.
        string ResolveLaunchSerial(string name, string ip, StringBuilder log)
        {
            var usb = new List<string[]>();
            var wifi = new List<string[]>();
            ListDevices(usb, wifi);
            string endpoint = ip + ":" + Port;
            foreach (var w in wifi)
                if (w[0] == endpoint) return endpoint;
            if (Reachable(ip))
            {
                int code = AcquireSmart(ip, log);
                if (code == 0) return endpoint;
                log.AppendLine(ExplainAcquire(code, name).Split('\n')[0]);
            }
            else
                log.AppendLine("Wireless unreachable (" + ip + ") - phone not on a network this PC can ping.");
            foreach (var u in usb)
                if (u[2] == ip)
                {
                    log.AppendLine("Using the USB cable instead (serial " + u[0] + ").");
                    return u[0];
                }
            var bms = BmLoad();
            string model = null;
            foreach (var b in bms)
                if (string.Equals(b[0], name, StringComparison.OrdinalIgnoreCase)) model = b[2];
            if (model != null && model.Length > 0)
                foreach (var u in usb)
                    if (u[1] == model)
                    {
                        if (u[2].Length > 0 && u[2] != ip)
                        {
                            foreach (var b in bms)
                                if (string.Equals(b[0], name, StringComparison.OrdinalIgnoreCase)) b[1] = u[2];
                            BmSave(bms);
                            log.AppendLine("Bookmark IP was stale - updated to " + u[2] + ".");
                        }
                        log.AppendLine("Using the USB cable instead (serial " + u[0] + ").");
                        return u[0];
                    }
            log.AppendLine("No wireless route and no matching USB device attached.");
            return null;
        }

        // Double-click a bookmark: acquire the endpoint, then mirror it.
        void OnBmConnectMirror()
        {
            if (lvBookmarks.SelectedItems.Count == 0) return;
            string name = lvBookmarks.SelectedItems[0].SubItems[0].Text;
            string ip = lvBookmarks.SelectedItems[0].SubItems[1].Text;
            string mode = ModeArgs();
            RunBg("connect+mirror " + name, delegate
            {
                var log = new StringBuilder();
                string serial = ResolveLaunchSerial(name, ip, log);
                if (serial == null) return log.ToString();
                LaunchScrcpy(serial, name, "Mirror", mode);
                RecordLast(name, ip);
                log.AppendLine("Launched mirror for [" + name + "]" + (serial.Contains(":") ? "" : " over USB") + ".");
                return log.ToString();
            }, true);
        }

        // Remember the last mirrored target and surface the reconnect button.
        void RecordLast(string label, string ip)
        {
            lastLabel = label;
            lastIp = ip;
            WritePref();
            try
            {
                BeginInvoke(new Action(delegate ()
                {
                    btnLast.Text = "Reconnect " + label;
                    btnLast.Visible = true;
                }));
            }
            catch { }
        }

        // Repeat the last mirror: prefer a live serial for the label, else the
        // stored IP through the acquire+USB-fallback ladder.
        void ReconnectLast()
        {
            if (lastLabel == null) return;
            string label = lastLabel, ip = lastIp;
            string mode = ModeArgs();
            RunBg("reconnect " + label, delegate
            {
                var log = new StringBuilder();
                // live device already present with this label/serial?
                var usb = new List<string[]>();
                var wifi = new List<string[]>();
                ListDevices(usb, wifi);
                string serial = null;
                foreach (var u in usb) if (u[0] == label || u[2] == ip) serial = u[0];
                foreach (var w in wifi) if (w[0].Split(':')[0] == ip) serial = w[0];
                if (serial == null && !string.IsNullOrEmpty(ip))
                {
                    serial = ResolveLaunchSerial(label, ip, log);
                    if (serial == null) return log.ToString();
                }
                if (serial == null) { log.AppendLine("Last device [" + label + "] not found and no saved IP."); return log.ToString(); }
                LaunchScrcpy(serial, label, "Mirror", mode);
                log.AppendLine("Reconnected mirror for [" + label + "]" + (serial.Contains(":") ? "" : " over USB") + ".");
                return log.ToString();
            }, true);
        }

        // Open the in-place editor on the given column of the selected row.
        void BmBeginEdit(int col)
        {
            if (lvBookmarks.SelectedItems.Count == 0) return;
            var item = lvBookmarks.SelectedItems[0];
            bmEditItem = item;
            bmEditCol = col;
            Rectangle r = col == 0
                ? new Rectangle(item.Bounds.X, item.Bounds.Y, lvBookmarks.Columns[0].Width, item.Bounds.Height)
                : item.SubItems[col].Bounds;
            bmEditBox.Bounds = r;
            bmEditBox.Text = item.SubItems[col].Text;
            bmEditBox.Visible = true;
            bmEditBox.BringToFront();
            bmEditBox.Focus();
            bmEditBox.SelectAll();
        }

        void OnBmEditKey(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; BmEditCommit(); }
            else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; bmEditItem = null; bmEditBox.Visible = false; }
        }

        void BmEditCommit()
        {
            if (!bmEditBox.Visible || bmEditItem == null) { bmEditBox.Visible = false; return; }
            var item = bmEditItem;
            int col = bmEditCol;
            bmEditItem = null;               // guard against LostFocus re-entry
            bmEditBox.Visible = false;
            string newVal = bmEditBox.Text.Trim();
            string oldVal = item.SubItems[col].Text;
            if (newVal == oldVal) return;
            string keyName = item.SubItems[0].Text;
            var list = BmLoad();
            string[] entry = null;
            foreach (var b in list)
                if (string.Equals(b[0], keyName, StringComparison.OrdinalIgnoreCase)) entry = b;
            if (entry == null) { AppendOutput("FAILED-NOTFOUND " + keyName + "\r\n"); return; }
            if (col == 0)
            {
                if (!BmNameValid(newVal)) { AppendOutput("FAILED-NAME " + newVal + " (letters, digits, dash, spaces)\r\n"); return; }
                foreach (var b in list)
                    if (b != entry && string.Equals(b[0], newVal, StringComparison.OrdinalIgnoreCase))
                    { AppendOutput("FAILED-EXISTS " + newVal + "\r\n"); return; }
                entry[0] = newVal;
            }
            else if (col == 1)
            {
                string ip = newVal.Split(':')[0];
                System.Net.IPAddress parsed;
                if (!System.Net.IPAddress.TryParse(ip, out parsed) || !ip.Contains("."))
                { AppendOutput("FAILED-IP " + newVal + " (IPv4 expected)\r\n"); return; }
                entry[1] = ip;
            }
            else
            {
                entry[2] = newVal.Replace("|", "-");
            }
            BmSave(list);
            AppendOutput("EDITED " + keyName + ": " + (col == 0 ? "name" : col == 1 ? "ip" : "model") + " -> " + (col == 0 ? entry[0] : col == 1 ? entry[1] : entry[2]) + "\r\n");
            RefreshAll();
        }

        void OnBmRemove(object sender, EventArgs e)
        {
            if (lvBookmarks.SelectedItems.Count == 0)
            {
                MessageBox.Show("Select a bookmark.", "scrcpy GUI");
                return;
            }
            string name = lvBookmarks.SelectedItems[0].SubItems[0].Text;
            var list = BmLoad();
            list.RemoveAll(delegate (string[] x) { return string.Equals(x[0], name, StringComparison.OrdinalIgnoreCase); });
            BmSave(list);
            AppendOutput("REMOVED " + name + "\r\n");
            RefreshAll();
        }

        // ==================================================== Drag and drop
        void OnDeviceItemDrag(object sender, ItemDragEventArgs e)
        {
            var item = (ListViewItem)e.Item;
            // payload: TYPE|SERIAL|IP
            string payload = item.SubItems[0].Text + "|" + item.SubItems[1].Text + "|" + item.SubItems[3].Text + "|" + item.SubItems[2].Text;
            if (!tgSide.Checked) tgSide.Checked = true;
            lvDevices.DoDragDrop(new DataObject(DataFormats.Text, payload), DragDropEffects.Copy);
        }

        void OnBmDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.Text) || e.Data.GetDataPresent(typeof(string)))
                e.Effect = DragDropEffects.Copy;
            else
                e.Effect = DragDropEffects.None;
        }

        void OnBmDragDrop(object sender, DragEventArgs e)
        {
            string payload = e.Data.GetData(DataFormats.Text) as string;
            if (payload == null) payload = e.Data.GetData(typeof(string)) as string;
            if (payload == null) { AppendOutput("Drop rejected: no text payload.\r\n"); return; }
            string[] parts = payload.Split('|');
            if (parts.Length != 4) { AppendOutput("Drop rejected: bad payload '" + payload + "'.\r\n"); return; }
            BookmarkDevice(parts[0], parts[1], parts[2], parts[3]);
        }

        void OnBookmarkDevice(object sender, EventArgs e)
        {
            if (lvDevices.SelectedItems.Count == 0)
            {
                MessageBox.Show("Select a device first.", "scrcpy GUI");
                return;
            }
            var it = lvDevices.SelectedItems[0];
            BookmarkDevice(it.SubItems[0].Text, it.SubItems[1].Text, it.SubItems[3].Text, it.SubItems[2].Text);
        }

        // Save name|ip with a silent auto-generated name (serial-based),
        // no dialog - the drop lands instantly. Rename later via Edit.
        void BookmarkDevice(string type, string serial, string ip, string model)
        {
            if (string.IsNullOrEmpty(ip))
            {
                AppendOutput("No IP detected for " + serial + " - device WiFi off or not on a network. Cannot bookmark.\r\n");
                return;
            }
            var list = BmLoad();
            foreach (var b in list)
                if (b[1] == ip)
                {
                    AppendOutput("Already bookmarked as '" + b[0] + "' (" + ip + ").\r\n");
                    return;
                }
            string basis = type == "WIFI" ? ip : serial;
            string name = AutoName(basis, list);
            AppendOutput(BmAdd(name, ip, model) + "  (rename via Edit)\r\n");
            RefreshAll();
        }

        // Sanitize basis to the bookmark charset, ensure uniqueness.
        string AutoName(string basis, List<string[]> existing)
        {
            var sb = new StringBuilder();
            foreach (char c in basis) sb.Append(char.IsLetterOrDigit(c) ? c : '-');
            string n = sb.ToString().Trim('-');
            if (n.Length == 0) n = "device";
            string cand = n;
            int i = 2;
            while (true)
            {
                bool taken = false;
                foreach (var b in existing)
                    if (string.Equals(b[0], cand, StringComparison.OrdinalIgnoreCase)) { taken = true; break; }
                if (!taken) return cand;
                cand = n + "-" + i;
                i++;
            }
        }

        // ==================================================== Settings (ini)
        // pref.ini: [settings] [last] [geometry] - single preferences file.
        // First run migrates scrcpy-settings.ini / mirror-geometry.txt /
        // last-target.txt into it, then deletes them (clean cutover).
        void LoadPref()
        {
            string path = Path.Combine(baseDir, PrefFile);
            if (!File.Exists(path)) MigrateOldPrefs();
            if (File.Exists(path))
            {
                string sec = "";
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = raw.Trim();
                    if (line.Length == 0) continue;
                    if (line.StartsWith("["))
                    {
                        sec = line.Trim('[', ']').ToLowerInvariant();
                        continue;
                    }
                    int eq = line.IndexOf('=');
                    if (eq < 1) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    string kl = k.ToLowerInvariant();
                    if (sec == "settings")
                    {
                        if (kl == "use_console") prefUseConsole = v;
                        else if (kl == "dex_resolution") prefRes = v;
                        else if (kl == "dex_dpi") prefDpi = v;
                        else if (kl == "session_mode") prefMode = v;
                        else if (kl == "webui_autostart") prefAutostart = v;
                        else if (kl == "audio") prefAudio = v;
                    }
                    else if (sec == "last")
                    {
                        if (kl == "label") lastLabel = v.Length > 0 ? v : null;
                        else if (kl == "ip") lastIp = v;
                    }
                    else if (sec == "geometry")
                    {
                        mirrorGeom[k] = v;   // key keeps its case (serial/name)
                    }
                }
            }
            chkConsole.Checked = prefUseConsole == "1";
            chkAutostart.Checked = prefAutostart == "1";
            cmbResolution.Text = prefRes + "/" + prefDpi;
            cmbMode.SelectedItem = prefMode;
            if (cmbMode.SelectedIndex < 0) cmbMode.SelectedIndex = 0;
            useConsoleCached = chkConsole.Checked;
            chkConsole.CheckedChanged += delegate { useConsoleCached = chkConsole.Checked; };
            chkAudio.Checked = prefAudio != "0";
            audioOnCached = chkAudio.Checked;
            chkAudio.CheckedChanged += delegate { audioOnCached = chkAudio.Checked; };
            if (lastLabel != null)
            {
                btnLast.Text = "Reconnect " + lastLabel;
                btnLast.Visible = true;
            }
        }

        void MigrateOldPrefs()
        {
            bool any = false;
            string p1 = Path.Combine(baseDir, "scrcpy-settings.ini");
            if (File.Exists(p1))
            {
                foreach (string raw in File.ReadAllLines(p1))
                {
                    string line = raw.Trim();
                    if (line.StartsWith("[") || line.Length == 0) continue;
                    int eq = line.IndexOf('=');
                    if (eq < 1) continue;
                    string k = line.Substring(0, eq).Trim().ToLowerInvariant();
                    string v = line.Substring(eq + 1).Trim();
                    if (k == "use_console") prefUseConsole = v;
                    else if (k == "dex_resolution") prefRes = v;
                    else if (k == "dex_dpi") prefDpi = v;
                    else if (k == "session_mode") prefMode = v;
                    else if (k == "webui_autostart") prefAutostart = v;
                }
                any = true;
            }
            string p2 = Path.Combine(baseDir, "mirror-geometry.txt");
            if (File.Exists(p2))
            {
                foreach (string raw in File.ReadAllLines(p2))
                {
                    int bar = raw.IndexOf('|');
                    if (bar > 0) mirrorGeom[raw.Substring(0, bar)] = raw.Substring(bar + 1).Trim();
                }
                any = true;
            }
            string p3 = Path.Combine(baseDir, "last-target.txt");
            if (File.Exists(p3))
            {
                string line = File.ReadAllText(p3).Trim();
                int bar = line.IndexOf('|');
                if (bar > 0)
                {
                    lastLabel = line.Substring(0, bar);
                    lastIp = line.Substring(bar + 1).Trim();
                }
                any = true;
            }
            if (!any) return;
            WritePref();
            try { File.Delete(p1); } catch { }
            try { File.Delete(p2); } catch { }
            try { File.Delete(p3); } catch { }
        }

        // Writes the whole pref.ini from cached values. Safe from any thread.
        void WritePref()
        {
            lock (prefLock)
            {
                var sb = new StringBuilder();
                sb.AppendLine("[settings]");
                sb.AppendLine("use_console=" + prefUseConsole);
                sb.AppendLine("dex_resolution=" + prefRes);
                sb.AppendLine("dex_dpi=" + prefDpi);
                sb.AppendLine("session_mode=" + prefMode);
                sb.AppendLine("webui_autostart=" + prefAutostart);
                sb.AppendLine("audio=" + prefAudio);
                sb.AppendLine("[last]");
                sb.AppendLine("label=" + (lastLabel ?? ""));
                sb.AppendLine("ip=" + (lastIp ?? ""));
                sb.AppendLine("[geometry]");
                foreach (var kv in mirrorGeom) sb.AppendLine(kv.Key + "=" + kv.Value);
                try { File.WriteAllText(Path.Combine(baseDir, PrefFile), sb.ToString()); } catch { }
            }
        }

        void OnSaveSettings(object sender, EventArgs e)
        {
            string resDpi = cmbResolution.Text.Trim();
            string[] rd = resDpi.Split('/');
            if (rd.Length != 2 || rd[0].IndexOf('x') < 1)
            {
                MessageBox.Show("Resolution must be WxH/dpi, e.g. 1920x1080/160.", "scrcpy GUI");
                return;
            }
            prefUseConsole = chkConsole.Checked ? "1" : "0";
            prefRes = rd[0].Trim();
            prefDpi = rd[1].Trim();
            prefMode = (string)cmbMode.SelectedItem;
            prefAutostart = chkAutostart.Checked ? "1" : "0";
            prefAudio = chkAudio.Checked ? "1" : "0";
            WritePref();
            AppendOutput("Settings saved to pref.ini.\r\n");
        }

        // ==================================================== Input dialog
        string Prompt(string label) { return Prompt(label, ""); }

        string Prompt(string label, string initial)
        {
            using (var f = new Form())
            {
                f.Text = "scrcpy GUI";
                f.Width = 400;
                f.Height = 160;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterParent;
                f.MinimizeBox = false;
                f.MaximizeBox = false;
                var lbl = new Label { Text = label, Left = 10, Top = 10, Width = 370, Height = 40 };
                var txt = new TextBox { Left = 10, Top = 55, Width = 370, Text = initial };
                var ok = new Button { Text = "OK", Left = 215, Top = 85, DialogResult = DialogResult.OK };
                var cancel = new Button { Text = "Cancel", Left = 300, Top = 85, DialogResult = DialogResult.Cancel };
                f.Controls.Add(lbl); f.Controls.Add(txt); f.Controls.Add(ok); f.Controls.Add(cancel);
                f.AcceptButton = ok;
                f.CancelButton = cancel;
                return f.ShowDialog(this) == DialogResult.OK ? txt.Text.Trim() : null;
            }
        }
    }
}
