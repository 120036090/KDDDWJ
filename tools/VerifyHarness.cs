using System;
using System.IO;

namespace KDDDWJ
{
    /// <summary>
    /// 仅供开发验证用的控制台入口：真正走一遍 UI 使用的同一套代码（IconLibrary + FolderCustomizer）。
    /// 用法：
    ///   verify.exe --apply   &lt;文件夹&gt; &lt;图片/ico&gt; &lt;显示名&gt; [悬停提示]
    ///   verify.exe --restore &lt;文件夹&gt;
    /// </summary>
    internal static class VerifyHarness
    {
        private static int Main(string[] args)
        {
            try
            {
                if (args == null || args.Length < 2)
                {
                    Console.WriteLine("usage: verify --apply <folder> <image> <name> | --restore <folder>");
                    return 2;
                }

                if (string.Equals(args[0], "--apply", StringComparison.OrdinalIgnoreCase) && args.Length >= 4)
                {
                    string folder = FolderCustomizer.NormalizeFolder(args[1]);
                    string iconResource;
                    string ico = IconLibrary.ImportIco(args[2], folder, out iconResource);
                    OpResult result = FolderCustomizer.Apply(folder, iconResource, args[3]);
                    Console.WriteLine((result.Ok ? "OK   " : "FAIL ") + result.Message);
                    Console.WriteLine("icon=" + ico);
                    return result.Ok ? 0 : 1;
                }

                if (string.Equals(args[0], "--appearance", StringComparison.OrdinalIgnoreCase))
                {
                    OpResult result = FolderCustomizer.RestoreAppearance(args[1]);
                    Console.WriteLine((result.Ok ? "OK   " : "FAIL ") + result.Message);
                    return result.Ok ? 0 : 1;
                }

                if (string.Equals(args[0], "--restore", StringComparison.OrdinalIgnoreCase))
                {
                    OpResult result = FolderCustomizer.Restore(args[1]);
                    Console.WriteLine((result.Ok ? "OK   " : "FAIL ") + result.Message);
                    return result.Ok ? 0 : 1;
                }

                Console.WriteLine("unknown command");
                return 2;
            }
            catch (Exception ex)
            {
                Console.WriteLine("EXCEPTION " + ex);
                return 3;
            }
        }
    }
}
