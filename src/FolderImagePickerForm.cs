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
    /// · 拖文件夹进来 → 扫描里面的图片，结果会累积保留
    /// · 同一个文件夹再拖进来，只要图片还在就不再重复扫描
    /// · 图片文件也可以直接拖进来，直接加进列表
    /// · 只有关掉窗口，这些结果才会清空
    /// </summary>
    internal sealed class FolderImagePickerForm : Form
    {
        private const int MaxImages = 400;
        private const int MaxScanFiles = 8000;

        private readonly Label _lblStatus = new Label();
        private readonly ProgressBar _progress = new ProgressBar();
        private readonly ListView _list = new ListView();
        private readonly Button _btnUse = new Button();
        private readonly Button _btnClose = new Button();
        private readonly ImageList _images = new ImageList();

        private readonly HashSet<string> _seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<string>> _scanned = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        private int _generation;
        private volatile bool _closed;

        public string SelectedFile { get; private set; }
        public event EventHandler IconChosen;

        public FolderImagePickerForm()
        {
            Text = "选图标";
            Font = new Font("Microsoft YaHei UI", 9F);
            ClientSize = new Size(540, 380);
            MinimumSize = new Size(420, 300);
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            MaximizeBox = false;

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

            _list.SetBounds(14, 36, 512, 292);
            _list.View = View.LargeIcon;
            _list.LargeImageList = _images;
            _list.MultiSelect = false;
            _list.HideSelection = false;
            _list.DoubleClick += delegate { UseSelected(); };
            Controls.Add(_list);

            _btnUse.SetBounds(360, 336, 80, 28);
            _btnUse.Text = "用这张";
            _btnUse.Enabled = false;
            _btnUse.Click += delegate { UseSelected(); };
            Controls.Add(_btnUse);

            _btnClose.SetBounds(448, 336, 78, 28);
            _btnClose.Text = "关闭";
            _btnClose.Click += delegate { Close(); };
            Controls.Add(_btnClose);

            AllowDrop = true;
            DragEnter += delegate(object sender, DragEventArgs e)
            {
                e.Effect = DragDropEffects.None;
                if (HasFolder(e) || GetDroppedImages(e).Count > 0) e.Effect = DragDropEffects.Copy;
            };
            DragDrop += delegate(object sender, DragEventArgs e)
            {
                if (HasFolder(e))
                {
                    LoadFolder(GetDroppedFolder(e));
                    return;
                }

                List<string> images = GetDroppedImages(e);
                if (images.Count == 0) return;
                PruneMissing();
                AddFiles(images);
            };

            Resize += delegate { ApplyLayout(); };
        }

        /// <summary>拖进来一个文件夹：扫过的、图片都还在，就直接用上次结果，不重复扫描。</summary>
        public void LoadFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;

            List<string> cached;
            if (_scanned.TryGetValue(folder, out cached) && AllExist(cached))
            {
                PruneMissing();
                AddFiles(cached);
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

        private void ApplyLayout()
        {
            int top = _progress.Visible ? 58 : 36;
            _lblStatus.SetBounds(14, 12, ClientSize.Width - 28, 20);
            _progress.SetBounds(14, 36, ClientSize.Width - 28, 14);
            _list.SetBounds(14, top, ClientSize.Width - 28, Math.Max(80, ClientSize.Height - top - 52));
            _btnUse.SetBounds(ClientSize.Width - 180, ClientSize.Height - 44, 80, 28);
            _btnClose.SetBounds(ClientSize.Width - 92, ClientSize.Height - 44, 78, 28);
        }

        private void Scan(string folder, int generation)
        {
            List<string> found = new List<string>();
            try
            {
                foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                {
                    if (_closed || generation != _generation) return;
                    if (IsImageFile(file)) found.Add(file);
                    if (found.Count >= MaxImages) break;
                }
            }
            catch
            {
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

        private void ShowResults(string folder, int generation, List<string> found)
        {
            if (_closed || generation != _generation) return;

            _progress.Visible = false;
            ApplyLayout();

            _scanned[folder] = found;
            PruneMissing();
            AddFiles(found);
            UpdateStatus();
        }

        /// <summary>把图片加进列表（已加过的跳过，读不出来的跳过）。</summary>
        private void AddFiles(IEnumerable<string> files)
        {
            bool added = false;
            _list.BeginUpdate();
            foreach (string file in files)
            {
                if (_list.Items.Count >= MaxImages) break;
                if (string.IsNullOrEmpty(file) || !_seen.Add(file)) continue;
                if (!File.Exists(file)) { _seen.Remove(file); continue; }

                Image preview = IconLibrary.LoadPreview(file, 64);
                if (preview == null) continue;

                _images.Images.Add(preview);
                ListViewItem item = new ListViewItem(Path.GetFileName(file), _images.Images.Count - 1);
                item.Tag = file;
                _list.Items.Add(item);
                added = true;
            }
            _list.EndUpdate();

            if (added)
            {
                _btnUse.Enabled = true;
                if (_list.SelectedItems.Count == 0 && _list.Items.Count > 0) _list.Items[0].Selected = true;
            }
            UpdateStatus();
        }

        /// <summary>清掉已经不存在的图片（原始文件被删了）。</summary>
        private void PruneMissing()
        {
            for (int i = _list.Items.Count - 1; i >= 0; i--)
            {
                string path = _list.Items[i].Tag as string;
                if (path != null && File.Exists(path)) continue;
                _list.Items.RemoveAt(i);
                if (path != null) _seen.Remove(path);
            }
            if (_list.Items.Count == 0) _btnUse.Enabled = false;
        }

        private void UpdateStatus()
        {
            int count = _list.Items.Count;
            if (count > 0) _lblStatus.Text = "找到 " + count + " 张图";
            else if (!_progress.Visible) _lblStatus.Text = "没找到能用的图片";
            else _lblStatus.Text = "扫描中…";
        }

        private void UseSelected()
        {
            if (_list.SelectedItems.Count == 0) return;
            SelectedFile = _list.SelectedItems[0].Tag as string;
            if (string.IsNullOrEmpty(SelectedFile)) return;

            EventHandler handler = IconChosen;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private static bool AllExist(List<string> files)
        {
            foreach (string file in files)
            {
                if (!File.Exists(file)) return false;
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

        private static List<string> GetDroppedImages(DragEventArgs e)
        {
            List<string> result = new List<string>();
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return result;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null) return result;
            foreach (string file in files)
            {
                if (File.Exists(file) && IsImageFile(file)) result.Add(file);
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
