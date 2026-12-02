﻿using System;
using System.Runtime.InteropServices;
using System.Text;

namespace PortKiller
{
    /// <summary>
    /// Win32 原生 API 声明层：IP Helper（端口 -> PID）+ Restart Manager（文件占用者）。
    /// </summary>
    internal static class Native
    {
        // ---------- IP Helper ----------
        public const int AF_INET = 2;   // IPv4
        public const int AF_INET6 = 23; // IPv6

        public const int ERROR_SUCCESS = 0;
        public const int ERROR_INSUFFICIENT_BUFFER = 122;

        // TCP_TABLE_CLASS
        public const int TCP_TABLE_ALL = 2;
        // UDP_TABLE_CLASS
        public const int UDP_TABLE_OWNER_PID = 2;

        [DllImport("iphlpapi.dll", SetLastError = true)]
        public static extern uint GetExtendedTcpTable(IntPtr pTcpTable, ref int dwOutBufLen, bool sort, int ipVersion, int tcpTableClass, int reserved);

        [DllImport("iphlpapi.dll", SetLastError = true)]
        public static extern uint GetExtendedUdpTable(IntPtr pUdpTable, ref int dwOutBufLen, bool sort, int ipVersion, int udpTableClass, int reserved);

        // ---------- Restart Manager ----------
        public const int CCH_RM_SESSION_KEY = 32;
        public const int ERROR_MORE_DATA = 234;

        public enum RM_APP_TYPE
        {
            RmUnknownApp = 0,
            RmMainWindow = 1,
            RmOtherWindow = 2,
            RmService = 3,
            RmExplorer = 4,
            RmConsole = 5,
            RmCritical = 1000
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RM_UNIQUE_PROCESS
        {
            public int dwProcessId;
            public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct RM_PROCESS_INFO
        {
            public RM_UNIQUE_PROCESS Process;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string strAppName;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
            public string strServiceShortName;

            public RM_APP_TYPE ApplicationType;
            public uint AppStatus;
            public uint TSSessionId;

            [MarshalAs(UnmanagedType.Bool)]
            public bool bRestartable;
        }

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        public static extern int RmStartSession(out uint pSessionHandle, int dwSessionFlags, StringBuilder strSessionKey);

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        public static extern int RmRegisterResources(uint pSessionHandle,
                                                     uint nFiles, string[] rgsFilenames,
                                                     uint nApplications, [In] RM_UNIQUE_PROCESS[] rgApplications,
                                                     uint nServices, string[] rgsServiceNames);

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        public static extern int RmGetList(uint dwSessionHandle,
                                          out uint pnProcInfoNeeded,
                                          ref uint pnProcInfo,
                                          [In, Out] RM_PROCESS_INFO[] rgAffectedApps,
                                          ref uint lpdwRebootReasons);

        [DllImport("rstrtmgr.dll", PreserveSig = true)]
        public static extern int RmEndSession(uint pSessionHandle);

        // ---------- 提权用 ----------
        [DllImport("user32.dll")]
        public static extern uint GetDpiForWindow(IntPtr hwnd);

        // ---------- 判断当前进程是否被提权（UAC） ----------
        public const uint TOKEN_QUERY = 0x0008;
        public const int TOKEN_ELEVATION_TYPE = 18;   // 实测：提权=2，未提权=3
        public const int TOKEN_ELEVATION = 20;         // 实测：TokenIsElevated，提权=1，未提权=0

        public enum TokenElevationType
        {
            TokenElevationTypeDefault = 0,
            TokenElevationTypeFull = 2,     // 已以管理员身份运行
            TokenElevationTypeLimited = 3   // 管理员账号但被 UAC 过滤（未提权）
        }

        [DllImport("kernel32.dll")]
        public static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("advapi32.dll", SetLastError = true)]
        public static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

        [DllImport("advapi32.dll", SetLastError = true)]
        public static extern bool GetTokenInformation(IntPtr TokenHandle, int TokenInformationClass,
            out TokenElevationType TokenInformation, int TokenInformationLength, out int ReturnLength);

        [DllImport("advapi32.dll", EntryPoint = "GetTokenInformation", SetLastError = true)]
        public static extern bool GetTokenInformationRaw(IntPtr TokenHandle, int TokenInformationClass,
            IntPtr TokenInformation, int TokenInformationLength, out int ReturnLength);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern int ShellExecuteEx(ref SHELLEXECUTEINFO lpExecInfo);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHELLEXECUTEINFO
        {
            public int cbSize;
            public uint fMask;
            public IntPtr hwnd;
            public string lpVerb;
            public string lpFile;
            public string lpParameters;
            public string lpDirectory;
            public int nShow;
            public IntPtr hInstApp;
            public IntPtr lpIDList;
            public string lpClass;
            public IntPtr hkeyClass;
            public uint dwHotKey;
            public IntPtr hIcon;
            public IntPtr hProcess;
        }
    }
}
