using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace KDDDWJ
{
    /// <summary>批量应用：列出父文件夹下的子文件夹，勾选后统一换图标。</summary>
    internal sealed class BatchApplyForm : Form
    {
        private readonly CheckedListBox _list = new CheckedListBox();
        private readonly Label _hint = new Label();
        private readonly Button _ok = new Button();
        private readonly Button _cancel = new Button();
        private readonly Button _all = new Button();
        private readonly Button _none = new Button();
        private readonly List<string> _folders = new List<string>();

        public List<string> SelectedFolders { get; private set; }

        public BatchApplyForm(string parentFolder)
        {
            Text = "批量应用图标";
            Font = new Font("Microsoft YaHei UI", 9F);
            ClientSize = new Size(460, 420);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;

            _hint.SetBounds(14, 10, 432, 34);
            _hint.Text = "把这些子文件夹的图标换成同一个（显示名保持不动）：\r\n" + parentFolder;
            Controls.Add(_hint);

            _list.SetBounds(14, 50, 432, 300);
            _list.CheckOnClick = true;
            Controls.Add(_list);

            string[] dirs = null;
            try { dirs = Directory.GetDirectories(parentFolder); }
            catch { }
            if (dirs != null)
            {
                Array.Sort(dirs, StringComparer.CurrentCultureIgnoreCase);
                foreach (string dir in dirs)
                {
                    FileAttributes attributes;
                    try { attributes = File.GetAttributes(dir); }
                    catch { continue; }
                    if ((attributes & FileAttributes.Hidden) != 0) continue;

                    string name = Path.GetFileName(dir);
                    if (string.IsNullOrEmpty(name)) name = dir;
                    _folders.Add(dir);
                    _list.Items.Add(name, true);
                }
            }

            _all.SetBounds(14, 360, 76, 26);
            _all.Text = "全选";
            _all.Click += delegate { SetAll(true); };
            Controls.Add(_all);

            _none.SetBounds(98, 360, 76, 26);
            _none.Text = "全不选";
            _none.Click += delegate { SetAll(false); };
            Controls.Add(_none);

            _ok.SetBounds(292, 360, 76, 26);
            _ok.Text = "开始";
            _ok.Click += delegate
            {
                SelectedFolders = new List<string>();
                for (int i = 0; i < _list.Items.Count && i < _folders.Count; i++)
                {
                    if (_list.GetItemChecked(i)) SelectedFolders.Add(_folders[i]);
                }
                if (SelectedFolders.Count == 0)
                {
                    MessageBox.Show(this, "至少勾选一个文件夹。", "批量应用图标", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    SelectedFolders = null;
                    return;
                }
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(_ok);

            _cancel.SetBounds(376, 360, 76, 26);
            _cancel.Text = "取消";
            _cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(_cancel);

            AcceptButton = _ok;
            CancelButton = _cancel;

            if (_folders.Count == 0)
            {
                _ok.Enabled = false;
                _hint.Text = "这个文件夹下面没有子文件夹：\r\n" + parentFolder;
            }
        }

        private void SetAll(bool value)
        {
            for (int i = 0; i < _list.Items.Count; i++) _list.SetItemChecked(i, value);
        }
    }
}
