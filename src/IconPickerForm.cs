using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace KDDDWJ
{
    /// <summary>从 exe / dll 里挑一个图标的小对话框。</summary>
    internal sealed class IconPickerForm : Form
    {
        private const int MaxIcons = 120;

        private readonly ListView _list = new ListView();
        private readonly ImageList _images = new ImageList();
        private readonly Button _ok = new Button();
        private readonly Button _cancel = new Button();
        private readonly Label _hint = new Label();
        private readonly List<Bitmap> _cache = new List<Bitmap>();
        private string _pendingFile;
        private int _pendingLimit;
        private int _pendingTotal;
        private volatile bool _closed;

        public int SelectedIndex = -1;

        public IconPickerForm(string file, string title)
        {
            Text = "选择图标 - " + title;
            Font = new Font("Microsoft YaHei UI", 9F);
            ClientSize = new Size(544, 424);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Color.White;

            _images.ImageSize = new Size(48, 48);
            _images.ColorDepth = ColorDepth.Depth32Bit;

            _list.SetBounds(16, 16, 512, 326);
            _list.View = View.LargeIcon;
            _list.LargeImageList = _images;
            _list.MultiSelect = false;
            _list.HideSelection = false;
            _list.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            _list.SelectedIndexChanged += delegate { _ok.Enabled = _list.SelectedItems.Count > 0; };
            _list.DoubleClick += delegate
            {
                if (_list.SelectedItems.Count == 0) return;
                SelectedIndex = (int)_list.SelectedItems[0].Tag;
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(_list);

            _hint.SetBounds(16, 350, 512, 20);
            _hint.ForeColor = Color.FromArgb(107, 114, 128);
            Controls.Add(_hint);

            _ok.SetBounds(360, 380, 76, 28);
            _ok.Text = "确定";
            _ok.DialogResult = DialogResult.OK;
            _ok.Enabled = false;
            Controls.Add(_ok);

            _cancel.SetBounds(448, 380, 76, 28);
            _cancel.Text = "取消";
            _cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(_cancel);

            AcceptButton = _ok;
            CancelButton = _cancel;

            int total = IconExtractor.CountIcons(file);
            _pendingFile = file;
            _pendingLimit = Math.Min(total, MaxIcons);
            _pendingTotal = total;
            _hint.Text = "正在读取图标…";
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (DialogResult == DialogResult.OK && _list.SelectedItems.Count > 0)
            {
                SelectedIndex = (int)_list.SelectedItems[0].Tag;
            }
            base.OnFormClosing(e);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _list.Focus();

            // 图标在后台读，窗口先出来：选中 shell32.dll 这种 300 多个图标的文件也不会卡住
            if (_pendingFile != null)
            {
                string file = _pendingFile;
                int limit = _pendingLimit;
                _pendingFile = null;
                Thread thread = new Thread(delegate() { LoadIcons(file, limit); });
                thread.IsBackground = true;
                thread.Start();
            }
        }

        private void LoadIcons(string file, int limit)
        {
            for (int i = 0; i < limit; i++)
            {
                if (_closed || IsDisposed) return;
                Bitmap bitmap = IconExtractor.Load(file, i, 48);
                if (bitmap == null) continue;
                int index = i;
                Post(delegate() { AddIcon(index, bitmap); });
            }
            Post(delegate() { FinishLoading(); });
        }

        private void Post(Action action)
        {
            if (_closed || IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(action); }
            catch { }
        }

        private void AddIcon(int index, Bitmap bitmap)
        {
            if (_closed || IsDisposed)
            {
                bitmap.Dispose();
                return;
            }

            _cache.Add(bitmap);
            _images.Images.Add(bitmap);
            ListViewItem item = new ListViewItem("图标 " + index, _images.Images.Count - 1);
            item.Tag = index;
            _list.Items.Add(item);

            if (_list.Items.Count == 1)
            {
                item.Selected = true;
                _ok.Enabled = true;
            }
        }

        private void FinishLoading()
        {
            _hint.Text = _pendingTotal > MaxIcons
                ? "共 " + _pendingTotal + " 个图标，仅显示前 " + MaxIcons + " 个"
                : "共 " + _pendingTotal + " 个图标";
            if (_list.Items.Count == 0) _hint.Text += "（没有读出来）";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _closed = true;
                _images.Dispose();
                foreach (Bitmap bitmap in _cache) bitmap.Dispose();
                _cache.Clear();
            }
            base.Dispose(disposing);
        }
    }
}
