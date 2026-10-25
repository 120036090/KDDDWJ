using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace KDDDWJ
{
    /// <summary>
    /// 独立的图片选择窗口：把文件夹丢进来（或从主窗口拖过来），
    /// 扫描时显示进度条，扫完只显示“找到 N 张图”。
    /// 窗口可以一直开着，换别的文件夹选图标直接再拖一个进来即可。
    /// </summary>
    internal sealed class FolderImagePickerForm : Form
    {
        private const int MaxImages = 150;
        private const int MaxScanFiles = 8000;

        private readonly Label _lblStatus = new Label();
        private readonly ProgressBar _progress = new ProgressBar();
        private readonly ListView _list = new ListView();
        private readonly Button _btnUse = new Button();
        private readonly Button _btnClose = new Button();
        private readonly ImageList _images = new ImageList();

        private string _folder;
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
            Controls.Add(_progress);

            _images.ColorDepth = ColorDepth.Depth32Bit;
            _images.ImageSize = new Size(64, 64);

            _list.SetBounds(14, 58, 512, 270);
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
                string folder = GetDroppedFolder(e);
                if (folder != null) e.Effect = DragDropEffects.Copy;
            };
            DragDrop += delegate(object sender, DragEventArgs e)
            {
                string folder = GetDroppedFolder(e);
                if (folder != null) LoadFolder(folder);
            };

            Resize += delegate { ApplyLayout(); };
        }

        /// <summary>换一个文件夹重新扫描（窗口本身不关，可以一直用）。</summary>
        public void LoadFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;

            _folder = folder;
            _generation++;
            int generation = _generation;

            SelectedFile = null;
            Text = "选图标 —— " + Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar));
            _images.Images.Clear();
            _list.Items.Clear();
            _btnUse.Enabled = false;
            _lblStatus.Text = "扫描中…";
            _progress.Visible = true;
            _progress.Style = ProgressBarStyle.Marquee;
            ApplyLayout();

            Thread thread = new Thread(delegate() { Scan(generation); });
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

        private void Scan(int generation)
        {
            List<string> found = new List<string>();
            int scanned = 0;
            try
            {
                foreach (string file in Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories))
                {
                    if (_closed || generation != _generation) return;
                    scanned++;
                    if (IsImageFile(file)) found.Add(file);
                    if (scanned >= MaxScanFiles) break;
                }
            }
            catch
            {
            }

            if (_closed || generation != _generation) return;
            Post(delegate() { ShowResults(generation, found); });
        }

        private void Post(Action action)
        {
            if (_closed || !IsHandleCreated) return;
            try { BeginInvoke(action); }
            catch { }
        }

        private void ShowResults(int generation, List<string> found)
        {
            if (_closed || generation != _generation) return;

            _progress.Visible = false;
            ApplyLayout();

            if (found.Count == 0)
            {
                _lblStatus.Text = "没找到能用的图片";
                return;
            }

            int count = Math.Min(found.Count, MaxImages);
            _lblStatus.Text = "找到 " + found.Count + " 张图";

            _list.BeginUpdate();
            for (int i = 0; i < count; i++)
            {
                if (generation != _generation) break;
                Image preview = IconLibrary.LoadPreview(found[i], 64);
                if (preview == null) continue;

                _images.Images.Add(preview);
                ListViewItem item = new ListViewItem(Path.GetFileName(found[i]), _images.Images.Count - 1);
                item.Tag = found[i];
                _list.Items.Add(item);
            }
            _list.EndUpdate();

            _btnUse.Enabled = _list.Items.Count > 0;
            if (_list.Items.Count > 0) _list.Items[0].Selected = true;
        }

        private void UseSelected()
        {
            if (_list.SelectedItems.Count == 0) return;
            SelectedFile = _list.SelectedItems[0].Tag as string;
            if (string.IsNullOrEmpty(SelectedFile)) return;

            EventHandler handler = IconChosen;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private static string GetDroppedFolder(DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return null;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length != 1) return null;
            return Directory.Exists(files[0]) ? files[0] : null;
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
