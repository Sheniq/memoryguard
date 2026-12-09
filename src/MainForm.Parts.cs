using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MemoryGuard
{
    public partial class MainForm
    {
        // ==================== Tab 2: 设置 ====================
        private TabPage BuildSettingsTab()
        {
            TabPage page = new TabPage("设置");
            page.BackColor = Color.White;
            page.AutoScroll = true;

            int left = 30;
            int y = 22;

            page.Controls.Add(SectionLabel("触发时机", left, ref y));

            _chkFullscreen = MakeCheckBox("只在检测到全屏时限制", left + 6, ref y);
            _chkFullscreen.Checked = _cfg.OnlyInFullscreen;
            _chkFullscreen.CheckedChanged += delegate
            {
                _cfg.OnlyInFullscreen = _chkFullscreen.Checked;
                ConfigIO.Save(_cfg);
                DoTick(null);
            };
            page.Controls.Add(_chkFullscreen);
            page.Controls.Add(Hint("开启（推荐）：进入游戏全屏才开始限制，退出全屏立即恢复。", left + 26, ref y));

            // ---- 全屏检测自检 ----
            Button btnProbe = new Button();
            btnProbe.Text = "测试全屏检测";
            btnProbe.Location = new Point(left + 6, y);
            btnProbe.Size = new Size(120, 30);
            btnProbe.FlatStyle = FlatStyle.Flat;
            btnProbe.FlatAppearance.BorderColor = Color.FromArgb(52, 152, 219);
            btnProbe.ForeColor = Color.FromArgb(41, 128, 185);
            btnProbe.Click += OnTestFullscreen;
            page.Controls.Add(btnProbe);

            Label lbProbeTip = new Label();
            lbProbeTip.Text = "点一下会隐藏窗口，5 秒后自动取一次检测结果，可用来逐款游戏验证";
            lbProbeTip.Location = new Point(left + 136, y + 7);
            lbProbeTip.AutoSize = true;
            lbProbeTip.ForeColor = Color.FromArgb(155, 162, 172);
            lbProbeTip.Font = new Font("Microsoft YaHei UI", 8.5F);
            page.Controls.Add(lbProbeTip);
            y += 38;

            _lblProbe = new Label();
            _lblProbe.Location = new Point(left + 6, y);
            _lblProbe.Size = new Size(760, 76);
            _lblProbe.Font = new Font("Consolas", 8.5F);
            _lblProbe.ForeColor = Color.FromArgb(130, 138, 150);
            _lblProbe.Text = "尚未测试";
            page.Controls.Add(_lblProbe);
            y += 84;

            page.Controls.Add(SectionLabel("限制手段", left, ref y));

            _chkEco = MakeCheckBox("启用效率模式（Windows 11 EcoQoS）", left + 6, ref y);
            _chkEco.Checked = _cfg.UseEcoQos;
            _chkEco.CheckedChanged += delegate
            {
                _cfg.UseEcoQos = _chkEco.Checked;
                ConfigIO.Save(_cfg);
            };
            page.Controls.Add(_chkEco);
            page.Controls.Add(Hint("让系统把后台程序的 CPU 调度降到最低，消息照常接收。Win10 会自动跳过。", left + 26, ref y));

            _chkPriority = MakeCheckBox("降低被限制进程的优先级", left + 6, ref y);
            _chkPriority.Checked = _cfg.LowerPriority;
            _chkPriority.CheckedChanged += delegate
            {
                _cfg.LowerPriority = _chkPriority.Checked;
                ConfigIO.Save(_cfg);
            };
            page.Controls.Add(_chkPriority);
            page.Controls.Add(Hint("设为「低于正常」，与游戏抢 CPU 时自动让路。", left + 26, ref y));

            page.Controls.Add(SectionLabel("启动与后台", left, ref y));

            _chkAutoStart = MakeCheckBox("开机自动启动", left + 6, ref y);
            _chkAutoStart.Checked = _cfg.AutoStart;
            _chkAutoStart.CheckedChanged += delegate
            {
                _cfg.AutoStart = _chkAutoStart.Checked;
                SetAutoStart(_cfg.AutoStart);
                ConfigIO.Save(_cfg);
            };
            page.Controls.Add(_chkAutoStart);
            page.Controls.Add(Hint("勾选后写入当前用户的启动项。程序路径改变时会自动更新为最新位置。", left + 26, ref y));

            _chkTray = MakeCheckBox("关闭窗口时最小化到托盘", left + 6, ref y);
            _chkTray.Checked = _cfg.MinimizeToTray;
            _chkTray.CheckedChanged += delegate
            {
                _cfg.MinimizeToTray = _chkTray.Checked;
                ConfigIO.Save(_cfg);
            };
            page.Controls.Add(_chkTray);
            page.Controls.Add(Hint("关闭后点右上角 X 会直接退出，退出前自动解除所有限制。", left + 26, ref y));

            Label lbInterval = new Label();
            lbInterval.Text = "检测间隔";
            lbInterval.Location = new Point(left + 6, y + 4);
            lbInterval.AutoSize = true;
            page.Controls.Add(lbInterval);

            _numInterval = new NumericUpDown();
            _numInterval.Location = new Point(left + 90, y);
            _numInterval.Size = new Size(70, 26);
            _numInterval.Minimum = 1;
            _numInterval.Maximum = 10;
            _numInterval.Value = Math.Max(1, Math.Min(10, _cfg.ScanIntervalMs / 1000));
            _numInterval.BorderStyle = BorderStyle.FixedSingle;
            _numInterval.ValueChanged += delegate
            {
                _cfg.ScanIntervalMs = (int)_numInterval.Value * 1000;
                ConfigIO.Save(_cfg);
                if (_timer != null) _timer.Change(200, _cfg.ScanIntervalMs);
            };
            page.Controls.Add(_numInterval);

            Label lbSec = new Label();
            lbSec.Text = "秒（越短反应越快，占用略高）";
            lbSec.Location = new Point(left + 168, y + 4);
            lbSec.AutoSize = true;
            lbSec.ForeColor = Color.FromArgb(150, 156, 166);
            page.Controls.Add(lbSec);
            y += 36;

            Button btnOpen = new Button();
            btnOpen.Text = "打开配置与日志位置";
            btnOpen.Location = new Point(left + 6, y);
            btnOpen.Size = new Size(160, 30);
            btnOpen.FlatStyle = FlatStyle.Flat;
            btnOpen.FlatAppearance.BorderColor = Color.FromArgb(200, 206, 214);
            btnOpen.Click += delegate
            {
                try { System.Diagnostics.Process.Start("explorer.exe", ConfigIO.Dir); }
                catch { }
            };
            page.Controls.Add(btnOpen);
            y += 44;

            page.Controls.Add(SectionLabel("说明", left, ref y));

            Label about = new Label();
            about.Location = new Point(left + 6, y);
            about.Size = new Size(790, 150);
            about.ForeColor = Color.FromArgb(130, 138, 150);
            about.Font = new Font("Microsoft YaHei UI", 8.8F);
            about.Text =
                "· 默认限制除系统软件外的所有后台程序，每个软件合计不超过统一上限（默认 100 MB）。\r\n" +
                "· 系统关键进程（explorer、svchost、显卡驱动等）和当前前台程序永不被限制。\r\n" +
                "· 「上限」是软上限：超过阈值时把该软件的后台进程内存换出到硬盘，把物理内存让给游戏，\r\n" +
                "　 它是换页而不是杀进程，不会让程序崩溃，也不会丢消息。\r\n" +
                "· 每个软件分组内占用最大的那个进程保留工作集，避免切回界面时整屏重绘卡顿。\r\n" +
                "· 程序退出时自动解除全部限制，不会留下副作用。切回被限制的程序时首次可能卡 1-2 秒。\r\n" +
                "· 输入法、加速器、远程控制这类进程被压制可能导致打字顿、掉线或画面卡死，可在列表里取消勾选排除。";
            page.Controls.Add(about);

            SyncAutoStart();
            return page;
        }

        // ==================== 全屏检测自检 ====================
        private void OnTestFullscreen(object sender, EventArgs e)
        {
            MessageBox.Show(
                "点击「确定」后窗口会隐藏，请在 5 秒内切回游戏的全屏画面。\r\n" +
                "5 秒后自动取一次检测结果并显示出来。",
                "测试全屏检测", MessageBoxButtons.OK, MessageBoxIcon.Information);

            this.WindowState = FormWindowState.Minimized;

            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 5000;
            t.Tick += delegate
            {
                t.Stop();
                t.Dispose();

                FullscreenProbe p = Native.Probe();

                this.WindowState = FormWindowState.Normal;
                this.Activate();

                _lblProbe.Text = FormatProbe(p);
                _lblProbe.ForeColor = p.IsFullscreen
                    ? Color.FromArgb(39, 174, 96)
                    : Color.FromArgb(190, 120, 90);
            };
            t.Start();
        }

        private string FormatProbe(FullscreenProbe p)
        {
            if (!p.HasWindow)
                return "结果：未检测到前台窗口\r\n" + p.Reason;

            return string.Format(
                "结果：{0}　{1}\r\n" +
                "进程：{2}.exe　窗口：{3}\r\n" +
                "窗口尺寸：{4} × {5}　显示器：{6} × {7}　标题栏：{8}\r\n" +
                "铺满显示器：{9}　铺满工作区：{10}　铺满虚拟桌面：{11}",
                p.IsFullscreen ? "判定为全屏 ✔" : "判定为不全屏 ✘",
                p.Reason,
                string.IsNullOrEmpty(p.Exe) ? "未知" : p.Exe,
                string.IsNullOrEmpty(p.ClassName) ? "未知" : p.ClassName,
                p.Window.Width, p.Window.Height,
                p.Monitor.Width, p.Monitor.Height,
                p.HasCaption ? "有" : "无",
                p.CoversMonitor ? "是" : "否",
                p.CoversWork ? "是" : "否",
                p.CoversVirtual ? "是" : "否");
        }

        // ==================== 布局小工具 ====================
        private Label SectionLabel(string text, int x, ref int y)
        {
            Label l = new Label();
            l.Text = text;
            l.Location = new Point(x, y);
            l.AutoSize = true;
            l.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            l.ForeColor = Color.FromArgb(45, 52, 66);
            y += 32;
            return l;
        }

        private CheckBox MakeCheckBox(string text, int x, ref int y)
        {
            CheckBox c = new CheckBox();
            c.Text = text;
            c.Location = new Point(x, y);
            c.AutoSize = true;
            c.ForeColor = Color.FromArgb(60, 68, 80);
            y += 26;
            return c;
        }

        private Label Hint(string text, int x, ref int y)
        {
            Label l = new Label();
            l.Text = text;
            l.Location = new Point(x, y);
            l.AutoSize = true;
            l.Font = new Font("Microsoft YaHei UI", 8.5F);
            l.ForeColor = Color.FromArgb(155, 162, 172);
            y += 34;
            return l;
        }

        // ==================== 自启动 ====================
        /// <summary>启动时校正一次：开关为开就确保注册表指向当前 exe（换目录后仍然有效）。</summary>
        private void SyncAutoStart()
        {
            if (!_cfg.AutoStart) return;
            SetAutoStart(true);
        }

        private void SetAutoStart(bool on)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey rk = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (rk == null) return;
                    if (on)
                        rk.SetValue("MemoryGuard", "\"" + Application.ExecutablePath + "\"");
                    else
                        rk.DeleteValue("MemoryGuard", false);
                }
            }
            catch { }
        }

        // ==================== 托盘与图标 ====================
        private void InitTray()
        {
            _tray = new NotifyIcon();
            _tray.Icon = this.Icon;
            _tray.Text = "MemoryGuard · 后台内存管家";
            _tray.Visible = true;

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("显示主界面", null, delegate { ShowMain(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, delegate { ExitApp(); });
            _tray.ContextMenuStrip = menu;
            _tray.DoubleClick += delegate { ShowMain(); };
        }

        private void ShowMain()
        {
            this.Show();
            if (this.WindowState == FormWindowState.Minimized)
                this.WindowState = FormWindowState.Normal;
            this.Activate();
        }

        private void ExitApp()
        {
            _reallyExit = true;
            this.Close();
        }

        private Icon MakeIcon()
        {
            Bitmap bmp = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (LinearGradientBrush br = new LinearGradientBrush(
                    new Rectangle(0, 0, 32, 32),
                    Color.FromArgb(64, 170, 232),
                    Color.FromArgb(38, 118, 178), 90f))
                {
                    g.FillEllipse(br, 1, 1, 30, 30);
                }
                using (Font f = new Font("Segoe UI", 14F, FontStyle.Bold))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString("M", f, Brushes.White, new RectangleF(0, 0, 32, 32), sf);
                }
            }

            IntPtr h = bmp.GetHicon();
            try
            {
                using (Icon tmp = Icon.FromHandle(h))
                    return (Icon)tmp.Clone();
            }
            finally { bmp.Dispose(); }
        }
    }
}
