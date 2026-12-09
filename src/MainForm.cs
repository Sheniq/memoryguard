using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace MemoryGuard
{
    public partial class MainForm : Form
    {
        // ---------- 控件 ----------
        private Label _lblStatus;
        private Label _lblSub;
        private Button _btnToggle;
        private TabControl _tabs;
        private DataGridView _gridProc;
        private DataGridView _gridRules;
        private TextBox _txtSearch;
        private NumericUpDown _numDefault;
        private CheckBox _chkFullscreen;
        private CheckBox _chkEco;
        private CheckBox _chkPriority;
        private CheckBox _chkTray;
        private CheckBox _chkAutoStart;
        private NumericUpDown _numInterval;
        private Label _lblLog;
        private NotifyIcon _tray;

        // ---------- 数据 ----------
        private AppConfig _cfg;
        private Monitor _monitor;
        private System.Threading.Timer _timer;
        private readonly object _lock = new object();

        private List<ProcGroup> _snapshot = new List<ProcGroup>();
        private bool _fsActive;
        private string _fsTitle = "";
        private bool _limiting;
        private int _limitedCount;
        private long _savedMB;
        private string _lastMsg = "";

        private bool _busy;
        private bool _loadingGrid;
        private bool _reallyExit;
        private string _lastLogged = "";

        public MainForm()
        {
            _cfg = ConfigIO.Load();
            _monitor = new Monitor(_cfg);

            BuildUI();
            LoadRulesGrid();

            _timer = new System.Threading.Timer(DoTick, null, 200, _cfg.ScanIntervalMs);

            this.FormClosing += OnFormClosing;
        }

        // ==================== 界面构建 ====================
        private void BuildUI()
        {
            this.Text = "MemoryGuard · 后台内存管家";
            this.Size = new Size(1000, 720);
            this.MinimumSize = new Size(860, 600);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Font = new Font("Microsoft YaHei UI", 9F);
            this.BackColor = Color.FromArgb(246, 247, 249);
            this.Icon = MakeIcon();

            // ---------- 顶部状态区 ----------
            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = 88;
            top.BackColor = Color.White;
            top.Padding = new Padding(20, 14, 20, 10);

            _lblStatus = new Label();
            _lblStatus.AutoSize = false;
            _lblStatus.Location = new Point(20, 14);
            _lblStatus.Size = new Size(600, 32);
            _lblStatus.Font = new Font("Microsoft YaHei UI", 15F, FontStyle.Bold);
            _lblStatus.ForeColor = Color.FromArgb(45, 52, 66);
            _lblStatus.Text = "正在初始化…";

            _lblSub = new Label();
            _lblSub.AutoSize = false;
            _lblSub.Location = new Point(22, 50);
            _lblSub.Size = new Size(640, 24);
            _lblSub.Font = new Font("Microsoft YaHei UI", 9F);
            _lblSub.ForeColor = Color.FromArgb(120, 128, 140);
            _lblSub.Text = "";

            _btnToggle = new Button();
            _btnToggle.Size = new Size(120, 40);
            _btnToggle.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnToggle.FlatStyle = FlatStyle.Flat;
            _btnToggle.FlatAppearance.BorderSize = 0;
            _btnToggle.BackColor = Color.FromArgb(52, 152, 219);
            _btnToggle.ForeColor = Color.White;
            _btnToggle.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            _btnToggle.Text = "暂停";
            _btnToggle.Cursor = Cursors.Hand;
            _btnToggle.Click += OnTogglePause;

            top.Controls.Add(_lblStatus);
            top.Controls.Add(_lblSub);
            top.Controls.Add(_btnToggle);

            // 按钮位置必须相对 top 面板计算，且面板尺寸变化时重新对齐
            top.Resize += delegate
            {
                _btnToggle.Left = top.ClientSize.Width - _btnToggle.Width - 20;
                _btnToggle.Top = 24;
            };

            // ---------- 选项卡 ----------
            _tabs = new TabControl();
            _tabs.Dock = DockStyle.Fill;
            _tabs.Padding = new Point(16, 6);
            _tabs.Font = new Font("Microsoft YaHei UI", 9.5F);

            _tabs.TabPages.Add(BuildProcessTab());
            _tabs.TabPages.Add(BuildRulesTab());
            _tabs.TabPages.Add(BuildSettingsTab());

            // ---------- 底部日志 ----------
            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 32;
            bottom.BackColor = Color.FromArgb(238, 240, 243);
            bottom.Padding = new Padding(20, 0, 20, 0);

            _lblLog = new Label();
            _lblLog.Dock = DockStyle.Fill;
            _lblLog.TextAlign = ContentAlignment.MiddleLeft;
            _lblLog.Font = new Font("Microsoft YaHei UI", 8.5F);
            _lblLog.ForeColor = Color.FromArgb(130, 138, 150);
            _lblLog.Text = "就绪";
            bottom.Controls.Add(_lblLog);

            this.Controls.Add(_tabs);
            this.Controls.Add(top);
            this.Controls.Add(bottom);

            InitTray();
        }

        // ==================== Tab 1: 进程 ====================
        private TabPage BuildProcessTab()
        {
            TabPage page = new TabPage("进程限制");
            page.BackColor = Color.White;
            page.Padding = new Padding(12);

            Panel bar = new Panel();
            bar.Dock = DockStyle.Top;
            bar.Height = 46;
            bar.BackColor = Color.White;

            Label lbSearch = new Label();
            lbSearch.Text = "搜索";
            lbSearch.Location = new Point(0, 13);
            lbSearch.AutoSize = true;
            lbSearch.ForeColor = Color.FromArgb(110, 118, 130);

            _txtSearch = new TextBox();
            _txtSearch.Location = new Point(44, 9);
            _txtSearch.Size = new Size(220, 26);
            _txtSearch.BorderStyle = BorderStyle.FixedSingle;
            _txtSearch.TextChanged += OnSearchChanged;

            Label lbDefault = new Label();
            lbDefault.Text = "统一上限(MB)";
            lbDefault.Location = new Point(290, 13);
            lbDefault.AutoSize = true;
            lbDefault.ForeColor = Color.FromArgb(110, 118, 130);

            _numDefault = new NumericUpDown();
            _numDefault.Location = new Point(392, 9);
            _numDefault.Size = new Size(96, 26);
            _numDefault.Minimum = 20;
            _numDefault.Maximum = 8000;
            _numDefault.Increment = 10;
            _numDefault.TextAlign = HorizontalAlignment.Right;
            _numDefault.Value = Math.Max(20, Math.Min(8000, _cfg.DefaultLimitMB));
            _numDefault.BorderStyle = BorderStyle.FixedSingle;
            _numDefault.ValueChanged += OnDefaultLimitChanged;

            Button btnAllOn = new Button();
            btnAllOn.Text = "全部启用";
            btnAllOn.Location = new Point(494, 8);
            btnAllOn.Size = new Size(84, 28);
            btnAllOn.FlatStyle = FlatStyle.Flat;
            btnAllOn.FlatAppearance.BorderColor = Color.FromArgb(200, 206, 214);
            btnAllOn.Click += delegate { SetAllVisible(true); };

            Button btnAllOff = new Button();
            btnAllOff.Text = "全部停用";
            btnAllOff.Location = new Point(584, 8);
            btnAllOff.Size = new Size(84, 28);
            btnAllOff.FlatStyle = FlatStyle.Flat;
            btnAllOff.FlatAppearance.BorderColor = Color.FromArgb(200, 206, 214);
            btnAllOff.Click += delegate { SetAllVisible(false); };

            Button btnNow = new Button();
            btnNow.Text = "立即执行一次";
            btnNow.Location = new Point(680, 8);
            btnNow.Size = new Size(110, 28);
            btnNow.FlatStyle = FlatStyle.Flat;
            btnNow.FlatAppearance.BorderColor = Color.FromArgb(52, 152, 219);
            btnNow.ForeColor = Color.FromArgb(41, 128, 185);
            btnNow.Click += delegate { DoTick(null); };

            bar.Controls.Add(lbSearch);
            bar.Controls.Add(_txtSearch);
            bar.Controls.Add(lbDefault);
            bar.Controls.Add(_numDefault);
            bar.Controls.Add(btnAllOn);
            bar.Controls.Add(btnAllOff);
            bar.Controls.Add(btnNow);

            _gridProc = MakeGrid();
            _gridProc.Columns.Add(MakeCheckCol("On", "限制", 46, 40));
            _gridProc.Columns.Add(MakeTextCol("Name", "程序 / 进程名", 210, 150));
            _gridProc.Columns.Add(MakeTextCol("Cat", "分类", 90, 70));
            _gridProc.Columns.Add(MakeTextCol("Count", "进程数", 60, 55));
            _gridProc.Columns.Add(MakeTextCol("WS", "当前占用(MB)", 100, 90));
            _gridProc.Columns.Add(MakeLimitCol());
            _gridProc.Columns.Add(MakeTextCol("State", "状态", 78, 70));
            _gridProc.CellValueChanged += OnProcCellChanged;
            _gridProc.CurrentCellDirtyStateChanged += OnDirtyState;
            _gridProc.CellFormatting += OnCellFormatting;

            page.Controls.Add(_gridProc);
            page.Controls.Add(bar);
            return page;
        }

        // ==================== 表格工厂 ====================
        private DataGridView MakeGrid()
        {
            DataGridView g = new DataGridView();
            g.Dock = DockStyle.Fill;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.AllowUserToResizeRows = false;
            g.RowHeadersVisible = false;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            g.MultiSelect = false;
            g.BackgroundColor = Color.White;
            g.BorderStyle = BorderStyle.None;
            g.GridColor = Color.FromArgb(238, 240, 243);
            g.ColumnHeadersHeight = 36;
            g.RowTemplate.Height = 30;
            g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            g.EnableHeadersVisualStyles = false;
            g.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(248, 249, 251);
            g.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(90, 98, 110);
            g.ColumnHeadersDefaultCellStyle.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(248, 249, 251);
            g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(232, 242, 252);
            g.DefaultCellStyle.SelectionForeColor = Color.FromArgb(40, 48, 60);
            g.DefaultCellStyle.Font = new Font("Microsoft YaHei UI", 9F);
            return g;
        }

        private DataGridViewCheckBoxColumn MakeCheckCol(string name, string header, int weight, int min)
        {
            DataGridViewCheckBoxColumn c = new DataGridViewCheckBoxColumn();
            c.Name = name;
            c.HeaderText = header;
            c.FillWeight = weight;
            c.MinimumWidth = min;
            c.SortMode = DataGridViewColumnSortMode.NotSortable;
            return c;
        }

        private DataGridViewTextBoxColumn MakeTextCol(string name, string header, int weight, int min)
        {
            DataGridViewTextBoxColumn c = new DataGridViewTextBoxColumn();
            c.Name = name;
            c.HeaderText = header;
            c.FillWeight = weight;
            c.MinimumWidth = min;
            c.ReadOnly = true;
            c.SortMode = DataGridViewColumnSortMode.NotSortable;
            return c;
        }

        private DataGridViewTextBoxColumn MakeLimitCol()
        {
            DataGridViewTextBoxColumn c = new DataGridViewTextBoxColumn();
            c.Name = "Limit";
            c.HeaderText = "上限(MB)";
            c.FillWeight = 70;
            c.MinimumWidth = 75;
            c.SortMode = DataGridViewColumnSortMode.NotSortable;
            return c;
        }

        // ==================== 数据刷新 ====================
        private void DoTick(object state)
        {
            if (_busy) return;
            _busy = true;
            try
            {
                _monitor.Tick();

                lock (_lock)
                {
                    _snapshot = _monitor.Groups;
                    _fsActive = _monitor.FullscreenActive;
                    _fsTitle = string.IsNullOrEmpty(_monitor.FullscreenExe)
                        ? _monitor.FullscreenTitle
                        : _monitor.FullscreenExe + ".exe";
                    _limiting = _monitor.LimitingActive;
                    _limitedCount = _monitor.LimitedGroupCount;
                    _savedMB = _monitor.LimitedSavedMB;
                    _lastMsg = _monitor.LastMessage;
                }

                if (IsHandleCreated && !IsDisposed)
                {
                    try { BeginInvoke(new Action(UpdateUI)); }
                    catch { }
                }
            }
            catch { }
            finally { _busy = false; }
        }

        private void UpdateUI()
        {
            if (IsDisposed) return;

            List<ProcGroup> snap;
            bool fs, lim; int lc; long sv; string msg, title;
            lock (_lock)
            {
                snap = _snapshot;
                fs = _fsActive;
                lim = _limiting;
                lc = _limitedCount;
                sv = _savedMB;
                msg = _lastMsg;
                title = _fsTitle;
            }

            if (_cfg.Paused)
            {
                _lblStatus.Text = "已暂停";
                _lblStatus.ForeColor = Color.FromArgb(150, 155, 165);
                _lblSub.Text = "点击右侧「启用」恢复自动限制";
                _btnToggle.Text = "启用";
                _btnToggle.BackColor = Color.FromArgb(52, 152, 219);
            }
            else if (lim)
            {
                _lblStatus.Text = "正在限制后台内存";
                _lblStatus.ForeColor = Color.FromArgb(39, 174, 96);
                _lblSub.Text = string.Format("已限制 {0} 组程序，释放约 {1} MB　|　全屏：{2}",
                    lc, sv, string.IsNullOrEmpty(title) ? "检测中" : title);
                _btnToggle.Text = "暂停";
                _btnToggle.BackColor = Color.FromArgb(230, 126, 34);
            }
            else if (fs)
            {
                _lblStatus.Text = "检测到全屏";
                _lblStatus.ForeColor = Color.FromArgb(52, 73, 94);
                _lblSub.Text = string.Format("当前全屏：{0}　|　未发现超出上限的程序", title);
                _btnToggle.Text = "暂停";
                _btnToggle.BackColor = Color.FromArgb(52, 152, 219);
            }
            else
            {
                _lblStatus.Text = "待机中";
                _lblStatus.ForeColor = Color.FromArgb(52, 73, 94);
                _lblSub.Text = _cfg.OnlyInFullscreen
                    ? "检测到游戏全屏后自动开始限制后台程序"
                    : "未处于全屏，但已设置为常驻限制";
                _btnToggle.Text = "暂停";
                _btnToggle.BackColor = Color.FromArgb(52, 152, 219);
            }

            _lblLog.Text = string.IsNullOrEmpty(msg) ? "就绪" : msg;

            // 把每次限制/恢复写进日志文件，便于事后核对
            if (!string.IsNullOrEmpty(msg) && msg != _lastLogged)
            {
                _lastLogged = msg;
                try
                {
                    string lp = Path.Combine(ConfigIO.Dir, "activity.log");
                    FileInfo fi = new FileInfo(lp);
                    if (fi.Exists && fi.Length > 512 * 1024) File.Delete(lp);   // 防止无限增长
                    File.AppendAllText(lp, msg + Environment.NewLine);
                }
                catch { }
            }

            RefreshProcGrid(snap);
        }

        private void RefreshProcGrid(List<ProcGroup> groups)
        {
            if (_gridProc == null || _gridProc.IsDisposed) return;

            _loadingGrid = true;
            try
            {
                HashSet<string> seen = new HashSet<string>();

                foreach (ProcGroup g in groups)
                {
                    seen.Add(g.Key);
                    DataGridViewRow row = FindRowByKey(_gridProc, g.Key);

                    if (row == null)
                    {
                        ProcRule r = _cfg.FindRule(g.Key);
                        int idx = _gridProc.Rows.Add();
                        row = _gridProc.Rows[idx];
                        row.Tag = g.Key;
                        row.Cells["On"].Value = (r != null && r.Enabled);
                        row.Cells["Name"].Value = r != null && !string.IsNullOrEmpty(r.Display)
                            ? r.Display + "  (" + g.Name + ")"
                            : g.Name;
                        row.Cells["Cat"].Value = r != null ? r.Category : "自定义";
                        row.Cells["Limit"].Value = r != null && r.LimitMB > 0
                            ? r.LimitMB.ToString()
                            : _cfg.DefaultLimitMB.ToString();
                    }

                    row.Cells["Count"].Value = g.Count;
                    row.Cells["WS"].Value = g.WorkingMB;

                    ProcRule rule = _cfg.FindRule(g.Key);
                    long limit = (rule != null && rule.LimitMB > 0) ? rule.LimitMB : _cfg.DefaultLimitMB;
                    bool on = rule != null && rule.Enabled;

                    if (!on) row.Cells["State"].Value = "未启用";
                    else if (g.WorkingMB > limit) row.Cells["State"].Value = "超限";
                    else row.Cells["State"].Value = "正常";

                    ApplyVisibility(row);
                }

                // 清理已退出的进程
                for (int i = _gridProc.Rows.Count - 1; i >= 0; i--)
                {
                    string k = _gridProc.Rows[i].Tag as string;
                    if (k != null && !seen.Contains(k)) _gridProc.Rows.RemoveAt(i);
                }
            }
            catch { }
            finally { _loadingGrid = false; }
        }

        private DataGridViewRow FindRowByKey(DataGridView g, string key)
        {
            for (int i = 0; i < g.Rows.Count; i++)
            {
                if (object.Equals(g.Rows[i].Tag, key)) return g.Rows[i];
            }
            return null;
        }

        private void ApplyVisibility(DataGridViewRow row)
        {
            string q = _txtSearch == null ? "" : _txtSearch.Text.Trim();
            if (q.Length == 0) { row.Visible = true; return; }

            string name = Convert.ToString(row.Cells["Name"].Value);
            string tag = Convert.ToString(row.Tag);
            row.Visible = name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                       || tag.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void OnSearchChanged(object sender, EventArgs e)
        {
            if (_gridProc == null) return;
            foreach (DataGridViewRow row in _gridProc.Rows) ApplyVisibility(row);
        }

        private void SetAllVisible(bool on)
        {
            _loadingGrid = true;
            try
            {
                foreach (DataGridViewRow row in _gridProc.Rows)
                {
                    if (!row.Visible) continue;
                    string key = row.Tag as string;
                    if (key == null) continue;
                    if (BuiltinRules.IsProtected(key)) continue;

                    row.Cells["On"].Value = on;
                    ProcRule r = _cfg.FindRule(key);
                    if (r == null)
                    {
                        r = new ProcRule(key, key, "自定义", _cfg.DefaultLimitMB, on, "");
                        r.Custom = true;
                        _cfg.Rules.Add(r);
                    }
                    r.Enabled = on;
                }
                ConfigIO.Save(_cfg);
            }
            finally { _loadingGrid = false; }
            DoTick(null);
        }

        private void OnDirtyState(object sender, EventArgs e)
        {
            DataGridView g = sender as DataGridView;
            if (g != null && g.IsCurrentCellDirty)
                g.CommitEdit(DataGridViewDataErrorContexts.Commit);
        }

        private void OnProcCellChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (_loadingGrid || e.RowIndex < 0) return;

            DataGridViewRow row = _gridProc.Rows[e.RowIndex];
            string key = row.Tag as string;
            if (string.IsNullOrEmpty(key)) return;

            ProcRule r = _cfg.FindRule(key);
            if (e.ColumnIndex == _gridProc.Columns["On"].Index)
            {
                bool on = Convert.ToBoolean(row.Cells["On"].Value ?? false);
                if (BuiltinRules.IsProtected(key)) return;
                if (r == null)
                {
                    r = new ProcRule(key, key, "自定义", _cfg.DefaultLimitMB, on, "");
                    r.Custom = true;
                    _cfg.Rules.Add(r);
                }
                r.Enabled = on;
                ConfigIO.Save(_cfg);
                DoTick(null);
            }
            else if (e.ColumnIndex == _gridProc.Columns["Limit"].Index)
            {
                int v;
                if (!int.TryParse(Convert.ToString(row.Cells["Limit"].Value), out v) || v <= 0)
                    return;
                if (v > 20000) v = 20000;
                if (r == null)
                {
                    r = new ProcRule(key, key, "自定义", v, true, "");
                    r.Custom = true;
                    _cfg.Rules.Add(r);
                }
                r.LimitMB = v;
                ConfigIO.Save(_cfg);
            }
        }

        private void OnCellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            DataGridView g = sender as DataGridView;
            if (g == null || e.RowIndex < 0) return;

            string col = g.Columns[e.ColumnIndex].Name;
            if (col != "State") return;

            string v = Convert.ToString(e.Value);
            if (v == "超限") e.CellStyle.ForeColor = Color.FromArgb(231, 76, 60);
            else if (v == "正常") e.CellStyle.ForeColor = Color.FromArgb(39, 174, 96);
            else e.CellStyle.ForeColor = Color.FromArgb(160, 166, 176);
        }

        private void OnDefaultLimitChanged(object sender, EventArgs e)
        {
            _cfg.DefaultLimitMB = (int)_numDefault.Value;
            ConfigIO.Save(_cfg);
            if (_gridProc != null)
            {
                _loadingGrid = true;
                try
                {
                    foreach (DataGridViewRow row in _gridProc.Rows)
                    {
                        string key = row.Tag as string;
                        ProcRule r = _cfg.FindRule(key);
                        if (r == null || r.LimitMB <= 0)
                            row.Cells["Limit"].Value = _cfg.DefaultLimitMB.ToString();
                    }
                }
                finally { _loadingGrid = false; }
            }
        }

        private void OnTogglePause(object sender, EventArgs e)
        {
            _cfg.Paused = !_cfg.Paused;
            ConfigIO.Save(_cfg);
            DoTick(null);
        }

        // ==================== 窗口事件 ====================
        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!_reallyExit && _cfg.MinimizeToTray && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                this.Hide();
                if (_tray != null) _tray.ShowBalloonTip(1500, "MemoryGuard",
                    "已最小化到托盘，全屏时仍会自动限制后台内存。", ToolTipIcon.Info);
                return;
            }

            try
            {
                if (_timer != null) _timer.Dispose();
                _monitor.Shutdown();
                ConfigIO.Save(_cfg);
                if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
            }
            catch { }
        }
    }
}
