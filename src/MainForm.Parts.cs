using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MemoryGuard
{
    public partial class MainForm
    {
        // ==================== Tab 2: 常见软件规则库 ====================
        private TabPage BuildRulesTab()
        {
            TabPage page = new TabPage("常见软件");
            page.BackColor = Color.White;
            page.Padding = new Padding(12);

            Panel bar = new Panel();
            bar.Dock = DockStyle.Top;
            bar.Height = 40;
            bar.BackColor = Color.White;

            Label tip = new Label();
            tip.Dock = DockStyle.Fill;
            tip.TextAlign = ContentAlignment.MiddleLeft;
            tip.ForeColor = Color.FromArgb(120, 128, 140);
            tip.Font = new Font("Microsoft YaHei UI", 8.8F);
            tip.Text = "勾选后，该软件在游戏全屏时会被限制。规则按「进程名」匹配，不依赖安装路径，换电脑同样生效。";
            bar.Controls.Add(tip);

            _gridRules = MakeGrid();
            _gridRules.Columns.Add(MakeCheckCol("ROn", "限制", 40, 42));
            _gridRules.Columns.Add(MakeTextCol("RName", "软件 / 进程", 160, 130));
            _gridRules.Columns.Add(MakeTextCol("RCat", "分类", 66, 66));
            _gridRules.Columns.Add(MakeLimitCol2("RLimit"));
            _gridRules.Columns.Add(MakeTextCol("RNote", "说明", 210, 150));
            _gridRules.CellValueChanged += OnRulesCellChanged;
            _gridRules.CurrentCellDirtyStateChanged += OnDirtyState;
            _gridRules.CellFormatting += OnRulesFormatting;

            page.Controls.Add(_gridRules);
            page.Controls.Add(bar);
            return page;
        }

        private DataGridViewTextBoxColumn MakeLimitCol2(string name)
        {
            DataGridViewTextBoxColumn c = new DataGridViewTextBoxColumn();
            c.Name = name;
            c.HeaderText = "上限(MB)";
            c.FillWeight = 62;
            c.MinimumWidth = 75;
            c.SortMode = DataGridViewColumnSortMode.NotSortable;
            return c;
        }

        private void LoadRulesGrid()
        {
            if (_gridRules == null) return;
            _loadingGrid = true;
            try
            {
                _gridRules.Rows.Clear();
                foreach (ProcRule r in _cfg.Rules)
                {
                    int i = _gridRules.Rows.Add();
                    DataGridViewRow row = _gridRules.Rows[i];
                    row.Tag = r.Key;
                    row.Cells["ROn"].Value = r.Enabled;
                    row.Cells["RName"].Value = string.IsNullOrEmpty(r.Display) ? r.Key : r.Display;
                    row.Cells["RCat"].Value = r.Category;
                    row.Cells["RLimit"].Value = r.LimitMB > 0 ? r.LimitMB.ToString() : _cfg.DefaultLimitMB.ToString();
                    row.Cells["RNote"].Value = r.Note;
                }
            }
            finally { _loadingGrid = false; }
        }

        private void OnRulesCellChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (_loadingGrid || e.RowIndex < 0) return;

            DataGridViewRow row = _gridRules.Rows[e.RowIndex];
            string key = row.Tag as string;
            if (string.IsNullOrEmpty(key)) return;

            ProcRule r = _cfg.FindRule(key);
            if (r == null) return;

            if (e.ColumnIndex == _gridRules.Columns["ROn"].Index)
            {
                r.Enabled = Convert.ToBoolean(row.Cells["ROn"].Value ?? false);
                ConfigIO.Save(_cfg);
                DoTick(null);
            }
            else if (e.ColumnIndex == _gridRules.Columns["RLimit"].Index)
            {
                int v;
                if (!int.TryParse(Convert.ToString(row.Cells["RLimit"].Value), out v) || v <= 0) return;
                if (v > 20000) v = 20000;
                r.LimitMB = v;
                ConfigIO.Save(_cfg);
            }
        }

        private void OnRulesFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0) return;
            DataGridView g = sender as DataGridView;
            if (g == null) return;

            if (g.Columns[e.ColumnIndex].Name == "RNote")
            {
                string note = Convert.ToString(e.Value);
                if (!string.IsNullOrEmpty(note) && note.IndexOf("勿限制", StringComparison.Ordinal) >= 0)
                    e.CellStyle.ForeColor = Color.FromArgb(231, 76, 60);
                else
                    e.CellStyle.ForeColor = Color.FromArgb(150, 156, 166);
            }
        }

        // ==================== Tab 3: 设置 ====================
        private TabPage BuildSettingsTab()
        {
            TabPage page = new TabPage("设置");
            page.BackColor = Color.White;
            page.AutoScroll = true;

            int left = 30;
            int y = 22;

            page.Controls.Add(SectionLabel("触发时机", left, ref y));

            _chkFullscreen = MakeCheckBox("只在程序全屏时限制", left + 6, ref y);
            _chkFullscreen.Checked = _cfg.OnlyInFullscreen;
            _chkFullscreen.CheckedChanged += delegate
            {
                _cfg.OnlyInFullscreen = _chkFullscreen.Checked;
                ConfigIO.Save(_cfg);
                DoTick(null);
            };
            page.Controls.Add(_chkFullscreen);
            page.Controls.Add(Hint("开启（推荐）：检测到游戏全屏才开始限制，退出全屏立即恢复。关闭：全程持续限制。", left + 26, ref y));

            page.Controls.Add(SectionLabel("限制手段", left, ref y));

            _chkEco = MakeCheckBox("启用效率模式（Windows 11 EcoQoS）", left + 6, ref y);
            _chkEco.Checked = _cfg.UseEcoQos;
            _chkEco.CheckedChanged += delegate
            {
                _cfg.UseEcoQos = _chkEco.Checked;
                ConfigIO.Save(_cfg);
            };
            page.Controls.Add(_chkEco);
            page.Controls.Add(Hint("让系统把后台程序的 CPU 调度降到最低，不占资源但消息照常接收。", left + 26, ref y));

            _chkPriority = MakeCheckBox("降低被限制进程的优先级", left + 6, ref y);
            _chkPriority.Checked = _cfg.LowerPriority;
            _chkPriority.CheckedChanged += delegate
            {
                _cfg.LowerPriority = _chkPriority.Checked;
                ConfigIO.Save(_cfg);
            };
            page.Controls.Add(_chkPriority);
            page.Controls.Add(Hint("设为「低于正常」，与游戏抢 CPU 时自动让路。", left + 26, ref y));

            page.Controls.Add(SectionLabel("运行", left, ref y));

            _chkAutoStart = MakeCheckBox("开机自动启动", left + 6, ref y);
            _chkAutoStart.Checked = _cfg.AutoStart;
            _chkAutoStart.CheckedChanged += delegate
            {
                _cfg.AutoStart = _chkAutoStart.Checked;
                SetAutoStart(_cfg.AutoStart);
                ConfigIO.Save(_cfg);
            };
            page.Controls.Add(_chkAutoStart);
            page.Controls.Add(Hint("推荐开启。开机后常驻托盘，打游戏时无需手动打开即可生效。", left + 26, ref y));

            _chkTray = MakeCheckBox("关闭窗口时最小化到托盘", left + 6, ref y);
            _chkTray.Checked = _cfg.MinimizeToTray;
            _chkTray.CheckedChanged += delegate
            {
                _cfg.MinimizeToTray = _chkTray.Checked;
                ConfigIO.Save(_cfg);
            };
            page.Controls.Add(_chkTray);
            page.Controls.Add(Hint("关闭后点右上角 X 会直接退出，退出前会自动解除所有限制。", left + 26, ref y));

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
            btnOpen.Text = "打开配置文件位置";
            btnOpen.Location = new Point(left + 6, y);
            btnOpen.Size = new Size(150, 30);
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
            about.Size = new Size(760, 130);
            about.ForeColor = Color.FromArgb(130, 138, 150);
            about.Font = new Font("Microsoft YaHei UI", 8.8F);
            about.Text =
                "· 这里的「上限」是软上限：超过阈值时把该程序的后台进程内存换出到硬盘，\r\n" +
                "　 从而把物理内存让给游戏。它不是硬性截断，不会让程序崩溃。\r\n" +
                "· 主界面进程只降级、不压缩，避免切回聊天窗口时整屏重绘卡顿。\r\n" +
                "· 程序退出时会自动解除全部限制，不会留下副作用。\r\n" +
                "· 消息接收不受影响；但切回被限制的程序时，首次可能卡顿 1-2 秒。";
            page.Controls.Add(about);

            return page;
        }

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

        // ==================== 托盘与图标 ====================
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
