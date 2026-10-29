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

        // USEFILEATTRIBUTES: the path is not touched on disk, so "file.zip"
        // returns the real .zip icon without that file existing.
        public static Icon Get(string path, bool isDir, out string typeName)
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
        readonly string serial;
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
        Button btnUp, btnDown;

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
        }

        // An entry in the jump-to combos (drives, common folders, device roots).
        class Place
        {
            public string Label;
            public string Path;
            public override string ToString() { return Label; }
        }

        public FileExplorerForm(string adb, string devSerial, string label)
        {
            adbPath = adb;
            serial = devSerial;
            deviceLabel = string.IsNullOrEmpty(label) ? devSerial : label;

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
                NavigateDevice("/sdcard", true);
            };
            FormClosed += delegate
            {
                // staging area for Explorer drag-out; best-effort cleanup
                try { if (tempDir != null && Directory.Exists(tempDir)) Directory.Delete(tempDir, true); }
                catch { }
            };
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
            var gbDev = new GroupBox { Text = "Device: " + deviceLabel, Dock = DockStyle.Fill };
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
            btns.Controls.Add(btnDown);
            btns.Controls.Add(btnUp);
            var statusRow = new Panel { Dock = DockStyle.Fill };
            lblXfer = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Text = "Ready" };
            barXfer = new ProgressBar { Dock = DockStyle.Right, Width = 220, Style = ProgressBarStyle.Marquee, Visible = false };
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
                // Explorer needs real local paths: pull selection to temp first.
                string[] tempPaths = PullToTemp(paths);
                if (tempPaths == null) return;   // aborted/failed - no drag starts
                var data = new DataObject();
                data.SetData("dev-paths", paths);                 // our own local pane
                data.SetData(DataFormats.FileDrop, tempPaths);    // Windows Explorer
                lvDev.DoDragDrop(data, DragDropEffects.Copy);
            };
            // device pane accepts both our own local-paths and Explorer FileDrop
            lvDev.DragEnter += delegate (object s, DragEventArgs e)
            {
                e.Effect = (e.Data.GetDataPresent("local-paths") || e.Data.GetDataPresent(DataFormats.FileDrop))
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
                if (paths != null) StartPull(paths);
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
            catch { }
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
                int code = RunAdb("shell ls -la \"" + (path == "/" ? "/" : path + "/") + "\"", out outp, out err);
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
                        FullPath = (basePath == "/" ? "" : basePath) + "/" + name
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
            catch { }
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
                int code = RunAdb("shell mkdir \"" + dir + "\"", out outp, out err);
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
                    if (RunAdb("shell rm -rf \"" + p + "\"", out outp, out err) != 0) failed++;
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

        // ------------------------------------------------ drag-out staging
        // Pull selection into a temp folder so Explorer drag-out has real paths.
        // Returns the temp paths, or null if anything failed.
        string[] PullToTemp(List<string> devPaths)
        {
            if (tempDir == null)
                tempDir = Path.Combine(Path.GetTempPath(), "scrcpy-gui-drag");
            Directory.CreateDirectory(tempDir);
            SetBusy(true, "preparing " + devPaths.Count + " item(s) for drag...");
            Refresh();   // repaint status before the blocking pull
            var result = new List<string>();
            bool ok = true;
            foreach (string src in devPaths)
            {
                string outp, err;
                int code = RunAdb("pull \"" + src + "\" \"" + tempDir + "\"", out outp, out err);
                if (code != 0)
                {
                    SetStatus("pull failed: " + Path.GetFileName(src) + " - " + err.Trim());
                    ok = false;
                    break;
                }
                result.Add(Path.Combine(tempDir, Path.GetFileName(src.TrimEnd('/'))));
            }
            SetBusy(false, ok ? "drag ready - drop on an Explorer window or the local pane" : "");
            return ok ? result.ToArray() : null;
        }

        // ------------------------------------------------ transfers
        void StartPull() { StartPull(SelectedDevPaths()); }

        void StartPull(List<string> devPaths)
        {
            if (busy || devPaths.Count == 0) return;
            string dest = txtLocalPath.Text;
            if (!Directory.Exists(dest)) { SetStatus("Local folder does not exist."); return; }
            RunXfer("pull", devPaths, dest);
        }

        void StartPush() { StartPush(SelectedLocalPaths()); }

        void StartPush(List<string> localPaths)
        {
            if (busy || localPaths.Count == 0) return;
            string destDir = CurDevDir();
            RunXfer("push", localPaths, destDir);
        }

        void RunXfer(string verb, List<string> sources, string dest)
        {
            SetBusy(true, verb + " " + sources.Count + " item(s)");
            var t = new Thread(delegate ()
            {
                int total = sources.Count;
                int done = 0, failed = 0;
                var speeds = new List<string>();
                foreach (string src in sources)
                {
                    string name = NameOf(src);
                    int idx = done + failed + 1;
                    BeginInvoke(new Action(delegate
                    {
                        SetStatus(verb + " (" + idx + "/" + total + ") " + name + " ...");
                    }));
                    string lastSummary = null;
                    string tail;
                    int code = RunAdbStream(verb + " \"" + src + "\" \"" + dest + "\"", delegate (string chunk)
                    {
                        // live percentage when adb reports it (large files)
                        var mp = Regex.Match(chunk, @"(\d+)\s?%");
                        if (mp.Success)
                        {
                            BeginInvoke(new Action(delegate
                            {
                                if (barXfer.Style != ProgressBarStyle.Continuous)
                                    barXfer.Style = ProgressBarStyle.Continuous;
                                int v;
                                if (int.TryParse(mp.Groups[1].Value, out v))
                                    barXfer.Value = Math.Min(100, Math.Max(0, v));
                                SetStatus(verb + " (" + idx + "/" + total + ") " + name
                                    + " - " + mp.Groups[1].Value + "%");
                            }));
                        }
                        // adb's final summary line holds the average speed
                        if (chunk.IndexOf("B/s") >= 0) lastSummary = chunk;
                    }, out tail);
                    string speedTxt = null;
                    var ms = Regex.Match(lastSummary ?? "", @"([\d.]+ [KMG]?B/s)");
                    if (ms.Success) speedTxt = ms.Groups[1].Value;
                    if (code == 0)
                    {
                        done++;
                        if (speedTxt != null) speeds.Add(name + " " + speedTxt);
                    }
                    else
                    {
                        failed++;
                        speeds.Add(name + " FAILED");
                    }
                    int d = done, f = failed;
                    string sp = speedTxt;
                    BeginInvoke(new Action(delegate
                    {
                        SetStatus(verb + " (" + d + "/" + total + ") " + name
                            + (sp != null ? " - " + sp : (f > 0 ? " - failed" : " - done")));
                    }));
                }
                BeginInvoke(new Action(delegate
                {
                    string detail = speeds.Count > 0 && speeds.Count <= 4
                        ? " - " + string.Join(", ", speeds) : "";
                    SetBusy(false, failed == 0
                        ? verb + " complete: " + done + " item(s)" + detail
                        : verb + ": " + done + " ok, " + failed + " failed" + detail);
                    // refresh the receiving pane
                    if (verb == "pull") NavigateLocal(txtLocalPath.Text, false);
                    else NavigateDevice(txtDevPath.Text, false);
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        // File or folder name from either a Windows or a device path.
        static string NameOf(string path)
        {
            string p = path.TrimEnd('/', '\\');
            int i = p.LastIndexOfAny(new char[] { '/', '\\' });
            return i >= 0 ? p.Substring(i + 1) : p;
        }

        // Run adb, reporting every output chunk live. adb writes progress as
        // carriage-return updates during big transfers, so split on \r and \n.
        int RunAdbStream(string args, Action<string> onChunk, out string tail)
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
            using (var p = Process.Start(psi))
            {
                var t1 = new Thread(delegate () { Drain(p.StandardOutput, onChunk, all, sync); });
                var t2 = new Thread(delegate () { Drain(p.StandardError, onChunk, all, sync); });
                t1.IsBackground = true;
                t2.IsBackground = true;
                t1.Start();
                t2.Start();
                p.WaitForExit();
                t1.Join();
                t2.Join();
                tail = all.ToString();
                return p.ExitCode;
            }
        }

        static void Drain(StreamReader r, Action<string> onChunk, StringBuilder all, object sync)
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
                    try { onChunk(s); } catch { }
                }
                else cur.Append(c);
            }
            if (cur.Length > 0)
            {
                string s = cur.ToString();
                lock (sync) { all.AppendLine(s); }
                try { onChunk(s); } catch { }
            }
        }

        // ------------------------------------------------ adb plumbing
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
            using (var p = Process.Start(psi))
            {
                stdout = p.StandardOutput.ReadToEnd();
                stderr = p.StandardError.ReadToEnd();
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        // ------------------------------------------------ status helpers
        void SetBusy(bool b, string what)
        {
            busy = b;
            if (b) { barXfer.Style = ProgressBarStyle.Marquee; barXfer.Value = 0; }
            barXfer.Visible = b;
            btnUp.Enabled = btnDown.Enabled = !b;
            UseWaitCursor = b;
            if (what.Length > 0) lblXfer.Text = what;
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
