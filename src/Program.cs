﻿using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("端口占用 / 文件占用 助手")]
[assembly: AssemblyProduct("端口占用助手")]
[assembly: AssemblyDescription("查询端口被哪些程序占用、检测文件被谁占用，并一键结束占用进程")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace PortKiller
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            MainForm form = new MainForm();

            int port = 0;
            string file = null;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if ((a == "--port" || a == "-p") && i + 1 < args.Length)
                {
                    int.TryParse(args[++i], out port);
                }
                else if ((a == "--file" || a == "-f") && i + 1 < args.Length)
                {
                    file = args[++i];
                }
                else if (port == 0)
                {
                    int t;
                    if (int.TryParse(a, out t)) port = t;
                    else if (File.Exists(a) || Directory.Exists(a)) file = a;
                }
            }

            if (file != null) form.RunFileCheck(file);
            if (port > 0) form.RunPortQuery(port);

            Application.Run(form);
        }
    }
}
