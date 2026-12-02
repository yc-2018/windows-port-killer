﻿using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PortKiller.Test
{
    /// <summary>
    /// 跨进程拖放自动化测试：
    ///   1) 弹出一个"源"窗口，里面放着待拖拽的文件；
    ///   2) 用真实鼠标事件（按下 -> 移动 -> 移动到目标 -> 松开）驱动 OLE 拖放；
    ///   3) 目标程序（端口占用助手.exe）收到拖放后会把结果写进 pk_debug_out.txt。
    /// 用法: DragDropTest.exe &lt;文件路径&gt; &lt;目标窗口句柄&gt; [dx] [dy]
    /// </summary>
    internal static class DragDropTest
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X, Y; }

        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] private static extern void mouse_event(uint f, uint dx, uint dy, uint d, IntPtr e);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr h, ref POINT p);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint GA_ROOT = 2;

        private const uint MOUSEEVENTF_MOVE = 0x0001;
        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;

        private static DataObject dragData;
        private static bool dragging;
        private static DragDropEffects result = DragDropEffects.None;

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("用法: DragDropTest.exe <文件路径> <目标窗口句柄> [dx] [dy]");
                return 1;
            }

            string file = args[0];
            IntPtr target = new IntPtr(long.Parse(args[1]));
            int dx = args.Length > 2 ? int.Parse(args[2]) : 300;
            int dy = args.Length > 3 ? int.Parse(args[3]) : 25;

            dragData = new DataObject();
            // 用 string[] 提供文件，WinForms 会自动转换成标准的 CF_HDROP（与资源管理器一致）
            dragData.SetData(DataFormats.FileDrop, new string[] { file });

            // 目标窗口置顶
            SetWindowPos(target, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
            ShowWindow(target, 9);
            BringWindowToTop(target);
            Thread.Sleep(600);

            // 计算目标落点的屏幕坐标
            POINT org;
            org.X = 0; org.Y = 0;
            ClientToScreen(target, ref org);
            int tx = org.X + dx;
            int ty = org.Y + dy;

            // 源窗口（"拖我"小窗）
            Form source = new Form();
            source.FormBorderStyle = FormBorderStyle.FixedToolWindow;
            source.StartPosition = FormStartPosition.Manual;
            source.Location = new Point(40, 40);
            source.Size = new Size(140, 70);
            source.Text = "拖我到右边";
            source.BackColor = Color.White;
            Label lbl = new Label();
            lbl.Text = "文件：" + Path.GetFileName(file);
            lbl.AutoSize = true;
            lbl.Location = new Point(10, 25);
            source.Controls.Add(lbl);
            source.MouseMove += delegate (object s, MouseEventArgs e)
            {
                if ((e.Button & MouseButtons.Left) != 0 && !dragging)
                {
                    dragging = true;
                    Console.WriteLine("开始 OLE 拖放...");
                    result = source.DoDragDrop(dragData, DragDropEffects.Copy);
                    Console.WriteLine("DoDragDrop 结果: " + result);
                    source.Close();
                }
            };

            // 鼠标动作线程：按下 -> 微动（触发拖放）-> 移到目标 -> 松开
            Thread mouse = new Thread(delegate ()
            {
                Thread.Sleep(1200);
                SetCursorPos(100, 70);          // 源窗口内部
                Thread.Sleep(300);
                mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, IntPtr.Zero);
                Thread.Sleep(200);
                mouse_event(MOUSEEVENTF_MOVE, 0, 0, 0, IntPtr.Zero);
                Thread.Sleep(300);
                mouse_event(MOUSEEVENTF_MOVE, 0, 0, 0, IntPtr.Zero);
                Thread.Sleep(400);

                POINT probe;
                probe.X = tx; probe.Y = ty;
                IntPtr under = WindowFromPoint(probe);
                IntPtr root = under == IntPtr.Zero ? IntPtr.Zero : GetAncestor(under, GA_ROOT);
                Console.WriteLine("落点窗口 == 目标窗口 ? " + (root == target));

                SetCursorPos(tx, ty);
                Thread.Sleep(500);
                mouse_event(MOUSEEVENTF_MOVE, 0, 0, 0, IntPtr.Zero);
                Thread.Sleep(300);
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, IntPtr.Zero);
            });
            mouse.IsBackground = true;
            mouse.Start();

            source.Show();
            Application.Run(source);

            SetWindowPos(target, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
            Console.WriteLine("最终结果: " + result);
            return result == DragDropEffects.Copy ? 0 : 3;
        }

        /// <summary>构造 shell 使用的 DROPFILES 内存格式。</summary>
        private static byte[] BuildDropFiles(string file)
        {
            byte[] name = Encoding.Unicode.GetBytes(file + "\0\0");
            int header = 20;   // DROPFILES: DWORD pFiles + POINT(8) + BOOL(4) + BOOL(4)
            byte[] data = new byte[header + name.Length];

            WriteInt32(data, 0, header);                 // pFiles
            WriteInt32(data, 4, 0);                      // pt.x
            WriteInt32(data, 8, 0);                      // pt.y
            WriteInt32(data, 12, 0);                     // fNC
            WriteInt32(data, 16, 1);                     // fWide = true (UTF-16)
            Buffer.BlockCopy(name, 0, data, header, name.Length);
            return data;
        }

        private static void WriteInt32(byte[] b, int off, int v)
        {
            b[off] = (byte)(v & 0xFF);
            b[off + 1] = (byte)((v >> 8) & 0xFF);
            b[off + 2] = (byte)((v >> 16) & 0xFF);
            b[off + 3] = (byte)((v >> 24) & 0xFF);
        }
    }
}
