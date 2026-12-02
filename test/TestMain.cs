﻿using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace PortKiller.Test
{
    /// <summary>控制台自检程序：验证端口 -> PID 解析、文件占用检测是否正确。</summary>
    internal static class TestMain
    {
        private static int Main(string[] args)
        {
            if (args.Length == 0)
            {
                Console.WriteLine("用法: TestApp.exe --port <端口> | --file <路径> | --dump");
                return 1;
            }

            string mode = args[0];
            if (mode == "--port" && args.Length > 1)
            {
                int port = int.Parse(args[1]);
                List<PortRow> rows = PortScanner.Scan(port, true);
                Console.WriteLine("端口 " + port + " 占用程序数: " + rows.Count);
                foreach (PortRow r in rows)
                {
                    Console.WriteLine(string.Format("  {0,-4} {1,-28} PID={2,-6} 连接数={3,-4} 本地={4} 路径={5}",
                        r.Protocol, r.ProcessName, r.Pid, r.Connections, r.LocalAddresses, r.ProcessPath));
                }
                return 0;
            }

            if (mode == "--file" && args.Length > 1)
            {
                string path = args[1];
                string err;
                List<LockEntry> locks = FileLockFinder.Find(path, out err);
                Console.WriteLine("文件: " + path);
                Console.WriteLine("占用进程数: " + locks.Count + (err != null ? "  错误: " + err : ""));
                foreach (LockEntry e in locks)
                {
                    Console.WriteLine(string.Format("  {0,-24} PID={1,-6} 类型={2,-8} 服务={3,-16} 路径={4}",
                        e.ProcessName, e.Pid, e.Type, e.ServiceName, e.ProcessPath));
                }
                string reason;
                bool locked = FileLockFinder.IsLocked(path, out reason);
                Console.WriteLine("是否被独占锁定: " + locked + (reason != null ? " (" + reason + ")" : ""));
                return 0;
            }

            if (mode == "--dump")
            {
                List<string> lines = PortScanner.DumpAll();
                Console.WriteLine("连接总数: " + lines.Count);
                foreach (string s in lines) Console.WriteLine(s);
                return 0;
            }

            if (mode == "--kill" && args.Length > 1)
            {
                int pid = int.Parse(args[1]);
                string msg;
                ProcessKiller.KillResult r = ProcessKiller.Kill(pid, false, out msg);
                Console.WriteLine("kill result: " + r + "  " + msg);
                return r == ProcessKiller.KillResult.Success ? 0 : 2;
            }

            if (mode == "--selftest")
            {
                string[] cases = new string[]
                {
                    "\"D:\\green\\aiexe\\端口停止\\dist\\端口占用助手.exe\"",
                    "\"C:\\one.exe\" \"D:\\two dir\\sub\"",
                    "  D:\\a b\\c.txt  ",
                    "'D:\\single\\quoted'",
                    "\"D:\\unclosed",
                    "\"\"",
                    "   "
                };
                foreach (string c in cases)
                {
                    List<string> parsed = PathInput.Parse(c);
                    Console.WriteLine("输入: [" + c + "]  ->  " + parsed.Count + " 个");
                    foreach (string p in parsed) Console.WriteLine("    [" + p + "]");
                }
                return 0;
            }

            if (mode == "--parse" && args.Length > 1)
            {
                List<string> parsed = PathInput.Parse(args[1]);
                Console.WriteLine("输入: [" + args[1] + "]");
                Console.WriteLine("解析出 " + parsed.Count + " 个路径:");
                foreach (string p in parsed) Console.WriteLine("  [" + p + "]");
                return 0;
            }

            if (mode == "--hold")
            {
                // 独占打开文件保持锁定，供测试用
                string path = args[1];
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    Console.WriteLine("holding: " + path);
                    Console.Out.Flush();
                    Thread.Sleep(600000);
                }
                return 0;
            }

            Console.WriteLine("未知参数");
            return 1;
        }
    }
}
