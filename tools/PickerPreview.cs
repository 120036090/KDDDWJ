using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace KDDDWJ
{
    /// <summary>开发期预览：单独打开图标选择框并截图，方便检查界面。</summary>
    internal static class PickerPreview
    {
        [STAThread]
        private static void Main(string[] args)
        {
            string log = args.Length > 1 ? args[1] + ".txt" : "picker.log";
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                string file = args[0];
                string outPath = args[1];

                using (IconPickerForm form = new IconPickerForm(file, Path.GetFileName(file)))
                {
                    form.Show();
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(700);
                    Application.DoEvents();

                    Rectangle bounds = form.Bounds;
                    File.AppendAllText(log, "bounds=" + bounds + Environment.NewLine);
                    using (Bitmap bitmap = new Bitmap(bounds.Width, bounds.Height))
                    {
                        form.DrawToBitmap(bitmap, new Rectangle(0, 0, bounds.Width, bounds.Height));
                        bitmap.Save(outPath, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    File.AppendAllText(log, "saved " + outPath + " items=" + IconExtractor.CountIcons(file) + Environment.NewLine);
                    form.Close();
                }
            }
            catch (Exception ex)
            {
                File.AppendAllText(log, "ERROR: " + ex + Environment.NewLine);
            }
        }
    }
}
