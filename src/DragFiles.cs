﻿using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows.Forms;

namespace PortKiller
{
    /// <summary>
    /// 从拖放数据中提取文件路径，兼容三种实际形态：
    ///   1) string[]            —— 资源管理器拖文件时的标准形态；
    ///   2) MemoryStream        —— 某些程序用 DROPFILES 结构当流传；
    ///   3) IStream (COM 对象)  —— OLE 以 TYMED_ISTREAM 形式传来时的表现。
    /// </summary>
    internal static class DragFiles
    {
        [DllImport("kernel32.dll")]
        private static extern IntPtr GlobalLock(IntPtr hMem);

        [DllImport("kernel32.dll")]
        private static extern bool GlobalUnlock(IntPtr hMem);

        /// <summary>取出拖放里的文件路径；取不到返回 null。</summary>
        public static string[] Extract(System.Windows.Forms.IDataObject data)
        {
            if (data == null) return null;
            try
            {
                object o = data.GetData(DataFormats.FileDrop);
                string[] list = FromObject(o);
                if (list != null && list.Length > 0) return list;
            }
            catch { }
            return null;
        }

        private static string[] FromObject(object o)
        {
            if (o == null) return null;

            // 1) 标准形态：字符串数组
            string[] arr = o as string[];
            if (arr != null) return arr;

            // 2) 内存流（DROPFILES 结构）
            MemoryStream ms = o as MemoryStream;
            if (ms != null)
            {
                try { return ParseDropFilesBytes(ms.ToArray()); }
                catch { return null; }
            }

            // 3) COM 流对象
            try
            {
                IStream st = o as IStream;
                if (st != null)
                {
                    byte[] buf = new byte[8192];
                    IntPtr readPtr = Marshal.AllocHGlobal(4);
                    try
                    {
                        using (MemoryStream mem = new MemoryStream())
                        {
                            while (true)
                            {
                                st.Read(buf, buf.Length, readPtr);
                                int read = Marshal.ReadInt32(readPtr);
                                if (read <= 0) break;
                                mem.Write(buf, 0, read);
                                if (mem.Length > 4 * 1024 * 1024) break;
                            }
                            return ParseDropFilesBytes(mem.ToArray());
                        }
                    }
                    finally { Marshal.FreeHGlobal(readPtr); }
                }
            }
            catch { }

            // 4) 全局内存句柄
            try
            {
                IntPtr h = (IntPtr)o;
                if (h != IntPtr.Zero) return ParseDropFiles(h);
            }
            catch { }

            return null;
        }

        /// <summary>解析内存中的 DROPFILES 结构（宽字符 / ANSI 都支持）。</summary>
        private static string[] ParseDropFilesBytes(byte[] data)
        {
            if (data == null || data.Length < 20) return null;
            int pFiles = BitConverter.ToInt32(data, 0);
            bool wide = BitConverter.ToInt32(data, 16) != 0;
            if (pFiles < 0 || pFiles >= data.Length) return null;

            List<string> list = new List<string>();
            int pos = pFiles;
            while (pos < data.Length)
            {
                string s;
                if (wide)
                {
                    int start = pos;
                    while (pos + 1 < data.Length && !(data[pos] == 0 && data[pos + 1] == 0)) pos += 2;
                    if (pos + 1 >= data.Length) break;
                    s = System.Text.Encoding.Unicode.GetString(data, start, pos - start);
                    pos += 2;
                }
                else
                {
                    int start = pos;
                    while (pos < data.Length && data[pos] != 0) pos++;
                    if (pos >= data.Length) break;
                    s = System.Text.Encoding.Default.GetString(data, start, pos - start);
                    pos++;
                }
                if (s.Length == 0) break;
                list.Add(s);
            }
            return list.ToArray();
        }

        /// <summary>解析 HDROP 全局内存里的 DROPFILES 结构。</summary>
        private static string[] ParseDropFiles(IntPtr hGlobal)
        {
            if (hGlobal == IntPtr.Zero) return null;
            IntPtr p = GlobalLock(hGlobal);
            if (p == IntPtr.Zero) return null;
            try
            {
                int size = 0;
                while (Marshal.ReadByte(p, size) != 0 || Marshal.ReadByte(p, size + 1) != 0) size++;
                byte[] data = new byte[size + 2];
                Marshal.Copy(p, data, 0, size + 2);
                return ParseDropFilesBytes(data);
            }
            catch { return null; }
            finally { GlobalUnlock(hGlobal); }
        }
    }
}
