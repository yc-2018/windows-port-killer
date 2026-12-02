﻿using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace PortKiller
{
    /// <summary>
    /// 粘贴路径的清洗：从命令行/终端复制出来的路径常带双引号和空白，
    /// 例如  "D:\app\tool.exe"   （Ctrl+Shift+C 复制）
    /// </summary>
    internal static class PathInput
    {
        private static readonly Regex QuotedPath = new Regex("\"([^\"]+)\"", RegexOptions.Compiled);

        /// <summary>解析用户输入的文本，返回一个或多个干净路径。</summary>
        public static List<string> Parse(string raw)
        {
            List<string> result = new List<string>();
            if (raw == null) return result;

            string text = raw.Trim();
            if (text.Length == 0) return result;

            // 情况一：一次粘贴了多个带引号的路径  "C:\a.exe" "C:\b.exe"
            MatchCollection matches = QuotedPath.Matches(text);
            if (matches.Count > 0)
            {
                foreach (Match m in matches)
                {
                    string p = Strip(m.Groups[1].Value);
                    if (p.Length > 0) result.Add(p);
                }
                return result;
            }

            // 情况二：单个路径（可能带引号、可能带多余空白）
            string one = Strip(text);
            if (one.Length > 0) result.Add(one);
            return result;
        }

        /// <summary>去掉路径首尾的成对引号以及多余空白。</summary>
        public static string Strip(string value)
        {
            if (value == null) return "";
            string s = value.Trim();

            // 首尾的引号分别去除（Windows 路径本身不允许包含引号）
            if (s.Length > 0 && (s[0] == '"' || s[0] == '\'')) s = s.Substring(1).Trim();
            if (s.Length > 0 && (s[s.Length - 1] == '"' || s[s.Length - 1] == '\''))
                s = s.Substring(0, s.Length - 1).Trim();

            return s;
        }

        /// <summary>把一批路径都清洗一遍。</summary>
        public static List<string> StripAll(IEnumerable<string> paths)
        {
            List<string> result = new List<string>();
            if (paths == null) return result;
            foreach (string p in paths)
            {
                string s = Strip(p);
                if (s.Length > 0) result.Add(s);
            }
            return result;
        }
    }
}
