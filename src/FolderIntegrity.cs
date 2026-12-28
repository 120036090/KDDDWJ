using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace KDDDWJ
{
    internal enum FolderIntegrityLevel
    {
        Unknown,
        Untrusted,
        Low,
        Medium,
        High,
        System
    }

    internal sealed class FolderIntegrityInfo
    {
        public FolderIntegrityLevel Level;
        public uint Rid;
        public bool HasExplicitLabel;
        public string Error;

        public bool IsKnown
        {
            get { return Level != FolderIntegrityLevel.Unknown; }
        }

        public bool IsLow
        {
            get
            {
                return IsKnown && (Level == FolderIntegrityLevel.Untrusted || Level == FolderIntegrityLevel.Low);
            }
        }
    }

    /// <summary>
    /// 读取/恢复文件夹的 Windows 完整性标签（Mandatory Label）。
    /// 低完整性目录里的 desktop.ini 会被 Windows 当成不可信配置而忽略，
    /// 因此写入前必须由用户明确同意才能把标签恢复为正常的 Medium。
    /// </summary>
    internal static class FolderIntegrity
    {
        private const int SE_FILE_OBJECT = 1;
        private const uint LABEL_SECURITY_INFORMATION = 0x00000010;
        private const uint UNTRUSTED_RID = 0x0000;
        private const uint LOW_RID = 0x1000;
        private const uint MEDIUM_RID = 0x2000;
        private const uint HIGH_RID = 0x3000;
        private const uint SYSTEM_RID = 0x4000;
        private const byte SYSTEM_MANDATORY_LABEL_ACE_TYPE = 0x11;
        private const uint SDDL_REVISION_1 = 1;

        // OI/CI 让目录本身和以后新建的子项继承标签，NW 是正常的 No-Write-Up 策略。
        private const string MediumLabelSddl = "S:(ML;OICI;NW;;;S-1-16-8192)";
        private const string LowLabelForTestSddl = "S:(ML;OICI;NW;;;S-1-16-4096)";

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern uint GetNamedSecurityInfoW(
            string objectName, int objectType, uint securityInfo,
            out IntPtr owner, out IntPtr group, out IntPtr dacl, out IntPtr sacl,
            out IntPtr securityDescriptor);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(
            string stringSecurityDescriptor, uint revision,
            out IntPtr securityDescriptor, out uint securityDescriptorSize);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetSecurityDescriptorSacl(
            IntPtr securityDescriptor, out int saclPresent, out IntPtr sacl, out int saclDefaulted);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern uint SetNamedSecurityInfoW(
            string objectName, int objectType, uint securityInfo,
            IntPtr owner, IntPtr group, IntPtr dacl, IntPtr sacl);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr memory);

        public static FolderIntegrityInfo Inspect(string folder)
        {
            FolderIntegrityInfo info = new FolderIntegrityInfo();
            info.Level = FolderIntegrityLevel.Unknown;
            if (string.IsNullOrEmpty(folder))
            {
                info.Error = "文件夹路径为空";
                return info;
            }

            IntPtr owner, group, dacl, sacl, descriptor;
            uint result = GetNamedSecurityInfoW(
                folder, SE_FILE_OBJECT, LABEL_SECURITY_INFORMATION,
                out owner, out group, out dacl, out sacl, out descriptor);
            if (result != 0)
            {
                info.Error = new Win32Exception((int)result).Message;
                return info;
            }

            try
            {
                // 没有显式完整性标签的普通目录按系统默认 Medium 处理。
                if (sacl == IntPtr.Zero) { info.Level = FolderIntegrityLevel.Medium; return info; }
                int aceCount = unchecked((ushort)Marshal.ReadInt16(sacl, 4));
                int offset = 8; // ACL_HEADER: revision(1) + sbz1(1) + size(2) + aceCount(2) + sbz2(2)
                for (int i = 0; i < aceCount; i++)
                {
                    IntPtr ace = IntPtr.Add(sacl, offset);
                    byte aceType = Marshal.ReadByte(ace);
                    int aceSize = unchecked((ushort)Marshal.ReadInt16(ace, 2));
                    if (aceSize < 4) break;
                    if (aceType == SYSTEM_MANDATORY_LABEL_ACE_TYPE && aceSize >= 16)
                    {
                        // SYSTEM_MANDATORY_LABEL_ACE: header(4) + mask(4) + SID。
                        IntPtr sid = IntPtr.Add(ace, 8);
                        int subAuthorityCount = Marshal.ReadByte(sid, 1);
                        if (subAuthorityCount < 1) break;
                        uint rid = unchecked((uint)Marshal.ReadInt32(sid, 8 + (subAuthorityCount - 1) * 4));
                        info.Rid = rid;
                        info.HasExplicitLabel = true;
                        info.Level = MapRid(rid);
                        return info;
                    }
                    offset += aceSize;
                }

                info.Level = FolderIntegrityLevel.Medium;
                return info;
            }
            catch (Exception ex)
            {
                info.Level = FolderIntegrityLevel.Unknown;
                info.Error = ex.Message;
                return info;
            }
            finally
            {
                if (descriptor != IntPtr.Zero) LocalFree(descriptor);
            }
        }

        /// <summary>只有用户明确同意后才调用：把低完整性目录恢复成 Medium 并继承给子项。</summary>
        public static bool TryRestoreToMedium(string folder, out string error)
        {
            error = null;
            FolderIntegrityInfo before = Inspect(folder);
            if (!before.IsKnown)
            {
                error = "无法读取完整性标签：" + (before.Error ?? "未知错误");
                return false;
            }
            if (!before.IsLow) return true;

            if (!TrySetLabel(folder, MediumLabelSddl, out error)) return false;

            FolderIntegrityInfo after = Inspect(folder);
            if (!after.IsKnown || after.IsLow)
            {
                error = "标签写入后系统仍返回" + (after.IsKnown ? LevelName(after.Level) : (after.Error ?? "未知状态"));
                return false;
            }
            return true;
        }

        /// <summary>仅供自检创建隔离的低完整性目录，业务代码不会调用。</summary>
        internal static bool TrySetLowForTest(string folder, out string error)
        {
            return TrySetLabel(folder, LowLabelForTestSddl, out error);
        }

        private static bool TrySetLabel(string folder, string sddl, out string error)
        {
            error = null;
            IntPtr descriptor;
            uint size;
            if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl, SDDL_REVISION_1, out descriptor, out size))
            {
                error = new Win32Exception(Marshal.GetLastWin32Error()).Message;
                return false;
            }
            try
            {
                int present, defaulted;
                IntPtr sacl;
                if (!GetSecurityDescriptorSacl(descriptor, out present, out sacl, out defaulted) || present == 0 || sacl == IntPtr.Zero)
                {
                    error = "无法构造完整性标签";
                    return false;
                }
                uint result = SetNamedSecurityInfoW(
                    folder, SE_FILE_OBJECT, LABEL_SECURITY_INFORMATION,
                    IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, sacl);
                if (result != 0)
                {
                    error = new Win32Exception((int)result).Message;
                    return false;
                }
                return true;
            }
            finally
            {
                LocalFree(descriptor);
            }
        }

        private static FolderIntegrityLevel MapRid(uint rid)
        {
            if (rid == UNTRUSTED_RID) return FolderIntegrityLevel.Untrusted;
            if (rid < MEDIUM_RID) return FolderIntegrityLevel.Low;
            if (rid == MEDIUM_RID) return FolderIntegrityLevel.Medium;
            if (rid < SYSTEM_RID) return FolderIntegrityLevel.High;
            return FolderIntegrityLevel.System;
        }

        public static string LevelName(FolderIntegrityLevel level)
        {
            switch (level)
            {
                case FolderIntegrityLevel.Untrusted: return "不可信（Untrusted）";
                case FolderIntegrityLevel.Low: return "低完整性（Low）";
                case FolderIntegrityLevel.Medium: return "中等完整性（Medium）";
                case FolderIntegrityLevel.High: return "高完整性（High）";
                case FolderIntegrityLevel.System: return "系统完整性（System）";
                default: return "未知";
            }
        }
    }
}
