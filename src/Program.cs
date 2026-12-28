using System;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("看得懂的文件")]
[assembly: AssemblyDescription("给文件夹换图标和中文显示名，只改 desktop.ini，不改变真实路径与文件")]
[assembly: AssemblyProduct("看得懂的文件")]
[assembly: AssemblyCompany("KDDDWJ")]
[assembly: AssemblyVersion("1.16.0.0")]
[assembly: AssemblyFileVersion("1.16.0.0")]

namespace KDDDWJ
{
    internal static class Program
    {
        /// <summary>界面显示的三段式版本号，例如 1.15.0；唯一来源是 AssemblyVersion。</summary>
        internal static string VersionText
        {
            get
            {
                Version version = Assembly.GetExecutingAssembly().GetName().Version;
                if (version == null) return "0.0.0";
                return string.Format("{0}.{1}.{2}", version.Major, version.Minor, Math.Max(0, version.Build));
            }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            try { Native.SetProcessDPIAware(); }
            catch { }

            if (args != null && args.Length > 0 && string.Equals(args[0], "--selftest", StringComparison.OrdinalIgnoreCase))
            {
                return SelfTest.Run();
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // 右键菜单里的「还原」：不打开主窗口，直接还原并弹一句结果
            if (args != null && args.Length >= 2 && string.Equals(args[0], "--restore", StringComparison.OrdinalIgnoreCase))
            {
                string folder = args[1] == null ? null : args[1].Trim('"');
                OpResult result = FolderCustomizer.Restore(folder);
                MessageBox.Show(
                    result.Message,
                    result.Ok ? "还原完成" : "还原失败",
                    MessageBoxButtons.OK,
                    result.Ok ? MessageBoxIcon.Information : MessageBoxIcon.Error);
                return result.Ok ? 0 : 1;
            }

            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                ShowFatal(e.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                ShowFatal(e.ExceptionObject as Exception);
            };

            Application.Run(new MainForm(GetInitialFolder(args)));
            return 0;
        }

        /// <summary>支持 “KDDDWJ.exe D:\某个文件夹” 直接带文件夹启动。</summary>
        private static string GetInitialFolder(string[] args)
        {
            if (args == null) return null;
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.IsNullOrEmpty(arg)) continue;
                if (arg.StartsWith("--", StringComparison.Ordinal)) continue;
                if (arg.StartsWith("-", StringComparison.Ordinal)) continue;
                return arg.Trim('"');
            }
            return null;
        }

        private static void ShowFatal(Exception ex)
        {
            if (ex == null) return;
            try
            {
                MessageBox.Show(ex.Message, "看得懂的文件 出错了", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch
            {
            }
        }
    }
}
