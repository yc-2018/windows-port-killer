﻿using System;
using System.Runtime.InteropServices;

namespace PortKiller.Test
{
    /// <summary>底层调试：枚举 (ipVersion, class) 组合，打印表头与首行原始数据。</summary>
    internal static class DebugMain
    {
        private static int Main(string[] args)
        {
            int[] versions = new int[] { 2, 23 };   // AF_INET, AF_INET6
            for (int v = 0; v < versions.Length; v++)
            {
                for (int cls = 0; cls <= 7; cls++)
                {
                    Probe(versions[v], cls, true);
                    Probe(versions[v], cls, false);
                }
            }
            return 0;
        }

        private static void Probe(int ipVersion, int cls, bool tcp)
        {
            int size = 0;
            IntPtr buf = IntPtr.Zero;
            uint res;
            if (tcp)
                res = Native.GetExtendedTcpTable(IntPtr.Zero, ref size, true, ipVersion, cls, 0);
            else
                res = Native.GetExtendedUdpTable(IntPtr.Zero, ref size, true, ipVersion, cls, 0);
            if (size <= 0)
            {
                Console.WriteLine("ip={0} cls={1} {2}: first-call res={3} size=0", ipVersion, cls, tcp ? "TCP" : "UDP", res);
                return;
            }
            buf = Marshal.AllocHGlobal(size);
            if (tcp)
                res = Native.GetExtendedTcpTable(buf, ref size, true, ipVersion, cls, 0);
            else
                res = Native.GetExtendedUdpTable(buf, ref size, true, ipVersion, cls, 0);
            if (res != 0)
            {
                Console.WriteLine("ip={0} cls={1} {2}: second-call res={3}", ipVersion, cls, tcp ? "TCP" : "UDP", res);
                Marshal.FreeHGlobal(buf);
                return;
            }
            byte[] data = new byte[size];
            Marshal.Copy(buf, data, 0, size);
            Marshal.FreeHGlobal(buf);

            int num = BitConverter.ToInt32(data, 0);
            int rowSize = num > 0 ? (data.Length - 4) / num : -1;
            Console.WriteLine("ip={0} cls={1} {2}: num={3} bufLen={4} rowSize={5}",
                ipVersion, cls, tcp ? "TCP" : "UDP", num, data.Length, rowSize);
            if (num <= 0 || rowSize <= 0) return;

            int show = Math.Min(rowSize / 4, 14);
            for (int r = 0; r < Math.Min(num, 3); r++)
            {
                int off = 4 + r * rowSize;
                string vals = "";
                for (int i = 0; i < show; i++)
                    vals += BitConverter.ToUInt32(data, off + i * 4) + " ";
                Console.WriteLine("    row{0}: {1}", r, vals);
            }
        }
    }
}
