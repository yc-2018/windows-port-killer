﻿using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace PortKiller
{
    internal class LockEntry
    {
        public int Pid;
        public string AppName = "";
        public string ServiceName = "";
        public string ProcessName = "";
        public string ProcessPath = "";
        public string Type = "";
        public bool CanKill = true;
    }

    /// <summary>
    /// 使用 Restart Manager (rstrtmgr.dll) 查询占用某个文件/目录的进程。
    /// </summary>
    internal static class FileLockFinder
    {
        public static List<LockEntry> Find(string path, out string error)
        {
            error = null;
            List<LockEntry> list = new List<LockEntry>();

            uint handle;
            StringBuilder key = new StringBuilder(Native.CCH_RM_SESSION_KEY + 1);
            int res = Native.RmStartSession(out handle, 0, key);
            if (res != 0)
            {
                error = "无法启动 Restart Manager 会话 (错误码 " + res + ")";
                return list;
            }

            try
            {
                string[] resources = new string[] { path };
                res = Native.RmRegisterResources(handle, 1, resources, 0, null, 0, null);
                if (res != 0)
                {
                    error = "RmRegisterResources 失败 (错误码 " + res + ")，文件可能不存在或不可访问";
                    return list;
                }

                uint needed = 0;
                uint count = 0;
                uint reasons = 0;
                res = Native.RmGetList(handle, out needed, ref count, null, ref reasons);

                if (res == 0)
                {
                    // 没有进程占用
                    return list;
                }
                else if (res == Native.ERROR_MORE_DATA)
                {
                    Native.RM_PROCESS_INFO[] infos = new Native.RM_PROCESS_INFO[needed];
                    count = needed;
                    res = Native.RmGetList(handle, out needed, ref count, infos, ref reasons);
                    if (res != 0)
                    {
                        error = "RmGetList 失败 (错误码 " + res + ")";
                        return list;
                    }
                    for (int i = 0; i < infos.Length; i++)
                    {
                        Native.RM_PROCESS_INFO info = infos[i];
                        LockEntry e = new LockEntry();
                        e.Pid = info.Process.dwProcessId;
                        e.AppName = info.strAppName == null ? "" : info.strAppName;
                        e.ServiceName = info.strServiceShortName == null ? "" : info.strServiceShortName;
                        e.Type = AppTypeName(info.ApplicationType);
                        FillProcess(e);
                        list.Add(e);
                    }
                }
                else
                {
                    error = "RmGetList 失败 (错误码 " + res + ")";
                    return list;
                }
            }
            finally
            {
                Native.RmEndSession(handle);
            }

            return list;
        }

        private static string AppTypeName(Native.RM_APP_TYPE t)
        {
            switch (t)
            {
                case Native.RM_APP_TYPE.RmMainWindow: return "主窗口程序";
                case Native.RM_APP_TYPE.RmOtherWindow: return "窗口程序";
                case Native.RM_APP_TYPE.RmService: return "服务";
                case Native.RM_APP_TYPE.RmExplorer: return "资源管理器";
                case Native.RM_APP_TYPE.RmConsole: return "控制台程序";
                case Native.RM_APP_TYPE.RmCritical: return "关键系统进程";
                default: return "未知";
            }
        }

        private static void FillProcess(LockEntry e)
        {
            e.ProcessName = "PID " + e.Pid;
            if (e.Pid <= 4)
            {
                e.CanKill = false;
                if (e.Pid == 4) e.ProcessName = "System";
                return;
            }
            try
            {
                Process p = Process.GetProcessById(e.Pid);
                e.ProcessName = p.ProcessName;
                try
                {
                    if (p.MainModule != null) e.ProcessPath = p.MainModule.FileName;
                }
                catch { e.ProcessPath = "(无法读取路径)"; }
            }
            catch
            {
                e.ProcessName = "(已退出或无权限)";
            }
        }

        /// <summary>尝试独占打开文件，判断文件当前是否被占用。</summary>
        public static bool IsLocked(string path, out string reason)
        {
            reason = null;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    return false;
                }
            }
            catch (IOException ex)
            {
                reason = ex.Message;
                return true;
            }
            catch (UnauthorizedAccessException ex)
            {
                reason = ex.Message;
                return true;
            }
            catch (Exception ex)
            {
                reason = ex.Message;
                return true;
            }
        }
    }
}
