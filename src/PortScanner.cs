﻿using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;

namespace PortKiller
{
    /// <summary>一个占用端口的“程序”聚合行（按 PID 聚合）。</summary>
    internal class PortRow
    {
        public string Protocol = "";
        public string ProcessName = "";
        public string ProcessPath = "";
        public int Pid;
        public int Connections;
        public bool IsListener;
        public bool Outbound;
        public string LocalAddresses = "";
        public string RemoteAddresses = "";
        public bool CanKill = true;
        public string Note = "";
    }

    internal static class PortScanner
    {
        private static readonly string[] TcpStates = new string[]
        {
            "未知", "CLOSED", "LISTENING", "SYN_SENT", "SYN_RCD", "ESTABLISHED",
            "FIN_WAIT1", "FIN_WAIT2", "CLOSE_WAIT", "CLOSING", "LAST_ACK", "TIME_WAIT", "DELETE_TCB"
        };

        // 表结构常量（通过实测 iphlpapi 返回的内存布局确定）
        private const int TCP_TABLE_ALL_WITH_PID = 5;   // 含 PID 的全部 TCP 连接
        private const int UDP_TABLE_OWNER_PID = 1;      // 含 PID 的 UDP 表

        /// <summary>扫描指定端口，返回按进程聚合后的结果。</summary>
        public static List<PortRow> Scan(int port, bool includeUdp)
        {
            List<PortRow> result = new List<PortRow>();

            List<Conn> conns = new List<Conn>();
            conns.AddRange(ScanTcp(port, Native.AF_INET, false, true));
            conns.AddRange(ScanTcp(port, Native.AF_INET6, true, true));
            if (includeUdp)
            {
                conns.AddRange(ScanUdp(port, Native.AF_INET, false, true));
                conns.AddRange(ScanUdp(port, Native.AF_INET6, true, true));
            }

            Dictionary<string, PortRow> map = new Dictionary<string, PortRow>();
            foreach (Conn c in conns)
            {
                if (c.Pid == 0) continue;   // PID 0 = System Idle Process（TIME_WAIT 残留），不代表真实程序
                string key = c.Protocol + "|" + c.Pid;
                PortRow row;
                if (!map.TryGetValue(key, out row))
                {
                    row = new PortRow();
                    row.Protocol = c.Protocol;
                    row.Pid = c.Pid;
                    FillProcess(row);
                    map[key] = row;
                    result.Add(row);
                }
                row.Connections++;
                if (c.State == "LISTENING") row.IsListener = true;
                if (c.RemoteMatch) row.Outbound = true;
                if (row.LocalAddresses.Length == 0)
                    row.LocalAddresses = c.Local;
                else if (row.LocalAddresses.IndexOf(c.Local, StringComparison.OrdinalIgnoreCase) < 0)
                    row.LocalAddresses = row.LocalAddresses + ", " + c.Local;
                if (row.RemoteAddresses.Length == 0 && c.Remote.Length > 0)
                    row.RemoteAddresses = c.Remote;
            }

            result.Sort(delegate (PortRow a, PortRow b)
            {
                int c = b.Connections.CompareTo(a.Connections);
                if (c != 0) return c;
                c = string.Compare(a.ProcessName, b.ProcessName, StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c;
                return a.Pid.CompareTo(b.Pid);
            });
            return result;
        }

        /// <summary>自检用：导出所有 TCP/UDP 连接（含 PID），用于和 netstat -ano 对拍。</summary>
        public static List<string> DumpAll()
        {
            List<string> lines = new List<string>();
            List<Conn> conns = new List<Conn>();
            conns.AddRange(ScanTcp(0, Native.AF_INET, false, false));
            conns.AddRange(ScanTcp(0, Native.AF_INET6, true, false));
            conns.AddRange(ScanUdp(0, Native.AF_INET, false, false));
            conns.AddRange(ScanUdp(0, Native.AF_INET6, true, false));
            foreach (Conn c in conns)
            {
                string name = "";
                try
                {
                    Process p = Process.GetProcessById(c.Pid);
                    name = p.ProcessName;
                }
                catch { name = "?"; }
                lines.Add(c.Protocol + "|" + c.Local + "|" + c.Remote + "|" + c.State + "|" + c.Pid + "|" + name);
            }
            return lines;
        }

        private static void FillProcess(PortRow row)
        {
            row.ProcessName = "PID " + row.Pid;
            row.ProcessPath = "";
            if (row.Pid <= 4)
            {
                row.CanKill = false;
                row.Note = "系统核心进程";
                if (row.Pid == 4) { row.ProcessName = "System"; return; }
            }
            try
            {
                Process p = Process.GetProcessById(row.Pid);
                row.ProcessName = p.ProcessName;
                try
                {
                    if (p.MainModule != null) row.ProcessPath = p.MainModule.FileName;
                }
                catch { row.ProcessPath = "(无法读取路径)"; }
            }
            catch
            {
                row.ProcessName = "(已退出或无权限)";
            }
        }

        private class Conn
        {
            public string Protocol;
            public string Local;
            public string Remote;
            public string State;
            public int Pid;
            public bool RemoteMatch;   // 仅"远端端口"匹配（出站连接）
        }

        // ---------------- TCP ----------------
        private static List<Conn> ScanTcp(int port, int ipVersion, bool v6, bool filterByPort)
        {
            List<Conn> list = new List<Conn>();
            byte[] data = GetTable(ipVersion, true);
            if (data == null) return list;

            int num = BitConverter.ToInt32(data, 0);
            if (num <= 0) return list;
            int rowSize = ResolveRowSize(data.Length, num, v6 ? 56 : 24);
            if (rowSize <= 0) return list;

            for (int i = 0; i < num; i++)
            {
                int off = 4 + i * rowSize;
                if (off + rowSize > data.Length) break;

                int state;
                string local, remote;
                int localPort, remotePort, pid;

                if (!v6)
                {
                    // MIB_TCPROW: state, localAddr, localPort, remoteAddr, remotePort, owningPid
                    state = BitConverter.ToInt32(data, off);
                    localPort = ReadNetPort(data, off + 8);
                    remotePort = ReadNetPort(data, off + 16);
                    local = FormatV4(data, off + 4) + ":" + localPort;
                    remote = FormatV4(data, off + 12) + ":" + remotePort;
                    pid = BitConverter.ToInt32(data, off + 20);
                }
                else
                {
                    // MIB_TCP6ROW: localAddr[4], localScope, localPort, remoteAddr[4], remoteScope, remotePort, state, owningPid
                    localPort = ReadNetPort(data, off + 20);
                    remotePort = ReadNetPort(data, off + 44);
                    local = FormatV6(data, off, BitConverter.ToInt32(data, off + 16)) + ":" + localPort;
                    remote = FormatV6(data, off + 24, BitConverter.ToInt32(data, off + 40)) + ":" + remotePort;
                    state = BitConverter.ToInt32(data, off + 48);
                    pid = BitConverter.ToInt32(data, off + 52);
                }

                if (filterByPort && localPort != port && remotePort != port) continue;

                Conn c = new Conn();
                c.Protocol = "TCP";
                c.Local = local;
                c.Remote = remote;
                c.State = (state >= 0 && state < TcpStates.Length) ? TcpStates[state] : ("状态" + state);
                c.Pid = pid;
                c.RemoteMatch = (localPort != port && remotePort == port);
                list.Add(c);
            }
            return list;
        }

        // ---------------- UDP ----------------
        private static List<Conn> ScanUdp(int port, int ipVersion, bool v6, bool filterByPort)
        {
            List<Conn> list = new List<Conn>();
            byte[] data = GetTable(ipVersion, false);
            if (data == null) return list;

            int num = BitConverter.ToInt32(data, 0);
            if (num <= 0) return list;
            int rowSize = ResolveRowSize(data.Length, num, v6 ? 28 : 12);
            if (rowSize <= 0) return list;

            for (int i = 0; i < num; i++)
            {
                int off = 4 + i * rowSize;
                if (off + rowSize > data.Length) break;

                int localPort, pid;
                string local;
                if (!v6)
                {
                    // MIB_UDPROW_OWNER_PID: localAddr, localPort, owningPid
                    localPort = ReadNetPort(data, off + 4);
                    pid = BitConverter.ToInt32(data, off + 8);
                    local = FormatV4(data, off) + ":" + localPort;
                }
                else
                {
                    // MIB_UDP6ROW_OWNER_PID: localAddr[4], scope, localPort, owningPid
                    localPort = ReadNetPort(data, off + 20);
                    pid = BitConverter.ToInt32(data, off + 24);
                    local = FormatV6(data, off, BitConverter.ToInt32(data, off + 16)) + ":" + localPort;
                }
                if (filterByPort && localPort != port) continue;

                Conn c = new Conn();
                c.Protocol = "UDP";
                c.Local = local;
                c.Remote = "";
                c.State = "-";
                c.Pid = pid;
                list.Add(c);
            }
            return list;
        }

        // ---------------- 底层表读取 ----------------
        private static byte[] GetTable(int ipVersion, bool tcp)
        {
            int size = 0;
            IntPtr buf = IntPtr.Zero;
            try
            {
                uint res;
                if (tcp)
                {
                    res = Native.GetExtendedTcpTable(IntPtr.Zero, ref size, true, ipVersion, TCP_TABLE_ALL_WITH_PID, 0);
                }
                else
                {
                    res = Native.GetExtendedUdpTable(IntPtr.Zero, ref size, true, ipVersion, UDP_TABLE_OWNER_PID, 0);
                }
                if (size <= 0) return null;

                buf = Marshal.AllocHGlobal(size);
                if (tcp)
                {
                    res = Native.GetExtendedTcpTable(buf, ref size, true, ipVersion, TCP_TABLE_ALL_WITH_PID, 0);
                }
                else
                {
                    res = Native.GetExtendedUdpTable(buf, ref size, true, ipVersion, UDP_TABLE_OWNER_PID, 0);
                }
                if (res != Native.ERROR_SUCCESS) return null;

                byte[] data = new byte[size];
                Marshal.Copy(buf, data, 0, size);
                return data;
            }
            catch { return null; }
            finally
            {
                if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
            }
        }

        /// <summary>确定行长度：优先用已知结构长度，不一致时按缓冲区长度推算。</summary>
        private static int ResolveRowSize(int bufLen, int num, int expected)
        {
            if (num <= 0) return -1;
            if ((long)num * expected <= bufLen - 4) return expected;
            int guess = (bufLen - 4) / num;
            return guess > 0 ? guess : -1;
        }

        private static int ReadNetPort(byte[] data, int offset)
        {
            uint v = BitConverter.ToUInt32(data, offset);
            ushort p = (ushort)(v & 0xFFFF);
            // 网络字节序（低 16 位为端口，字节序反转）
            return (p >> 8) | ((p & 0xFF) << 8);
        }

        private static string FormatV4(byte[] data, int offset)
        {
            byte[] b = new byte[] { data[offset], data[offset + 1], data[offset + 2], data[offset + 3] };
            return new IPAddress(b).ToString();
        }

        private static string FormatV6(byte[] data, int offset, int scopeId)
        {
            byte[] b = new byte[16];
            Buffer.BlockCopy(data, offset, b, 0, 16);
            string s = new IPAddress(b).ToString();
            if (scopeId != 0) s = s + "%" + scopeId;
            return "[" + s + "]";
        }
    }
}
