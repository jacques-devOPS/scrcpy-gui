// ============================================================
//  scrcpy GUI - user interface wrapper for scrcpy
//    Version: AppVersion.GuiVersion below - the only place to change it.
//    Idea and implementation by Jacques Sabah
//    GUI suggestion by Sam Trindade
//    AI generated code. Free and open source - MIT licence.
//  Target: .NET Framework 4.5+
//  Compile: build-gui.bat (uses %WINDIR% csc.exe, no SDK needed)
//    One source, two builds:
//    scrcpy-gui.exe          data and scrcpy beside the executable
//    scrcpy-gui-profile.exe  data and scrcpy in %APPDATA%\scrcpyGUI,
//                            so the executable runs from anywhere
//                            (compiled with /define:PROFILE_BUILD)
//
//  How it works: docs/architecture.md
// ============================================================
using System;
using System.Reflection;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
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
[assembly: AssemblyCopyright("Copyright (c) 2026 Jacques Sabah. MIT licence.")]
[assembly: AssemblyVersion(ScrcpyGui.AppVersion.GuiVersion + ".0")]
[assembly: AssemblyFileVersion(ScrcpyGui.AppVersion.GuiVersion + ".0")]

namespace ScrcpyGui
{
    // Single version source. Feeds the assembly attributes above, the window
    // title, the console banner, and build-msi.bat (which reads this line).
    static class AppVersion
    {
        public const string GuiVersion = "1.1.62";
    }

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
        // Versioning: last digit increments on every delivery - see AppVersion.
        const string PrefFile = "pref.ini";
        readonly object prefLock = new object();
        // cached pref values - safe to read from background threads
        string prefUseConsole = "0", prefRes = "1920x1080", prefDpi = "160", prefMode = "default", prefAudio = "0", prefUpdateCheck = "", prefAspectLock = "1", prefRenderFit = "letterbox", prefForwardClicks = "0", prefDexFlex = "0", prefDexHideIme = "0", prefHwDec = "1";
        volatile bool audioOnCached = false;   // audio stays on the phone unless enabled
        // Window sizing, both read at launch from background threads.
        volatile bool aspectLockCached = true;
        volatile bool forwardClicksCached = false;   // right/middle click go to the device
        volatile bool hwDecCached = true;            // scrcpy 5.0+ GPU decoding (its default)
        volatile string renderFitCached = "letterbox";
        const string BmFile = "bookmarks.txt";
        const string FallbackVer = "v3.3.4";
        const int Port = 5555;
        const string NtArg = "--screen-off-timeout=2147483";
        // Passport layout: the window IS the bookmark list. Devices and
        // sessions live in a panel that slides out to the right on demand.
        // Default window = minimum window, as compact as the bookmark button
        // row allows: at least 400 x 420, wider only if the measured buttons
        // need it. The toolbar toggles are pinned from mainWidth, so it tracks
        // the default width or they would move when the Devices panel opens.
        int mainWidth = 380;
        const int DefaultHeight = 420;
        // Bookmark-row buttons share one width, taken from WinForms' own
        // measure of the widest label, so no label can wrap or clip.
        int bmBtnWidth = 64;
        // Space between the window's outer width and the button row inside it
        // (frame, tab, group box), measured from the running window.
        const int RowChrome = 48;
        const int PanelWidth = 700;

        const int ConsoleHeight = 170;
        const int SessionsHeight = 165;

        ListView lvDevices, lvBookmarks, lvSessions;
        TextBox txtOutput;
        Button btnRefresh, btnMirror, btnVd, btnKillSel, btnKillDev, btnKillAll, btnBookmarkDev, btnSaveGeom;
        Button btnConnectAll, btnBmDex, btnBmAdd;
        System.Windows.Forms.Timer saveFlashTimer;
        string pendingStatus;   // UI thread only
        // Concurrency guards, UI thread only. One launch-type operation at a
        // time; kills may run alongside it. Refreshes never overlap: a refresh
        // asked for while one runs is merged into one more pass afterwards.
        bool opBusy;
        string opWhat;
        int bgOps;
        bool refreshing, refreshAgain;
        // bookmarks.txt is read and written from the UI and worker threads.
        readonly object bmLock = new object();
        TextBox bmEditBox;
        ListViewItem bmEditItem;
        int bmEditCol;
        CheckBox chkConsole, chkAudio, chkLockAspect, chkForwardClicks, chkDexFlex, chkDexHideIme, chkHwDec;
        RadioButton rbFitLetterbox, rbFitStretched, rbFitUnscaled;
        Button tgConsole;
        bool consoleOpen;
        GroupBox gbOutRef;
        TableLayoutPanel leftPanelRef;
        ComboBox cmbResolution, cmbDpi, cmbMode;
        Button btnSaveSettings, btnCheckUpdate;
        CheckBox tgSide;
        Panel sidePanel;
        GroupBox gbBm, gbSet;
        TabControl sideTabs;
        Label lblStatus, lblAdb;
        Button btnLast;
        string lastLabel, lastIp;
        System.Windows.Forms.Timer statusTimer;
        string baseDir, adbPath, scrcpyPath;
        volatile bool depsReady;
        // Installed scrcpy, stored by DepsNeeded (start-up, after an update) and
        // after a first-run download; null when unreadable. DexArgs needs it (#39).
        volatile Version scrcpyVersion;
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
        // Per-device mirror crop, same key as the geometry (W:H:X:Y, device pixels).
        Dictionary<string, string> mirrorCrop = new Dictionary<string, string>();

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
#if PROFILE_BUILD
            // Profile build: binaries, bookmarks and preferences live in the
            // roaming application data folder, so the executable itself can
            // run from anywhere.
            baseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "scrcpyGUI");
            try { Directory.CreateDirectory(baseDir); } catch { }   // reported by OnFormLoad when the folder is missing
#else
            baseDir = AppDomain.CurrentDomain.BaseDirectory;
