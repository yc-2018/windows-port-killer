﻿using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Security.Principal;
using System.Windows.Forms;

namespace PortKiller
{
    internal static class ProcessKiller
    {
        public enum KillResult { Success, Failed, NeedAdmin, NoSuchProcess }

        /// <summary>结束进程；权限不足时自动用 UAC 提权 taskkill。</summary>
        public static KillResult Kill(int pid, bool killChildren, out string message)
        {
            message = null;
            if (pid <= 4)
            {
                message = "PID " + pid + " 是系统核心进程，无法结束。";
                return KillResult.Failed;
            }

            if (pid == Process.GetCurrentProcess().Id)
            {
                message = "不能结束本程序自身。";
                return KillResult.Failed;
            }

            try
            {
                Process p = Process.GetProcessById(pid);
                p.Kill();
                p.WaitForExit(3000);
                message = "已结束 PID " + pid + "。";
                return KillResult.Success;
            }
            catch (ArgumentException)
            {
                message = "进程 PID " + pid + " 已经不存在（可能已退出）。";
                return KillResult.NoSuchProcess;
            }
            catch (Win32Exception ex)
            {
                // 5 = Access denied：多半是需要管理员权限
                return KillElevated(pid, killChildren, ex.Message, out message);
            }
            catch (InvalidOperationException ex)
            {
                return KillElevated(pid, killChildren, ex.Message, out message);
            }
            catch (Exception ex)
            {
                message = "结束进程失败：" + ex.Message;
                return KillResult.Failed;
            }
        }

        private static KillResult KillElevated(int pid, bool killChildren, string origError, out string message)
        {
            try
            {
                string args = "/F /PID " + pid + (killChildren ? " /T" : "");
                ProcessStartInfo psi = new ProcessStartInfo("taskkill.exe", args);
                psi.Verb = "runas";               // 触发 UAC 提权
                psi.UseShellExecute = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                Process t = Process.Start(psi);
                if (t != null) t.WaitForExit(20000);
                message = "已通过管理员权限结束 PID " + pid + "。";
                return KillResult.Success;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                message = "没有权限结束该进程（" + origError + "）。\r\n请点击右上角“以管理员身份重启”后再试。";
                return KillResult.NeedAdmin;
            }
            catch (Exception ex)
            {
                message = "提权结束进程失败：" + ex.Message + "\r\n(" + origError + ")";
                return KillResult.Failed;
            }
        }

        /// <summary>以管理员身份重启本程序（可携带参数，恢复当前查询状态）。</summary>
        public static void RelaunchAsAdmin(string extraArgs)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(Application.ExecutablePath);
                if (!string.IsNullOrEmpty(extraArgs)) psi.Arguments = extraArgs;
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                Process.Start(psi);
                Application.Exit();
            }
            catch (Exception ex)
            {
                MessageBoxError("以管理员身份重启失败：" + ex.Message);
            }
        }

        /// <summary>读取当前令牌的提升类型：0=默认 1=受限(未提权) 2=完全(已提权)。</summary>
        public static int GetElevationType()
        {
            IntPtr token = IntPtr.Zero;
            try
            {
                if (!Native.OpenProcessToken(Native.GetCurrentProcess(), Native.TOKEN_QUERY, out token))
                    return -1;
                Native.TokenElevationType type;
                int len;
                if (!Native.GetTokenInformation(token, Native.TOKEN_ELEVATION_TYPE, out type, 4, out len))
                    return -1;
                return (int)type;
            }
            catch { return -1; }
            finally
            {
                if (token != IntPtr.Zero) Native.CloseHandle(token);
            }
        }

        /// <summary>.NET 自带的判断（检查 Administrators 组是否已启用）。</summary>
        public static bool IsAdministratorDotNet()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal p = new WindowsPrincipal(id);
                    return p.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch { return false; }
        }

        /// <summary>调试用：打印若干令牌信息类的原始值，便于确认各类编号的真实语义。</summary>
        public static string ProbeTokenClasses()
        {
            StringBuilder sb = new StringBuilder();
            IntPtr token = IntPtr.Zero;
            IntPtr buf = IntPtr.Zero;
            try
            {
                if (!Native.OpenProcessToken(Native.GetCurrentProcess(), Native.TOKEN_QUERY, out token))
                    return "open failed";
                buf = Marshal.AllocHGlobal(64);
                for (int cls = 17; cls <= 21; cls++)
                {
                    int ret;
                    bool ok = Native.GetTokenInformationRaw(token, cls, buf, 4, out ret);
                    sb.Append(cls).Append(":ok=").Append(ok ? 1 : 0)
                      .Append(",len=").Append(ret)
                      .Append(",val=").Append(Marshal.ReadInt32(buf)).Append("  ");
                }
            }
            catch (Exception ex) { sb.Append(ex.Message); }
            finally
            {
                if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
                if (token != IntPtr.Zero) Native.CloseHandle(token);
            }
            return sb.ToString();
        }

        /// <summary>
        /// 当前进程是否真正被 UAC 提权。
        /// 判据一：TokenIsElevated（提权=1）；判据二：提升类型 == Full（=2）。
        /// 注意不能只看"是不是管理员组成员"——未提权时 Administrators 是 deny-only。
        /// </summary>
        public static bool IsAdministrator()
        {
            IntPtr token = IntPtr.Zero;
            try
            {
                if (!Native.OpenProcessToken(Native.GetCurrentProcess(), Native.TOKEN_QUERY, out token))
                    return false;

                IntPtr buf = Marshal.AllocHGlobal(4);
                try
                {
                    int ret;
                    if (Native.GetTokenInformationRaw(token, Native.TOKEN_ELEVATION, buf, 4, out ret))
                    {
                        if (Marshal.ReadInt32(buf) != 0) return true;   // TokenIsElevated
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }

                return GetElevationType() == (int)Native.TokenElevationType.TokenElevationTypeFull;
            }
            catch { return false; }
            finally
            {
                if (token != IntPtr.Zero) Native.CloseHandle(token);
            }
        }

        private static void MessageBoxError(string text)
        {
            try
            {
                System.Windows.Forms.MessageBox.Show(text, "提示",
                    System.Windows.Forms.MessageBoxButtons.OK,
                    System.Windows.Forms.MessageBoxIcon.Warning);
            }
            catch { }
        }
    }
}
