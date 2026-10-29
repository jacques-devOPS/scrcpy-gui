// ============================================================
//  FileExplorer.cs - two-pane ADB file browser popup for scrcpy GUI
//    Left: local filesystem. Right: device filesystem via adb shell.
//    Transfers run through adb pull/push on background threads.
//  Target: .NET Framework 4.5+ (same as scrcpy-gui.cs)
//  AI generated code. Free and open source - MIT licence.
// ============================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ScrcpyGui
{
    public class FileExplorerForm : Form
    {
        readonly string adbPath;
        readonly string serial;
        readonly string deviceLabel;

        // local pane
        TextBox txtLocalPath;
        ListView lvLocal;
        // device pane
        TextBox txtDevPath;
        ListView lvDev;
        // transfer strip
        Label lblXfer;
        ProgressBar barXfer;
        Button btnUp, btnDown, btnDevUp, btnLocalUp, btnRefreshDev;

        volatile bool busy = false;
        string tempDir = null;   // staging area for drag-out to Explorer

        // One device entry parsed from `adb shell ls -la` output.
        class DevEntry
        {
            public string Name;
            public bool IsDir;
            public long Size;
            public string FullPath;
        }

        public FileExplorerForm(string adb, string devSerial, string label)
        {
            adbPath = adb;
            serial = devSerial;
            deviceLabel = string.IsNullOrEmpty(label) ? devSerial : label;

            Text = "Files - " + deviceLabel;
            Width = 980;
            Height = 560;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;

            BuildUi();
            Load += delegate
            {
                NavigateLocal(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
                NavigateDevice("/sdcard/");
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
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64f));

            // -- local group
            var gbLocal = new GroupBox { Text = "Local", Dock = DockStyle.Fill };
            txtLocalPath = new TextBox { Dock = DockStyle.Top };
            txtLocalPath.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { NavigateLocal(txtLocalPath.Text); e.SuppressKeyPress = true; }
            };
            lvLocal = MakePane();
            lvLocal.DoubleClick += OnLocalActivate;
            var localStrip = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 32, FlowDirection = FlowDirection.LeftToRight };
            btnLocalUp = MkBtn(localStrip, "Up", delegate { LocalUp(); });
            var btnLocalRef = MkBtn(localStrip, "Refresh", delegate { NavigateLocal(txtLocalPath.Text); });
            gbLocal.Controls.Add(lvLocal);
            gbLocal.Controls.Add(txtLocalPath);
            gbLocal.Controls.Add(localStrip);
            lvLocal.Dock = DockStyle.Fill;

            // -- device group
            var gbDev = new GroupBox { Text = "Device: " + deviceLabel, Dock = DockStyle.Fill };
            txtDevPath = new TextBox { Dock = DockStyle.Top, Text = "/sdcard/" };
            txtDevPath.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { NavigateDevice(txtDevPath.Text); e.SuppressKeyPress = true; }
            };
            lvDev = MakePane();
            lvDev.DoubleClick += OnDevActivate;
            var devStrip = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 32, FlowDirection = FlowDirection.LeftToRight };
            btnDevUp = MkBtn(devStrip, "Up", delegate { DeviceUp(); });
            btnRefreshDev = MkBtn(devStrip, "Refresh", delegate { NavigateDevice(txtDevPath.Text); });
            gbDev.Controls.Add(lvDev);
            gbDev.Controls.Add(txtDevPath);
            gbDev.Controls.Add(devStrip);
            lvDev.Dock = DockStyle.Fill;

            // -- transfer strip spanning both columns
            var xfer = new Panel { Dock = DockStyle.Fill };
            btnDown = new Button { Text = "<< Download (pull)", Left = 8, Top = 6, Width = 150 };
            btnUp = new Button { Text = "Upload (push) >>", Left = 166, Top = 6, Width = 150 };
            barXfer = new ProgressBar { Left = 8, Top = 36, Width = 400, Height = 20, Style = ProgressBarStyle.Marquee, Visible = false };
            lblXfer = new Label { Left = 324, Top = 10, Width = 640, Text = "Ready" };
            btnDown.Click += delegate { StartPull(); };
            btnUp.Click += delegate { StartPush(); };
            xfer.Controls.Add(btnDown);
            xfer.Controls.Add(btnUp);
            xfer.Controls.Add(lblXfer);
            xfer.Controls.Add(barXfer);

            root.Controls.Add(gbLocal, 0, 0);
            root.Controls.Add(gbDev, 1, 0);
            root.Controls.Add(xfer, 0, 1);
            root.SetColumnSpan(xfer, 2);
            Controls.Add(root);

            // drag-and-drop between panes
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
        }

        ListView MakePane()
        {
            var lv = new ListView
            {
                View = View.Details,
                FullRowSelect = true,
                AllowDrop = true,
                MultiSelect = true,
                Dock = DockStyle.Fill
            };
            lv.Columns.Add("Name", 240);
            lv.Columns.Add("Size", 90);
            lv.Columns.Add("Type", 70);
            return lv;
        }

        Button MkBtn(Control parent, string text, EventHandler onClick)
        {
            var b = new Button { Text = text, AutoSize = true };
            b.Click += onClick;
            parent.Controls.Add(b);
            return b;
        }

        DragEventHandler DragAccept(string format)
        {
            return delegate (object s, DragEventArgs e)
            {
                e.Effect = e.Data.GetDataPresent(format) ? DragDropEffects.Copy : DragDropEffects.None;
            };
        }

        // ------------------------------------------------ local pane
        void NavigateLocal(string path)
        {
            try
            {
                var dir = new DirectoryInfo(path);
                txtLocalPath.Text = dir.FullName;
                lvLocal.Items.Clear();
                if (dir.Parent != null)
                {
                    var up = new ListViewItem(new string[] { "..", "", "<dir>" });
                    up.Tag = dir.Parent.FullName;
                    lvLocal.Items.Add(up);
                }
                foreach (var d in dir.GetDirectories())
                {
                    var it = new ListViewItem(new string[] { d.Name, "", "<dir>" });
                    it.Tag = d.FullName;
                    lvLocal.Items.Add(it);
                }
                foreach (var f in dir.GetFiles())
                {
                    var it = new ListViewItem(new string[] { f.Name, FmtSize(f.Length), "file" });
                    it.Tag = f.FullName;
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
                if (parent != null) NavigateLocal(parent.FullName);
            }
            catch { }
        }

        void OnLocalActivate(object sender, EventArgs e)
        {
            if (lvLocal.SelectedItems.Count == 0) return;
            string tag = lvLocal.SelectedItems[0].Tag as string;
            if (tag != null && Directory.Exists(tag)) NavigateLocal(tag);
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

        void NavigateDevice(string path)
        {
            if (busy) return;
            if (!path.StartsWith("/")) path = "/" + path;
            if (path.Length > 1) path = path.TrimEnd('/');
            txtDevPath.Text = path;
            SetBusy(true, "ls " + path);
            var t = new Thread(delegate ()
            {
                string outp, err;
                int code = RunAdb("shell ls -la \"" + path + "\"", out outp, out err);
                var entries = ParseLs(outp, path);
                BeginInvoke(new Action(delegate
                {
                    lvDev.Items.Clear();
                    if (path != "/")
                    {
                        var up = new ListViewItem(new string[] { "..", "", "<dir>" });
                        up.Tag = new DevEntry { IsDir = true, FullPath = ParentDir(path), Name = ".." };
                        lvDev.Items.Add(up);
                    }
                    foreach (var de in entries)
                    {
                        var it = new ListViewItem(new string[] {
                            de.Name, de.IsDir ? "" : FmtSize(de.Size), de.IsDir ? "<dir>" : "file" });
                        it.Tag = de;
                        lvDev.Items.Add(it);
                    }
                    SetBusy(false, code == 0 ? "" : "adb: " + err.Trim());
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
            NavigateDevice(ParentDir(CurDevDir()));
        }

        void OnDevActivate(object sender, EventArgs e)
        {
            if (lvDev.SelectedItems.Count == 0) return;
            var de = lvDev.SelectedItems[0].Tag as DevEntry;
            if (de != null && de.IsDir) NavigateDevice(de.FullPath);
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
                    if (name == "." || name == "..") continue;
                    // symlink "a -> b": keep the link name only
                    int arrow = name.IndexOf(" -> ");
                    if (arrow > 0) name = name.Substring(0, arrow);
                    long size = 0;
                    long.TryParse(parts[4], out size);
                    list.Add(new DevEntry
                    {
                        Name = name,
                        IsDir = line.StartsWith("d"),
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
                var log = new StringBuilder();
                int done = 0, failed = 0;
                foreach (string src in sources)
                {
                    string outp, err;
                    int code = RunAdb(verb + " \"" + src + "\" \"" + dest + "\"", out outp, out err);
                    if (code == 0) done++;
                    else { failed++; log.AppendLine(Path.GetFileName(src) + ": " + err.Trim()); }
                    int d = done, f = failed;
                    BeginInvoke(new Action(delegate
                    {
                        SetStatus(string.Format("{0}: {1} done, {2} failed", verb, d, f));
                    }));
                }
                BeginInvoke(new Action(delegate
                {
                    SetBusy(false, failed == 0
                        ? string.Format("{0} complete: {1} item(s)", verb, done)
                        : string.Format("{0}: {1} ok, {2} failed - {3}", verb, done, failed, log));
                    // refresh the receiving pane
                    if (verb == "pull") NavigateLocal(txtLocalPath.Text);
                    else NavigateDevice(txtDevPath.Text);
                }));
            });
            t.IsBackground = true;
            t.Start();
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
