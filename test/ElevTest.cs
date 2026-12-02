﻿using System;
using System.Runtime.InteropServices;

namespace PortKiller.Test
{
    internal static class ElevTest
    {
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool OpenProcessToken(IntPtr p, uint access, out IntPtr token);
        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool GetTokenInformation(IntPtr token, int cls, IntPtr info, int len, out int ret);

        private static int Main()
        {
            IntPtr token;
            OpenProcessToken(GetCurrentProcess(), 0x0008, out token);

            Console.WriteLine("cls  ok    retLen  value   (4-byte probe)");
            for (int cls = 10; cls <= 30; cls++)
            {
                IntPtr buf = Marshal.AllocHGlobal(64);
                int ret;
                bool ok = GetTokenInformation(token, cls, buf, 4, out ret);
                int v = Marshal.ReadInt32(buf);
                Console.WriteLine("{0,-4} {1,-5} {2,-7} {3}", cls, ok, ret, v);
                Marshal.FreeHGlobal(buf);
            }
            CloseHandle(token);
            return 0;
        }
    }
}