#endif
            ResolveToolPaths();
            Text = "scrcpy Manager GUI v" + AppVersion.GuiVersion;
            Height = DefaultHeight;   // console starts collapsed
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }   // the window keeps the default icon
            BuildUi();
            // The button widths are known only once the buttons exist: size
            // the window to the narrowest width that keeps all five on one row.
            int w = Math.Max(400, 5 * (bmBtnWidth + 4) + RowChrome);
            mainWidth = w - 20;
            MinimumSize = new Size(w, DefaultHeight);
            Width = w;
            PositionToolbarToggles();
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
            // Fixed box with ellipsis: a long device name must not slide under
            // the toggles, which sit at a fixed x.
            btnLast = new Button
            {
                Text = "Reconnect last", AutoSize = false, AutoEllipsis = true,
                Location = new Point(150, 4), Height = 24,
                Visible = false
            };
            btnLast.Click += delegate { ReconnectLast(); };
            // Anchored left with an explicit Left so they stay put when the
            // side panel opens (the window widens; these must not travel).
            tgSide = new CheckBox
            {
                Text = "Devices >>", Appearance = Appearance.Button,
                AutoSize = false, Width = 84, Height = 24, Top = 3,
                TextAlign = ContentAlignment.MiddleCenter
            };
            // The console toggle lives at the bottom of the main body, next to
            // the bookmark buttons, pointing down at what it opens.
            tgConsole = new Button
            {
                Text = "Console v", AutoSize = false, Size = new Size(bmBtnWidth, 23),
                Margin = new Padding(2), TabStop = false,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            tgConsole.Click += delegate
            {
                consoleOpen = !consoleOpen;
                UpdateConsoleVisibility();
            };
            toolbar.Controls.Add(lblAdb);
            toolbar.Controls.Add(btnLast);
            toolbar.Controls.Add(tgSide);

            lblStatus = new Label { Dock = DockStyle.Bottom, Height = 18, Text = "Ready" };

            // Slide-out panel: Devices over Active sessions. Sessions is a
            // fixed height, Devices absorbs the slack.
            var devPanel = new TableLayoutPanel();
            devPanel.Dock = DockStyle.Fill;
            devPanel.ColumnCount = 1;
            devPanel.RowCount = 2;
            devPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            devPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, SessionsHeight));

            var gbDev = MakeGroup("Devices  (drag a row left onto Bookmarks to save it)");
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
            devPanel.Controls.Add(gbDev, 0, 0);

            var gbSess = MakeGroup("Active sessions  (running scrcpy windows)");
            lvSessions = MakeList(new string[] { "Device", "Role" }, new int[] { 220, 90 });
            var sessButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 34 };
            btnKillSel = MakeBtn("Kill selected", sessButtons);
            btnKillDev = MakeBtn("Kill device", sessButtons);
            btnKillAll = MakeBtn("Kill all", sessButtons);
            gbSess.Controls.Add(lvSessions);
            gbSess.Controls.Add(sessButtons);
            devPanel.Controls.Add(gbSess, 0, 1);

            var gbOut = MakeGroup("Console");
            gbOut.Visible = false;          // console starts collapsed
            gbOutRef = gbOut;
            txtOutput = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                Dock = DockStyle.Fill, Font = new Font(FontFamily.GenericMonospace, 8.5f)
            };
            gbOut.Controls.Add(txtOutput);
            var conStrip = new Panel { Dock = DockStyle.Bottom, Height = 30 };
            var btnClearCon = new Button { Text = "Clear", AutoSize = true, Dock = DockStyle.Left };
            btnClearCon.Click += delegate { txtOutput.Clear(); };
            conStrip.Controls.Add(btnClearCon);
            gbOut.Controls.Add(conStrip);


            gbBm = MakeGroup("Bookmarks  (double-click to connect and mirror)");
            gbBm.Dock = DockStyle.Fill;
            lvBookmarks = MakeList(new string[] { "Name", "IP", "Serial", "Link" }, new int[] { 120, 80, 120, 55 });
            lvBookmarks.ClientSizeChanged += delegate { FitBookmarkColumns(); };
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
            // One bar: the four bookmark buttons flow from the left, the
            // console toggle sits hard right on the same line.
            var bmBar = new Panel { Dock = DockStyle.Bottom, Height = 34 };
            var bmButtons = new FlowLayoutPanel { Dock = DockStyle.Fill };
            btnConnectAll = MakeBtn("Mirror all", bmButtons);
            btnBmDex = MakeBtn("DeX", bmButtons);
            btnSaveGeom = MakeBtn("Save layout", bmButtons);
            btnBmAdd = MakeBtn("Add", bmButtons);
            var rowButtons = new Button[] { btnConnectAll, btnBmDex, btnSaveGeom, btnBmAdd };
            // One width for all five: the widest label as WinForms itself
            // measures it. The console toggle flips between two labels, so both count.
            int bw = 0;
            foreach (var rb in rowButtons) bw = Math.Max(bw, rb.GetPreferredSize(Size.Empty).Width);
            foreach (string t in new string[] { "Console v", "Console ^" })
            {
                tgConsole.Text = t;
                bw = Math.Max(bw, tgConsole.GetPreferredSize(Size.Empty).Width);
            }
            tgConsole.Text = "Console v";
            bmBtnWidth = bw;
            foreach (var rb in rowButtons)
            {
                rb.AutoSize = false;
                rb.Size = new Size(bmBtnWidth, 23);
                rb.Margin = new Padding(2);
            }
            tgConsole.Size = new Size(bmBtnWidth, 23);
            bmButtons.Padding = new Padding(0, 0, bmBtnWidth + 4, 0);
            bmBar.Controls.Add(bmButtons);
            bmBar.Controls.Add(tgConsole);
            tgConsole.BringToFront();
            var bmLegend = new Label
            {
                Text = "Legend: USB=blue, WiFi=green, USB+WiFi=cyan, bold=active session",
                Dock = DockStyle.Bottom,
                Height = 18,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(4, 0, 0, 0),
                ForeColor = Color.DimGray
            };
            // Same size rules as the flow buttons; only the position differs.
            bmBar.Layout += delegate
            {
                tgConsole.Top = 2;
                tgConsole.Left = bmBar.ClientSize.Width - tgConsole.Width - 2;
            };
            gbBm.Controls.Add(lvBookmarks);
            gbBm.Controls.Add(bmLegend);
            gbBm.Controls.Add(bmBar);

            gbSet = MakeGroup("Settings (pref.ini)");
            gbSet.Dock = DockStyle.Top;
            gbSet.Height = 322;
            var setPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 10 };
            setPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
            setPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));
            // Fixed row heights; the last row takes any slack, with its buttons
            // anchored to the top so they stay level with each other. 27 px keeps
            // the button row inside the tab at the window's minimum height.
            for (int r = 0; r < 9; r++) setPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));
            setPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            chkConsole = new CheckBox { Text = "Show scrcpy console", Dock = DockStyle.Fill };
            // Both writable: pick a preset or type anything (WxH / integer dpi).
            cmbResolution = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown };
            cmbResolution.Items.AddRange(new object[] {
                "1280x720", "1600x900", "1920x1080", "1920x1200",
                "2560x1440", "2560x1600", "3440x1440", "3840x2160" });
            cmbDpi = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown };
            cmbDpi.Items.AddRange(new object[] { "120", "160", "200", "240", "280", "320", "400", "480" });
            cmbMode = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
            cmbMode.Items.AddRange(new object[] { "default", "no-timeout", "screen-off" });
            btnSaveSettings = new Button { Text = "Save settings", AutoSize = true };
            chkAudio = new CheckBox { Text = "Route audio to PC", Dock = DockStyle.Fill };
            setPanel.Controls.Add(chkConsole, 0, 0);
            setPanel.Controls.Add(chkAudio, 1, 0);
            setPanel.Controls.Add(new Label { Text = "DeX resolution:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 1);
            setPanel.Controls.Add(cmbResolution, 1, 1);
            setPanel.Controls.Add(new Label { Text = "DeX dpi:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 2);
            setPanel.Controls.Add(cmbDpi, 1, 2);
            setPanel.Controls.Add(new Label { Text = "Session mode:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 3);
            setPanel.Controls.Add(cmbMode, 1, 3);
            // Window sizing (scrcpy 4.0+). The defaults pass no flags at all,
            // so an older scrcpy that would reject them is unaffected.
            chkLockAspect = new CheckBox { Text = "Lock aspect ratio", Dock = DockStyle.Fill, Checked = true };
            setPanel.Controls.Add(chkLockAspect, 0, 4);
            // Off: right-click = BACK, middle = HOME (scrcpy default).
            // On: all clicks reach the device; Shift+click keeps the shortcuts.
            chkForwardClicks = new CheckBox { Text = "Forward all mouse clicks", Dock = DockStyle.Fill };
            setPanel.Controls.Add(chkForwardClicks, 1, 4);
            var fitRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) };
            fitRow.Controls.Add(new Label { Text = "Window fit:", AutoSize = true, Margin = new Padding(3, 7, 10, 0) });
            rbFitLetterbox = new RadioButton { Text = "Letterbox", AutoSize = true, Checked = true };
            rbFitStretched = new RadioButton { Text = "Stretched", AutoSize = true };
            rbFitUnscaled = new RadioButton { Text = "Unscaled", AutoSize = true };
            fitRow.Controls.Add(rbFitLetterbox);
            fitRow.Controls.Add(rbFitStretched);
            fitRow.Controls.Add(rbFitUnscaled);
            setPanel.Controls.Add(fitRow, 0, 5);
            setPanel.SetColumnSpan(fitRow, 2);
            // Flex DeX (scrcpy 4.0+): the virtual display resizes with its
            // window. Off passes nothing, so older scrcpy is unaffected.
            chkDexFlex = new CheckBox { Text = "Flex DeX display (resizes with window)", Dock = DockStyle.Fill };
            setPanel.Controls.Add(chkDexFlex, 0, 6);
            setPanel.SetColumnSpan(chkDexFlex, 2);
            // On: --display-ime-policy=hide, no on-screen keyboard in DeX windows
            // (scrcpy accepts it on a new display only). Off passes nothing.
            chkDexHideIme = new CheckBox { Text = "Hide on-screen keyboard in DeX", Dock = DockStyle.Fill };
            setPanel.Controls.Add(chkDexHideIme, 0, 7);
            setPanel.SetColumnSpan(chkDexHideIme, 2);
            // Hardware decoding (scrcpy 5.0+). On passes nothing (scrcpy's own
            // --hwdec=auto); off forces software decoding, --hwdec=disabled.
            chkHwDec = new CheckBox { Text = "Hardware decoding (GPU)", Dock = DockStyle.Fill, Checked = true };
            setPanel.Controls.Add(chkHwDec, 0, 8);
            setPanel.SetColumnSpan(chkHwDec, 2);
            btnCheckUpdate = new Button { Text = "Check for scrcpy updates", AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            btnSaveSettings.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            setPanel.Controls.Add(btnCheckUpdate, 1, 9);
            setPanel.Controls.Add(btnSaveSettings, 0, 9);
            gbSet.Controls.Add(setPanel);

            // Tabs instead of stacking: bookmarks get the full column height,
            // settings stay one click away rather than eating 220px permanently.
            sideTabs = new TabControl { Dock = DockStyle.Fill };
            var tabBm = new TabPage("Bookmarks");
            var tabSet = new TabPage("Settings");
            tabBm.Controls.Add(gbBm);
            tabSet.Controls.Add(gbSet);
            sideTabs.TabPages.Add(tabBm);
            sideTabs.TabPages.Add(tabSet);
            // Drag-to-bookmark must survive the tab split: accept drops on the
            // page and on the control itself, and switch to Bookmarks on entry.
            tabBm.AllowDrop = true;
            tabBm.DragEnter += OnBmDragEnter;
            tabBm.DragOver += OnBmDragEnter;
            tabBm.DragDrop += OnBmDragDrop;
            sideTabs.AllowDrop = true;
            sideTabs.DragEnter += delegate (object sn, DragEventArgs ev)
            {
                if (sideTabs.SelectedIndex != 0) sideTabs.SelectedIndex = 0;
                OnBmDragEnter(sn, ev);
            };
            sideTabs.DragOver += OnBmDragEnter;
            sideTabs.DragDrop += OnBmDragDrop;
            // Main body: the tabs fill it, the console is a collapsible row
            // underneath. Only the console row ever changes size.
            var mainPanel = new TableLayoutPanel();
            mainPanel.Dock = DockStyle.Fill;
            mainPanel.ColumnCount = 1;
            mainPanel.RowCount = 2;
            mainPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            mainPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
            mainPanel.Controls.Add(sideTabs, 0, 0);
            mainPanel.Controls.Add(gbOut, 0, 1);
            leftPanelRef = mainPanel;

            sidePanel = new Panel { Dock = DockStyle.Right, Width = PanelWidth, Visible = false };
            sidePanel.Controls.Add(devPanel);

            Controls.Add(mainPanel);
            Controls.Add(sidePanel);
            Controls.Add(toolbar);
            Controls.Add(lblStatus);

            PositionToolbarToggles();
            Resize += delegate { PositionToolbarToggles(); };
            ActiveControl = lvBookmarks;   // no focus outline on the toggle

            tgSide.CheckedChanged += delegate { UpdateSidePanel(); };
            btnRefresh.Click += delegate { RefreshAll(); };
            btnMirror.Click += delegate { LaunchSelected("Mirror"); };
            btnVd.Click += delegate { LaunchSelected("VD"); };
            btnBookmarkDev.Click += OnBookmarkDevice;
            btnSaveGeom.Click += delegate { SaveAllGeometry(); };
            btnKillSel.Click += OnKillSelectedSession;
            btnKillDev.Click += OnKillDevice;
            btnKillAll.Click += delegate
            {
                if (ScrcpyProcs().Length > 1 &&
                    MessageBox.Show("Close every scrcpy window on all devices?", "Kill all",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                RunBg("kill all", delegate { KillAll(); return "KILLED all"; }, true);
            };
            btnConnectAll.Click += OnConnectAll;
            btnBmAdd.Click += OnBmAdd;
            btnBmDex.Click += delegate { LaunchSelected("VD", true); };
            btnSaveSettings.Click += OnSaveSettings;
            btnCheckUpdate.Click += delegate { CheckForUpdate(true); };

            statusTimer = new System.Windows.Forms.Timer();
            statusTimer.Interval = 5000;
            statusTimer.Tick += delegate { UpdateAdbStatus(); };
        }

        void UpdateSidePanel()
        {
            if (tgSide.Checked && !sidePanel.Visible)
            {
                sidePanel.Visible = true;
                Width = Width + PanelWidth;
                tgSide.Text = "<< Devices";
            }
            else if (!tgSide.Checked && sidePanel.Visible)
            {
                sidePanel.Visible = false;
                Width = Width - PanelWidth;
                tgSide.Text = "Devices >>";
            }
            PositionToolbarToggles();
        }

        // Fixed position: derived from mainWidth, never from the
        // live window size. Opening the device panel, expanding the console or
        // widening the window all leave these two buttons exactly where they
        // were. Only a window narrower than mainWidth shifts them, to keep
        // them on screen.
        void PositionToolbarToggles()
        {
            if (tgSide == null) return;
            int rightEdge = mainWidth - 8;
            if (ClientSize.Width < mainWidth) rightEdge = ClientSize.Width - 8;
            tgSide.Left = rightEdge - tgSide.Width;
            if (btnLast != null)
            {
                // Fit the label, never past the Devices toggle. AutoSize is not
                // an option here: a long device name would slide underneath it.
                int room = tgSide.Left - btnLast.Left - 8;
                int want = TextRenderer.MeasureText(btnLast.Text, btnLast.Font).Width + 24;
                int w = want < room ? want : room;
                btnLast.Width = w > 80 ? w : 80;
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

        string SelectedRenderFit()
        {
            if (rbFitStretched.Checked) return "stretched";
            if (rbFitUnscaled.Checked) return "unscaled";
            return "letterbox";
        }

        Button MakeBtn(string text, Control parent)
        {
            var b = new Button { Text = text, AutoSize = true };
            parent.Controls.Add(b);
            return b;
        }


        // Mirrors UpdateSidePanel: the window itself grows/shrinks, the
        // remaining panels keep their proportions instead of stretching.
        void UpdateConsoleVisibility()
        {
            bool show = consoleOpen;
            if (show && !gbOutRef.Visible)
            {
                leftPanelRef.SuspendLayout();
                gbOutRef.Visible = true;
                tgConsole.Text = "Console ^";
                leftPanelRef.RowStyles[1].Height = ConsoleHeight;
                Height = Height + ConsoleHeight;
                leftPanelRef.ResumeLayout();
            }
            else if (!show && gbOutRef.Visible)
            {
                leftPanelRef.SuspendLayout();
                gbOutRef.Visible = false;
                tgConsole.Text = "Console v";
                leftPanelRef.RowStyles[1].Height = 0;
                Height = Height - ConsoleHeight;
                leftPanelRef.ResumeLayout();
            }
        }


        // ==================================================== Platform / tool paths
        bool IsWindows()
        {
            PlatformID p = Environment.OSVersion.Platform;
            return p == PlatformID.Win32NT || p == PlatformID.Win32Windows || p == PlatformID.Win32S || p == PlatformID.WinCE;
        }

        string FindOnPath(string name)
        {
            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dirRaw in path.Split(new char[] { Path.PathSeparator }))
            {
                string dir = dirRaw.Trim();
                if (dir.Length == 0) continue;
                try
                {
                    string f = Path.Combine(dir, name);
                    if (File.Exists(f)) return f;
                }
                catch { }   // a malformed PATH entry is skipped
            }
            return null;
        }

        string ResolveTool(string unixName, string winName)
        {
            bool win = IsWindows();
            string primary = Path.Combine(baseDir, win ? winName : unixName);
            if (File.Exists(primary)) return primary;
            string alternate = Path.Combine(baseDir, win ? unixName : winName);
            if (File.Exists(alternate)) return alternate;
            string found = FindOnPath(win ? winName : unixName);
            if (found != null) return found;
            if (!win)
            {
                found = FindOnPath(winName);
                if (found != null) return found;
            }
            return primary;
        }

        void ResolveToolPaths()
        {
            adbPath = ResolveTool("adb", "adb.exe");
            scrcpyPath = ResolveTool("scrcpy", "scrcpy.exe");
        }

        string ToolNamesText()
        {
            return IsWindows() ? "scrcpy.exe and adb.exe" : "scrcpy and adb";
        }

        bool CanAutoDownloadDeps()
        {
            return IsWindows();
        }

        string ManualInstallText()
        {
            if (IsWindows())
            {
#if PROFILE_BUILD
                string step3 = "3. Copy the contents of the extracted folder into\r\n    " + baseDir + "\r\n";
#else
                string step3 = "3. Put scrcpy-gui.exe inside that folder, beside scrcpy.exe and adb.exe\r\n";
#endif
                return "To run scrcpy GUI with your own copy:\r\n\r\n" +
                    "1. Download scrcpy from github.com/Genymobile/scrcpy/releases\r\n" +
                    "2. Extract the archive\r\n" +
                    step3 +
                    "4. Start scrcpy-gui.exe again";
            }
            return "Linux auto-download is not used. Install native tools with your package manager, then restart.\r\n\r\n" +
                "Debian/Ubuntu example:\r\n" +
                "sudo apt install scrcpy adb\r\n\r\n" +
                "The GUI also accepts scrcpy and adb placed beside scrcpy-gui.exe.";
        }

        // ==================================================== Startup
        void OnFormLoad(object sender, EventArgs e)
        {
            AppendOutput("scrcpy GUI v" + AppVersion.GuiVersion + " - by JS (free & open source)\r\n");
            AppendOutput("Data folder: " + baseDir + "\r\n");
            if (!Directory.Exists(baseDir)) AppendOutput("Data folder could not be created: " + baseDir + "\r\n");
            bool firstRun = !File.Exists(Path.Combine(baseDir, PrefFile));
            LoadPref();
            if (firstRun)
                AppendOutput("First run: check the Settings tab. Defaults are active until saved.\r\n");
            PaintBookmarks(BmLoad());   // instant: no adb, no network
            SetBusy(true, "checking scrcpy/adb");
            var t = new Thread(delegate ()
            {
                bool need = DepsNeeded();
                ProgressForm pf = null;
                if (need)
                {
                    if (!CanAutoDownloadDeps())
                    {
                        BeginInvoke(new Action(delegate ()
                        {
                            SetBusy(false, "");
                            MessageBox.Show(ToolNamesText() + " were not found.\r\n\r\n" + ManualInstallText() +
                                "\r\n\r\nThe application will now close.",
                                "scrcpy GUI", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            Close();
                        }));
                        return;
                    }
                    // Never fetch binaries onto someone's PC silently - ask first.
                    bool consent = false;
                    var asked = new ManualResetEvent(false);
                    BeginInvoke(new Action(delegate ()
                    {
                        consent = MessageBox.Show(
                            "scrcpy was not found.\r\n\r\nWould you like to download it now?\r\n\r\n" +
                            "scrcpy and adb will be fetched from the official releases page\r\n" +
                            "(github.com/Genymobile/scrcpy) into:\r\n" + baseDir,
                            "scrcpy GUI", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
                        asked.Set();
                    }));
                    asked.WaitOne();
                    if (!consent)
                    {
                        BeginInvoke(new Action(delegate ()
                        {
                            SetBusy(false, "");
                            MessageBox.Show(
                                "No download was performed.\r\n\r\n" + ManualInstallText() +
                                "\r\n\r\nThe application will now close.",
                                "scrcpy GUI", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            Close();
                        }));
                        return;
                    }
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
                string msg = "";
                bool ok = !need || DownloadDeps(delegate (string m, int pct)
                        {
                            BeginInvoke(new Action(delegate () { if (pf != null) pf.Report(m, pct); }));
                        }, out msg);
                // DepsNeeded read the version unless scrcpy was just downloaded;
                // set before depsReady so no DeX launch sees it missing.
                if (need && ok) scrcpyVersion = LocalScrcpyVersion();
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
                    if (need)
                    {
                        // Just installed the latest release: nothing to check this month.
                        prefUpdateCheck = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                        WritePref();
                    }
                    else if (UpdateCheckDue())
                        CheckForUpdate(false);
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        // ==================================================== Dependency bootstrap
        bool DepsNeeded()
        {
            ResolveToolPaths();
            if (!File.Exists(scrcpyPath) || !File.Exists(adbPath)) { scrcpyVersion = null; return true; }
            string v = RunTool(scrcpyPath, "--version", 8000);
            scrcpyVersion = ScrcpyVersionFrom(v);
            return v == null || v.Trim().Length == 0;
        }

        bool DownloadDeps(Action<string, int> progress, out string log)
        {
            return DownloadDeps(progress, out log, null);
        }

        // knownTag is set by the updater, which has already confirmed the
        // release: re-fetching could fail and fall back to an older version,
        // turning an update into a downgrade.
        bool DownloadDeps(Action<string, int> progress, out string log, string knownTag)
        {
            if (!CanAutoDownloadDeps())
            {
                log = ManualInstallText().Replace("\n", "\r\n");
                return false;
            }
            var sb = new StringBuilder();
            sb.AppendLine(knownTag != null
                ? "Updating scrcpy to " + knownTag + "..."
                : "scrcpy/adb missing or not working. Downloading latest release...");
            string ver = knownTag;
            if (ver == null)
            {
                progress("Checking latest scrcpy version...", -1);
                ver = FetchLatestTag();
                if (ver == null) { ver = FallbackVer; sb.AppendLine("GitHub API unavailable - using fallback " + FallbackVer + "."); }
            }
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
                // A scrcpy that keeps running makes the copy below fail, logged as "Extract failed".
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
            ResolveToolPaths();
            bool okNow = File.Exists(scrcpyPath) && File.Exists(adbPath);
            sb.AppendLine(okNow ? "Install complete: " + ver : "Install failed - " + ToolNamesText() + " still missing.");
            progress(okNow ? "Install complete." : "Install failed.", 100);
            log = sb.ToString().Replace("\n", "\r\n");
            return okNow;
        }

        // ==================================================== scrcpy updates
        const int UpdateCheckDays = 30;

        bool UpdateCheckDue()
        {
            DateTime last;
            if (!DateTime.TryParseExact(prefUpdateCheck, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                        DateTimeStyles.None, out last)) return true;
            return (DateTime.Today - last).TotalDays >= UpdateCheckDays;
        }

        // "v4.1" or "4.1" -> 4.1; null when unreadable.
        Version ParseVer(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            s = s.Trim().TrimStart('v', 'V');
            if (s.IndexOf('.') < 0) s += ".0";
            Version r;
            return Version.TryParse(s, out r) ? r : null;
        }

        // First line of `scrcpy --version` is "scrcpy 4.1 <https://...>".
        Version LocalScrcpyVersion()
        {
            return ScrcpyVersionFrom(RunTool(scrcpyPath, "--version", 8000));
        }

        Version ScrcpyVersionFrom(string versionOutput)
        {
            if (versionOutput == null) return null;
            string[] parts = versionOutput.Trim().Split(new char[] { '\n' })[0].Trim().Split(new char[] { ' ' });
            return parts.Length >= 2 ? ParseVer(parts[1]) : null;
        }

        // manual: pressed in Settings, always reports an outcome.
        // automatic: monthly, silent unless there is something to offer.
        void CheckForUpdate(bool manual)
        {
            if (!CanAutoDownloadDeps())
            {
                if (manual)
                    MessageBox.Show("On Linux, update scrcpy and adb with your package manager.",
                        "scrcpy GUI", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!depsReady)
            {
                if (manual) MessageBox.Show("scrcpy is not installed yet.", "scrcpy GUI");
                return;
            }
            if (manual) { btnCheckUpdate.Enabled = false; SetBusy(true, "checking for scrcpy updates"); }
            var t = new Thread(delegate ()
            {
                Version local = LocalScrcpyVersion();
                string tag = FetchLatestTag();
                Version remote = ParseVer(tag);
                BeginInvoke(new Action(delegate ()
                {
                    if (manual) { btnCheckUpdate.Enabled = true; SetBusy(false, ""); }
                    if (remote == null)
                    {
                        // Not recorded: an offline launch should not defer the check a month.
                        AppendOutput("Update check: could not reach GitHub.\r\n");
                        if (manual)
                            MessageBox.Show("Could not reach GitHub to check for updates.\r\n\r\nCheck the internet connection and try again.",
                                "scrcpy GUI", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    prefUpdateCheck = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    WritePref();
                    string localText = local == null ? "an unknown version" : local.ToString();
                    if (local != null && local >= remote)
                    {
                        AppendOutput("Update check: scrcpy " + local + " is current.\r\n");
                        if (manual)
                            MessageBox.Show("scrcpy " + local + " is up to date.",
                                "scrcpy GUI", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    AppendOutput("Update check: scrcpy " + remote + " available (installed: " + localText + ").\r\n");
                    OfferUpdate(tag, remote.ToString(), localText);
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        void OfferUpdate(string tag, string remoteText, string localText)
        {
            if (MessageBox.Show(
                    "scrcpy " + remoteText + " is available - you have " + localText + ".\r\n\r\nUpdate now?\r\n\r\n" +
                    "It will be downloaded from the official releases page\r\n" +
                    "(github.com/Genymobile/scrcpy) into:\r\n" + baseDir,
                    "scrcpy GUI", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
            {
                AppendOutput("Update declined - offered again at the next monthly check.\r\n");
                return;
            }
            // Windows locks a running scrcpy.exe: overwriting it mid-session
            // fails part-way and can leave a mixed install. Refuse, never kill.
            // The update stops the adb server, which would break any transfer
            // running in a Files window.
            foreach (Form f in Application.OpenForms)
                if (f is FileExplorerForm)
                {
                    MessageBox.Show("Close the Files windows before updating.\r\n\r\nNothing was changed.",
                        "scrcpy GUI", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            int open = Process.GetProcessesByName("scrcpy").Length;
            if (open > 0)
            {
                MessageBox.Show("Close all mirror windows before updating (" + open + " open).\r\n\r\n" +
                    "Nothing was changed. Use \"Check for scrcpy updates\" in Settings once they are closed.",
                    "scrcpy GUI", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            RunUpdate(tag);
        }

        void RunUpdate(string tag)
        {
            var pf = new ProgressForm();
            pf.Text = "scrcpy GUI - updating scrcpy";
            pf.Show(this);
            Enabled = false;
            SetBusy(true, "updating scrcpy");
            var t = new Thread(delegate ()
            {
                // The adb server holds adb.exe and its DLLs open; stop it so
                // they can be replaced. The next refresh starts it again.
                RunTool(adbPath, "kill-server", 8000);
                string msg;
                bool ok = DownloadDeps(delegate (string m, int pct)
                {
                    BeginInvoke(new Action(delegate () { pf.Report(m, pct); }));
                }, out msg, tag);
                bool works = !DepsNeeded();
                BeginInvoke(new Action(delegate ()
                {
                    pf.Close(); pf.Dispose(); Enabled = true; Activate();
                    if (msg.Length > 0) AppendOutput(msg);
                    SetBusy(false, "");
                    depsReady = works;
                    if (ok && works)
                        MessageBox.Show("scrcpy updated to " + tag + ".",
                            "scrcpy GUI", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    else
                        MessageBox.Show("The update did not complete. Details are in the console.",
                            "scrcpy GUI", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    RefreshAll();
                }));
            });
            t.IsBackground = true;
            t.Start();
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

        // Bounded wait: WebClient's default is 100 seconds, far too long for a
        // button someone is watching.
        string FetchLatestTag()
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/Genymobile/scrcpy/releases/latest");
                req.UserAgent = "scrcpy-gui";
                req.Timeout = 10000;
                req.ReadWriteTimeout = 10000;
                using (var resp = req.GetResponse())
                using (var rd = new StreamReader(resp.GetResponseStream()))
                {
                    string json = rd.ReadToEnd();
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
                    // A kill that fails means it ended at the timeout; null either way.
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
            catch { }   // window closed: nothing to show
        }

        string Adb(string args) { return RunTool(adbPath, args, 15000); }

        // ==================================================== Devices, connect, launch, layout, sessions
        // Enumerate devices. Wifi serial contains ':'. Both types carry model;
        // USB entries also carry the wlan IP detected over the cable.
        void ListDevices(List<string[]> usb, List<string[]> wifi)
        {
            var serials = ConnectedSerials();
            // Each device needs its own adb round trips; run them side by
            // side so the wait is one device's worth, not the sum of all.
            var rows = new string[serials.Count][];
            var probes = new List<Thread>();
            for (int i = 0; i < serials.Count; i++)
            {
                int idx = i;
                string sn = serials[i];
                var th = new Thread(delegate ()
                {
                    try { rows[idx] = ProbeDevice(sn); }
                    catch (Exception ex) { LogLine("[" + sn + "] could not be read: " + ex.Message); }
                });
                th.IsBackground = true;
                th.Start();
                probes.Add(th);
            }
            foreach (var th in probes) th.Join();
            foreach (var row in rows)
            {
                if (row == null) continue;
                if (row[0].Contains(":")) wifi.Add(row); else usb.Add(row);
            }
        }

        // Serials adb reports as ready ("device" state), in adb's order.
        List<string> ConnectedSerials()
        {
            var serials = new List<string>();
            string outp = Adb("devices") ?? "";
            foreach (string raw in outp.Split(new char[] { '\n' }))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("List of devices")) continue;
                string[] tok = line.Split(new char[] { '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (tok.Length < 2 || tok[1] != "device") continue;
                serials.Add(tok[0]);
            }
            return serials;
        }

        // One device's row: { serial, model, hardware serial } over WiFi,
        // { serial, model, wlan IP } over USB.
        string[] ProbeDevice(string sn)
        {
            if (sn.Contains(":"))
            {
                // Over WiFi the adb serial is only ip:port, so the hardware
                // serial is read from the device - in the same shell call
                // as the model, so it costs no extra round trip.
                string props = Adb("-s " + sn + " shell \"getprop ro.product.model; getprop ro.serialno\"") ?? "";
                string[] pl = props.Replace("\r", "").Split(new char[] { '\n' });
                string wm = pl.Length > 0 ? pl[0].Trim() : "";
                string ws = pl.Length > 1 ? pl[1].Trim() : "";
                return new string[] { sn, wm.Length > 0 ? wm : "unknown", ws };
            }
            string model = (Adb("-s " + sn + " shell getprop ro.product.model") ?? "unknown").Trim();
            if (model.Length == 0) model = "unknown";
            string ip = DetectIp(sn) ?? "";
            return new string[] { sn, model, ip };
        }

        // Same-network verdict for several IPs at once. An unreachable IP
        // costs a full ping timeout, so the pings run side by side.
        bool[] ReachableAll(List<string> ips)
        {
            var ok = new bool[ips.Count];
            var pings = new List<Thread>();
            for (int i = 0; i < ips.Count; i++)
            {
                int idx = i;
                string ip = ips[i];
                if (ip.Length == 0) continue;
                var th = new Thread(delegate ()
                {
                    try { ok[idx] = SameSubnet(ip) || Reachable(ip); }
                    catch (Exception ex) { LogLine("Ping " + ip + " failed: " + ex.Message); }
                });
                th.IsBackground = true;
                th.Start();
                pings.Add(th);
            }
            foreach (var th in pings) th.Join();
            return ok;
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
            catch { }   // no interface data: answer false and let the ping decide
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
            // Restart the adb server only when it no longer answers. A restart
            // drops every other wireless connection and any file transfer in
            // progress, so a merely refused connect must not trigger it.
            if (Adb("devices") == null)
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
                    if (log != null) log.AppendLine(msg.Split(new char[] { '\n' })[0]);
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
                foreach (string raw in outp.Split(new char[] { '\n' }))
                {
                    string line = raw.Trim();
                    if (!line.StartsWith("inet ") || line.StartsWith("inet6")) continue;
                    string[] tok = line.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (tok.Length < 2) continue;
                    string ip = tok[1].Split(new char[] { '/' })[0];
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

        // Launch scrcpy. Hidden console unless use_console=1.
        // Mirror and DeX windows get the saved layout (if any); Mirror also the crop.
        void LaunchScrcpy(string serial, string label, string role, string extraArgs)
        {
            string title = "[" + label + "] " + role;
            string geomFlags = "";
            string cropFlag = "";
            string gk = GeomKey(label);
            bool mirror = role == "Mirror";
            lock (prefLock)
            {
                string layout;   // one layout for all DeX slots of a device
                if (mirrorGeom.TryGetValue(mirror ? gk : gk + "|DeX", out layout)) geomFlags = layout + " ";
                if (mirror && mirrorCrop.ContainsKey(gk)) cropFlag = "--crop=" + mirrorCrop[gk] + " ";
            }
            string audioFlag = audioOnCached ? "" : "--no-audio ";
            string fitFlags = (aspectLockCached ? "" : "--no-window-aspect-ratio-lock ")
                            + (renderFitCached == "letterbox" ? "" : "--render-fit=" + renderFitCached + " ");
            string clickFlag = forwardClicksCached ? "--mouse-bind=++++:bhsn " : "";
            string hwdecFlag = hwDecCached ? "" : "--hwdec=disabled ";
            string args = "-s \"" + serial + "\" \"--window-title=" + title + "\" " + geomFlags + audioFlag + fitFlags + clickFlag + hwdecFlag + cropFlag + (extraArgs ?? "");
            var psi = new ProcessStartInfo
            {
                FileName = scrcpyPath, Arguments = args.Trim(), WorkingDirectory = baseDir
            };
            if (useConsoleCached) { psi.UseShellExecute = true; }
            else { psi.UseShellExecute = false; psi.CreateNoWindow = true; }
            var proc = Process.Start(psi);
            if (proc == null) return;
            // With the console hidden, a scrcpy that rejects an option (an
            // older scrcpy given a 4.0 flag, say) dies unseen. Watch the first
            // moments and say so instead of leaving a silent "Launched".
            var watch = new Thread(delegate ()
            {
                try
                {
                    if (proc.WaitForExit(2500) && proc.ExitCode != 0)
                        LogLine("[" + label + "] " + role + ": scrcpy closed at once (exit code " + proc.ExitCode
                              + "). Tick \"Show scrcpy console\" in Settings and launch again to see the reason.");
                }
                catch { }   // exit code unreadable: nothing to report
                finally { try { proc.Dispose(); } catch { } }   // the watch is over either way
            });
            watch.IsBackground = true;
            watch.Start();
        }

        // One line into the Console and the status bar, from any thread.
        void LogLine(string line)
        {
            try
            {
                if (!IsHandleCreated) return;
                BeginInvoke(new Action(delegate ()
                {
                    AppendOutput(line + "\r\n");
                    pendingStatus = line;
                    lblStatus.Text = line;
                }));
            }
            catch { }   // window closed: nothing to show
        }

        // Saves the position and size of every open mirror and DeX window at once.
        // Nothing to select: whatever is on screen is what gets remembered.
        void SaveAllGeometry()
        {
            int saved = 0, skipped = 0;
            var sessions = Sessions();
            var dexDone = new HashSet<string>();   // DeX slots share one layout: lowest slot wins
            sessions.Sort((a, b) => string.CompareOrdinal(a[1], b[1]));   // Mirror, VD1, VD2, VD3
            foreach (var sess in sessions)
            {
                if (sess[1] != "Mirror" && dexDone.Contains(sess[0])) continue;
                if (!SaveGeometryFor(sess[0], sess[1])) { skipped++; continue; }
                if (sess[1] != "Mirror") dexDone.Add(sess[0]);
                saved++;
            }
            if (saved == 0 && skipped == 0)
            {
                AppendOutput("No mirror or DeX windows open - nothing to save.\r\n");
                FlashSave("None open", "Nothing to save - no mirror or DeX windows are open.");
                return;
            }
            if (!WritePref()) { FlashSave("Not saved", "Layouts not saved: " + PrefFile + " could not be written."); return; }
            string msg = saved + " layout" + (saved == 1 ? "" : "s") + " saved"
                       + (skipped > 0 ? ", " + skipped + " skipped" : "");
            AppendOutput(msg + ".\r\n");
            FlashSave(saved > 0 ? "Saved " + saved : "Not saved", msg + ".");
        }

        // Confirmation the operator can see without opening the console: the
        // button reports the result for a moment, the status line keeps it.
        void FlashSave(string buttonText, string status)
        {
            lblStatus.Text = status;
            btnSaveGeom.Text = buttonText;
            if (saveFlashTimer == null)
            {
                saveFlashTimer = new System.Windows.Forms.Timer();
                saveFlashTimer.Interval = 1800;
                saveFlashTimer.Tick += delegate
                {
                    saveFlashTimer.Stop();
                    btnSaveGeom.Text = "Save layout";
                };
            }
            saveFlashTimer.Stop();
            saveFlashTimer.Start();
        }

        bool SaveGeometryFor(string label, string role)
        {
            if (!IsWindows())
            {
                AppendOutput("Save layout reads window positions through Windows; not available on Linux yet.\r\n");
                return false;
            }
            string title = "[" + label + "] " + role;
            IntPtr hwnd = FindWindow(null, title);
            RECT r;
            if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out r))
            {
                AppendOutput("Could not read the window for [" + label + "] " + role + ".\r\n");
                return false;
            }
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            if (w < 100 || h < 100)
            {
                AppendOutput("[" + label + "] " + role + " looks minimized - restore it before saving.\r\n");
                return false;
            }
            string geomKey = GeomKey(label) + (role == "Mirror" ? "" : "|DeX");
            lock (prefLock)
            {
                mirrorGeom[geomKey] = "--window-x=" + r.Left + " --window-y=" + r.Top +
                                " --window-width=" + w + " --window-height=" + h;
            }
            AppendOutput("Saved [" + label + "] " + (role == "Mirror" ? "Mirror" : "DeX") + ": " + w + "x" + h + " at " + r.Left + "," + r.Top + ".\r\n");
            return true;
        }

        Process[] ScrcpyProcs() { return Process.GetProcessesByName("scrcpy"); }

        // Sessions from live window titles "[label] Role".
        // Enumerate scrcpy windows by their top-level titles "[label] Role".
        // Uses EnumWindows (not Process.MainWindowTitle, which returns empty for
        // hidden-console launches). Only windows owned by a scrcpy.exe count.
        List<string[]> Sessions()
        {
            var list = new List<string[]>();
            if (!IsWindows()) return list;   // window enumeration is Win32; see README (Linux)
            var scrcpyPids = new HashSet<uint>();
            foreach (var p in ScrcpyProcs()) scrcpyPids.Add((uint)p.Id);
            EnumWindows(delegate (IntPtr hwnd, IntPtr lp)
            {
                if (!IsWindowVisible(hwnd)) return true;
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (!scrcpyPids.Contains(pid)) return true;
                string t = WinText(hwnd);
                if (t.Length == 0 || t[0] != '[') return true;
                int rb = t.LastIndexOf(']');   // a label may itself contain ']'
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
            if (!IsWindows()) return;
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
                if (kill.Contains((uint)p.Id)) EndScrcpy(p);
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
            foreach (var p in ScrcpyProcs()) EndScrcpy(p);
        }

        // End one scrcpy and say so when it cannot be ended. One that has
        // already ended is not an error; one ending at that very moment can
        // still be reported ("Access is denied").
        void EndScrcpy(Process p)
        {
            try { p.Kill(); }
            catch (InvalidOperationException) { }   // already ended
            catch (Exception ex) { LogLine("Could not end scrcpy (process " + p.Id + "): " + ex.Message); }
        }

        // ==================================================== Bookmarks (bookmarks.txt)
        // Lines: name|ip[|model[|serial]]. Trailing fields are optional, so
        // 2- and 3-field files from older builds and from the bat still load.
        // The serial is the only identifier that never changes, so it is what
        // window geometry is keyed on (see GeomKey).
        List<string[]> BmLoad()
        {
            lock (bmLock) { return BmLoadLocked(); }
        }

        List<string[]> BmLoadLocked()
        {
            var list = new List<string[]>();
            string path = Path.Combine(baseDir, BmFile);
            if (!File.Exists(path)) return list;
            string[] lines;
            try { lines = File.ReadAllLines(path); }
            catch (IOException ex) { LogLine("Could not read " + BmFile + ": " + ex.Message); return list; }
            foreach (string raw in lines)
            {
                string[] p = raw.Trim().Split(new char[] { '|' });
                if (p.Length >= 2 && p[0].Length > 0 && p[1].Length > 0)
                    list.Add(new string[] { p[0], p[1],
                                            p.Length >= 3 ? p[2] : "",
                                            p.Length >= 4 ? p[3] : "" });
            }
            return list;
        }

        void BmSave(List<string[]> list)
        {
            var sb = new StringBuilder();
            foreach (var e in list)
            {
                string line = e[0] + "|" + e[1];
                string model = e.Length > 2 ? e[2] : "";
                string serial = e.Length > 3 ? e[3] : "";
                if (serial.Length > 0) line += "|" + model + "|" + serial;
                else if (model.Length > 0) line += "|" + model;
                sb.AppendLine(line);
            }
            // Written to a temp file and swapped in, so a crash or a full disk
            // never leaves a half-written bookmarks.txt. Retried briefly: an
            // antivirus scan can hold the file for a moment.
            string path = Path.Combine(baseDir, BmFile);
            string tmp = path + ".tmp";
            lock (bmLock)
            {
                for (int attempt = 0; ; attempt++)
                {
                    try
                    {
                        File.WriteAllText(tmp, sb.ToString());
                        if (File.Exists(path)) File.Replace(tmp, path, null);
                        else File.Move(tmp, path);
                        return;
                    }
                    catch (Exception ex)
                    {
                        if (attempt < 2 && (ex is IOException || ex is UnauthorizedAccessException)) { Thread.Sleep(150); continue; }
                        try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }   // logged below; the next save overwrites the .tmp
                        LogLine("Could not save " + BmFile + ": " + ex.Message);
                        return;
                    }
                }
            }
        }

        // Read-modify-write as one step, so a worker updating models/serials
        // cannot overwrite a rename made a moment earlier, or the reverse.
        List<string[]> BmUpdate(Func<List<string[]>, bool> change)
        {
            lock (bmLock)
            {
                var list = BmLoadLocked();
                if (change(list)) BmSave(list);
                return list;
            }
        }

        // Letters, digits, dash and spaces. '|' is the file delimiter and
        // stays forbidden; leading/trailing spaces are trimmed by callers.
        // "|" separates the fields in bookmarks.txt, so it is the one
        // character a name cannot contain. Everything else is allowed:
        // apostrophes, dots, brackets, underscores, accents.
        bool BmNameValid(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Trim().Length == 0) return false;
            if (name.IndexOf('|') >= 0) return false;
            if (name.IndexOf('"') >= 0) return false;   // would break the scrcpy --window-title argument
            foreach (char c in name)
                if (char.IsControl(c)) return false;
            return true;
        }

        // Plain IPv4 check - a typo here would otherwise create a bookmark
        // that can never connect, with nothing to show why.
        bool IpValid(string ip)
        {
            if (string.IsNullOrEmpty(ip)) return false;
            string[] p = ip.Trim().Split(new char[] { '.' });
            if (p.Length != 4) return false;
            foreach (string part in p)
            {
                int v;
                if (!int.TryParse(part, out v) || v < 0 || v > 255) return false;
                if (part.Length == 0 || part.Length > 3) return false;
            }
            return true;
        }

        string BmAdd(string name, string ip) { return BmAdd(name, ip, "", ""); }

        string BmAdd(string name, string ip, string model, string serial)
        {
            if (!BmNameValid(name)) return "FAILED-NAME " + name;
            var list = BmLoad();
            foreach (var e in list)
                if (string.Equals(e[0], name, StringComparison.OrdinalIgnoreCase)) return "FAILED-EXISTS " + name;
            list.Add(new string[] { name, ip.Split(new char[] { ':' })[0],
                                    model == "unknown" ? "" : (model ?? ""),
                                    serial ?? "" });
            BmSave(list);
            return "ADDED " + name + " " + ip.Split(new char[] { ':' })[0];
        }

        string BmLabelForIp(string ip)
        {
            foreach (var e in BmLoad())
                if (e[1] == ip) return e[0];
            return ip;
        }

        // Preferred label for a device: the bookmark name when bookmarked -
        // matched on serial first so the name survives an IP change - and the
        // serial or IP otherwise.
        string LabelForDevice(string serial, string ip)
        {
            if (string.IsNullOrEmpty(serial)) return serial;
            string bySerial = BmLabelForSerial(serial);
            if (bySerial != null) return bySerial;
            if (!string.IsNullOrEmpty(ip))
            {
                string byIp = BmLabelForIp(ip);
                if (byIp != ip) return byIp;
            }
            return serial.Contains(":") ? BmLabelForIp(serial.Split(new char[] { ':' })[0]) : serial;
        }

        // A bookmarked device keeps its name even after its IP changes, as
        // long as the bookmark carries the serial.
        string BmLabelForSerial(string serial)
        {
            if (string.IsNullOrEmpty(serial)) return null;
            foreach (var e in BmLoad())
                if (e.Length > 3 && e[3].Length > 0 && e[3] == serial) return e[0];
            return null;
        }

        // Every device answers to several names over its life: a serial on the
        // cable, an IP over WiFi, a bookmark name once saved - and the IP moves
        // between networks. Window geometry is stored against the serial when
        // one is known, so a saved position survives all of that.
        string GeomKey(string label)
        {
            if (string.IsNullOrEmpty(label)) return label;
            string bare = label.Split(new char[] { ':' })[0];
            foreach (var b in BmLoad())
            {
                bool hit = string.Equals(b[0], label, StringComparison.OrdinalIgnoreCase)
                        || b[1] == bare
                        || (b.Length > 3 && b[3].Length > 0 && b[3] == label);
                if (hit) return (b.Length > 3 && b[3].Length > 0) ? b[3] : b[0];
            }
            return label;
        }

        // ==================================================== Background op wrapper
        // Returns false when the work was refused (dependencies missing, or busy).
        bool RunBg(string what, Func<string> work, bool refreshAfter)
        {
            if (!depsReady) { AppendOutput("Dependencies not ready.\r\n"); return false; }
            // Kills always run. Anything else waits for the current launch or
            // connect: two at once open duplicate windows and race on adb.
            bool exclusive = !what.StartsWith("kill");
            if (exclusive && opBusy)
            {
                string m = "Busy: " + opWhat + " is still running. Try again when it finishes.";
                AppendOutput(m + "\r\n");
                lblStatus.Text = m;
                return false;
            }
            if (exclusive) { opBusy = true; opWhat = what; }
            bgOps++;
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
                // Closing the window mid-operation must not crash the process.
                try
                {
                    BeginInvoke(new Action(delegate ()
                    {
                        bgOps--;
                        if (exclusive) { opBusy = false; opWhat = null; }
                        AppendOutput("> " + what + "\r\n" + msg.Replace("\n", "\r\n").Trim() + "\r\n");
                        ShowIdleOrBusy();
                        if (refreshAfter) RefreshAll();
                    }));
                }
                catch { }   // window closed: nothing to show
            });
            t.IsBackground = true;
            t.Start();
            return true;
        }

        // Status after one of several overlapping operations ends: still busy
        // if another is running, else the idle text (keeping a failure note).
        void ShowIdleOrBusy()
        {
            if (bgOps > 0) { lblStatus.Text = "Running: " + (opWhat ?? "kill"); UseWaitCursor = true; }
            else if (refreshing) { lblStatus.Text = "Running: refresh"; UseWaitCursor = true; }
            else { lblStatus.Text = pendingStatus ?? IdleStatus(); UseWaitCursor = false; }
        }
        // Idle status line: the scrcpy version in use (#40).
        string IdleStatus()
        {
            Version v = scrcpyVersion;
            if (v != null) return "Ready - scrcpy " + v;
            return depsReady ? "Ready" : "scrcpy not found";
        }

        void SetBusy(bool busy, string what)
        {
            // A launch failure reported by LogLine stays on the status line
            // until the next operation, instead of being wiped by "Ready".
            if (busy && what != "refresh") pendingStatus = null;
            lblStatus.Text = busy ? "Running: " + what : (pendingStatus ?? IdleStatus());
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
            catch { }   // for information only: the line is left short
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
            if (refreshing) { refreshAgain = true; return; }
            refreshing = true;
            refreshAgain = false;
            SetBusy(true, "refresh");
            var t = new Thread(delegate ()
            {
                // An exception on this thread would take the whole app down
                // (a locked bookmarks file, the window closing mid-refresh).
                try {
                var usb = new List<string[]>();
                var wifi = new List<string[]>();
                List<string[]> bms, sess;
                try { ListDevices(usb, wifi); }
                catch (Exception ex) { LogLine("Device list failed: " + ex.Message); }
                var geomMoves = new List<string[]>();   // { oldKey, newKey }
                lock (bmLock)
                {
                bms = BmLoad();
                // Name and IP belong to the user; model and serial belong to
                // the device. Whenever a device is connected at a bookmarked IP,
                // adb's values replace what is stored - so the serial column
                // always shows which physical phone actually answers there.
                bool bmDirty = false;
                foreach (var b in bms)
                {
                    string liveModel = null, liveSerial = null;
                    foreach (var u in usb)
                        if (u[2].Length > 0 && u[2] == b[1]) { liveModel = u[1]; liveSerial = u[0]; }
                    foreach (var w in wifi)
                        if (w[0].Split(new char[] { ':' })[0] == b[1])
                        {
                            liveModel = w[1];
                            if (w.Length > 2 && w[2].Length > 0) liveSerial = w[2];
                        }
                    if (liveModel != null && liveModel != "unknown" && b[2] != liveModel) { b[2] = liveModel; bmDirty = true; }
                    if (liveSerial != null && b[3] != liveSerial)
                    {
                        // A layout saved before the serial was known is keyed
                        // by the bookmark name; carry it over to the serial.
                        if (b[3].Length == 0) geomMoves.Add(new string[] { b[0], liveSerial });
                        b[3] = liveSerial;
                        bmDirty = true;
                    }
                }
                if (bmDirty) BmSave(bms);
                }
                sess = Sessions();
                var probeIps = new List<string>();
                foreach (var u in usb) probeIps.Add(u[2]);
                foreach (var w in wifi) probeIps.Add(w[0].Split(new char[] { ':' })[0]);
                bool[] reach = ReachableAll(probeIps);
                var usbOk = new List<bool>();
                for (int i = 0; i < usb.Count; i++) usbOk.Add(reach[i]);
                var wifiOk = new List<bool>();
                for (int i = 0; i < wifi.Count; i++) wifiOk.Add(reach[usb.Count + i]);
                BeginInvoke(new Action(delegate ()
                {
                    try
                    {
                    // Layout moves run here, on the UI thread, where the
                    // layout table is otherwise edited.
                    bool geomDirty = false;
                    lock (prefLock)
                    {
                        foreach (var mv in geomMoves)
                            foreach (var store in new[] { mirrorGeom, mirrorCrop })
                                foreach (var sfx in new[] { "", "|DeX" })
                                    if (store.ContainsKey(mv[0] + sfx) && !store.ContainsKey(mv[1] + sfx))
                                    {
                                        store[mv[1] + sfx] = store[mv[0] + sfx];
                                        store.Remove(mv[0] + sfx);
                                        geomDirty = true;
                                    }
                    }
                    if (geomDirty) WritePref();
                    lvDevices.Items.Clear();
                    for (int i = 0; i < usb.Count; i++)
                    {
                        string cmt = usb[i][2].Length == 0
                            ? "no IP - phone WiFi off"
                            : (usbOk[i] ? "wireless ready" : "PC cannot reach this IP");
                        var it = new ListViewItem(new string[] { "USB", usb[i][0], usb[i][1], usb[i][2], cmt });
                        it.UseItemStyleForSubItems = false;
                        Color c = usb[i][2].Length == 0 ? Color.Gray : (usbOk[i] ? Color.Green : Color.Firebrick);
                        it.SubItems[3].ForeColor = c;
                        it.SubItems[4].ForeColor = c;
                        lvDevices.Items.Add(it);
                    }
                    for (int i = 0; i < wifi.Count; i++)
                    {
                        string cmt = wifiOk[i] ? "wireless ready" : "PC cannot reach this IP";
                        var it = new ListViewItem(new string[] { "WIFI", wifi[i][0], wifi[i][1], wifi[i][0].Split(new char[] { ':' })[0], cmt });
                        it.UseItemStyleForSubItems = false;
                        Color c = wifiOk[i] ? Color.Green : Color.Firebrick;
                        it.SubItems[3].ForeColor = c;
                        it.SubItems[4].ForeColor = c;
                        lvDevices.Items.Add(it);
                    }
                    PaintBookmarks(bms, usb, wifi, sess);
                    lvSessions.Items.Clear();
                    foreach (var s in sess) lvSessions.Items.Add(new ListViewItem(new string[] { s[0], s[1] }));
                    UpdateAdbStatus();
                    }
                    finally { EndRefresh(); }
                }));
                }
                catch (Exception ex)
                {
                    try
                    {
                        BeginInvoke(new Action(delegate ()
                        {
                            AppendOutput("Refresh failed: " + ex.Message + "\r\n");
                            EndRefresh();
                        }));
                    }
                    catch { }   // window closed: nothing to show
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        // UI thread. Runs the merged follow-up pass if one was asked for.
        void EndRefresh()
        {
            refreshing = false;
            ShowIdleOrBusy();
            if (refreshAgain) { refreshAgain = false; RefreshAll(); }
        }

        // Bookmarks come from a local file and depend on nothing else, so they
        // are painted the moment they are read rather than waiting behind adb
        // enumeration and network probes.
        void PaintBookmarks(List<string[]> bms)
        {
            PaintBookmarks(bms, null, null, null);
        }

        void PaintBookmarks(List<string[]> bms, List<string[]> usb, List<string[]> wifi, List<string[]> sess)
        {
            string keep = lvBookmarks.SelectedItems.Count > 0
                        ? lvBookmarks.SelectedItems[0].SubItems[0].Text : null;
            lvBookmarks.BeginUpdate();
            lvBookmarks.Items.Clear();
            foreach (var b in bms)
            {
                string link = BookmarkLink(b, usb, wifi);
                var it = new ListViewItem(new string[] { b[0], b[1], b.Length > 3 ? b[3] : "", link });
                it.UseItemStyleForSubItems = true;
                Color c = BookmarkLinkColor(link);
                if (c != Color.Empty) it.ForeColor = c;
                if (BookmarkHasSession(b, sess))
                    it.Font = new Font(lvBookmarks.Font, FontStyle.Bold);
                lvBookmarks.Items.Add(it);
                if (keep != null && b[0] == keep) it.Selected = true;
            }
            lvBookmarks.EndUpdate();
            FitBookmarkColumns();
        }

        bool BookmarkMatchesUsb(string[] b, string[] u)
        {
            string bmIp = b.Length > 1 ? b[1] : "";
            string bmSerial = b.Length > 3 ? b[3] : "";
            return (bmSerial.Length > 0 && u[0] == bmSerial)
                || (bmIp.Length > 0 && u.Length > 2 && u[2] == bmIp);
        }

        bool BookmarkMatchesWifi(string[] b, string[] w)
        {
            string bmIp = b.Length > 1 ? b[1] : "";
            string bmSerial = b.Length > 3 ? b[3] : "";
            string wifiIp = w[0].Split(new char[] { ':' })[0];
            string hwSerial = w.Length > 2 ? w[2] : "";
            return (bmIp.Length > 0 && wifiIp == bmIp)
                || (bmSerial.Length > 0 && hwSerial.Length > 0 && hwSerial == bmSerial);
        }

        string BookmarkLink(string[] b, List<string[]> usb, List<string[]> wifi)
        {
            bool hasUsb = false, hasWifi = false;
            if (usb != null)
                foreach (var u in usb)
                    if (BookmarkMatchesUsb(b, u)) { hasUsb = true; break; }
            if (wifi != null)
                foreach (var w in wifi)
                    if (BookmarkMatchesWifi(b, w)) { hasWifi = true; break; }
            if (hasUsb && hasWifi) return "USB+WiFi";
            if (hasUsb) return "USB";
            if (hasWifi) return "WiFi";
            return "";
        }

        Color BookmarkLinkColor(string link)
        {
            if (link == "USB") return Color.RoyalBlue;
            if (link == "WiFi") return Color.Green;
            if (link == "USB+WiFi") return Color.DarkCyan;
            return Color.Empty;
        }

        bool BookmarkHasSession(string[] b, List<string[]> sess)
        {
            if (sess == null) return false;
            string name = b.Length > 0 ? b[0] : "";
            string ip = b.Length > 1 ? b[1] : "";
            string serial = b.Length > 3 ? b[3] : "";
            foreach (var s in sess)
            {
                string label = s[0];
                string bare = label.Split(new char[] { ':' })[0];
                if (label == name || bare == ip || (serial.Length > 0 && label == serial)) return true;
            }
            return false;
        }

        // IP is sized for the longest possible address, Serial for the longest
        // one present, Link for its fixed labels, and Name takes what is left.
        void FitBookmarkColumns()
        {
            if (lvBookmarks == null || lvBookmarks.Columns.Count < 4) return;
            int client = lvBookmarks.ClientSize.Width;
            if (client < 120) return;
            Font f = lvBookmarks.Font;
            const int pad = 14;   // cell inset on both sides, with headroom before the ellipsis
            int ipW = TextRenderer.MeasureText("255.255.255.255", f).Width + pad;
            using (Font bold = new Font(f, FontStyle.Bold))
            {
                int serW = TextRenderer.MeasureText("Serial", bold).Width + pad;
                int linkW = TextRenderer.MeasureText("USB+WiFi", bold).Width + pad;
                foreach (ListViewItem it in lvBookmarks.Items)
                {
                    int w = TextRenderer.MeasureText(it.SubItems[2].Text, it.Font).Width + pad + 10;
                    if (w > serW) serW = w;
                }
                int nameW = client - ipW - serW - linkW - 1;   // -1: never trigger a horizontal scrollbar
                if (nameW < 40) nameW = 40;
                lvBookmarks.Columns[0].Width = nameW;
                lvBookmarks.Columns[1].Width = ipW;
                lvBookmarks.Columns[2].Width = serW;
                lvBookmarks.Columns[3].Width = linkW;
            }
        }

        // ==================================================== Actions
        string ModeArgs()
        {
            string m = (string)cmbMode.SelectedItem;
            if (m == "no-timeout") return NtArg;
            if (m == "screen-off") return NtArg + " --turn-screen-off";
            return "";
        }

        // scrcpy 5.2 made desktop mode on a new display opt-in (Android 17+: apps in
        // floating windows, launcher starts apps); 5.1 had it by default and older
        // versions refuse the option, so it is passed from 5.2 on only (#39).
        string DexArgs()
        {
            Version v = scrcpyVersion;
            return "--new-display=" + cmbResolution.Text.Trim() + "/" + cmbDpi.Text.Trim()
                 + (chkDexFlex.Checked ? " --flex-display" : "")
                 + (chkDexHideIme.Checked ? " --display-ime-policy=hide" : "")
                 + (v != null && v >= new Version(5, 2) ? " --vd-desktop-mode" : "");
        }

        // Open the two-pane ADB file browser for the selected bookmark.

        void OpenFiles()
        {
            if (lvBookmarks.SelectedItems.Count > 0)
            {
                string label = lvBookmarks.SelectedItems[0].SubItems[0].Text;
                string ip = lvBookmarks.SelectedItems[0].SubItems[1].Text;
                // Same reach as Mirror (ping first, then USB), on the shared
                // worker; the window opens at once and shows that it is connecting.
                // fx is assigned and its Load has run before the Connected callback can run (both on this thread).
                FileExplorerForm fx = null;
                if (RunBg("files " + label, delegate
                {
                    var log = new StringBuilder();
                    string sn = null;
                    try { sn = ResolveLaunchSerial(label, ip, log); }
                    finally
                    {
                        string[] why = log.ToString().Trim().Split('\n');
                        BeginInvoke(new Action(delegate () { fx.Connected(sn, why[why.Length - 1].Trim()); }));
                    }
                    return log + (sn != null ? "Files: " + label + " via " + sn + "." : "");
                }, false))
                { fx = new FileExplorerForm(adbPath, label); fx.Show(this); }
            }
            else AppendOutput("Select a bookmark first.\r\n");
        }

        void LaunchSelected(string kind) { LaunchSelected(kind, false); }

        // fromBookmarks: the button lives in the bookmark view, so it reads
        // the bookmark selection rather than a device row that may be sitting
        // selected, out of sight, in the collapsed panel.
        void LaunchSelected(string kind, bool fromBookmarks)
        {
            string serial = null, label = null, acquireIp = null, usbIp = "";
            if (fromBookmarks && lvBookmarks.SelectedItems.Count > 0)
            {
                acquireIp = lvBookmarks.SelectedItems[0].SubItems[1].Text;
                label = lvBookmarks.SelectedItems[0].SubItems[0].Text;
                serial = acquireIp + ":" + Port;
            }
            else if (!fromBookmarks && lvDevices.SelectedItems.Count > 0)
            {
                serial = lvDevices.SelectedItems[0].SubItems[1].Text;
                if (!serial.Contains(":")) usbIp = lvDevices.SelectedItems[0].SubItems[3].Text;
                label = LabelForDevice(serial, usbIp);   // one identity everywhere
            }
            else
            {
                // Nothing selected: offer everything connectable instead of refusing.
                string[] pick = PickTarget(kind);
                if (pick == null) return;
                if (pick[0] == "D")
                {
                    serial = pick[1];
                    label = LabelForDevice(serial, "");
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
            string resText = cmbResolution.Text.Trim() + "/" + cmbDpi.Text.Trim();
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
                    log.AppendLine(pm.Split(new char[] { '\n' })[0]);
                    if (got != null) launchSerial = got + ":" + Port;
                    else log.AppendLine("Falling back to the USB cable.");
                }
                if (kind == "Mirror")
                {
                    LaunchScrcpy(launchSerial, label, "Mirror", mode);
                    RecordLast(label, acquireIp != null ? acquireIp : (serial.Contains(":") ? serial.Split(new char[] { ':' })[0] : ""));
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

        // Mirrors every bookmark, not just connects them: a connect with no
        // window on screen looks like nothing happened. Devices already
        // mirrored are left alone rather than opening a second window.
        void OnConnectAll(object sender, EventArgs e)
        {
            var bms = BmLoad();
            if (bms.Count == 0) { AppendOutput("No bookmarks.\r\n"); return; }
            string mode = ModeArgs();
            RunBg("mirror-all", delegate
            {
                var sb = new StringBuilder();
                int opened = 0, already = 0, failed = 0;

                var live = new List<string>();
                foreach (var sess in Sessions())
                    if (sess[1] == "Mirror") live.Add(sess[0]);

                foreach (var b in bms)
                {
                    if (live.Contains(b[0]))
                    {
                        sb.AppendLine("[" + b[0] + "] already mirrored.");
                        already++;
                        continue;
                    }
                    var log = new StringBuilder();
                    string serial = ResolveLaunchSerial(b[0], b[1], log);
                    if (log.Length > 0) sb.Append(log.ToString());
                    if (serial == null) { failed++; continue; }
                    LaunchScrcpy(serial, b[0], "Mirror", mode);
                    RecordLast(b[0], b[1]);
                    sb.AppendLine("Launched mirror for [" + b[0] + "]"
                                  + (serial.Contains(":") ? "" : " over USB") + ".");
                    opened++;
                    Thread.Sleep(400);   // stagger: adb dislikes simultaneous launches
                }
                sb.AppendLine(opened + " opened, " + already + " already running, " + failed + " failed.");
                return sb.ToString();
            }, true);
        }

        // Adding a bookmark touches nothing but the local file: no adb, no
        // device, no network. Every outcome is reported in the window, since
        // the console may well be collapsed.
        void OnBmAdd(object sender, EventArgs e)
        {
            string name = Prompt("Bookmark name:");
            if (name == null) return;
            name = name.Trim();
            if (!BmNameValid(name))
            {
                MessageBox.Show("That name cannot be used.\r\n\r\nAny name is accepted except one containing the \"|\" or the double-quote character.",
                    "scrcpy GUI", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string ip = Prompt("Device IP (e.g. 192.168.1.50):");
            if (ip == null) return;
            ip = ip.Trim();
            if (!IpValid(ip))
            {
                MessageBox.Show("\"" + ip + "\" is not a valid IPv4 address.\r\n\r\nExpected four numbers separated by dots, e.g. 192.168.1.50.",
                    "scrcpy GUI", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string result = BmAdd(name, ip);
            AppendOutput(result + "\r\n");
            if (result.StartsWith("FAILED-EXISTS"))
            {
                MessageBox.Show("A bookmark named \"" + name + "\" already exists.",
                    "scrcpy GUI", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            PaintBookmarks(BmLoad());   // immediate, independent of adb
            lblStatus.Text = "Added " + name + " (" + ip + ").";
            RefreshAll();
        }

        // ==================================================== Bookmark context menu + actions
        void BuildBmContextMenu()
        {
            var menu = new ContextMenuStrip();
            // Same two actions as the bookmark buttons. Connecting is a step
            // inside each, not something to do on its own.
            menu.Items.Add("Mirror", null, delegate (object s, EventArgs a) { OnBmConnectMirror(); });
            menu.Items.Add("Crop...", null, delegate (object s, EventArgs a) { OnBmCrop(); });
            menu.Items.Add("DeX", null, delegate (object s, EventArgs a) { LaunchSelected("VD", true); });
            menu.Items.Add("Files", null, delegate (object s, EventArgs a) { OpenFiles(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Edit name", null, delegate (object s, EventArgs a) { BmBeginEdit(0); });
            menu.Items.Add("Edit IP", null, delegate (object s, EventArgs a) { BmBeginEdit(1); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Delete", null, delegate (object s, EventArgs a) { OnBmRemove(s, a); });
            int rowItemCount = menu.Items.Count;
            // Empty-space menu: list-wide actions, same handlers as the buttons.
            menu.Items.Add("Refresh", null, delegate (object s, EventArgs a) { RefreshAll(); });
            menu.Items.Add("Mirror all", null, delegate (object s, EventArgs a) { OnConnectAll(s, a); });
            menu.Items.Add("Add", null, delegate (object s, EventArgs a) { OnBmAdd(s, a); });
            var miDevices = new ToolStripMenuItem("Devices");
            miDevices.Click += delegate { tgSide.Checked = !tgSide.Checked; };
            menu.Items.Add(miDevices);
            menu.Opening += delegate (object s, System.ComponentModel.CancelEventArgs a)
            {
                // A row under the cursor gets the bookmark actions; empty space
                // gets the list actions. Opened from the keyboard (cursor
                // elsewhere), the current selection decides.
                Point pt = lvBookmarks.PointToClient(Cursor.Position);
                bool onRow = lvBookmarks.ClientRectangle.Contains(pt)
                    ? lvBookmarks.GetItemAt(pt.X, pt.Y) != null
                    : lvBookmarks.SelectedItems.Count > 0;
                if (!onRow) lvBookmarks.SelectedItems.Clear();
                for (int i = 0; i < menu.Items.Count; i++)
                    menu.Items[i].Visible = (i < rowItemCount) == onRow;
                miDevices.Checked = tgSide.Checked;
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
            string endpoint = ip + ":" + Port;
            // Already connected: one "adb devices" answers it, without
            // querying every attached device for model and IP first.
            if (ConnectedSerials().Contains(endpoint)) return endpoint;
            var usb = new List<string[]>();
            var wifi = new List<string[]>();
            ListDevices(usb, wifi);
            foreach (var w in wifi)
                if (w[0] == endpoint) return endpoint;
            if (Reachable(ip))
            {
                int code = AcquireSmart(ip, log);
                if (code == 0) return endpoint;
                log.AppendLine(ExplainAcquire(code, name).Split(new char[] { '\n' })[0]);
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
                            string newIp = u[2];
                            BmUpdate(delegate (List<string[]> l)
                            {
                                bool changed = false;
                                foreach (var b in l)
                                    if (string.Equals(b[0], name, StringComparison.OrdinalIgnoreCase) && b[1] != newIp)
                                    { b[1] = newIp; changed = true; }
                                return changed;
                            });
                            log.AppendLine("Bookmark IP was stale - updated to " + newIp + ".");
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
            MirrorBookmark(name, lvBookmarks.SelectedItems[0].SubItems[1].Text);
        }

        void MirrorBookmark(string name, string ip)
        {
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
                    PositionToolbarToggles();
                    btnLast.Visible = true;
                }));
            }
            catch { }   // window closed: nothing to show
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
                foreach (var w in wifi) if (w[0].Split(new char[] { ':' })[0] == ip) serial = w[0];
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
        // Only the user's fields - name and IP - are editable. The serial
        // comes from the device.
        void BmBeginEdit(int col)
        {
            if (col > 1) return;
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
                if (!BmNameValid(newVal))
                {
                    MessageBox.Show("That name cannot be used.\r\n\r\nAny name is accepted except one containing the \"|\" or the double-quote character.",
                        "scrcpy GUI", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                foreach (var b in list)
                    if (b != entry && string.Equals(b[0], newVal, StringComparison.OrdinalIgnoreCase))
                    {
                        MessageBox.Show("A bookmark named \"" + newVal + "\" already exists.",
                            "scrcpy GUI", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                entry[0] = newVal;
            }
            else if (col == 1)
            {
                string ip = newVal.Split(new char[] { ':' })[0];
                System.Net.IPAddress parsed;
                if (!System.Net.IPAddress.TryParse(ip, out parsed) || !ip.Contains("."))
                {
                    MessageBox.Show("\"" + newVal + "\" is not a valid IPv4 address.",
                        "scrcpy GUI", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                entry[1] = ip;
            }
            else return;
            BmSave(list);
            AppendOutput("EDITED " + keyName + ": " + (col == 0 ? "name" : "ip") + " -> " + (col == 0 ? entry[0] : entry[1]) + "\r\n");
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
            string[] parts = payload.Split(new char[] { '|' });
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
            // Only a USB row carries a real hardware serial; a WiFi row's
            // "serial" is just ip:5555 and is not stable enough to store.
            string hw = type == "USB" ? serial : "";
            AppendOutput(BmAdd(name, ip, model, hw) + "  (rename via Edit)\r\n");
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
        void LoadPref()
        {
            string path = Path.Combine(baseDir, PrefFile);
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
                        else if (kl == "audio") prefAudio = v;
                        else if (kl == "aspect_lock") prefAspectLock = v;
                        else if (kl == "render_fit") prefRenderFit = v;
                        else if (kl == "forward_clicks") prefForwardClicks = v;
                        else if (kl == "dex_flex") prefDexFlex = v;
                        else if (kl == "dex_hide_ime") prefDexHideIme = v;
                        else if (kl == "hwdec") prefHwDec = v;
                        else if (kl == "update_check") prefUpdateCheck = v;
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
                    else if (sec == "crop")
                    {
                        mirrorCrop[k] = v;
                    }
                }
            }
            chkConsole.Checked = prefUseConsole == "1";
            cmbResolution.Text = prefRes;
            cmbDpi.Text = prefDpi;
            cmbMode.SelectedItem = prefMode;
            if (cmbMode.SelectedIndex < 0) cmbMode.SelectedIndex = 0;
            useConsoleCached = chkConsole.Checked;
            chkConsole.CheckedChanged += delegate { useConsoleCached = chkConsole.Checked; };
            chkAudio.Checked = prefAudio != "0";
            audioOnCached = chkAudio.Checked;
            chkAudio.CheckedChanged += delegate { audioOnCached = chkAudio.Checked; };
            chkLockAspect.Checked = prefAspectLock != "0";
            aspectLockCached = chkLockAspect.Checked;
            chkLockAspect.CheckedChanged += delegate { aspectLockCached = chkLockAspect.Checked; };
            chkForwardClicks.Checked = prefForwardClicks == "1";
            forwardClicksCached = chkForwardClicks.Checked;
            chkForwardClicks.CheckedChanged += delegate { forwardClicksCached = chkForwardClicks.Checked; };
            chkDexFlex.Checked = prefDexFlex == "1";
            chkDexHideIme.Checked = prefDexHideIme == "1";
            chkHwDec.Checked = prefHwDec != "0";
            hwDecCached = chkHwDec.Checked;
            chkHwDec.CheckedChanged += delegate { hwDecCached = chkHwDec.Checked; };
            if (prefRenderFit == "stretched") rbFitStretched.Checked = true;
            else if (prefRenderFit == "unscaled") rbFitUnscaled.Checked = true;
            else rbFitLetterbox.Checked = true;
            renderFitCached = SelectedRenderFit();
            foreach (var rb in new RadioButton[] { rbFitLetterbox, rbFitStretched, rbFitUnscaled })
                rb.CheckedChanged += delegate { renderFitCached = SelectedRenderFit(); };
            if (lastLabel != null)
            {
                btnLast.Text = "Reconnect " + lastLabel;
                PositionToolbarToggles();
                btnLast.Visible = true;
            }
        }

        // Writes the whole pref.ini from cached values. Safe from any thread.
        // Returns false, after logging why, when pref.ini could not be written.
        bool WritePref()
        {
            lock (prefLock)
            {
                var sb = new StringBuilder();
                sb.AppendLine("[settings]");
                sb.AppendLine("use_console=" + prefUseConsole);
                sb.AppendLine("dex_resolution=" + prefRes);
                sb.AppendLine("dex_dpi=" + prefDpi);
                sb.AppendLine("session_mode=" + prefMode);
                sb.AppendLine("audio=" + prefAudio);
                sb.AppendLine("aspect_lock=" + prefAspectLock);
                sb.AppendLine("render_fit=" + prefRenderFit);
                sb.AppendLine("forward_clicks=" + prefForwardClicks);
                sb.AppendLine("dex_flex=" + prefDexFlex);
                sb.AppendLine("dex_hide_ime=" + prefDexHideIme);
                sb.AppendLine("hwdec=" + prefHwDec);
                sb.AppendLine("update_check=" + prefUpdateCheck);
                sb.AppendLine("[last]");
                sb.AppendLine("label=" + (lastLabel ?? ""));
                sb.AppendLine("ip=" + (lastIp ?? ""));
                sb.AppendLine("[geometry]");
                foreach (var kv in mirrorGeom) sb.AppendLine(kv.Key + "=" + kv.Value);
                sb.AppendLine("[crop]");
                foreach (var kv in mirrorCrop) sb.AppendLine(kv.Key + "=" + kv.Value);
                try { File.WriteAllText(Path.Combine(baseDir, PrefFile), sb.ToString()); return true; }
                catch (Exception ex) { LogLine("Could not save " + PrefFile + ": " + ex.Message); return false; }
            }
        }

        void OnSaveSettings(object sender, EventArgs e)
        {
            string res = cmbResolution.Text.Trim();
            string dpi = cmbDpi.Text.Trim();
            string[] wh = res.Split(new char[] { 'x' });
            int w, h, d;
            if (wh.Length != 2 || !int.TryParse(wh[0].Trim(), out w) || !int.TryParse(wh[1].Trim(), out h) || w < 1 || h < 1)
            {
                MessageBox.Show("Resolution must be WxH, e.g. 1920x1080.", "scrcpy GUI");
                return;
            }
            if (!int.TryParse(dpi, out d) || d < 1)
            {
                MessageBox.Show("DPI must be a whole number, e.g. 160.", "scrcpy GUI");
                return;
            }
            prefUseConsole = chkConsole.Checked ? "1" : "0";
            prefRes = w + "x" + h;
            prefDpi = d.ToString();
            prefMode = (string)cmbMode.SelectedItem;
            prefAudio = chkAudio.Checked ? "1" : "0";
            prefAspectLock = chkLockAspect.Checked ? "1" : "0";
            prefForwardClicks = chkForwardClicks.Checked ? "1" : "0";
            prefDexFlex = chkDexFlex.Checked ? "1" : "0";
            prefDexHideIme = chkDexHideIme.Checked ? "1" : "0";
            prefHwDec = chkHwDec.Checked ? "1" : "0";
            prefRenderFit = SelectedRenderFit();
            if (WritePref()) AppendOutput("Settings saved to pref.ini.\r\n");
        }

        // ==================================================== Crop (draw the region on a still)
        // scrcpy fixes --crop when it starts, so a new region means a new
        // window. The region is drawn on a screenshot; Shift keeps the phone's
        // aspect ratio, which is a zoom with no black bars.
        void OnBmCrop()
        {
            if (lvBookmarks.SelectedItems.Count == 0) return;
            string name = lvBookmarks.SelectedItems[0].SubItems[0].Text;
            string ip = lvBookmarks.SelectedItems[0].SubItems[1].Text;
            RunBg("crop " + name, delegate
            {
                var log = new StringBuilder();
                string serial = ResolveLaunchSerial(name, ip, log);
                if (serial == null) return log.ToString();
                // Several screens (foldables): without -d, screencap writes a warning
                // ahead of the PNG. Use the screen behind logical display 0, which scrcpy mirrors.
                var vp = System.Text.RegularExpressions.Regex.Match(Adb("-s \"" + serial + "\" shell dumpsys display") ?? "",
                                                                    @"displayId=0, uniqueId='local:(\d+)'");
                byte[] png = AdbBytes("-s \"" + serial + "\" exec-out screencap " + (vp.Success ? "-d " + vp.Groups[1].Value + " " : "") + "-p");
                Image shot = null;
                try { shot = Image.FromStream(new MemoryStream(png)); } catch { }   // shot stays null: reported just below
                if (shot == null)
                    return log + "Could not take a screenshot of [" + name + "]: "
                         + (png == null ? "no output." : "\"" + Encoding.ASCII.GetString(png, 0, Math.Min(80, png.Length)).Trim() + "\"");
                // --crop is in the natural orientation; a rotated still would map wrongly.
                var m = System.Text.RegularExpressions.Regex.Matches(Adb("-s \"" + serial + "\" shell wm size") ?? "", @"(\d+)x(\d+)");
                if (m.Count > 0 && shot.Width.ToString() == m[m.Count - 1].Groups[2].Value
                    && shot.Height.ToString() == m[m.Count - 1].Groups[1].Value && shot.Width != shot.Height)
                { shot.Dispose(); return log + "[" + name + "] is rotated. Turn it to its normal orientation, then Crop again."; }
                // Shown after this returns: the queued completion clears the busy flag
                // inside the dialog's message loop, so the relaunch below is allowed.
                BeginInvoke(new Action(delegate () { CropDialogAndApply(name, ip, shot); }));
                return log.ToString();
            }, false);
        }

        void CropDialogAndApply(string name, string ip, Image shot)
        {
            string gk = GeomKey(name), cur;
            lock (prefLock) { mirrorCrop.TryGetValue(gk, out cur); }
            string res = CropDialog(name, shot, cur);
            shot.Dispose();
            if (res == null) return;
            lock (prefLock) { if (res.Length == 0) mirrorCrop.Remove(gk); else mirrorCrop[gk] = res; }
            WritePref();
            AppendOutput("[" + name + "] crop " + (res.Length == 0 ? "cleared" : "set to " + res) + ".\r\n");
            KillSession(name, "Mirror");
            MirrorBookmark(name, ip);
        }

        // Returns "W:H:X:Y" in device pixels, "" for Reset, null for Cancel.
        string CropDialog(string name, Image shot, string cur)
        {
            float k = Math.Min(480f / shot.Width, 720f / shot.Height);
            var pic = new PictureBox { Left = 10, Top = 10, Width = (int)(shot.Width * k), Height = (int)(shot.Height * k),
                                       Image = shot, SizeMode = PictureBoxSizeMode.StretchImage, Cursor = Cursors.Cross };
            Rectangle sel = Rectangle.Empty;   // picture coordinates
            int[] c = ParseCrop(cur);
            if (c != null) sel = new Rectangle((int)(c[2] * k), (int)(c[3] * k), (int)(c[0] * k), (int)(c[1] * k));
            Point start = Point.Empty;
            bool drag = false;
            bool drawn = false;
            pic.MouseDown += delegate (object s, MouseEventArgs e) { drag = true; start = e.Location; };
            pic.MouseMove += delegate (object s, MouseEventArgs e)
            {
                if (!drag) return;
                drawn = true;
                int x = Math.Max(0, Math.Min(e.X, pic.Width)), y = Math.Max(0, Math.Min(e.Y, pic.Height));
                int w = Math.Abs(x - start.X), h = Math.Abs(y - start.Y);
                if ((ModifierKeys & Keys.Shift) != 0)
                {   // screen shape, as large as the mouse allows, never past an edge
                    float ar = (float)pic.Height / pic.Width;
                    w = (int)Math.Min(Math.Max(w, h / ar), Math.Min(x < start.X ? start.X : pic.Width - start.X,
                                                                    (y < start.Y ? start.Y : pic.Height - start.Y) / ar));
                    h = (int)(w * ar);
                }
                int left = x < start.X ? start.X - w : start.X, top = y < start.Y ? start.Y - h : start.Y;
                sel = Rectangle.Intersect(new Rectangle(left, top, w, h), new Rectangle(0, 0, pic.Width, pic.Height));
                pic.Invalidate();
            };
            pic.MouseUp += delegate { drag = false; };
            pic.Paint += delegate (object s, PaintEventArgs e)
            {
                if (sel.Width < 2 || sel.Height < 2) return;
                using (var dim = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
                using (var outside = new Region(new Rectangle(0, 0, pic.Width, pic.Height)))
                {
                    outside.Exclude(sel);
                    e.Graphics.FillRegion(dim, outside);
                }
                using (var pen = new Pen(Color.Orange, 2)) e.Graphics.DrawRectangle(pen, sel);
            };
            using (var f = new Form())
            {
                f.Text = "Crop [" + name + "] - drag a region, Shift keeps the screen shape";
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterParent;
                f.MinimizeBox = f.MaximizeBox = false;
                f.ClientSize = new Size(Math.Max(pic.Width + 20, 300), pic.Height + 55);
                var ok = new Button { Text = "OK", Left = 10, Top = pic.Height + 20, DialogResult = DialogResult.OK };
                var reset = new Button { Text = "Reset", Left = 95, Top = pic.Height + 20, DialogResult = DialogResult.Retry };
                var cancel = new Button { Text = "Cancel", Left = 180, Top = pic.Height + 20, DialogResult = DialogResult.Cancel };
                f.Controls.AddRange(new Control[] { pic, ok, reset, cancel });
                f.AcceptButton = ok;
                f.CancelButton = cancel;
                var r = f.ShowDialog(this);
                pic.Image = null;
                if (r == DialogResult.Retry) return "";
                if (r != DialogResult.OK || !drawn) return null;   // nothing new drawn: keep as is
                if (sel.Width < 8 || sel.Height < 8) { AppendOutput("Crop: region too small, nothing changed.\r\n"); return null; }
                // Device pixels, even sizes (video encoders want them), kept on screen.
                int cw = Math.Min((int)(sel.Width / k) & ~1, shot.Width), ch = Math.Min((int)(sel.Height / k) & ~1, shot.Height);
                int cx = Math.Min((int)(sel.X / k), shot.Width - cw), cy = Math.Min((int)(sel.Y / k), shot.Height - ch);
                return cw + ":" + ch + ":" + cx + ":" + cy;
            }
        }

        static int[] ParseCrop(string v)
        {
            string[] p = (v ?? "").Split(':');
            var n = new int[4];
            for (int i = 0; i < 4; i++) if (p.Length != 4 || !int.TryParse(p[i], out n[i])) return null;
            return n;
        }

        // adb output as raw bytes (screencap PNG); RunTool reads text.
        byte[] AdbBytes(string args)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = adbPath, Arguments = args, WorkingDirectory = baseDir,
                    UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true
                };
                using (var p = Process.Start(psi))
                using (var ms = new MemoryStream())
                {
                    var copy = p.StandardOutput.BaseStream.CopyToAsync(ms);
                    // A kill that fails means it ended at the timeout; null either way.
                    if (!p.WaitForExit(15000)) { try { p.Kill(); } catch { } return null; }
                    copy.Wait(5000);
                    return ms.ToArray();
                }
            }
            catch { return null; }
        }

        // ==================================================== Input dialog
        string Prompt(string label)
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
                var txt = new TextBox { Left = 10, Top = 55, Width = 370 };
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
