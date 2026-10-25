using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace KDDDWJ
{
    /// <summary>
    /// 把一个文件夹拖到图标框时弹出：先扫描文件夹里所有可用图片（带实时进度条），
    /// 扫完列出来让用户挑一张当图标。
    /// </summary>
    internal sealed class FolderImagePickerForm : Form
    {
        private const int MaxImages = 150;
        private const int MaxScanFiles = 8000;

        private readonly string _folder;
        private readonly Label _lblStatus = new Label();
        private readonly ProgressBar _progress = new ProgressBar();
        private readonly ListView _list = new ListView();
        private readonly Button _btnOk = new Button();
        private readonly Button _btnCancel = new Button();
        private readonly ImageList _images = new ImageList();

        private volatile bool _closed;
        private int _scanned;
        private int _found;

        public string SelectedFile { get; private set; }

        public FolderImagePickerForm(string folder)
        {
            _folder = folder;

            Text = "从文件夹里选图标 —— " + Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar));
            Font = new Font("Microsoft YaHei UI", 9F);
            ClientSize = new Size(560, 420);
            MinimumSize = new Size(480, 360);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;

            _lblStatus.SetBounds(16, 14, 528, 22);
            _lblStatus.Text = "正在扫描文件夹…";
            _lblStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(_lblStatus);

            _progress.SetBounds(16, 40, 528, 16);
            _progress.Minimum = 0;
            _progress.Maximum = 100;
            _progress.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(_progress);

            _images.ColorDepth = ColorDepth.Depth32Bit;
            _images.ImageSize = new Size(64, 64);

            _list.SetBounds(16, 66, 528, 300);
            _list.View = View.LargeIcon;
            _list.LargeImageList = _images;
            _list.MultiSelect = false;
            _list.HideSelection = false;
            _list.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _list.DoubleClick += delegate { Accept(); };
            Controls.Add(_list);

            _btnOk.SetBounds(380, 378, 80, 28);
            _btnOk.Text = "确定";
            _btnOk.Enabled = false;
            _btnOk.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            _btnOk.Click += delegate { Accept(); };
            Controls.Add(_btnOk);

            _btnCancel.SetBounds(468, 378, 76, 28);
            _btnCancel.Text = "取消";
            _btnCancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            _btnCancel.DialogResult = DialogResult.Cancel;
            Controls.Add(_btnCancel);

            CancelButton = _btnCancel;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Thread thread = new Thread(Scan);
            thread.IsBackground = true;
            thread.Start();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _closed = true;
            base.OnFormClosed(e);
        }

        private void Scan()
        {
            List<string> found = new List<string>();
            int scanned = 0;
            try
            {
                foreach (string file in Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories))
                {
                    if (_closed) return;
                    scanned++;
                    if (IsImageFile(file)) found.Add(file);
                    if (scanned % 20 == 0) Report(scanned, found.Count);
                    if (scanned >= MaxScanFiles) break;
                }
            }
            catch
            {
            }
            Report(scanned, found.Count);
            ShowResults(found);
        }

        private void Report(int scanned, int found)
        {
            _scanned = scanned;
            _found = found;
            if (_closed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((Action)(delegate
                {
                    _progress.Style = ProgressBarStyle.Marquee;
                    _lblStatus.Text = "正在扫描… 已看 " + scanned + " 个文件，找到 " + found + " 张图片";
                }));
            }
            catch
            {
            }
        }

        private void ShowResults(List<string> found)
        {
            if (_closed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((Action)(delegate
                {
                    if (_closed) return;
                    _progress.Style = ProgressBarStyle.Continuous;
                    _progress.Maximum = Math.Max(1, Math.Min(found.Count, MaxImages));
                    _progress.Value = 0;

                    if (found.Count == 0)
                    {
                        _lblStatus.Text = "这个文件夹里没有找到能用的图片（已看 " + _scanned + " 个文件）";
                        _progress.Visible = false;
                        return;
                    }

                    int count = Math.Min(found.Count, MaxImages);
                    _lblStatus.Text = "找到 " + found.Count + " 张图片" + (found.Count > MaxImages ? "，先列出前 " + MaxImages + " 张" : "") + "，挑一张吧";

                    _list.BeginUpdate();
                    for (int i = 0; i < count; i++)
                    {
                        Image preview = IconLibrary.LoadPreview(found[i], 64);
                        if (preview == null) continue;

                        _images.Images.Add(preview);
                        ListViewItem item = new ListViewItem(Path.GetFileName(found[i]), _images.Images.Count - 1);
                        item.Tag = found[i];
                        _list.Items.Add(item);

                        if (i % 5 == 0)
                        {
                            _progress.Value = Math.Min(_progress.Maximum, i + 1);
                            Application.DoEvents();
                        }
                    }
                    _list.EndUpdate();
                    _progress.Value = _progress.Maximum;
                    _btnOk.Enabled = _list.Items.Count > 0;
                    if (_list.Items.Count > 0) _list.Items[0].Selected = true;
                }));
            }
            catch
            {
            }
        }

        private void Accept()
        {
            if (_list.SelectedItems.Count == 0) return;
            SelectedFile = _list.SelectedItems[0].Tag as string;
            DialogResult = DialogResult.OK;
            Close();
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
