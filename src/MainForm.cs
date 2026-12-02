﻿using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace PortKiller
{
    internal class MainForm : Form
    {
        private TabControl tabs;
        private TabPage tabPort;
        private TabPage tabFile;

        // 端口页
        private TextBox txtPort;
        private CheckBox chkUdp;
        private Button btnScan;
        private DataGridView dgvPort;

        // 文件页
        private TextBox txtPath;
        private Button btnCheck;
        private Button btnRefreshFile;
        private DataGridView dgvFile;
        private Panel dropZone;
        private List<string> currentFiles = new List<string>();

        private StatusStrip statusStrip;
        private ToolStripStatusLabel stStatus;
        private ToolStripStatusLabel stAdmin;

        private Panel topBarPanel;
        private Panel fileBarPanel;
        private Button btnAdmin;
        private Label lblFilePath;

        private bool silent;
        private int pendingPort = 0;
        private string pendingFile = null;

        public MainForm()
        {
            // .NET Framework 4.7+ 默认不开启 WinForms 高 DPI 自动缩放，
            // 这里自行按实际 DPI 缩放布局，保证单 exe、无需 app.config。
            AutoScaleMode = AutoScaleMode.None;
            BuildUi();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ApplyDpiScale();
        }

        private float lastDpiFactor = 1f;

        private float GetDpiFactor()
        {
            uint dpi = 0;
            try { dpi = Native.GetDpiForWindow(Handle); } catch { dpi = 0; }
            if (dpi == 0)
            {
                try { dpi = (uint)this.DeviceDpi; } catch { dpi = 96; }
            }
            if (dpi < 96) dpi = 96;
            return dpi / 96f;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x02E0)   // WM_DPICHANGED
            {
                float newFactor = GetDpiFactor();
                float delta = newFactor / lastDpiFactor;
                if (delta > 1.02f || delta < 0.98f)
                {
                    ScaleControlTree(this, delta);
                    lastDpiFactor = newFactor;
                }
            }
            base.WndProc(ref m);
        }

        private void ApplyDpiScale()
        {
            float f = GetDpiFactor();
            if (f <= 1.02f) { lastDpiFactor = f; return; }

            ScaleControlTree(this, f);
            lastDpiFactor = f;
            ClientSize = new Size((int)(ClientSize.Width * f), (int)(ClientSize.Height * f));
            MinimumSize = new Size((int)(MinimumSize.Width * f), (int)(MinimumSize.Height * f));
        }

        private static void ScaleControlTree(Control parent, float f)
        {
            foreach (Control child in parent.Controls)
            {
                TableLayoutPanel tlp = child as TableLayoutPanel;
                if (tlp != null) ScaleTableLayout(tlp, f);

                DataGridView gv = child as DataGridView;
                if (gv != null) ScaleGrid(gv, f);

                if (child.Dock == DockStyle.None)
                {
                    child.Location = new Point((int)(child.Left * f), (int)(child.Top * f));
                    child.Size = new Size((int)(child.Width * f), (int)(child.Height * f));
                }

                ScaleControlTree(child, f);
            }
        }

        private static void ScaleTableLayout(TableLayoutPanel t, float f)
        {
            foreach (RowStyle rs in t.RowStyles)
            {
                if (rs.SizeType == SizeType.Absolute) rs.Height = (int)(rs.Height * f);
            }
            foreach (ColumnStyle cs in t.ColumnStyles)
            {
                if (cs.SizeType == SizeType.Absolute) cs.Width = (int)(cs.Width * f);
            }
        }

        private static void ScaleGrid(DataGridView g, float f)
        {
            foreach (DataGridViewColumn col in g.Columns)
            {
                if (col.AutoSizeMode != DataGridViewAutoSizeColumnMode.Fill)
                    col.Width = (int)(col.Width * f);
            }
            g.RowTemplate.Height = (int)(g.RowTemplate.Height * f);
            g.ColumnHeadersHeight = (int)(g.ColumnHeadersHeight * f);
            ScalePadding(g.DefaultCellStyle, f);
            ScalePadding(g.ColumnHeadersDefaultCellStyle, f);
        }

        private static void ScalePadding(DataGridViewCellStyle style, float f)
        {
            Padding p = style.Padding;
            style.Padding = new Padding(
                (int)(p.Left * f), (int)(p.Top * f),
                (int)(p.Right * f), (int)(p.Bottom * f));
        }

        /// <summary>命令行模式：静默执行，不弹提示框。</summary>
        public void SetSilent(bool value)
        {
            silent = value;
        }

        public void RunPortQuery(int port)
        {
            pendingPort = port;
        }

        public void RunFileCheck(string path)
        {
            pendingFile = path;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ApplyManualLayout();
            // 窗口显示后再执行预置查询，避免控件尚未创建时文本被滚动裁剪
            if (pendingFile != null)
            {
                tabs.SelectedTab = tabFile;
                txtPath.Text = pendingFile;
                pendingFile = null;
                CheckPath(txtPath.Text.Trim());
            }
            if (pendingPort > 0)
            {
                txtPort.Text = pendingPort.ToString();
                pendingPort = 0;
                try { txtPort.Select(0, 0); } catch { }
                DoScanPort();
            }

            DebugDump();
        }

        /// <summary>提权重启时携带当前的查询状态，避免重新输入。</summary>
        private string BuildLaunchArgs()
        {
            try
            {
                string args = "";
                int p;
                if (int.TryParse(txtPort.Text.Trim(), out p) && p > 0 && p < 65536)
                    args = "--port " + p;
                if (currentFiles.Count == 1 && txtPath.Text.Trim().Length > 0)
                {
                    if (args.Length > 0) args += " ";
                    args += "--file \"" + txtPath.Text.Trim() + "\"";
                }
                return args;
            }
            catch { return ""; }
        }

        /// <summary>右侧按钮/输入框按实际宽度手工定位，避免高 DPI 下锚定计算越界。</summary>
        private void ApplyManualLayout()
        {
            try
            {
                if (topBarPanel != null && btnAdmin != null)
                {
                    btnAdmin.Location = new Point(
                        Math.Max(0, topBarPanel.ClientSize.Width - btnAdmin.Width - 14),
                        Math.Max(0, (topBarPanel.ClientSize.Height - btnAdmin.Height) / 2));
                }
                if (fileBarPanel != null && btnCheck != null && btnRefreshFile != null && txtPath != null)
                {
                    int w = fileBarPanel.ClientSize.Width;
                    btnRefreshFile.Location = new Point(Math.Max(0, w - btnRefreshFile.Width - 14), 9);
                    btnCheck.Location = new Point(Math.Max(0, btnRefreshFile.Left - btnCheck.Width - 8), 9);

                    // 输入框左边缘跟着标签实际宽度走，避免高 DPI 下文字被压住
                    int left = (lblFilePath != null) ? lblFilePath.Right + 10 : 92;
                    txtPath.Location = new Point(left, txtPath.Top);
                    int pathW = btnCheck.Left - left - 12;
                    if (pathW > 120) txtPath.Width = pathW;
                }
            }
            catch { }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ApplyManualLayout();
        }

        /// <summary>调试模式（exe 同目录放 pk_debug.txt）下追加一行日志，便于自动化校验。</summary>
        private void AppendDebug(string line)
        {
            try
            {
                string dir = Path.GetDirectoryName(Application.ExecutablePath);
                if (string.IsNullOrEmpty(dir)) return;
                if (!File.Exists(Path.Combine(dir, "pk_debug.txt"))) return;
                File.AppendAllText(Path.Combine(dir, "pk_debug_out.txt"), line + Environment.NewLine);
            }
            catch { }
        }

        /// <summary>在 exe 同目录放一个 pk_debug.txt 标记文件，即可导出布局与提权诊断信息。</summary>
        private void DebugDump()
        {
            try
            {
                string dir = Path.GetDirectoryName(Application.ExecutablePath);
                if (string.IsNullOrEmpty(dir)) return;
                if (!File.Exists(Path.Combine(dir, "pk_debug.txt"))) return;

                StringBuilder sb = new StringBuilder();
                sb.AppendLine("dpi=" + (int)(lastDpiFactor * 96));
                sb.AppendLine("isAdmin(token)=" + ProcessKiller.IsAdministrator());
                sb.AppendLine("isAdmin(dotnet)=" + ProcessKiller.IsAdministratorDotNet());
                sb.AppendLine("adminBtnVisible=" + (btnAdmin != null && btnAdmin.Visible));
                sb.AppendLine("elevType=" + ProcessKiller.GetElevationType());
                sb.AppendLine("tokenClasses=" + ProcessKiller.ProbeTokenClasses());
                sb.AppendLine("client=" + ClientSize.Width + "x" + ClientSize.Height);
                sb.AppendLine("rowH=" + dgvPort.RowTemplate.Height);
                File.WriteAllText(Path.Combine(dir, "pk_debug_out.txt"), sb.ToString());

                using (Bitmap bmp = new Bitmap(this.Width, this.Height))
                {
                    this.DrawToBitmap(bmp, new Rectangle(0, 0, this.Width, this.Height));
                    bmp.Save(Path.Combine(dir, "pk_debug_out.png"), System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            catch { }
        }

        private bool ShowMsg(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            if (silent) return true;
            return MessageBox.Show(text, caption, buttons, icon) == DialogResult.Yes;
        }

        // =====================================================================
        // 界面构建（使用 TableLayoutPanel，避免 Dock 顺序带来的布局不确定性）
        // =====================================================================
        private void BuildUi()
        {
            Text = "端口占用 / 文件占用 助手";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1080, 660);
            MinimumSize = new Size(920, 560);
            Font = new Font("Microsoft YaHei UI", 9F);
            AllowDrop = true;
            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 3;
            root.Margin = new Padding(0);
            root.Padding = new Padding(0);
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            Controls.Add(root);

            // ---------- 顶部工具条 ----------
            Panel topBar = new Panel();
            topBarPanel = topBar;
            topBar.Dock = DockStyle.Fill;
            topBar.BackColor = Color.FromArgb(245, 246, 248);
            topBar.Margin = new Padding(0);

            Label lblTitle = new Label();
            lblTitle.Text = "端口占用查询  ·  文件占用检测";
            lblTitle.AutoSize = true;
            lblTitle.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold);
            lblTitle.Location = new Point(14, 13);
            topBar.Controls.Add(lblTitle);

            Button btnAdmin = new Button();
            this.btnAdmin = btnAdmin;
            btnAdmin.Text = "以管理员身份重启";
            btnAdmin.Size = new Size(140, 28);
            btnAdmin.Location = new Point(900, 8);
            btnAdmin.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            btnAdmin.Click += delegate { ProcessKiller.RelaunchAsAdmin(BuildLaunchArgs()); };
            // 已经以管理员身份运行时就不必再显示这个按钮
            btnAdmin.Visible = !ProcessKiller.IsAdministrator();
            topBar.Controls.Add(btnAdmin);

            root.Controls.Add(topBar, 0, 0);

            // ---------- 标签页 ----------
            tabs = new TabControl();
            tabs.Dock = DockStyle.Fill;
            tabs.Padding = new Point(14, 6);
            tabs.Margin = new Padding(0);
            root.Controls.Add(tabs, 0, 1);

            tabPort = new TabPage("端口占用");
            tabFile = new TabPage("文件占用");
            tabs.TabPages.Add(tabPort);
            tabs.TabPages.Add(tabFile);

            BuildPortPage();
            BuildFilePage();

            // 所有子控件都注册为拖放目标，避免光标停在子控件上时显示"禁止"符号
            EnableDropTargets(this);

            // ---------- 状态栏 ----------
            statusStrip = new StatusStrip();
            stStatus = new ToolStripStatusLabel("就绪");
            stStatus.Spring = true;
            stStatus.TextAlign = ContentAlignment.MiddleLeft;
            stAdmin = new ToolStripStatusLabel(ProcessKiller.IsAdministrator()
                ? "管理员权限"
                : "普通权限（部分系统进程无法结束，可点右上角提权）");
            stAdmin.ForeColor = ProcessKiller.IsAdministrator() ? Color.DarkGreen : Color.DarkOrange;
            statusStrip.Items.Add(stStatus);
            statusStrip.Items.Add(stAdmin);
            root.Controls.Add(statusStrip, 0, 2);
        }

        // ================= 端口页 =================
        private void BuildPortPage()
        {
            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 1;
            layout.RowCount = 2;
            layout.Margin = new Padding(0);
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            tabPort.Controls.Add(layout);

            Panel pnl = new Panel();
            pnl.Dock = DockStyle.Fill;
            pnl.Margin = new Padding(0);
            pnl.Padding = new Padding(12, 10, 12, 6);

            Label lbl = new Label();
            lbl.Text = "端口号：";
            lbl.AutoSize = true;
            lbl.Location = new Point(14, 16);
            pnl.Controls.Add(lbl);

            txtPort = new TextBox();
            txtPort.Location = new Point(70, 12);
            txtPort.Width = 110;
            txtPort.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { DoScanPort(); e.Handled = true; e.SuppressKeyPress = true; }
            };
            pnl.Controls.Add(txtPort);

            btnScan = new Button();
            btnScan.Text = "查询占用程序";
            btnScan.Size = new Size(120, 28);
            btnScan.Location = new Point(195, 9);
            btnScan.Click += delegate { DoScanPort(); };
            pnl.Controls.Add(btnScan);

            chkUdp = new CheckBox();
            chkUdp.Text = "包含 UDP";
            chkUdp.AutoSize = true;
            chkUdp.Location = new Point(325, 15);
            chkUdp.Checked = true;
            pnl.Controls.Add(chkUdp);

            Label lblPortHint = new Label();
            lblPortHint.AutoSize = true;
            lblPortHint.ForeColor = Color.Gray;
            lblPortHint.Text = "提示：支持任意端口，如 80、443、3389、135；回车即可查询";
            lblPortHint.Location = new Point(420, 16);
            pnl.Controls.Add(lblPortHint);

            layout.Controls.Add(pnl, 0, 0);

            dgvPort = CreateGrid();
            dgvPort.Columns.Add(TextCol("colProto", "协议", 55));
            dgvPort.Columns.Add(TextCol("colName", "程序名", 175));
            dgvPort.Columns.Add(TextCol("colPid", "PID", 65));
            dgvPort.Columns.Add(TextCol("colState", "状态", 140));
            dgvPort.Columns.Add(TextCol("colLocal", "本地地址", 215));
            dgvPort.Columns.Add(TextCol("colCount", "连接数", 65));
            DataGridViewButtonColumn act = new DataGridViewButtonColumn();
            act.HeaderText = "操作";
            act.Name = "colAction";
            act.Text = "结束进程";
            act.UseColumnTextForButtonValue = true;
            act.Width = 85;
            dgvPort.Columns.Add(act);
            // 路径列放在最后并使用 Fill，避免把前面的按钮列挤出可视区
            dgvPort.Columns.Add(TextCol("colPath", "程序路径", 260));
            dgvPort.Columns["colPath"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;

            dgvPort.CellContentClick += OnPortActionClick;
            dgvPort.CellDoubleClick += OnPortActionClick;
            dgvPort.CellMouseDown += delegate (object s, DataGridViewCellMouseEventArgs e)
            {
                if (e.Button == MouseButtons.Right && e.RowIndex >= 0)
                    dgvPort.Rows[e.RowIndex].Selected = true;
            };
            dgvPort.ContextMenuStrip = BuildPortContextMenu();

            layout.Controls.Add(dgvPort, 0, 1);
        }

        private ContextMenuStrip BuildPortContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            ToolStripMenuItem kill = new ToolStripMenuItem("结束该进程");
            kill.Click += delegate { KillSelectedPortRow(); };
            ToolStripMenuItem killTree = new ToolStripMenuItem("结束该进程及其子进程");
            killTree.Click += delegate { KillSelectedPortRow(true); };
            ToolStripMenuItem copy = new ToolStripMenuItem("复制 PID");
            copy.Click += delegate
            {
                PortRow r = SelectedPortRow();
                if (r != null) TryCopy(r.Pid.ToString());
            };
            menu.Items.Add(kill);
            menu.Items.Add(killTree);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(copy);
            return menu;
        }

        private PortRow SelectedPortRow()
        {
            if (dgvPort.CurrentRow == null) return null;
            return dgvPort.CurrentRow.Tag as PortRow;
        }

        private void OnPortActionClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            DataGridViewColumn col = dgvPort.Columns[e.ColumnIndex];
            if (col == null || col.Name != "colAction") return;
            KillSelectedPortRow();
        }

        private void KillSelectedPortRow(bool withChildren = false)
        {
            PortRow r = SelectedPortRow();
            if (r == null) return;
            if (!r.CanKill)
            {
                ShowMsg("PID " + r.Pid + " 是系统核心进程，不能结束。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string q = withChildren
                ? "确定要结束进程 " + r.ProcessName + " (PID " + r.Pid + ") 及其所有子进程吗？"
                : "确定要结束进程 " + r.ProcessName + " (PID " + r.Pid + ") 吗？";
            if (!ShowMsg(q, "确认", MessageBoxButtons.YesNo, MessageBoxIcon.Question)) return;

            string msg;
            ProcessKiller.KillResult res = ProcessKiller.Kill(r.Pid, withChildren, out msg);
            SetStatus(res + ": " + msg);
            if (res == ProcessKiller.KillResult.Success)
            {
                System.Threading.Thread.Sleep(300);
                DoScanPort();
            }
            else
            {
                ShowMsg(msg, "结果", MessageBoxButtons.OK,
                    res == ProcessKiller.KillResult.NeedAdmin ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            }
        }

        private void DoScanPort()
        {
            int port;
            string text = txtPort.Text.Trim();
            if (text.Length == 0)
            {
                ShowMsg("请输入要查询的端口号。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                txtPort.Focus();
                return;
            }
            if (!int.TryParse(text, out port) || port < 1 || port > 65535)
            {
                ShowMsg("端口号必须是 1 - 65535 之间的数字。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtPort.Focus();
                txtPort.SelectAll();
                return;
            }

            SetStatus("正在查询端口 " + port + " ...");
            btnScan.Enabled = false;
            try
            {
                List<PortRow> rows = PortScanner.Scan(port, chkUdp.Checked);
                dgvPort.SuspendLayout();
                dgvPort.Rows.Clear();
                foreach (PortRow r in rows)
                {
                    int idx = dgvPort.Rows.Add(
                        r.Protocol,
                        r.ProcessName,
                        r.Pid.ToString(),
                        r.IsListener ? "LISTENING（监听）"
                            : (r.Outbound ? "出站连接到该端口" : "已建立连接"),
                        Trim(r.LocalAddresses, 120),
                        r.Connections.ToString(),
                        r.CanKill ? "结束进程" : "系统进程",
                        r.ProcessPath);
                    dgvPort.Rows[idx].Tag = r;
                    if (!r.CanKill)
                    {
                        dgvPort.Rows[idx].Cells["colAction"].Style.ForeColor = Color.Gray;
                        dgvPort.Rows[idx].DefaultCellStyle.ForeColor = Color.Gray;
                    }
                }
                dgvPort.ResumeLayout();
                dgvPort.Columns["colPath"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;

                if (rows.Count == 0)
                {
                    SetStatus("端口 " + port + " 没有任何程序在使用。");
                    ShowMsg("端口 " + port + " 上没有程序在使用。", "查询结果",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    SetStatus("端口 " + port + " 被 " + rows.Count + " 个程序占用。");
                }
            }
            catch (Exception ex)
            {
                SetStatus("查询失败: " + ex.Message);
                ShowMsg("查询失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                btnScan.Enabled = true;
            }
        }

        // ================= 文件页 =================
        private void BuildFilePage()
        {
            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 1;
            layout.RowCount = 3;
            layout.Margin = new Padding(0);
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 74F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            tabFile.Controls.Add(layout);

            Panel pnl = new Panel();
            fileBarPanel = pnl;
            pnl.Dock = DockStyle.Fill;
            pnl.Margin = new Padding(0);

            Label lbl = new Label();
            lbl.Text = "文件路径：";
            lbl.AutoSize = true;
            lbl.Location = new Point(14, 16);
            lblFilePath = lbl;
            pnl.Controls.Add(lbl);

            txtPath = new TextBox();
            txtPath.Location = new Point(92, 12);
            txtPath.Width = 700;
            txtPath.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            txtPath.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { CheckPath(txtPath.Text.Trim()); e.Handled = true; e.SuppressKeyPress = true; }
            };
            pnl.Controls.Add(txtPath);

            btnCheck = new Button();
            btnCheck.Text = "检测占用";
            btnCheck.Size = new Size(100, 28);
            btnCheck.Location = new Point(790, 9);
            btnCheck.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            btnCheck.Click += delegate { CheckPath(txtPath.Text.Trim()); };
            pnl.Controls.Add(btnCheck);

            btnRefreshFile = new Button();
            btnRefreshFile.Text = "刷新";
            btnRefreshFile.Size = new Size(80, 28);
            btnRefreshFile.Location = new Point(896, 9);
            btnRefreshFile.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            btnRefreshFile.Click += delegate { if (currentFiles.Count > 0) CheckFiles(currentFiles, true); };
            pnl.Controls.Add(btnRefreshFile);

            layout.Controls.Add(pnl, 0, 0);

            // 拖放区
            dropZone = new Panel();
            dropZone.Dock = DockStyle.Fill;
            dropZone.Margin = new Padding(0);
            dropZone.BackColor = Color.FromArgb(250, 250, 252);
            dropZone.BorderStyle = BorderStyle.FixedSingle;
            dropZone.AllowDrop = true;
            dropZone.DragEnter += OnDragEnter;
            dropZone.DragDrop += OnDragDrop;
            dropZone.DragLeave += OnDragLeave;

            Label lblDrop = new Label();
            lblDrop.Text = "把被锁定的文件（或文件夹）拖到这里 —— 立即显示是哪个程序占用它";
            lblDrop.Dock = DockStyle.Fill;
            lblDrop.TextAlign = ContentAlignment.MiddleCenter;
            lblDrop.ForeColor = Color.FromArgb(120, 120, 130);
            lblDrop.Font = new Font("Microsoft YaHei UI", 11F);
            dropZone.Controls.Add(lblDrop);

            layout.Controls.Add(dropZone, 0, 1);

            dgvFile = CreateGrid();
            dgvFile.Columns.Add(TextCol("colFile", "文件", 280));
            dgvFile.Columns.Add(TextCol("colFName", "程序名", 175));
            dgvFile.Columns.Add(TextCol("colFPid", "PID", 65));
            dgvFile.Columns.Add(TextCol("colFType", "类型", 105));
            dgvFile.Columns.Add(TextCol("colFService", "服务名", 130));
            DataGridViewButtonColumn actF = new DataGridViewButtonColumn();
            actF.HeaderText = "操作";
            actF.Name = "colAction";
            actF.Text = "结束进程";
            actF.UseColumnTextForButtonValue = true;
            actF.Width = 85;
            dgvFile.Columns.Add(actF);
            dgvFile.Columns.Add(TextCol("colFPath", "程序路径", 240));
            dgvFile.Columns["colFPath"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;

            dgvFile.CellContentClick += OnFileActionClick;
            dgvFile.CellDoubleClick += OnFileActionClick;
            dgvFile.ContextMenuStrip = BuildFileContextMenu();

            layout.Controls.Add(dgvFile, 0, 2);
        }

        private ContextMenuStrip BuildFileContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            ToolStripMenuItem kill = new ToolStripMenuItem("结束占用进程");
            kill.Click += delegate { KillSelectedFileRow(); };
            ToolStripMenuItem killTree = new ToolStripMenuItem("结束占用进程及其子进程");
            killTree.Click += delegate { KillSelectedFileRow(true); };
            menu.Items.Add(kill);
            menu.Items.Add(killTree);
            return menu;
        }

        private void OnFileActionClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            DataGridViewColumn col = dgvFile.Columns[e.ColumnIndex];
            if (col == null || col.Name != "colAction") return;
            KillSelectedFileRow();
        }

        private void KillSelectedFileRow(bool withChildren = false)
        {
            if (dgvFile.CurrentRow == null) return;
            LockEntry e = dgvFile.CurrentRow.Tag as LockEntry;
            if (e == null) return;
            if (!e.CanKill)
            {
                ShowMsg("PID " + e.Pid + " 是系统核心进程，不能结束。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string q = withChildren
                ? "确定要结束进程 " + e.ProcessName + " (PID " + e.Pid + ") 及其子进程吗？"
                : "确定要结束进程 " + e.ProcessName + " (PID " + e.Pid + ") 吗？";
            if (!ShowMsg(q, "确认", MessageBoxButtons.YesNo, MessageBoxIcon.Question)) return;

            string msg;
            ProcessKiller.KillResult res = ProcessKiller.Kill(e.Pid, withChildren, out msg);
            SetStatus(res + ": " + msg);
            if (res == ProcessKiller.KillResult.Success)
            {
                System.Threading.Thread.Sleep(300);
                CheckFiles(currentFiles, true);
            }
            else
            {
                ShowMsg(msg, "结果", MessageBoxButtons.OK,
                    res == ProcessKiller.KillResult.NeedAdmin ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            }
        }

        private void CheckPath(string path)
        {
            // 粘贴的路径可能带双引号（Ctrl+Shift+C 复制）或包含多个路径
            List<string> list = PathInput.Parse(path);
            if (list.Count == 0)
            {
                ShowMsg("请输入文件路径，或直接把文件拖到下面的区域。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            // 文本框里显示清洗后的真实路径
            txtPath.Text = list.Count == 1 ? list[0] : string.Join("  ", list.ToArray());
            CheckFiles(list, false);
        }

        private void CheckFiles(List<string> paths, bool isRefresh)
        {
            currentFiles = new List<string>(paths);
            SetStatus("正在检测占用 ...");
            try
            {
                dgvFile.SuspendLayout();
                dgvFile.Rows.Clear();
                int totalLocks = 0;
                bool anyError = false;

                foreach (string path in paths)
                {
                    if (!File.Exists(path) && !Directory.Exists(path))
                    {
                        AddInfoRow(path, "文件不存在或无法访问", null);
                        continue;
                    }

                    string err;
                    List<LockEntry> locks = FileLockFinder.Find(path, out err);
                    if (err != null) anyError = true;

                    string reason;
                    bool isLocked = FileLockFinder.IsLocked(path, out reason);

                    if (locks.Count == 0)
                    {
                        if (isLocked)
                            AddInfoRow(path, "文件被占用，但未能定位到占用进程（建议以管理员身份运行）", null);
                        else
                            AddInfoRow(path, "没有被占用，可以正常删除", null);
                        if (err != null) AddInfoRow(path, err, null);
                        continue;
                    }

                    totalLocks += locks.Count;
                    foreach (LockEntry e in locks) AddInfoRow(path, null, e);
                }
                dgvFile.ResumeLayout();
                dgvFile.Columns["colFPath"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;

                if (totalLocks > 0)
                    SetStatus("发现 " + totalLocks + " 个占用进程。");
                else
                    SetStatus("检测完成，没有发现占用进程。");

                AppendDebug("checked: " + string.Join(" | ", paths.ToArray()));

                if (!isRefresh && totalLocks == 0)
                    ShowMsg("该文件当前没有被占用，可以直接删除。", "检测结果",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                else if (!isRefresh && anyError)
                    ShowMsg("部分文件检测时出错，请查看列表中的说明。", "提示",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                SetStatus("检测失败: " + ex.Message);
                ShowMsg("检测失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void AddInfoRow(string file, string info, LockEntry e)
        {
            int idx;
            if (e != null)
            {
                idx = dgvFile.Rows.Add(
                    file,
                    e.ProcessName,
                    e.Pid.ToString(),
                    e.Type,
                    e.ServiceName,
                    e.CanKill ? "结束进程" : "系统进程",
                    e.ProcessPath);
                dgvFile.Rows[idx].Tag = e;
                if (!e.CanKill) dgvFile.Rows[idx].DefaultCellStyle.ForeColor = Color.Gray;
            }
            else
            {
                idx = dgvFile.Rows.Add(file, info, "", "", "", "", "");
                dgvFile.Rows[idx].DefaultCellStyle.ForeColor = Color.FromArgb(0, 120, 0);
            }
        }

        // ================= 拖放 =================
        /// <summary>
        /// WinForms 的 OLE 拖放只投递给"自己注册了 drop target"的控件，
        /// 因此必须给所有子控件都开启 AllowDrop，否则鼠标停在 Label/表格上会显示禁止符号。
        /// </summary>
        private void EnableDropTargets(Control parent)
        {
            foreach (Control c in parent.Controls)
            {
                try
                {
                    c.AllowDrop = true;
                    c.DragEnter += OnDragEnter;
                    c.DragDrop += OnDragDrop;
                    c.DragLeave += OnDragLeave;
                }
                catch { }
                EnableDropTargets(c);
            }
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            bool hasFile = e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop);
            AppendDebug("DragEnter on " + sender.GetType().Name + " hasFile=" + hasFile);
            if (hasFile)
            {
                e.Effect = DragDropEffects.Copy;
                if (dropZone != null && dropZone.IsHandleCreated)
                    dropZone.BackColor = Color.FromArgb(226, 240, 255);
            }
            else
            {
                e.Effect = DragDropEffects.None;
            }
        }
        private void OnDragLeave(object sender, EventArgs e)
        {
            if (dropZone != null) dropZone.BackColor = Color.FromArgb(250, 250, 252);
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            AppendDebug("DragDrop on " + sender.GetType().Name);
            if (dropZone != null) dropZone.BackColor = Color.FromArgb(250, 250, 252);
            if (e.Data == null) { AppendDebug("  data=null"); return; }

            string[] files = DragFiles.Extract(e.Data);
            AppendDebug("  解析到 " + (files == null ? 0 : files.Length) + " 个路径");
            if (files == null || files.Length == 0) return;

            tabs.SelectedTab = tabFile;
            List<string> list = PathInput.StripAll(files);
            if (list.Count == 0) return;
            txtPath.Text = list.Count == 1 ? list[0] : string.Join("  ", list.ToArray());
            CheckFiles(list, false);
        }

        // ================= 工具 =================
        private DataGridView CreateGrid()
        {
            DataGridView g = new DataGridView();
            g.Dock = DockStyle.Fill;
            g.Margin = new Padding(0);
            g.ReadOnly = true;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.AllowUserToResizeRows = false;
            g.RowHeadersVisible = false;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            g.MultiSelect = false;
            g.AutoGenerateColumns = false;
            g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;   // 尊重显式列宽
            g.BackgroundColor = Color.White;
            g.BorderStyle = BorderStyle.FixedSingle;
            // 行高与内边距：给中文留出足够的呼吸空间，避免文字挤在一起
            g.RowTemplate.Height = 30;
            g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.EnableResizing;
            g.ColumnHeadersHeight = 32;
            g.DefaultCellStyle.Padding = new Padding(4, 6, 4, 6);
            g.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
            g.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 6, 4, 6);
            g.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
            g.EnableHeadersVisualStyles = false;
            g.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(238, 240, 244);
            g.ColumnHeadersDefaultCellStyle.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            return g;
        }

        private DataGridViewTextBoxColumn TextCol(string name, string header, int width)
        {
            DataGridViewTextBoxColumn c = new DataGridViewTextBoxColumn();
            c.Name = name;
            c.HeaderText = header;
            c.Width = width;
            c.SortMode = DataGridViewColumnSortMode.Automatic;
            return c;
        }

        private void SetStatus(string text)
        {
            if (stStatus != null) stStatus.Text = text;
        }

        private void TryCopy(string text)
        {
            try { Clipboard.SetText(text); SetStatus("已复制：" + text); }
            catch { }
        }

        private static string Trim(string s, int max)
        {
            if (s == null) return "";
            if (s.Length <= max) return s;
            return s.Substring(0, max) + "…";
        }
    }
}
