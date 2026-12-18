// ============================================================
//  FileExplorer.cs - two-pane ADB file browser popup for scrcpy GUI
//    Explorer-style: shell folder/file icons, Back/Forward/Up,
//    drive picker (local), storage shortcuts (device),
//    drag-and-drop between panes and to/from Windows Explorer.
//  Target: .NET Framework 4.5+ (same as scrcpy-gui.cs)
//  AI generated code. Free and open source - MIT licence.
// ============================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace ScrcpyGui
{
    // Small icons straight from the Windows shell: real folder icon,
    // real per-extension file icons and Explorer type names. No images to ship.
    static class ShellIcon
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes,
            ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool DestroyIcon(IntPtr hIcon);

        const uint SHGFI_ICON = 0x000000100;
        const uint SHGFI_SMALLICON = 0x000000001;
        const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;
        const uint ATTR_DIR = 0x00000010;
        const uint ATTR_FILE = 0x00000080;

        static bool IsWindows()
        {
            PlatformID p = Environment.OSVersion.Platform;
            return p == PlatformID.Win32NT || p == PlatformID.Win32Windows || p == PlatformID.Win32S || p == PlatformID.WinCE;
        }

        // USEFILEATTRIBUTES: the path is not touched on disk, so "file.zip"
        // returns the real .zip icon without that file existing.
        public static Icon Get(string path, bool isDir, out string typeName)
        {
            typeName = "";
            if (!IsWindows()) return null;
            try
            {
                var sh = new SHFILEINFO();
                SHGetFileInfo(path, isDir ? ATTR_DIR : ATTR_FILE, ref sh,
                    (uint)Marshal.SizeOf(sh), SHGFI_ICON | SHGFI_SMALLICON | SHGFI_USEFILEATTRIBUTES);
                typeName = sh.szTypeName;
                if (sh.hIcon == IntPtr.Zero) return null;
                Icon ic = (Icon)Icon.FromHandle(sh.hIcon).Clone();
                DestroyIcon(sh.hIcon);
                return ic;
            }
            catch { typeName = ""; return null; }
        }
    }

    // ImageList fed by the shell; per-extension icons fetched once and cached.
    class ShellIconCache
    {
        public readonly ImageList Images;
        public readonly string FolderType;
        readonly Dictionary<string, int> extMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, string> typeMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public ShellIconCache()
        {
            Images = new ImageList { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };
            string tn;
            var folder = ShellIcon.Get("folder", true, out tn);
            Images.Images.Add(folder ?? SystemIcons.WinLogo);        // 0 = folder
            FolderType = string.IsNullOrEmpty(tn) ? "Folder" : tn;
            var generic = ShellIcon.Get("file", false, out tn);
            Images.Images.Add(generic ?? SystemIcons.Application);   // 1 = generic file
        }

        public int FileIndex(string name, out string typeName)
        {
            // Device filenames are not Windows filenames. Characters like > or
            // control bytes make Path.GetExtension throw on .NET Framework.
            // An odd name gets the generic icon; it must never crash the listing.
            try
            {
                string ext = Path.GetExtension(name);
                if (ext.Length == 0) { typeName = "File"; return 1; }
                int idx;
                if (extMap.TryGetValue(ext, out idx))
                {
                    typeName = typeMap[ext];
                    return idx;
                }
                string tn;
                var ic = ShellIcon.Get("file" + ext, false, out tn);
                if (string.IsNullOrEmpty(tn)) tn = ext.TrimStart('.').ToUpperInvariant() + " File";
                idx = Images.Images.Count;
                Images.Images.Add(ic ?? SystemIcons.Application);
                extMap[ext] = idx;
                typeMap[ext] = tn;
                typeName = tn;
                return idx;
            }
            catch (ArgumentException)
            {
                typeName = "File";
                return 1;
            }
        }
    }

    public class FileExplorerForm : Form
    {
        readonly string adbPath;
        string serial;   // null until the main window has reached the phone
        GroupBox gbDev;  // disabled while serial is null
        readonly string deviceLabel;
        readonly ShellIconCache icons = new ShellIconCache();

        // local pane
        TextBox txtLocalPath;
        ComboBox cmbLocalPlace;
        ListView lvLocal;
        Button btnLocalBack, btnLocalFwd;
        // device pane
        TextBox txtDevPath;
        ComboBox cmbDevPlace;
        ListView lvDev;
        Button btnDevBack, btnDevFwd;
        // transfer strip
        Label lblXfer;
        ProgressBar barXfer;
        Button btnUp, btnDown, btnCancel;

        volatile bool busy = false;
        string tempDir = null;   // staging area for drag-out to Explorer

        // navigation history, one stack per pane
        readonly List<string> localHist = new List<string>();
        int localIdx = -1;
        readonly List<string> devHist = new List<string>();
        int devIdx = -1;

        // One device entry parsed from `adb shell ls -la` output.
        class DevEntry
        {
            public string Name;
            public bool IsDir;
            public long Size;
            public string FullPath;
            public string Date = "";    // "yyyy-MM-dd HH:mm" from ls -la
        }

        // An entry in the jump-to combos (drives, common folders, device roots).
        class Place
        {
            public string Label;
            public string Path;
            public override string ToString() { return Label; }
        }

        public FileExplorerForm(string adb, string label)
        {
            adbPath = adb;
            deviceLabel = label;

            Text = "Files - " + deviceLabel;
            Width = 1100;
            Height = 640;
            MinimumSize = new Size(840, 480);
            StartPosition = FormStartPosition.CenterParent;

            BuildUi();
            Load += delegate
            {
                FillLocalPlaces();
                FillDevPlaces();
                NavigateLocal(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), true);
                gbDev.Enabled = false;
                SetBusy(true, "Connecting to " + deviceLabel + "...");
            };
            FormClosed += delegate
            {
                CancelXfer();
                StopDropWatch();
                // staging area for Explorer drag-out; best-effort cleanup
                try { if (tempDir != null && Directory.Exists(tempDir)) Directory.Delete(tempDir, true); }
                catch { }   // a file Explorer still holds stays until a later Files window that drags out closes
            };
        }

        // Called once the main window has resolved the serial (null: not reachable).
        public void Connected(string devSerial, string error)
        {
            if (IsDisposed) return;
            SetBusy(false, devSerial == null ? error : "");
            serial = devSerial;
            gbDev.Enabled = serial != null;
            if (serial != null) NavigateDevice("/sdcard", true);
        }

        // ------------------------------------------------ UI construction
        void BuildUi()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 70f));

            // ---- local pane
            var gbLocal = new GroupBox { Text = "Local", Dock = DockStyle.Fill };
            var tbLocal = new Panel { Dock = DockStyle.Top, Height = 30 };
            btnLocalBack = NavBtn(tbLocal, "<", 4, 26, delegate { LocalBack(); });
            btnLocalFwd = NavBtn(tbLocal, ">", 32, 26, delegate { LocalFwd(); });
            NavBtn(tbLocal, "Up", 60, 32, delegate { LocalUp(); });
            cmbLocalPlace = new ComboBox { Left = 96, Top = 4, Width = 150, DropDownStyle = ComboBoxStyle.DropDownList };
            cmbLocalPlace.SelectedIndexChanged += delegate
            {
                var p = cmbLocalPlace.SelectedItem as Place;
                if (p != null) NavigateLocal(p.Path, true);
            };
            tbLocal.Controls.Add(cmbLocalPlace);
            txtLocalPath = new TextBox { Left = 252, Top = 5, Anchor = AnchorStyles.Left | AnchorStyles.Top };
            txtLocalPath.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    cmbLocalPlace.SelectedIndex = -1;
                    NavigateLocal(txtLocalPath.Text, true);
                    e.SuppressKeyPress = true;
                }
            };
            tbLocal.Controls.Add(txtLocalPath);
            var btnLocalRef = new Button { Text = "Refresh", Width = 62, Top = 4, Height = 23, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            btnLocalRef.Click += delegate { NavigateLocal(txtLocalPath.Text, false); };
            tbLocal.Controls.Add(btnLocalRef);
            tbLocal.Resize += delegate
            {
                btnLocalRef.Left = tbLocal.Width - btnLocalRef.Width - 4;
                txtLocalPath.Width = btnLocalRef.Left - 6 - txtLocalPath.Left;
            };
            lvLocal = MakePane();
            lvLocal.DoubleClick += OnLocalActivate;
            gbLocal.Controls.Add(lvLocal);      // added first: docks Fill LAST
            gbLocal.Controls.Add(tbLocal);

            // ---- device pane
            gbDev = new GroupBox { Text = "Device: " + deviceLabel, Dock = DockStyle.Fill };
            var tbDev = new Panel { Dock = DockStyle.Top, Height = 30 };
            btnDevBack = NavBtn(tbDev, "<", 4, 26, delegate { DevBack(); });
            btnDevFwd = NavBtn(tbDev, ">", 32, 26, delegate { DevFwd(); });
            NavBtn(tbDev, "Up", 60, 32, delegate { DeviceUp(); });
            cmbDevPlace = new ComboBox { Left = 96, Top = 4, Width = 170, DropDownStyle = ComboBoxStyle.DropDownList };
            cmbDevPlace.SelectedIndexChanged += delegate
            {
                var p = cmbDevPlace.SelectedItem as Place;
                if (p != null) NavigateDevice(p.Path, true);
            };
            tbDev.Controls.Add(cmbDevPlace);
            txtDevPath = new TextBox { Left = 272, Top = 5, Anchor = AnchorStyles.Left | AnchorStyles.Top };
            txtDevPath.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    cmbDevPlace.SelectedIndex = -1;
                    NavigateDevice(txtDevPath.Text, true);
                    e.SuppressKeyPress = true;
                }
            };
            tbDev.Controls.Add(txtDevPath);
            var btnDevRef = new Button { Text = "Refresh", Width = 62, Top = 4, Height = 23, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            btnDevRef.Click += delegate { NavigateDevice(txtDevPath.Text, false); };
            tbDev.Controls.Add(btnDevRef);
            tbDev.Resize += delegate
            {
                btnDevRef.Left = tbDev.Width - btnDevRef.Width - 4;
                txtDevPath.Width = btnDevRef.Left - 6 - txtDevPath.Left;
            };
            lvDev = MakePane();
            lvDev.DoubleClick += OnDevActivate;
            gbDev.Controls.Add(lvDev);
            gbDev.Controls.Add(tbDev);

            // ---- transfer strip spanning both columns
            var xfer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            xfer.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));
            xfer.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            var btns = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight };
            btnDown = new Button { Text = "<< Download (pull)", Width = 150, Height = 24 };
            btnUp = new Button { Text = "Upload (push) >>", Width = 150, Height = 24 };
            btnCancel = new Button { Text = "Cancel", Width = 90, Height = 24, Visible = false };
            btnCancel.Click += delegate { CancelXfer(); };
            btns.Controls.Add(btnDown);
            btns.Controls.Add(btnUp);
            btns.Controls.Add(btnCancel);
            var statusRow = new Panel { Dock = DockStyle.Fill };
            lblXfer = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Text = "Ready" };
            barXfer = new ProgressBar { Dock = DockStyle.Right, Width = 360, Style = ProgressBarStyle.Continuous, Maximum = 1000, Visible = false };
            statusRow.Controls.Add(lblXfer);    // added first: fills space left after the bar
            statusRow.Controls.Add(barXfer);
            btnDown.Click += delegate { StartPull(); };
            btnUp.Click += delegate { StartPush(); };
            xfer.Controls.Add(btns, 0, 0);
            xfer.Controls.Add(statusRow, 0, 1);

            root.Controls.Add(gbLocal, 0, 0);
            root.Controls.Add(gbDev, 1, 0);
            root.Controls.Add(xfer, 0, 1);
            root.SetColumnSpan(xfer, 2);
            Controls.Add(root);

            // drag-and-drop: between panes, and to/from Windows Explorer
            lvLocal.ItemDrag += delegate (object s, ItemDragEventArgs e)
            {
                var paths = SelectedLocalPaths();
                if (paths.Count > 0) lvLocal.DoDragDrop(new DataObject("local-paths", paths), DragDropEffects.Copy);
            };
            lvDev.ItemDrag += delegate (object s, ItemDragEventArgs e)
            {
                var paths = SelectedDevPaths();
                if (paths.Count == 0) return;
                if (Environment.OSVersion.Platform != PlatformID.Win32NT)
                {
                    // The drop-to-file-manager trick watches every drive root
                    // recursively. On Linux that is the whole filesystem, so
                    // drags stay inside this window: drop on the local pane.
                    lvDev.DoDragDrop(new DataObject("dev-paths", paths), DragDropEffects.Copy);
                    return;
                }
                var sizes = DevSizesFor(paths);
                string marker;
                try { marker = MakeDropMarker(); }
                catch (Exception ex) { SetStatus("drag failed: " + ex.Message); return; }
                int gen = ++dropGen;
                WatchForDrop(Path.GetFileName(marker), paths, sizes);
                var data = new DataObject();
                data.SetData("dev-paths", paths);                         // our own local pane
                data.SetData(DataFormats.FileDrop, new string[] { marker });  // Windows Explorer
                lvDev.DoDragDrop(data, DragDropEffects.Copy);
                // Explorer copies the marker just after the drop; stop watching
                // if nothing arrives within 15 s (drop cancelled or on our pane)
                var tm = new System.Windows.Forms.Timer { Interval = 15000 };
                tm.Tick += delegate
                {
                    tm.Stop();
                    tm.Dispose();
                    if (gen == dropGen && dropHandled == 0) StopDropWatch();
                };
                tm.Start();
            };
            // device pane accepts both our own local-paths and Explorer FileDrop
            lvDev.DragEnter += delegate (object s, DragEventArgs e)
            {
                bool own = e.Data.GetDataPresent("dev-paths");
                e.Effect = !own && (e.Data.GetDataPresent("local-paths") || e.Data.GetDataPresent(DataFormats.FileDrop))
                    ? DragDropEffects.Copy : DragDropEffects.None;
            };
            lvLocal.DragEnter += DragAccept("dev-paths");
            lvDev.DragDrop += delegate (object s, DragEventArgs e)
            {
                var paths = e.Data.GetData("local-paths") as List<string>;
                if (paths != null) { StartPush(paths); return; }
                var dropped = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (dropped != null && dropped.Length > 0) StartPush(new List<string>(dropped));
            };
            lvLocal.DragDrop += delegate (object s, DragEventArgs e)
            {
                var paths = e.Data.GetData("dev-paths") as List<string>;
                if (paths == null) return;
                Interlocked.Exchange(ref dropHandled, 1);   // handled here, not by Explorer
                StopDropWatch();
                StartPull(paths);
            };

            // right-click context menus on both panes
            lvLocal.ContextMenuStrip = BuildLocalMenu();
            lvDev.ContextMenuStrip = BuildDevMenu();
            lvLocal.MouseDown += SelectOnRightClick(lvLocal);
            lvDev.MouseDown += SelectOnRightClick(lvDev);
        }

        Button NavBtn(Control parent, string text, int left, int width, EventHandler onClick)
        {
            var b = new Button { Text = text, Left = left, Top = 3, Width = width, Height = 23 };
            b.Click += onClick;
            parent.Controls.Add(b);
            return b;
        }

        ListView MakePane()
        {
            var lv = new ListView
            {
                View = View.Details,
                FullRowSelect = true,
                AllowDrop = true,
                MultiSelect = true,
                HideSelection = false,
                Dock = DockStyle.Fill,
                SmallImageList = icons.Images
            };
            lv.Columns.Add("Name", 300);
            lv.Columns.Add("Size", 80);
            lv.Columns.Add("Type", 140);
            lv.Resize += delegate { FitColumns(lv); };
            return lv;
        }

        // Name column soaks up whatever width the other two don't use.
        void FitColumns(ListView lv)
        {
            if (lv.Columns.Count < 3) return;
            int w = lv.ClientSize.Width - lv.Columns[1].Width - lv.Columns[2].Width
                    - SystemInformation.VerticalScrollBarWidth - 6;
            if (w > 80 && w != lv.Columns[0].Width) lv.Columns[0].Width = w;
        }

        DragEventHandler DragAccept(string format)
        {
            return delegate (object s, DragEventArgs e)
            {
                e.Effect = e.Data.GetDataPresent(format) ? DragDropEffects.Copy : DragDropEffects.None;
            };
        }

        // ------------------------------------------------ jump-to combos
        void FillLocalPlaces()
        {
            cmbLocalPlace.Items.Clear();
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady) continue;
                    string lbl = d.Name;                     // "C:\"
                    if (!string.IsNullOrEmpty(d.VolumeLabel)) lbl += "  (" + d.VolumeLabel + ")";
                    cmbLocalPlace.Items.Add(new Place { Label = lbl, Path = d.RootDirectory.FullName });
                }
                catch { }   // one unreadable drive must not hide the rest
            }
            string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            cmbLocalPlace.Items.Add(new Place { Label = "Downloads", Path = Path.Combine(user, "Downloads") });
            cmbLocalPlace.Items.Add(new Place { Label = "Documents", Path = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) });
            cmbLocalPlace.Items.Add(new Place { Label = "Desktop", Path = Environment.GetFolderPath(Environment.SpecialFolder.Desktop) });
            cmbLocalPlace.Items.Add(new Place { Label = "Pictures", Path = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) });
        }

        void FillDevPlaces()
        {
            cmbDevPlace.Items.Clear();
            cmbDevPlace.Items.Add(new Place { Label = "Internal storage", Path = "/sdcard" });
            cmbDevPlace.Items.Add(new Place { Label = "Download", Path = "/sdcard/Download" });
            cmbDevPlace.Items.Add(new Place { Label = "DCIM (camera)", Path = "/sdcard/DCIM" });
            cmbDevPlace.Items.Add(new Place { Label = "Pictures", Path = "/sdcard/Pictures" });
            cmbDevPlace.Items.Add(new Place { Label = "Movies", Path = "/sdcard/Movies" });
            cmbDevPlace.Items.Add(new Place { Label = "Music", Path = "/sdcard/Music" });
            cmbDevPlace.Items.Add(new Place { Label = "Documents", Path = "/sdcard/Documents" });
            cmbDevPlace.Items.Add(new Place { Label = "SD cards / USB", Path = "/storage" });
            cmbDevPlace.Items.Add(new Place { Label = "Root (advanced)", Path = "/" });
        }

        // ------------------------------------------------ history
        void PushHist(List<string> hist, ref int idx, string path)
        {
            if (idx >= 0 && idx < hist.Count && hist[idx] == path) return;
            if (idx < hist.Count - 1) hist.RemoveRange(idx + 1, hist.Count - idx - 1);
            hist.Add(path);
            idx = hist.Count - 1;
        }

        void UpdateNavButtons()
        {
            btnLocalBack.Enabled = localIdx > 0;
            btnLocalFwd.Enabled = localIdx < localHist.Count - 1;
            btnDevBack.Enabled = devIdx > 0;
            btnDevFwd.Enabled = devIdx < devHist.Count - 1;
        }

        void LocalBack() { if (localIdx > 0) { localIdx--; NavigateLocal(localHist[localIdx], false); } }
        void LocalFwd() { if (localIdx < localHist.Count - 1) { localIdx++; NavigateLocal(localHist[localIdx], false); } }
        void DevBack() { if (devIdx > 0) { devIdx--; NavigateDevice(devHist[devIdx], false); } }
        void DevFwd() { if (devIdx < devHist.Count - 1) { devIdx++; NavigateDevice(devHist[devIdx], false); } }

        // ------------------------------------------------ local pane
        void NavigateLocal(string path, bool push)
        {
            try
            {
                var dir = new DirectoryInfo(path);
                txtLocalPath.Text = dir.FullName;
                if (push) PushHist(localHist, ref localIdx, dir.FullName);
                UpdateNavButtons();
                lvLocal.Items.Clear();
                if (dir.Parent != null)
                {
                    var up = new ListViewItem(new string[] { "..", "", icons.FolderType });
                    up.Tag = dir.Parent.FullName;
                    up.ImageIndex = 0;
                    lvLocal.Items.Add(up);
                }
                foreach (var d in dir.GetDirectories())
                {
                    var it = new ListViewItem(new string[] { d.Name, "", icons.FolderType });
                    it.Tag = d.FullName;
                    it.ImageIndex = 0;
                    lvLocal.Items.Add(it);
                }
                foreach (var f in dir.GetFiles())
                {
                    string tn;
                    int ii = icons.FileIndex(f.Name, out tn);
                    var it = new ListViewItem(new string[] { f.Name, FmtSize(f.Length), tn });
                    it.Tag = f.FullName;
                    it.ImageIndex = ii;
                    lvLocal.Items.Add(it);
                }
            }
            catch (Exception ex)
            {
                SetStatus("Local error: " + ex.Message);
            }
        }

        void LocalUp()
        {
            try
            {
                var parent = Directory.GetParent(txtLocalPath.Text);
                if (parent != null) NavigateLocal(parent.FullName, true);
            }
            catch { }   // no valid path in the box: stay where we are
        }

        void OnLocalActivate(object sender, EventArgs e)
        {
            if (lvLocal.SelectedItems.Count == 0) return;
            string tag = lvLocal.SelectedItems[0].Tag as string;
            if (tag == null) return;
            if (Directory.Exists(tag)) { NavigateLocal(tag, true); return; }
            // files open with their Windows association, like Explorer
            try { Process.Start(tag); }
            catch (Exception ex) { SetStatus("open failed: " + ex.Message); }
        }

        List<string> SelectedLocalPaths()
        {
            var list = new List<string>();
            foreach (ListViewItem it in lvLocal.SelectedItems)
            {
                string p = it.Tag as string;
                if (p != null && it.Text != "..") list.Add(p);
            }
            return list;
        }

        // ------------------------------------------------ device pane
        string CurDevDir()
        {
            string p = txtDevPath.Text.Trim();
            if (!p.StartsWith("/")) p = "/" + p;
            return p.TrimEnd('/');
        }

        void NavigateDevice(string path, bool push)
        {
            if (busy) return;
            if (!path.StartsWith("/")) path = "/" + path;
            if (path.Length > 1) path = path.TrimEnd('/');
            txtDevPath.Text = path;
            if (push) PushHist(devHist, ref devIdx, path);
            UpdateNavButtons();
            SetBusy(true, "ls " + path);
            var t = new Thread(delegate ()
            {
                string outp, err;
                // Trailing slash: ls then lists a symlinked dir's contents
                // (/sdcard is a link on Android) instead of the link itself.
                int code = RunAdb(Sh("ls -la " + ShQ(path == "/" ? "/" : path + "/")), out outp, out err);
                var entries = ParseLs(outp, path);
                BeginInvoke(new Action(delegate
                {
                    try
                    {
                        lvDev.Items.Clear();
                        if (path != "/")
                        {
                            var up = new ListViewItem(new string[] { "..", "", icons.FolderType });
                            up.Tag = new DevEntry { IsDir = true, FullPath = ParentDir(path), Name = ".." };
                            up.ImageIndex = 0;
                            lvDev.Items.Add(up);
                        }
                        foreach (var de in entries)
                        {
                            // tn must be assigned on both paths or csc rejects it (CS0165)
                            string tn;
                            int ii;
                            if (de.IsDir) { ii = 0; tn = icons.FolderType; }
                            else { ii = icons.FileIndex(de.Name, out tn); }
                            var it = new ListViewItem(new string[] {
                                de.Name, de.IsDir ? "" : FmtSize(de.Size), tn });
                            it.Tag = de;
                            it.ImageIndex = ii;
                            lvDev.Items.Add(it);
                        }
                        SetBusy(false, code == 0 ? "" : "adb: " + err.Trim());
                    }
                    catch (Exception ex)
                    {
                        // odd ls output must degrade to a status line, not a crash dialog
                        SetBusy(false, "listing error: " + ex.Message);
                    }
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        static string ParentDir(string path)
        {
            string p = path.TrimEnd('/');
            int i = p.LastIndexOf('/');
            if (i <= 0) return "/";
            return p.Substring(0, i);
        }

        void DeviceUp()
        {
            NavigateDevice(ParentDir(CurDevDir()), true);
        }

        void OnDevActivate(object sender, EventArgs e)
        {
            if (lvDev.SelectedItems.Count == 0) return;
            var de = lvDev.SelectedItems[0].Tag as DevEntry;
            if (de != null && de.IsDir) NavigateDevice(de.FullPath, true);
        }

        List<string> SelectedDevPaths()
        {
            var list = new List<string>();
            foreach (ListViewItem it in lvDev.SelectedItems)
            {
                var de = it.Tag as DevEntry;
                if (de != null && de.Name != "..") list.Add(de.FullPath);
            }
            return list;
        }

        // `ls -la` lines look like:
        //   drwxrwx--x 14 root sdcard_rw 4096 2026-10-01 09:12 Android
        //   -rw-rw----  1 root sdcard_rw 5231 2026-09-30 18:04 note.txt
        List<DevEntry> ParseLs(string outp, string basePath)
        {
            var list = new List<DevEntry>();
            using (var sr = new StringReader(outp))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line.Length == 0 || line.StartsWith("total ")) continue;
                    var parts = line.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 8) continue;
                    // name may contain spaces: everything after the time field
                    int nameIdx = 7;
                    string name = string.Join(" ", parts, nameIdx, parts.Length - nameIdx);
                    // strip control bytes (ANSI color, stray escapes) - Windows
                    // path APIs reject them and the shell can emit them
                    var clean = new StringBuilder(name.Length);
                    foreach (char c in name) if (c >= ' ') clean.Append(c);
                    name = clean.ToString().Trim();
                    if (name == "." || name == ".." || name.Length == 0) continue;
                    // symlink "a -> b": keep the link name only, tolerate odd spacing
                    int arrow = name.IndexOf("->");
                    if (arrow > 0) name = name.Substring(0, arrow).TrimEnd();
                    if (name.Length == 0) continue;
                    long size = 0;
                    long.TryParse(parts[4], out size);
                    // symlinks on Android almost always point to directories
                    // (/sdcard, /storage/emulated/0) - show them as folders
                    bool isDir = line.StartsWith("d") || line.StartsWith("l");
                    list.Add(new DevEntry
                    {
                        Name = name,
                        IsDir = isDir,
                        Size = size,
                        FullPath = (basePath == "/" ? "" : basePath) + "/" + name,
                        Date = parts[5] + " " + parts[6]
                    });
                }
            }
            list.Sort(delegate (DevEntry a, DevEntry b)
            {
                if (a.IsDir != b.IsDir) return a.IsDir ? -1 : 1;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        // ------------------------------------------------ context menus
        // right-click selects the item under the cursor first, like Explorer
        MouseEventHandler SelectOnRightClick(ListView lv)
        {
            return delegate (object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Right) return;
                var hit = lv.GetItemAt(e.X, e.Y);
                if (hit != null && !hit.Selected)
                {
                    lv.SelectedItems.Clear();
                    hit.Selected = true;
                }
            };
        }

        ContextMenuStrip BuildLocalMenu()
        {
            var m = new ContextMenuStrip();
            m.Items.Add("Open", null, delegate { OnLocalActivate(null, EventArgs.Empty); });
            m.Items.Add("Upload (push)", null, delegate { StartPush(); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("New folder...", null, delegate { NewFolderLocal(); });
            m.Items.Add("Copy path", null, delegate { CopyPaths(SelectedLocalPaths()); });
            m.Items.Add("Delete...", null, delegate { DeleteLocal(); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Refresh", null, delegate { NavigateLocal(txtLocalPath.Text, false); });
            return m;
        }

        ContextMenuStrip BuildDevMenu()
        {
            var m = new ContextMenuStrip();
            m.Items.Add("Open", null, delegate { OnDevActivate(null, EventArgs.Empty); });
            m.Items.Add("Download (pull)", null, delegate { StartPull(); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("New folder...", null, delegate { NewFolderDevice(); });
            m.Items.Add("Copy path", null, delegate { CopyPaths(SelectedDevPaths()); });
            m.Items.Add("Delete...", null, delegate { DeleteDevice(); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Refresh", null, delegate { NavigateDevice(txtDevPath.Text, false); });
            return m;
        }

        void CopyPaths(List<string> paths)
        {
            if (paths.Count == 0) return;
            try { Clipboard.SetText(string.Join(Environment.NewLine, paths)); }
            catch (Exception ex) { SetStatus("Could not copy to the clipboard: " + ex.Message); }
        }

        // Minimal text prompt - WinForms has none built in.
        static bool Prompt(string title, string label, out string value)
        {
            value = null;
            var f = new Form
            {
                Text = title, Width = 400, Height = 150,
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false, MinimizeBox = false
            };
            var lbl = new Label { Text = label, Left = 12, Top = 12, Width = 360 };
            var tb = new TextBox { Left = 12, Top = 36, Width = 360 };
            var ok = new Button { Text = "OK", Left = 208, Top = 70, Width = 80, DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "Cancel", Left = 294, Top = 70, Width = 80, DialogResult = DialogResult.Cancel };
            f.Controls.Add(lbl);
            f.Controls.Add(tb);
            f.Controls.Add(ok);
            f.Controls.Add(cancel);
            f.AcceptButton = ok;
            f.CancelButton = cancel;
            if (f.ShowDialog() != DialogResult.OK) return false;
            value = tb.Text.Trim();
            return value.Length > 0;
        }

        static bool ValidName(string name)
        {
            return name.Length > 0 && name.IndexOfAny(new char[] { '/', '\\' }) < 0;
        }

        void NewFolderLocal()
        {
            string name;
            if (!Prompt("New folder", "Folder name:", out name) || !ValidName(name)) return;
            try
            {
                Directory.CreateDirectory(Path.Combine(txtLocalPath.Text, name));
                NavigateLocal(txtLocalPath.Text, false);
            }
            catch (Exception ex) { SetStatus("mkdir failed: " + ex.Message); }
        }

        void NewFolderDevice()
        {
            string name;
            if (!Prompt("New folder on device", "Folder name:", out name) || !ValidName(name)) return;
            string dir = CurDevDir() + "/" + name;
            SetBusy(true, "mkdir " + name);
            var t = new Thread(delegate ()
            {
                string outp, err;
                int code = RunAdb(Sh("mkdir " + ShQ(dir)), out outp, out err);
                BeginInvoke(new Action(delegate
                {
                    SetBusy(false, code == 0 ? "" : "mkdir failed: " + err.Trim());
                    NavigateDevice(txtDevPath.Text, false);
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        void DeleteLocal()
        {
            var paths = SelectedLocalPaths();
            if (paths.Count == 0) return;
            if (MessageBox.Show("Delete " + paths.Count + " local item(s)? This cannot be undone.",
                "Delete", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            int failed = 0;
            foreach (string p in paths)
            {
                try
                {
                    if (Directory.Exists(p)) Directory.Delete(p, true);
                    else File.Delete(p);
                }
                catch { failed++; }
            }
            SetStatus(failed == 0 ? "deleted" : failed + " item(s) could not be deleted");
            NavigateLocal(txtLocalPath.Text, false);
        }

        void DeleteDevice()
        {
            var paths = SelectedDevPaths();
            if (paths.Count == 0 || busy) return;
            if (MessageBox.Show("Delete " + paths.Count + " item(s) from the device? This cannot be undone.",
                "Delete on device", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            SetBusy(true, "deleting " + paths.Count + " item(s)");
            var t = new Thread(delegate ()
            {
                int failed = 0;
                foreach (string p in paths)
                {
                    string outp, err;
                    if (RunAdb(Sh("rm -rf " + ShQ(p)), out outp, out err) != 0) failed++;
                }
                int f = failed;
                BeginInvoke(new Action(delegate
                {
                    SetBusy(false, f == 0 ? "deleted" : f + " item(s) could not be deleted");
                    NavigateDevice(txtDevPath.Text, false);
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        // ------------------------------------------------ drag-out to Explorer
        // Explorer needs a real file at drop time. Pulling before the drag
        // blocked the window, so the drag carries an empty marker file instead.
        // Watchers on the local drives see where Explorer copies the marker;
        // the real pull then runs into that folder in the background.
        readonly List<FileSystemWatcher> dropWatchers = new List<FileSystemWatcher>();
        int dropHandled;   // 0 = waiting, 1 = taken (Interlocked)
        int dropGen;       // drag generation, so an old timeout cannot stop a new drag

        string MakeDropMarker()
        {
            if (tempDir == null)
                tempDir = Path.Combine(Path.GetTempPath(), "scrcpy-gui-drag");
            Directory.CreateDirectory(tempDir);
            string name = "scrcpy-drop-" + Guid.NewGuid().ToString("N").Substring(0, 12) + ".tmp";
            string path = Path.Combine(tempDir, name);
            File.WriteAllBytes(path, new byte[0]);
            return path;
        }

        void WatchForDrop(string markerName, List<string> devPaths, Dictionary<string, long> sizes)
        {
            StopDropWatch();
            dropHandled = 0;
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady) continue;
                    if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) continue;
                    var w = new FileSystemWatcher(d.RootDirectory.FullName, markerName);
                    w.IncludeSubdirectories = true;
                    w.NotifyFilter = NotifyFilters.FileName;
                    w.InternalBufferSize = 65536;
                    FileSystemEventHandler h = delegate (object s, FileSystemEventArgs e)
                    {
                        if (tempDir != null && e.FullPath.StartsWith(tempDir, StringComparison.OrdinalIgnoreCase)) return;
                        if (Interlocked.Exchange(ref dropHandled, 1) != 0) return;
                        string target = Path.GetDirectoryName(e.FullPath);
                        string marker = e.FullPath;
                        UI(delegate ()
                        {
                            StopDropWatch();
                            DeleteSoon(marker);
                            StartPull(devPaths, target, sizes);
                        });
                    };
                    w.Created += h;
                    w.Renamed += delegate (object s, RenamedEventArgs e) { h(s, e); };
                    w.EnableRaisingEvents = true;
                    dropWatchers.Add(w);
                }
                catch { }   // an unwatchable drive must not block the others
            }
        }

        void StopDropWatch()
        {
            foreach (var w in dropWatchers)
            {
                try { w.EnableRaisingEvents = false; w.Dispose(); }
                catch { }   // the watcher is dropped either way
            }
            dropWatchers.Clear();
        }

        // Explorer may still hold the marker for a moment after copying it.
        static void DeleteSoon(string path)
        {
            var t = new Thread(delegate ()
            {
                for (int i = 0; i < 20; i++)
                {
                    try
                    {
                        if (File.Exists(path)) File.Delete(path);
                        return;
                    }
                    catch { Thread.Sleep(250); }
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        // ------------------------------------------------ transfer queue
        // Every pull/push request is appended to one queue. Up to ParallelXfers
        // adb processes drain it; requests made while it runs simply join it.
        // Progress is measured on the receiving side (bytes actually landed).
        class XferItem
        {
            public string Verb, Src, Name, Dest, DestPath, Error;
            public bool IsDir, Renamed;
            public long Size = -1;          // -1 = not known yet
            public volatile int State;      // 0 queued, 1 running, 2 done, 3 failed
        }

        const int ParallelXfers = 3;
        volatile bool xferBusy, cancelXfer;
        readonly List<Process> activeProcs = new List<Process>();
        readonly List<XferItem> xferItems = new List<XferItem>();   // current session, under xferLock
        readonly object xferLock = new object();
        int xferNext;           // index of the next queued item, under xferLock
        int measuring;          // batches still being sized before joining the queue
        Thread xferRunner;      // null when the queue is idle, under xferLock

        // path -> size from the device listing; -1 marks a folder
        Dictionary<string, long> DevSizesFor(List<string> paths)
        {
            var want = new HashSet<string>(paths);
            var map = new Dictionary<string, long>();
            foreach (ListViewItem it in lvDev.Items)
            {
                var de = it.Tag as DevEntry;
                if (de == null || !want.Contains(de.FullPath)) continue;
                map[de.FullPath] = de.IsDir ? -1 : de.Size;
            }
            return map;
        }

        void StartPull() { StartPull(SelectedDevPaths()); }

        void StartPull(List<string> devPaths)
        {
            StartPull(devPaths, txtLocalPath.Text, DevSizesFor(devPaths));
        }

        void StartPull(List<string> devPaths, string dest, Dictionary<string, long> sizes)
        {
            if (devPaths.Count == 0) return;
            if (!Directory.Exists(dest)) { SetStatus("Local folder does not exist: " + dest); return; }
            Enqueue("pull", devPaths, dest, sizes);
        }

        void StartPush() { StartPush(SelectedLocalPaths()); }

        void StartPush(List<string> localPaths)
        {
            if (localPaths.Count == 0 || serial == null) return;   // also reached from the local pane
            Enqueue("push", localPaths, CurDevDir(), null);
        }

        void CancelXfer()
        {
            if (!xferBusy) return;
            cancelXfer = true;
            lock (activeProcs)
            {
                foreach (var p in activeProcs)
                {
                    try { if (!p.HasExited) p.Kill(); }
                    catch { }   // ended between the check and the kill
                }
            }
            SetStatus("cancelling...");
        }

        // Size the batch off the UI thread, then append it to the queue.
        void Enqueue(string verb, List<string> sources, string dest, Dictionary<string, long> sizes)
        {
            bool pull = verb == "pull";
            var batch = new List<XferItem>();
            foreach (string src in sources)
            {
                var it = new XferItem { Verb = verb, Src = src, Dest = dest, Name = NameOf(src) };
                it.DestPath = pull ? Path.Combine(dest, it.Name) : dest + "/" + it.Name;
                long sz;
                if (sizes != null && sizes.TryGetValue(src, out sz))
                {
                    if (sz < 0) it.IsDir = true;
                    else it.Size = sz;
                }
                else if (!pull) it.IsDir = Directory.Exists(src);
                batch.Add(it);
            }
            Interlocked.Increment(ref measuring);
            SetStatus((xferBusy ? "queued: " : verb + ": preparing ") + batch.Count + " item(s)");
            var t = new Thread(delegate ()
            {
                foreach (var it in batch)
                    if (it.Size < 0) it.Size = pull ? RemoteSize(it.Src, it.IsDir) : LocalSize(it.Src);
                var accepted = ResolveConflicts(pull, batch, dest);
                int skipped = batch.Count - accepted.Count;
                if (accepted.Count == 0)
                    UI(delegate () { if (!xferBusy) SetStatus("nothing to transfer: " + skipped + " item(s) skipped"); });
                lock (xferLock)
                {
                    xferItems.AddRange(accepted);
                    Interlocked.Decrement(ref measuring);
                    if (accepted.Count > 0 && xferRunner == null)
                    {
                        xferRunner = new Thread(new ThreadStart(RunQueue));
                        xferRunner.IsBackground = true;
                        xferRunner.Start();
                    }
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        // ------------------------------------------------ name conflicts
        // Runs on the sizing thread before a batch joins the queue. Every item
        // whose name already exists at the destination gets a prompt (size and
        // date of both sides); "apply to all" reuses the answer for the batch.
        // Drags to Windows Explorer land here too: they become pulls.
        List<XferItem> ResolveConflicts(bool pull, List<XferItem> batch, string dest)
        {
            var result = new List<XferItem>();
            var remoteCache = new Dictionary<string, Dictionary<string, DevEntry>>();
            Dictionary<string, DevEntry> destRemote = pull ? null : RemoteDir(dest, remoteCache);
            var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // names taken by this batch
            int sticky = -1;    // apply-to-all answer: 0 overwrite, 1 skip, 2 rename
            for (int i = 0; i < batch.Count; i++)
            {
                if (cancelXfer) break;
                var it = batch[i];
                bool exists = pull
                    ? File.Exists(it.DestPath) || Directory.Exists(it.DestPath)
                    : destRemote.ContainsKey(it.Name);
                exists = exists || reserved.Contains(it.Name);
                if (!exists)
                {
                    reserved.Add(it.Name);
                    result.Add(it);
                    continue;
                }

                int choice = sticky;
                if (choice < 0)
                {
                    long exSize, inSize = it.Size;
                    string exDate, inDate;
                    if (pull)
                    {
                        exSize = LocalSize(it.DestPath);
                        exDate = LocalDate(it.DestPath);
                        DevEntry src = RemoteEntry(it.Src, remoteCache);
                        inDate = src != null ? src.Date : "";
                    }
                    else
                    {
                        DevEntry ex;
                        if (destRemote.TryGetValue(it.Name, out ex))
                        {
                            exSize = ex.IsDir ? RemoteSize(it.DestPath, true) : ex.Size;
                            exDate = ex.Date;
                        }
                        else { exSize = -1; exDate = ""; }
                        inDate = LocalDate(it.Src);
                    }
                    // dates share the yyyy-MM-dd HH:mm format, so they compare as text
                    int cmp = exDate.Length == 16 && inDate.Length == 16 ? string.CompareOrdinal(exDate, inDate) : 0;
                    string exInfo = Describe(exSize, exDate) + (cmp > 0 ? "   (newer)" : "");
                    string inInfo = Describe(inSize, inDate) + (cmp < 0 ? "   (newer)" : "");
                    int remaining = batch.Count - i - 1;
                    bool applyAll = false;
                    int c = 1;
                    try
                    {
                        Invoke(new Action(delegate ()
                        {
                            c = AskConflict(it.Name, it.IsDir, pull, exInfo, inInfo, remaining, out applyAll);
                        }));
                    }
                    catch { c = 1; }    // window closed mid-prompt: skip
                    choice = c;
                    if (applyAll) sticky = c;
                }

                if (choice == 1) continue;                  // skip
                if (choice == 2)                            // rename: "name (1).ext"
                {
                    string newName = MakeUnique(it.Name, it.IsDir, delegate (string n)
                    {
                        if (reserved.Contains(n)) return true;
                        if (pull) return File.Exists(Path.Combine(dest, n)) || Directory.Exists(Path.Combine(dest, n));
                        return destRemote.ContainsKey(n);
                    });
                    it.Name = newName;
                    it.DestPath = pull ? Path.Combine(dest, newName) : dest + "/" + newName;
                    it.Renamed = true;
                }
                reserved.Add(it.Name);
                result.Add(it);                             // overwrite or renamed
            }
            return result;
        }

        static string MakeUnique(string name, bool isDir, Func<string, bool> taken)
        {
            string stem = name, ext = "";
            int dot = name.LastIndexOf('.');
            if (!isDir && dot > 0) { stem = name.Substring(0, dot); ext = name.Substring(dot); }
            for (int n = 1; n < 10000; n++)
            {
                string cand = stem + " (" + n + ")" + ext;
                if (!taken(cand)) return cand;
            }
            return stem + " (" + Guid.NewGuid().ToString("N").Substring(0, 6) + ")" + ext;
        }

        // One ls per device folder per batch: name -> entry (size and date).
        Dictionary<string, DevEntry> RemoteDir(string dir, Dictionary<string, Dictionary<string, DevEntry>> cache)
        {
            Dictionary<string, DevEntry> map;
            if (cache.TryGetValue(dir, out map)) return map;
            map = new Dictionary<string, DevEntry>();
            try
            {
                string outp, err;
                RunAdb(Sh("ls -la " + ShQ(dir == "/" ? "/" : dir.TrimEnd('/') + "/")), out outp, out err);
                foreach (var de in ParseLs(outp, dir == "/" ? "/" : dir.TrimEnd('/')))
                    map[de.Name] = de;
            }
            catch { }   // only when adb cannot start: the transfer cannot start it either, so nothing is overwritten
            cache[dir] = map;
            return map;
        }

        DevEntry RemoteEntry(string path, Dictionary<string, Dictionary<string, DevEntry>> cache)
        {
            DevEntry de;
            return RemoteDir(ParentDir(path), cache).TryGetValue(NameOf(path), out de) ? de : null;
        }

        static string LocalDate(string path)
        {
            try
            {
                if (File.Exists(path)) return File.GetLastWriteTime(path).ToString("yyyy-MM-dd HH:mm");
                if (Directory.Exists(path)) return Directory.GetLastWriteTime(path).ToString("yyyy-MM-dd HH:mm");
            }
            catch { }   // the conflict dialog shows the date blank
            return "";
        }

        static string Describe(long size, string date)
        {
            return (size >= 0 ? FmtSize(size) : "size unknown")
                + (date.Length > 0 ? ", modified " + date : "");
        }

        // 0 overwrite, 1 skip, 2 rename. Esc = skip.
        int AskConflict(string name, bool isDir, bool pull, string existing, string incoming,
                        int remaining, out bool applyAll)
        {
            var f = new Form
            {
                Text = isDir ? "Folder already exists" : "File already exists",
                Width = 560, Height = 250,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false
            };
            var lbl = new Label
            {
                Left = 12, Top = 12, Width = 520, Height = 36, AutoEllipsis = true,
                Text = (isDir ? "A folder" : "A file") + " named \"" + name + "\" already exists "
                    + (pull ? "in the local folder." : "in the device folder.")
                    + (isDir ? " Overwrite merges the folders." : "")
            };
            var bold = new Font(lbl.Font, FontStyle.Bold);
            var lblEx = new Label { Left = 12, Top = 56, Width = 90, Text = "Existing:", Font = bold };
            var valEx = new Label { Left = 104, Top = 56, Width = 428, Text = existing, AutoEllipsis = true };
            var lblIn = new Label { Left = 12, Top = 80, Width = 90, Text = "Incoming:", Font = bold };
            var valIn = new Label { Left = 104, Top = 80, Width = 428, Text = incoming, AutoEllipsis = true };
            var chk = new CheckBox
            {
                Left = 12, Top = 112, Width = 520,
                Text = "Apply to all conflicts in this transfer"
                    + (remaining > 0 ? " (" + remaining + " more item(s) to check)" : ""),
                Enabled = remaining > 0
            };
            var btnOver = new Button { Text = "Overwrite", Left = 196, Top = 160, Width = 105, DialogResult = DialogResult.Yes };
            var btnRen = new Button { Text = "Rename", Left = 309, Top = 160, Width = 105, DialogResult = DialogResult.Retry };
            var btnSkip = new Button { Text = "Skip", Left = 422, Top = 160, Width = 105, DialogResult = DialogResult.No };
            f.Controls.AddRange(new Control[] { lbl, lblEx, valEx, lblIn, valIn, chk, btnOver, btnRen, btnSkip });
            // Enter presses the FOCUSED button in WinForms, not AcceptButton,
            // so Skip must hold focus and lead the tab order.
            btnSkip.TabIndex = 0;
            btnRen.TabIndex = 1;
            btnOver.TabIndex = 2;
            chk.TabIndex = 3;
            f.AcceptButton = btnSkip;
            f.CancelButton = btnSkip;
            f.ActiveControl = btnSkip;
            f.Shown += delegate { btnSkip.Focus(); };
            var r = f.ShowDialog(this);
            applyAll = chk.Checked;
            f.Dispose();
            bold.Dispose();
            if (r == DialogResult.Yes) return 0;
            if (r == DialogResult.Retry) return 2;
            return 1;
        }

        void XferWorker()
        {
            while (!cancelXfer)
            {
                XferItem it;
                lock (xferLock)
                {
                    if (xferNext >= xferItems.Count) return;
                    it = xferItems[xferNext++];
                }
                it.State = 1;
                string tail;
                // renamed: target the new full path; otherwise the folder (a folder
                // target that already exists would nest a directory inside itself)
                string target = it.Renamed ? it.DestPath : it.Dest;
                // -a: pull keeps the device file's modification time instead of stamping
                // the copy time, so conflict dates compare real ages
                string opts = it.Verb == "pull" ? " -a" : "";
                int code = RunAdbStream(it.Verb + opts + " " + Arg(it.Src) + " " + Arg(target), out tail);
                if (code == 0) it.State = 2;
                else { it.Error = cancelXfer ? "cancelled" : LastLine(tail); it.State = 3; }
            }
        }

        // Owns one queue session: starts workers, reports progress, and ends
        // the session only when nothing is queued and nothing is being sized.
        void RunQueue()
        {
            cancelXfer = false;
            UI(delegate () { SetXfer(true); });
            var clock = Stopwatch.StartNew();
            var workers = new List<Thread>();
            long lastBytes = 0;
            double lastT = 0, speed = 0;
            while (true)
            {
                // keep ParallelXfers workers alive while items are queued
                lock (xferLock)
                {
                    workers.RemoveAll(delegate (Thread w) { return !w.IsAlive; });
                    int queued = xferItems.Count - xferNext;
                    while (!cancelXfer && workers.Count < ParallelXfers && queued > workers.Count)
                    {
                        var wt = new Thread(new ThreadStart(XferWorker));
                        wt.IsBackground = true;
                        wt.Start();
                        workers.Add(wt);
                    }
                    if (workers.Count == 0 && (queued == 0 || cancelXfer) && (measuring == 0 || cancelXfer))
                    {
                        FinishSession(xferItems.ToArray(), clock.Elapsed.TotalSeconds);
                        xferItems.Clear();
                        xferNext = 0;
                        xferRunner = null;
                        return;
                    }
                }

                XferItem[] items;
                lock (xferLock) items = xferItems.ToArray();
                long total = 0, doneBytes = 0;
                int nDone = 0, nFail = 0, nQueued = 0;
                var running = new List<string>();
                foreach (var it in items)
                {
                    total += Math.Max(0, it.Size);
                    if (it.State == 2) { doneBytes += Math.Max(0, it.Size); nDone++; }
                    else if (it.State == 3) nFail++;
                    else if (it.State == 0) nQueued++;
                    else
                    {
                        long cur = it.Verb == "pull" ? LocalSize(it.DestPath) : RemoteSize(it.DestPath, it.IsDir);
                        if (it.Size >= 0 && cur > it.Size) cur = it.Size;
                        doneBytes += cur;
                        running.Add(it.Name);
                    }
                }
                double now = clock.Elapsed.TotalSeconds;
                if (now - lastT >= 0.3)
                {
                    double inst = (doneBytes - lastBytes) / (now - lastT);
                    speed = speed <= 0 ? inst : speed * 0.6 + inst * 0.4;
                    lastBytes = doneBytes;
                    lastT = now;
                }
                int permille = total > 0
                    ? (int)Math.Min(1000, doneBytes * 1000 / total)
                    : (nDone + nFail) * 1000 / Math.Max(1, items.Length);
                double eta = speed > 1 && total > doneBytes ? (total - doneBytes) / speed : -1;
                string msg = (nDone + nFail) + "/" + items.Length + " done"
                    + (nQueued > 0 ? ", " + nQueued + " queued" : "")
                    + " | " + string.Join(", ", running.ToArray())
                    + " | " + FmtSize(doneBytes) + " / " + FmtSize(total)
                    + " | " + FmtSize((long)Math.Max(0, speed)) + "/s"
                    + (eta >= 0 ? " | " + FmtTime(eta) + " left" : "");
                UI(delegate ()
                {
                    barXfer.Value = Math.Max(0, Math.Min(1000, permille));
                    SetStatus(msg);
                });
                Thread.Sleep(400);
            }
        }

        // Called under xferLock, so a new session's SetXfer(true) is queued
        // to the UI thread after this session's SetXfer(false).
        void FinishSession(XferItem[] items, double secs)
        {
            secs = Math.Max(0.001, secs);
            long landed = 0;
            int ok = 0, failed = 0;
            string firstErr = null;
            bool anyPull = false, anyPush = false;
            var pullDests = new List<string>();
            foreach (var it in items)
            {
                if (it.State == 2)
                {
                    ok++;
                    landed += Math.Max(0, it.Size);
                    if (it.Verb == "pull") { anyPull = true; pullDests.Add(it.Dest); }
                    else anyPush = true;
                }
                else
                {
                    failed++;
                    if (firstErr == null) firstErr = it.Name + ": " + (it.Error ?? "cancelled");
                }
            }
            bool cancelled = cancelXfer;
            int total = items.Length;
            UI(delegate ()
            {
                SetXfer(false);
                string avg = FmtSize((long)(landed / secs)) + "/s";
                if (cancelled)
                    SetStatus("cancelled: " + ok + " of " + total + " item(s) done");
                else if (failed == 0)
                    SetStatus("complete: " + ok + " item(s), " + FmtSize(landed)
                        + " in " + FmtTime(secs) + " (" + avg + ")");
                else
                    SetStatus(ok + " ok, " + failed + " failed - " + firstErr);
                // refresh whichever pane received files
                if (anyPull)
                {
                    string here = Path.GetFullPath(txtLocalPath.Text).TrimEnd('\\');
                    foreach (string d in pullDests)
                    {
                        if (string.Equals(Path.GetFullPath(d).TrimEnd('\\'), here, StringComparison.OrdinalIgnoreCase))
                        {
                            NavigateLocal(txtLocalPath.Text, false);
                            break;
                        }
                    }
                }
                if (anyPush) NavigateDevice(txtDevPath.Text, false);
            });
        }

        // Bytes of a device file (stat) or folder (du, KB granularity). 0 if absent.
        long RemoteSize(string path, bool isDir)
        {
            try
            {
                string outp, err;
                if (isDir)
                {
                    RunAdb(Sh("du -sk " + ShQ(path.TrimEnd('/') + "/")), out outp, out err);
                    var m = Regex.Match(outp, @"^\s*(\d+)");
                    return m.Success ? long.Parse(m.Groups[1].Value) * 1024 : 0;
                }
                RunAdb(Sh("stat -c %s " + ShQ(path)), out outp, out err);
                long v;
                return long.TryParse(outp.Trim(), out v) ? v : 0;
            }
            catch { return 0; }
        }

        // Bytes of a local file or folder tree. 0 if absent.
        static long LocalSize(string path)
        {
            try
            {
                if (File.Exists(path)) return new FileInfo(path).Length;
                if (!Directory.Exists(path)) return 0;
                long sum = 0;
                foreach (string f in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                {
                    try { sum += new FileInfo(f).Length; }
                    catch { }   // a vanished or unreadable file is left out of the size shown
                }
                return sum;
            }
            catch { return 0; }
        }

        static string LastLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return "adb error";
            var lines = s.Trim().Split(new char[] { '\n' });
            return lines[lines.Length - 1].Trim();
        }

        static string FmtTime(double s)
        {
            if (s < 0 || double.IsInfinity(s) || double.IsNaN(s)) return "?";
            var ts = TimeSpan.FromSeconds(s);
            if (ts.TotalHours >= 1)
                return string.Format("{0}:{1:00}:{2:00}", (int)ts.TotalHours, ts.Minutes, ts.Seconds);
            return string.Format("{0}:{1:00}", ts.Minutes, ts.Seconds);
        }

        // Marshal to the UI thread; silently dropped once the window is gone.
        void UI(Action a)
        {
            try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); }
            catch { }   // window closed: nothing to update
        }

        // File or folder name from either a Windows or a device path.
        static string NameOf(string path)
        {
            string p = path.TrimEnd('/', '\\');
            int i = p.LastIndexOfAny(new char[] { '/', '\\' });
            return i >= 0 ? p.Substring(i + 1) : p;
        }

        // Run adb and collect its output. adb writes progress as
        // carriage-return updates during big transfers, so split on \r and \n.
        int RunAdbStream(string args, out string tail)
        {
            var psi = new ProcessStartInfo
            {
                FileName = adbPath,
                Arguments = "-s \"" + serial + "\" " + args,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            var all = new StringBuilder();
            object sync = new object();
            if (cancelXfer) { tail = "cancelled"; return -1; }
            // A failed start is returned, not thrown: this runs on a worker thread,
            // where an exception nothing catches closes the app (#29).
            Process p;
            try { p = Process.Start(psi); }
            catch (Exception ex) { tail = "adb could not start: " + ex.Message; return -1; }
            using (p)
            {
                lock (activeProcs) activeProcs.Add(p);
                var t1 = new Thread(delegate () { Drain(p.StandardOutput, all, sync); });
                var t2 = new Thread(delegate () { Drain(p.StandardError, all, sync); });
                t1.IsBackground = true;
                t2.IsBackground = true;
                t1.Start();
                t2.Start();
                p.WaitForExit();
                t1.Join();
                t2.Join();
                lock (activeProcs) activeProcs.Remove(p);
                tail = all.ToString();
                return p.ExitCode;
            }
        }

        static void Drain(StreamReader r, StringBuilder all, object sync)
        {
            var cur = new StringBuilder();
            int ch;
            while ((ch = r.Read()) >= 0)
            {
                char c = (char)ch;
                if (c == '\r' || c == '\n')
                {
                    if (cur.Length == 0) continue;
                    string s = cur.ToString();
                    cur.Length = 0;
                    lock (sync) { all.AppendLine(s); }
                }
                else cur.Append(c);
            }
            if (cur.Length > 0)
            {
                string s = cur.ToString();
                lock (sync) { all.AppendLine(s); }
            }
        }

        // ------------------------------------------------ adb plumbing
        // adb joins everything after "shell" with spaces and hands the result
        // to the device shell, so quotes around a single path never arrive:
        // a name with a space would reach rm/ls/mkdir as two paths. The whole
        // device command therefore travels as ONE adb argument (Arg), with
        // each path single-quoted for the device shell (ShQ) - which also
        // keeps $, backticks and the like literal.
        static string ShQ(string path)
        {
            return "'" + path.Replace("'", "'\\''") + "'";
        }

        static string Sh(string deviceCommand)
        {
            return "shell " + Arg(deviceCommand);
        }

        // One process argument, quoted by the Windows command-line rules
        // (backslashes double only before a quote).
        static string Arg(string a)
        {
            var sb = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in a)
            {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') { sb.Append('\\', slashes * 2 + 1); sb.Append('"'); }
                else { sb.Append('\\', slashes); sb.Append(c); }
                slashes = 0;
            }
            sb.Append('\\', slashes * 2);
            sb.Append('"');
            return sb.ToString();
        }

        int RunAdb(string args, out string stdout, out string stderr)
        {
            var psi = new ProcessStartInfo
            {
                FileName = adbPath,
                Arguments = "-s \"" + serial + "\" " + args,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            // A failed start is returned, not thrown: callers run on worker threads,
            // where an exception nothing catches closes the app (#29).
            Process p;
            try { p = Process.Start(psi); }
            catch (Exception ex) { stdout = ""; stderr = "adb could not start: " + ex.Message; return -1; }
            using (p)
            {
                // Drain stderr on its own thread: reading the two pipes one
                // after the other deadlocks once the unread one fills up.
                string errText = "";
                // Cannot fail in practice (a closed pipe reads as end of stream); stderr would stay empty and the exit code still reports.
                var te = new Thread(delegate () { try { errText = p.StandardError.ReadToEnd(); } catch { } });
                te.IsBackground = true;
                te.Start();
                stdout = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                te.Join();
                stderr = errText;
                return p.ExitCode;
            }
        }

        // ------------------------------------------------ status helpers
        // Listing / mkdir / delete: status text only. Browsing stays usable
        // while a transfer runs.
        void SetBusy(bool b, string what)
        {
            busy = b;
            if (what.Length > 0 && !xferBusy) lblXfer.Text = what;
        }

        void SetXfer(bool b)
        {
            xferBusy = b;
            if (b) cancelXfer = false;
            barXfer.Value = 0;
            barXfer.Visible = b;
            btnCancel.Visible = b;
        }

        void SetStatus(string msg) { lblXfer.Text = msg; }

        static string FmtSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
            if (bytes < 1024L * 1024 * 1024) return (bytes / 1048576.0).ToString("0.0") + " MB";
            return (bytes / 1073741824.0).ToString("0.00") + " GB";
        }
    }
}
