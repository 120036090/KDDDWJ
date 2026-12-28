using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace KDDDWJ
{
    /// <summary>
    /// 独立的图片选择窗口，常驻不关：
    /// · 拖文件夹进来 → 扫描里面的图片，也会把 exe/dll/ico 这些程序里的图标提取出来
    /// · 同一个文件夹再拖进来，只要东西都还在就不再重复扫描
    /// · 图片文件也可以直接拖进来，直接加进列表
    /// · 双击某个图，主窗口立刻用它当图标；这个窗口不会关
    /// · 只有关掉窗口，这些结果才会清空
    /// </summary>
    internal sealed class FolderImagePickerForm : Form
    {
        private const int MaxItems = 400;
        private const int MaxIconsPerFile = 8;

        private readonly Label _lblStatus = new Label();
        private readonly ProgressBar _progress = new ProgressBar();
        private readonly ListView _list = new ListView();
        private readonly ImageList _images = new ImageList();

        private readonly HashSet<string> _seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<Candidate>> _scanned = new Dictionary<string, List<Candidate>>(StringComparer.OrdinalIgnoreCase);

        private int _generation;
        private volatile bool _closed;

        public string SelectedFile { get; private set; }

        /// <summary>图标序号（从程序/ico 里提取的第几个）；-1 表示整张图片直接用。</summary>
        public int SelectedIndex { get; private set; }

        public event EventHandler IconChosen;

        /// <summary>候选：一个图片文件（Index=-1），或某个文件里的第 N 个图标。</summary>
        private sealed class Candidate
        {
            public string File;
            public int Index;

            public Candidate(string file, int index)
            {
                File = file;
                Index = index;
            }

            public string Key
            {
                get { return File + "|" + Index; }
            }

            public string Text
            {
                get { return Index < 0 ? Path.GetFileName(File) : Path.GetFileName(File) + "（" + Index + "）"; }
            }
        }

        public FolderImagePickerForm()
        {
            Text = "选图标";
            Font = new Font("Microsoft YaHei UI", 9F);
            ClientSize = new Size(540, 380);
            MinimumSize = new Size(420, 300);
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            MaximizeBox = false;
            // 选图标时常驻并需要从资源管理器/其它窗口继续拖图片进来，默认保持在最前。
            TopMost = true;

            _lblStatus.SetBounds(14, 12, 512, 20);
            _lblStatus.Text = "";
            Controls.Add(_lblStatus);

            _progress.SetBounds(14, 36, 512, 14);
            _progress.Minimum = 0;
            _progress.Maximum = 100;
            _progress.Visible = false;
            Controls.Add(_progress);

            _images.ColorDepth = ColorDepth.Depth32Bit;
            _images.ImageSize = new Size(64, 64);

            _list.SetBounds(14, 36, 512, 330);
            _list.View = View.LargeIcon;
            _list.LargeImageList = _images;
            _list.MultiSelect = false;
            _list.HideSelection = false;
            _list.DoubleClick += delegate { UseSelected(); };
            Controls.Add(_list);

            AllowDrop = true;
            DragEnter += delegate(object sender, DragEventArgs e)
            {
                e.Effect = DragDropEffects.None;
                if (HasFolder(e) || GetDroppedFiles(e).Count > 0) e.Effect = DragDropEffects.Copy;
            };
            DragDrop += delegate(object sender, DragEventArgs e)
            {
                if (HasFolder(e))
                {
                    LoadFolder(GetDroppedFolder(e));
                    return;
                }

                List<string> files = GetDroppedFiles(e);
                if (files.Count == 0) return;
                PruneMissing();
                AddCandidates(BuildCandidates(files));
            };

            Resize += delegate { ApplyLayout(); };
        }

        /// <summary>拖进来一个文件夹：扫过的、东西都还在，就直接用上次结果，不重复扫描。</summary>
        public void LoadFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
            folder = FolderCustomizer.NormalizeFolder(folder) ?? folder;

            List<Candidate> cached;
            if (_scanned.TryGetValue(folder, out cached) && AllExist(cached))
            {
                PruneMissing();
                AddCandidates(cached);
                Text = "选图标 —— " + ShortName(folder);
                return;
            }

            _generation++;
            int generation = _generation;

            Text = "选图标 —— " + ShortName(folder);
            _lblStatus.Text = "扫描中…";
            _progress.Visible = true;
            _progress.Style = ProgressBarStyle.Marquee;
            ApplyLayout();

            string target = folder;
            Thread thread = new Thread(delegate() { Scan(target, generation); });
            thread.IsBackground = true;
            thread.Start();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _closed = true;
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _closed = true;
                _images.Dispose();
            }
            base.Dispose(disposing);
        }

        private void ApplyLayout()
        {
            int top = _progress.Visible ? 58 : 36;
            _lblStatus.SetBounds(14, 12, ClientSize.Width - 28, 20);
            _progress.SetBounds(14, 36, ClientSize.Width - 28, 14);
            _list.SetBounds(14, top, ClientSize.Width - 28, Math.Max(80, ClientSize.Height - top - 12));
        }

        /// <summary>后台扫描：图片直接收；exe/dll 这类把里面的图标也提出来。</summary>
        private void Scan(string folder, int generation)
        {
            List<Candidate> found = new List<Candidate>();
            Stack<string> pending = new Stack<string>();
            pending.Push(folder);

            // 自己压栈遍历：某一个子目录没权限就跳过，不会把整个扫描中断
            while (pending.Count > 0)
            {
                if (_closed || generation != _generation) return;
                if (found.Count >= MaxItems) break;

                string dir = pending.Pop();

                string[] files = null;
                try { files = Directory.GetFiles(dir); }
                catch { }

                if (files != null)
                {
                    foreach (string file in files)
                    {
                        if (_closed || generation != _generation) return;
                        if (found.Count >= MaxItems) break;

                        if (IsImageFile(file))
                        {
                            found.Add(new Candidate(file, -1));
                            continue;
                        }

                        if (!IconExtractor.CanExtract(file)) continue;

                        int count;
                        try { count = IconExtractor.CountIcons(file); }
                        catch { continue; }
                        if (count > MaxIconsPerFile) count = MaxIconsPerFile;
                        for (int i = 0; i < count && found.Count < MaxItems; i++)
                        {
                            found.Add(new Candidate(file, i));
                        }
                    }
                }

                if (found.Count >= MaxItems) break;

                string[] subDirs = null;
                try { subDirs = Directory.GetDirectories(dir); }
                catch { }
                if (subDirs == null) continue;

                foreach (string sub in subDirs)
                {
                    try
                    {
                        // 不跟随 junction / 符号链接，避免绕圈扫全盘
                        FileAttributes attributes = File.GetAttributes(sub);
                        if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                    }
                    catch
                    {
                        continue;
                    }
                    pending.Push(sub);
                }
            }

            if (_closed || generation != _generation) return;
            Post(delegate() { ShowResults(folder, generation, found); });
        }

        private void Post(Action action)
        {
            if (_closed || !IsHandleCreated) return;
            try { BeginInvoke(action); }
            catch { }
        }

        private void ShowResults(string folder, int generation, List<Candidate> found)
        {
            if (_closed || generation != _generation) return;

            _progress.Visible = false;
            ApplyLayout();

            _scanned[folder] = found;
            PruneMissing();
            AddCandidates(found);
            UpdateStatus();
        }

        /// <summary>把候选加进列表（已加过的跳过，读不出来的跳过）。</summary>
        private void AddCandidates(IEnumerable<Candidate> items)
        {
            _list.BeginUpdate();
            foreach (Candidate candidate in items)
            {
                if (_list.Items.Count >= MaxItems) break;
                if (!_seen.Add(candidate.Key)) continue;
                if (!File.Exists(candidate.File)) { _seen.Remove(candidate.Key); continue; }

                Image preview = IconLibrary.LoadPreview(candidate.File, 64, candidate.Index);
                if (preview == null) continue;

                _images.Images.Add(preview);
                ListViewItem item = new ListViewItem(candidate.Text, _images.Images.Count - 1);
                item.Tag = candidate;
                _list.Items.Add(item);
            }
            _list.EndUpdate();

            if (_list.SelectedItems.Count == 0 && _list.Items.Count > 0) _list.Items[0].Selected = true;
            UpdateStatus();
        }

        /// <summary>清掉已经不存在的条目（原始文件被删了）。</summary>
        private void PruneMissing()
        {
            for (int i = _list.Items.Count - 1; i >= 0; i--)
            {
                Candidate candidate = _list.Items[i].Tag as Candidate;
                if (candidate != null && File.Exists(candidate.File)) continue;
                _list.Items.RemoveAt(i);
                if (candidate != null) _seen.Remove(candidate.Key);
            }
        }

        private void UpdateStatus()
        {
            if (_progress.Visible)
            {
                _lblStatus.Text = "扫描中…";
                return;
            }
            int count = _list.Items.Count;
            _lblStatus.Text = count > 0 ? "找到 " + count + " 张图" : "没找到能用的图片";
        }

        private void UseSelected()
        {
            if (_list.SelectedItems.Count == 0) return;
            Candidate candidate = _list.SelectedItems[0].Tag as Candidate;
            if (candidate == null || string.IsNullOrEmpty(candidate.File)) return;

            SelectedFile = candidate.File;
            SelectedIndex = candidate.Index;

            EventHandler handler = IconChosen;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private static List<Candidate> BuildCandidates(List<string> files)
        {
            List<Candidate> result = new List<Candidate>();
            foreach (string file in files)
            {
                if (!File.Exists(file)) continue;
                if (IsImageFile(file))
                {
                    result.Add(new Candidate(file, -1));
                    continue;
                }

                if (!IconExtractor.CanExtract(file)) continue;

                int count;
                try { count = IconExtractor.CountIcons(file); }
                catch { continue; }
                if (count > MaxIconsPerFile) count = MaxIconsPerFile;
                for (int i = 0; i < count && result.Count < MaxItems; i++)
                {
                    result.Add(new Candidate(file, i));
                }
            }
            return result;
        }

        private static bool AllExist(List<Candidate> items)
        {
            foreach (Candidate candidate in items)
            {
                if (!File.Exists(candidate.File)) return false;
            }
            return true;
        }

        private static string ShortName(string folder)
        {
            string name = Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar));
            return string.IsNullOrEmpty(name) ? folder : name;
        }

        private static bool HasFolder(DragEventArgs e)
        {
            return GetDroppedFolder(e) != null;
        }

        private static string GetDroppedFolder(DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return null;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length != 1) return null;
            return Directory.Exists(files[0]) ? files[0] : null;
        }

        private static List<string> GetDroppedFiles(DragEventArgs e)
        {
            List<string> result = new List<string>();
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return result;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null) return result;
            foreach (string file in files)
            {
                if (File.Exists(file)) result.Add(file);
            }
            return result;
        }

        /// <summary>只认常见图片后缀；真正能不能读，LoadPreview 会再确认。</summary>
        private static bool IsImageFile(string file)
        {
            string extension = (Path.GetExtension(file) ?? string.Empty).ToLowerInvariant();
            switch (extension)
            {
                case ".png":
                case ".jpg":
                case ".jpeg":
                case ".jpe":
                case ".jfif":
                case ".bmp":
                case ".dib":
                case ".gif":
                case ".tif":
                case ".tiff":
                case ".ico":
                case ".cur":
                case ".webp":
                case ".heic":
                case ".heif":
                case ".avif":
                case ".emf":
                case ".wmf":
                    return true;
            }
            return false;
        }
    }
}
