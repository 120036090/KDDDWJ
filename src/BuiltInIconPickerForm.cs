using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace KDDDWJ
{
    /// <summary>常用图标选择窗口：双击一个现画的图标直接套用。</summary>
    internal sealed class BuiltInIconPickerForm : Form
    {
        private readonly ListView _list = new ListView();
        private readonly ImageList _images = new ImageList();
        private readonly List<Bitmap> _cache = new List<Bitmap>();

        public string SelectedKey { get; private set; }

        public BuiltInIconPickerForm()
        {
            Text = "常用图标";
            Font = new Font("Microsoft YaHei UI", 9F);
            ClientSize = new Size(520, 300);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;

            _images.ColorDepth = ColorDepth.Depth32Bit;
            _images.ImageSize = new Size(64, 64);

            _list.SetBounds(12, 12, 496, 236);
            _list.View = View.LargeIcon;
            _list.LargeImageList = _images;
            _list.MultiSelect = false;
            _list.HideSelection = false;
            _list.DoubleClick += delegate { UseSelected(); };
            Controls.Add(_list);

            Label hint = new Label();
            hint.SetBounds(12, 256, 496, 20);
            hint.ForeColor = Color.FromArgb(107, 114, 128);
            hint.Text = "双击一个图标套用；这些图标由程序现画，不用额外文件";
            Controls.Add(hint);

            foreach (BuiltInIcon icon in BuiltInIcons.All)
            {
                Bitmap bitmap = BuiltInIcons.Render(icon, 64);
                if (bitmap == null) continue;
                _cache.Add(bitmap);
                _images.Images.Add(bitmap);
                ListViewItem item = new ListViewItem(icon.Text, _images.Images.Count - 1);
                item.Tag = icon.Key;
                _list.Items.Add(item);
            }

            if (_list.Items.Count > 0) _list.Items[0].Selected = true;
        }

        private void UseSelected()
        {
            if (_list.SelectedItems.Count == 0) return;
            SelectedKey = _list.SelectedItems[0].Tag as string;
            if (string.IsNullOrEmpty(SelectedKey)) return;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _list.Focus();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _images.Dispose();
                foreach (Bitmap bitmap in _cache) bitmap.Dispose();
                _cache.Clear();
            }
            base.Dispose(disposing);
        }
    }
}
