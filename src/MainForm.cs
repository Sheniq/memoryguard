using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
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
        private DataGridView _grid;
        private TextBox _txtSearch;
        private NumericUpDown _numDefault;
        private Label _lblHint;
        private CheckBox _chkFullscreen;
        private CheckBox _chkEco;
        private CheckBox _chkPriority;
        private CheckBox _chkTray;
        private CheckBox _chkAutoStart;
        private NumericUpDown _numInterval;
        private Label _lblLog;
        private Label _lblProbe;
        private NotifyIcon _tray;

        // ---------- 数据 ----------
        private AppConfig _cfg;
        private Monitor _monitor;
        private System.Threading.Timer _timer;
        private readonly object _lock = new object();

        private List<ProcGroup> _snapshot = new List<ProcGroup>();
        private bool _fsActive;
        private string _fsTitle = "";
        private string _fgExe = "";
        private bool _limiting;
        private int _limitedCount;
        private long _savedMB;
        private string _lastMsg = "";

        /// <summary>哪些软件被展开，按进程名记录，刷新后保持。</summary>
        private readonly HashSet<string> _expanded = new HashSet<string>();
        /// <summary>行索引表，key 为 "g:进程名" 或 "c:进程名:PID"。</summary>
        private readonly Dictionary<string, DataGridViewRow> _rows = new Dictionary<string, DataGridViewRow>();
        /// <summary>结构指纹，用于判断是否必须重建行。</summary>
        private string _structSig = "";
        /// <summary>展开/折叠后希望滚到视野内的行标记。</summary>
        private string _anchorTag = null;

        /// <summary>子进程行共用一个字体实例，避免每次重建都新建 Font 造成 GDI 句柄泄漏。</summary>
        private static readonly Font ChildFont = new Font("Microsoft YaHei UI", 8.5F);
        private static readonly Font SectionFont = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold);
        private static readonly string[] SectionTitles = { "应用", "后台进程", "Windows 进程" };
        private readonly HashSet<string> _sysTags = new HashSet<string>();

        private bool _busy;
        private bool _loadingGrid;
        private bool _reallyExit;
        private string _lastLogged = "";
        private System.Windows.Forms.Timer _idleTrim;
        private static readonly int _selfPid = System.Diagnostics.Process.GetCurrentProcess().Id;

        public MainForm()
        {
            _cfg = ConfigIO.Load();
            _monitor = new Monitor(_cfg);
            ConfigIO.Save(_cfg);

            BuildUI();

            _timer = new System.Threading.Timer(DoTick, null, 200, _cfg.ScanIntervalMs);

            _idleTrim = new System.Windows.Forms.Timer();
            _idleTrim.Interval = 12000;
            _idleTrim.Tick += OnIdleTrim;
            _idleTrim.Start();

            this.FormClosing += OnFormClosing;
        }

        // ==================== 界面构建 ====================
        private void BuildUI()
        {
            this.Text = "MemoryGuard · 后台内存管家";
            this.Size = new Size(1020, 740);
            this.MinimumSize = new Size(880, 620);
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
            _lblStatus.Size = new Size(640, 32);
            _lblStatus.Font = new Font("Microsoft YaHei UI", 15F, FontStyle.Bold);
            _lblStatus.ForeColor = Color.FromArgb(45, 52, 66);
            _lblStatus.Text = "正在初始化…";

            _lblSub = new Label();
            _lblSub.AutoSize = false;
            _lblSub.Location = new Point(22, 50);
            _lblSub.Size = new Size(700, 24);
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

            // 从托盘/最小化恢复时列表已被释放，立刻重建一次，避免出现空白
            this.VisibleChanged += delegate
            {
                if (this.Visible && _grid != null && _grid.Rows.Count == 0) DoTick(null);
            };
            this.Resize += delegate
            {
                if (this.WindowState != FormWindowState.Minimized &&
                    _grid != null && _grid.Rows.Count == 0) DoTick(null);
            };
        }

        // ==================== Tab 1: 后台进程 ====================
        private TabPage BuildProcessTab()
        {
            TabPage page = new TabPage("后台进程");
            page.BackColor = Color.White;
            page.Padding = new Padding(12, 8, 12, 8);

            // ---- 工具条 ----
            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Top;
            bar.Height = 50;
            bar.WrapContents = false;
            bar.BackColor = Color.White;
            bar.Padding = new Padding(0, 10, 0, 0);

            Label lbSearch = new Label();
            lbSearch.Text = "搜索";
            lbSearch.AutoSize = true;
            lbSearch.Margin = new Padding(0, 6, 6, 0);
            lbSearch.ForeColor = Color.FromArgb(110, 118, 130);

            _txtSearch = new TextBox();
            _txtSearch.Size = new Size(170, 26);
            _txtSearch.Margin = new Padding(0, 2, 18, 0);
            _txtSearch.BorderStyle = BorderStyle.FixedSingle;
            _txtSearch.TextChanged += OnSearchChanged;

            Label lbDefault = new Label();
            lbDefault.Text = "统一上限(MB)";
            lbDefault.AutoSize = true;
            lbDefault.Margin = new Padding(0, 6, 6, 0);
            lbDefault.ForeColor = Color.FromArgb(110, 118, 130);

            _numDefault = new NumericUpDown();
            _numDefault.Size = new Size(80, 26);
            _numDefault.Margin = new Padding(0, 2, 18, 0);
            _numDefault.Minimum = 20;
            _numDefault.Maximum = 8000;
            _numDefault.Increment = 10;
            _numDefault.TextAlign = HorizontalAlignment.Right;
            _numDefault.Value = Math.Max(20, Math.Min(8000, _cfg.DefaultLimitMB));
            _numDefault.BorderStyle = BorderStyle.FixedSingle;
            _numDefault.ValueChanged += OnDefaultLimitChanged;

            Button btnAll = MakeBarButton("全部展开", 92);
            btnAll.Click += delegate { ToggleAll(); };

            Button btnNow = MakeBarButton("立即执行一次", 110);
            btnNow.ForeColor = Color.FromArgb(41, 128, 185);
            btnNow.FlatAppearance.BorderColor = Color.FromArgb(52, 152, 219);
            btnNow.Click += delegate { ApplyNow(); };

            Button btnReset = MakeBarButton("清除自定义", 100);
            btnReset.Click += delegate { ResetOverrides(); };

            bar.Controls.Add(lbSearch);
            bar.Controls.Add(_txtSearch);
            bar.Controls.Add(lbDefault);
            bar.Controls.Add(_numDefault);
            bar.Controls.Add(btnAll);
            bar.Controls.Add(btnNow);
            bar.Controls.Add(btnReset);

            // ---- 说明 ----
            _lblHint = new Label();
            _lblHint.Dock = DockStyle.Top;
            _lblHint.Height = 26;
            _lblHint.TextAlign = ContentAlignment.MiddleLeft;
            _lblHint.Font = new Font("Microsoft YaHei UI", 8.5F);
            _lblHint.ForeColor = Color.FromArgb(150, 157, 168);
            _lblHint.Text = "系统关键进程和当前前台程序不参与限制　·　勾选＝参与限制，取消＝排除　·　点 ▶ 展开查看子进程";
            _lblHint.Padding = new Padding(0, 0, 0, 4);

            // ---- 列表 ----
            _grid = MakeGrid();
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;

            DataGridViewTextBoxColumn colTree = new DataGridViewTextBoxColumn();
            colTree.Name = "Tree";
            colTree.HeaderText = "";
            colTree.Width = 26;
            colTree.MinimumWidth = 26;
            colTree.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            colTree.ReadOnly = true;
            colTree.SortMode = DataGridViewColumnSortMode.NotSortable;
            colTree.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            _grid.Columns.Add(colTree);

            DataGridViewCheckBoxColumn colOn = new DataGridViewCheckBoxColumn();
            colOn.Name = "On";
            colOn.HeaderText = "限制";
            colOn.FillWeight = 42;
            colOn.MinimumWidth = 44;
            colOn.SortMode = DataGridViewColumnSortMode.NotSortable;
            _grid.Columns.Add(colOn);

            _grid.Columns.Add(MakeTextCol("Name", "软件 / 进程", 230, 170, DataGridViewContentAlignment.MiddleLeft));
            _grid.Columns.Add(MakeTextCol("Count", "进程数", 55, 52, DataGridViewContentAlignment.MiddleRight));
            _grid.Columns.Add(MakeTextCol("WS", "内存(MB)", 90, 80, DataGridViewContentAlignment.MiddleRight));
            _grid.Columns.Add(MakeEditCol("Limit", "上限(MB)", 75, 78));
            _grid.Columns.Add(MakeTextCol("State", "状态", 78, 76, DataGridViewContentAlignment.MiddleLeft));

            _grid.CellValueChanged += OnProcCellChanged;
            _grid.CurrentCellDirtyStateChanged += OnDirtyState;
            _grid.CellFormatting += OnCellFormatting;
            _grid.CellPainting += OnGridCellPainting;
            _grid.CellClick += OnGridCellClick;
            _grid.CellContentClick += OnGridCellContentClick;
            _grid.CellDoubleClick += OnGridCellDoubleClick;
            _grid.CellMouseMove += OnGridMouseMove;

            page.Controls.Add(_grid);
            page.Controls.Add(_lblHint);
            page.Controls.Add(bar);
            return page;
        }

        private Button MakeBarButton(string text, int width)
        {
            Button b = new Button();
            b.Text = text;
            b.Size = new Size(width, 28);
            b.Margin = new Padding(0, 1, 8, 0);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Color.FromArgb(200, 206, 214);
            b.BackColor = Color.White;
            b.ForeColor = Color.FromArgb(60, 68, 80);
            return b;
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
            g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            g.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(248, 249, 251);
            g.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(90, 98, 110);
            g.ColumnHeadersDefaultCellStyle.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(248, 249, 251);
            g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(232, 242, 252);
            g.DefaultCellStyle.SelectionForeColor = Color.FromArgb(40, 48, 60);
            g.DefaultCellStyle.Font = new Font("Microsoft YaHei UI", 9F);
            return g;
        }

        private DataGridViewTextBoxColumn MakeTextCol(string name, string header, int weight, int min,
            DataGridViewContentAlignment align)
        {
            DataGridViewTextBoxColumn c = new DataGridViewTextBoxColumn();
            c.Name = name;
            c.HeaderText = header;
            c.FillWeight = weight;
            c.MinimumWidth = min;
            c.ReadOnly = true;
            c.SortMode = DataGridViewColumnSortMode.NotSortable;
            c.DefaultCellStyle.Alignment = align;
            if (align == DataGridViewContentAlignment.MiddleRight)
                c.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
            return c;
        }

        private DataGridViewTextBoxColumn MakeEditCol(string name, string header, int weight, int min)
        {
            DataGridViewTextBoxColumn c = new DataGridViewTextBoxColumn();
            c.Name = name;
            c.HeaderText = header;
            c.FillWeight = weight;
            c.MinimumWidth = min;
            c.SortMode = DataGridViewColumnSortMode.NotSortable;
            c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            c.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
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
                    _fsTitle = _monitor.ForegroundExe;
                    _fgExe = _monitor.ForegroundExe;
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

        private List<ProcGroup> Snapshot()
        {
            lock (_lock) { return _snapshot; }
        }

        /// <summary>手动立即执行一次，不依赖全屏状态。</summary>
        private void ApplyNow()
        {
            try
            {
                _monitor.ApplyOnce();
                lock (_lock)
                {
                    _snapshot = _monitor.Groups;
                    _limiting = _monitor.LimitingActive;
                    _limitedCount = _monitor.LimitedGroupCount;
                    _savedMB = _monitor.LimitedSavedMB;
                    _lastMsg = _monitor.LastMessage;
                }
                UpdateUI();
            }
            catch { }
        }

        private void UpdateUI()
        {
            if (IsDisposed) return;

            List<ProcGroup> snap;
            bool fs, lim; int lc; long sv; string msg, title, fg;
            lock (_lock)
            {
                snap = _snapshot;
                fs = _fsActive;
                lim = _limiting;
                lc = _limitedCount;
                sv = _savedMB;
                msg = _lastMsg;
                title = _fsTitle;
                fg = _fgExe;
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
                _lblSub.Text = string.Format("已限制 {0} 个软件，释放约 {1} MB　|　全屏：{2}",
                    lc, sv, string.IsNullOrEmpty(title) ? "检测中" : title + ".exe");
                _btnToggle.Text = "暂停";
                _btnToggle.BackColor = Color.FromArgb(230, 126, 34);
            }
            else if (fs)
            {
                _lblStatus.Text = "检测到全屏";
                _lblStatus.ForeColor = Color.FromArgb(52, 73, 94);
                _lblSub.Text = string.Format("当前全屏：{0}.exe　|　没有软件超过 {1} MB",
                    title, _cfg.DefaultLimitMB);
                _btnToggle.Text = "暂停";
                _btnToggle.BackColor = Color.FromArgb(52, 152, 219);
            }
            else
            {
                _lblStatus.Text = "待机中";
                _lblStatus.ForeColor = Color.FromArgb(52, 73, 94);
                _lblSub.Text = _cfg.OnlyInFullscreen
                    ? string.Format("检测到全屏后开始限制，每个软件上限 {0} MB（当前前台：{1}）",
                        _cfg.DefaultLimitMB,
                        string.IsNullOrEmpty(fg) ? "—" : fg + ".exe")
                    : string.Format("常驻限制中：每个软件上限 {0} MB", _cfg.DefaultLimitMB);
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
                    if (fi.Exists && fi.Length > 512 * 1024) File.Delete(lp);
                    File.AppendAllText(lp, msg + Environment.NewLine);
                }
                catch { }
            }

            // 托盘常驻时界面不可见，此时把列表整体释放掉，把自身占用压到最低。
            // 重新打开窗口时会自动重建，用户看不到任何差别。
            bool visible = this.Visible && this.WindowState != FormWindowState.Minimized;
            if (!visible)
            {
                if (_grid != null && _grid.Rows.Count > 0)
                {
                    _loadingGrid = true;
                    try
                    {
                        _grid.Rows.Clear();
                        _rows.Clear();
                        _structSig = "";
                    }
                    catch { }
                    finally { _loadingGrid = false; }
                    TrimSelf();
                }
                return;
            }

            RefreshProcGrid(snap);
        }

        /// <summary>回收托管堆并把本进程的工作集交还系统，让常驻占用降到最低。</summary>
        private void TrimSelf()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                Native.TrimWorkingSet(_selfPid);
            }
            catch { }
        }

        /// <summary>
        /// 空闲自压：窗口开着但用户没在看（不在前台）时，定期把工作集交还系统。
        /// 用户正盯着界面时不动，避免重绘时从硬盘读页面造成卡顿。
        /// </summary>
        private void OnIdleTrim(object sender, EventArgs e)
        {
            try
            {
                if (!this.Visible || this.WindowState == FormWindowState.Minimized) return;
                if (Native.GetForegroundWindow() == this.Handle) return;
                TrimSelf();
            }
            catch { }
        }

        /// <summary>刷新列表。结构没变就只改数字，避免每两秒重建一次导致闪烁。</summary>
        private void RefreshProcGrid(List<ProcGroup> groups)
        {
            if (_grid == null || _grid.IsDisposed) return;
            if (groups == null) groups = new List<ProcGroup>();

            // 结构指纹：软件集合 + 展开状态 + 子进程集合
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < groups.Count; i++)
            {
                ProcGroup g = groups[i];
                sb.Append(g.Key).Append('|').Append(g.Category);
                bool exp = _expanded.Contains(g.Key);
                sb.Append(exp ? '1' : '0');
                if (exp)
                {
                    for (int j = 0; j < g.Items.Count; j++)
                        sb.Append(':').Append(g.Items[j].Pid);
                }
                sb.Append(';');
            }
            string sig = sb.ToString();

            _loadingGrid = true;
            try
            {
                if (sig != _structSig)
                {
                    Rebuild(groups);
                    _structSig = sig;
                }
                UpdateValues(groups);
            }
            catch { }
            finally { _loadingGrid = false; }

            ApplyFilter();
        }

        private void Rebuild(List<ProcGroup> groups)
        {
            int first = 0;
            object sel = null;
            object firstTag = null;
            try
            {
                if (_grid.Rows.Count > 0)
                {
                    first = _grid.FirstDisplayedScrollingRowIndex;
                    if (first >= 0 && first < _grid.Rows.Count) firstTag = _grid.Rows[first].Tag;
                }
                if (_grid.CurrentRow != null) sel = _grid.CurrentRow.Tag;
            }
            catch { }

            _grid.SuspendLayout();
            try { if (_grid.IsCurrentCellInEditMode) _grid.CancelEdit(); }
            catch { }
            _rows.Clear();
            _sysTags.Clear();
            try { _grid.Rows.Clear(); }
            catch { }

            // 按任务管理器的分层：应用 / 后台进程 / Windows 进程，各带一个分区标题行
            for (int cat = 0; cat < 3; cat++)
            {
                List<ProcGroup> list = new List<ProcGroup>();
                long catProcs = 0, catMB = 0;
                foreach (ProcGroup g in groups)
                {
                    if (g.Category != cat) continue;
                    list.Add(g);
                    catProcs += g.Items.Count;
                    catMB += g.WorkingMB;
                }
                if (list.Count == 0) continue;

                string stag = "s:" + cat;
                int si = _grid.Rows.Add();
                DataGridViewRow sr = _grid.Rows[si];
                sr.Tag = stag;
                sr.Height = 26;
                sr.ReadOnly = true;
                sr.Cells["Tree"].Value = "";
                sr.Cells["On"].Value = null;
                sr.Cells["Name"].Value = SectionTitles[cat] + "  ·  " + list.Count;
                sr.Cells["Count"].Value = catProcs;
                sr.Cells["WS"].Value = catMB;
                sr.Cells["Limit"].Value = "";
                sr.Cells["State"].Value = cat == 2 ? "不参与限制" : "";
                _rows[stag] = sr;

                foreach (ProcGroup g in list)
                {
                    string gtag = "g:" + g.Key;
                    int gi = _grid.Rows.Add();
                    DataGridViewRow row = _grid.Rows[gi];
                    row.Tag = gtag;
                    row.Height = 30;
                    if (!g.Limitable) _sysTags.Add(gtag);

                    bool exp = _expanded.Contains(g.Key);
                    row.Cells["Tree"].Value = exp ? "\u25BC" : "\u25B6";   // ▼ / ▶
                    row.Cells["Name"].Value = g.Caption;
                    _rows[gtag] = row;

                    if (!exp) continue;

                    foreach (PidInfo it in g.Items)
                    {
                        string ctag = "c:" + g.Key + ":" + it.Pid;
                        int ci = _grid.Rows.Add();
                        DataGridViewRow cr = _grid.Rows[ci];
                        cr.Tag = ctag;
                        cr.Height = 24;

                        cr.Cells["Tree"].Value = "";
                        cr.Cells["On"].Value = null;
                        cr.Cells["On"].ReadOnly = true;
                        cr.Cells["Name"].Value = "    └ PID " + it.Pid;
                        cr.Cells["Count"].Value = "";
                        cr.Cells["WS"].Value = it.WorkingMB;
                        cr.Cells["Limit"].Value = "";
                        cr.Cells["Limit"].ReadOnly = true;
                        cr.Cells["State"].Value = it.IsMain ? "保留工作集" : "";

                        _rows[ctag] = cr;
                    }
                }
            }

            _grid.ResumeLayout();

            // 先恢复选中行，再单独定位滚动位置（设置 CurrentCell 会顺带滚动，必须放在后面覆盖）
            try
            {
                if (sel != null)
                {
                    string st = Convert.ToString(sel);
                    DataGridViewRow r;
                    if (_rows.TryGetValue(st, out r) && r.Visible)
                        _grid.CurrentCell = r.Cells["Name"];
                }
            }
            catch { }

            try
            {
                // 展开/折叠时对准刚才点的那一行；普通刷新则贴在原来的首行，避免列表乱跳
                string target = _anchorTag;
                if (target == null) target = Convert.ToString(firstTag);

                int idx = -1;
                if (!string.IsNullOrEmpty(target))
                {
                    DataGridViewRow tr;
                    if (_rows.TryGetValue(target, out tr)) idx = tr.Index;
                }
                if (idx < 0 && _grid.Rows.Count > 0)
                    idx = Math.Max(0, Math.Min(first, _grid.Rows.Count - 1));

                if (idx >= 0) _grid.FirstDisplayedScrollingRowIndex = idx;
            }
            catch { }

            _anchorTag = null;
        }

        private void UpdateValues(List<ProcGroup> groups)
        {
            string fgKey = (_fgExe ?? "").ToLowerInvariant();

            // 分区标题行的合计
            int[] catGroups = new int[3];
            int[] catProcs = new int[3];
            long[] catMB = new long[3];
            foreach (ProcGroup g in groups)
            {
                if (g.Category < 0 || g.Category > 2) continue;
                catGroups[g.Category]++;
                catProcs[g.Category] += g.Count;
                catMB[g.Category] += g.WorkingMB;
            }
            for (int c = 0; c < 3; c++)
            {
                DataGridViewRow sr;
                if (!_rows.TryGetValue("s:" + c, out sr)) continue;
                sr.Cells["Name"].Value = SectionTitles[c] + "  ·  " + catGroups[c];
                sr.Cells["Count"].Value = catProcs[c];
                sr.Cells["WS"].Value = catMB[c];
            }

            foreach (ProcGroup g in groups)
            {
                DataGridViewRow row;
                if (!_rows.TryGetValue("g:" + g.Key, out row)) continue;

                row.Cells["Count"].Value = g.Count;
                row.Cells["WS"].Value = g.WorkingMB;
                row.Cells["Name"].Value = g.Caption;

                if (!g.Limitable)
                {
                    // Windows 进程：不给开关、不给上限，明确标出「不参与限制」
                    row.Cells["On"].Value = null;
                    row.Cells["On"].ReadOnly = true;
                    row.Cells["Limit"].Value = "";
                    row.Cells["Limit"].ReadOnly = true;
                    row.Cells["State"].Value = "系统";
                }
                else
                {
                    bool on = _cfg.IsEnabled(g.Key);
                    long limit = _cfg.LimitFor(g.Key);

                    row.Cells["On"].Value = on;
                    row.Cells["On"].ReadOnly = false;
                    row.Cells["Limit"].ReadOnly = false;
                    row.Cells["Limit"].Value = limit.ToString();

                    string st;
                    if (!on) st = "已排除";
                    else if (g.Key == fgKey) st = "前台程序";
                    else if (g.WorkingMB > limit) st = "超限";
                    else st = "正常";
                    row.Cells["State"].Value = st;
                }

                if (_expanded.Contains(g.Key))
                {
                    foreach (PidInfo it in g.Items)
                    {
                        DataGridViewRow cr;
                        if (_rows.TryGetValue("c:" + g.Key + ":" + it.Pid, out cr))
                            cr.Cells["WS"].Value = it.WorkingMB;
                    }
                }
            }
        }

        private void ApplyFilter()
        {
            if (_grid == null || _grid.IsDisposed) return;
            string q = _txtSearch == null ? "" : _txtSearch.Text.Trim();
            bool searching = q.Length > 0;

            foreach (DataGridViewRow row in _grid.Rows)
            {
                string tag = Convert.ToString(row.Tag);
                if (tag == null) continue;

                if (tag.StartsWith("c:", StringComparison.Ordinal))
                {
                    // 搜索时只看软件行；平时按展开状态显示
                    int c2 = tag.IndexOf(':', 2);
                    string key = c2 > 2 ? tag.Substring(2, c2 - 2) : "";
                    row.Visible = !searching && key.Length > 0 && _expanded.Contains(key);
                    continue;
                }

                if (tag.StartsWith("s:", StringComparison.Ordinal))
                {
                    // 分区标题在搜索时不显示，结果一屏看完更清楚
                    row.Visible = !searching;
                    continue;
                }

                if (!searching) { row.Visible = true; continue; }

                string name = Convert.ToString(row.Cells["Name"].Value);
                string keyName = tag.Substring(2);
                row.Visible = name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                           || keyName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        // ==================== 交互 ====================
        private void OnGridCellClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            if (_grid.Columns[e.ColumnIndex].Name != "Tree") return;
            ToggleExpand(_grid.Rows[e.RowIndex]);
        }

        private void OnGridCellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            string col = _grid.Columns[e.ColumnIndex].Name;
            if (col == "On" || col == "Limit") return;
            ToggleExpand(_grid.Rows[e.RowIndex]);
        }

        private void OnGridMouseMove(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            bool overTree = _grid.Columns[e.ColumnIndex].Name == "Tree";
            Cursor c = overTree && Convert.ToString(_grid.Rows[e.RowIndex].Tag).StartsWith("g:", StringComparison.Ordinal)
                ? Cursors.Hand : Cursors.Default;
            if (_grid.Cursor != c) _grid.Cursor = c;
        }

        private void ToggleExpand(DataGridViewRow row)
        {
            if (row == null) return;
            string tag = Convert.ToString(row.Tag);
            if (tag == null || !tag.StartsWith("g:", StringComparison.Ordinal)) return;

            string key = tag.Substring(2);
            if (!_expanded.Remove(key)) _expanded.Add(key);

            _anchorTag = tag;
            _structSig = "";
            RefreshProcGrid(Snapshot());
        }

        private void ToggleAll()
        {
            List<ProcGroup> snap = Snapshot();
            bool anyCollapsed = false;
            foreach (ProcGroup g in snap)
                if (!_expanded.Contains(g.Key) && g.Items.Count > 1) { anyCollapsed = true; break; }

            _expanded.Clear();
            if (anyCollapsed)
                foreach (ProcGroup g in snap)
                    if (g.Items.Count > 1) _expanded.Add(g.Key);

            // 找到按钮并改文字
            UpdateExpandButton(anyCollapsed ? "全部折叠" : "全部展开");

            _structSig = "";
            RefreshProcGrid(snap);
        }

        private void UpdateExpandButton(string text)
        {
            foreach (Control c in _tabs.TabPages[0].Controls)
            {
                FlowLayoutPanel fp = c as FlowLayoutPanel;
                if (fp == null) continue;
                foreach (Control b in fp.Controls)
                {
                    Button btn = b as Button;
                    if (btn != null && (btn.Text == "全部展开" || btn.Text == "全部折叠"))
                        btn.Text = text;
                }
            }
        }

        private void OnSearchChanged(object sender, EventArgs e)
        {
            ApplyFilter();
        }

        private void OnDirtyState(object sender, EventArgs e)
        {
            DataGridView g = sender as DataGridView;
            if (g != null && g.IsCurrentCellDirty)
                g.CommitEdit(DataGridViewDataErrorContexts.Commit);
        }

        private void OnProcCellChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (_loadingGrid || e.RowIndex < 0 || e.ColumnIndex < 0) return;

            DataGridViewRow row = _grid.Rows[e.RowIndex];
            string tag = Convert.ToString(row.Tag);
            if (tag == null || !tag.StartsWith("g:", StringComparison.Ordinal)) return;
            string key = tag.Substring(2);

            if (e.ColumnIndex == _grid.Columns["Limit"].Index)
            {
                int v;
                if (!int.TryParse(Convert.ToString(row.Cells["Limit"].Value), out v) || v <= 0)
                    return;
                if (v > 20000) v = 20000;

                ProcRule r = _cfg.EnsureRule(key);
                r.LimitMB = v;
                r.Enabled = true;
                Cleanup(key);
                ConfigIO.Save(_cfg);
                DoTick(null);
            }
        }

        /// <summary>
        /// 复选框只在真实点击时处理。以配置为唯一事实来源取反，
        /// 不依赖单元格当前值，避免程序刷新或残留消息造成误翻转。
        /// </summary>
        private void OnGridCellContentClick(object sender, DataGridViewCellEventArgs e)
        {
            if (_loadingGrid || e.RowIndex < 0 || e.ColumnIndex < 0) return;
            if (_grid.Columns[e.ColumnIndex].Name != "On") return;

            DataGridViewRow row = _grid.Rows[e.RowIndex];
            string tag = Convert.ToString(row.Tag);
            if (tag == null || !tag.StartsWith("g:", StringComparison.Ordinal)) return;
            string key = tag.Substring(2);

            bool wanted = !_cfg.IsEnabled(key);
            ProcRule r = _cfg.EnsureRule(key);
            r.Enabled = wanted;
            Cleanup(key);
            ConfigIO.Save(_cfg);

            _loadingGrid = true;
            try { row.Cells["On"].Value = wanted; }
            finally { _loadingGrid = false; }

            DoTick(null);
        }

        /// <summary>如果某条覆盖与默认行为完全一致，就删掉它，保持配置干净。</summary>
        private void Cleanup(string key)
        {
            ProcRule r = _cfg.FindRule(key);
            if (r == null) return;
            bool noCustomLimit = r.LimitMB <= 0 || r.LimitMB == _cfg.DefaultLimitMB;
            if (r.Enabled && noCustomLimit) _cfg.Rules.Remove(r);
        }

        private void OnCellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            DataGridView g = sender as DataGridView;
            if (g == null) return;

            string col = g.Columns[e.ColumnIndex].Name;

            if (col == "State")
            {
                string v = Convert.ToString(e.Value);
                if (v == "超限") e.CellStyle.ForeColor = Color.FromArgb(231, 76, 60);
                else if (v == "正常") e.CellStyle.ForeColor = Color.FromArgb(39, 174, 96);
                else if (v == "保留工作集") e.CellStyle.ForeColor = Color.FromArgb(190, 160, 90);
                else if (v == "不参与限制") e.CellStyle.ForeColor = Color.FromArgb(150, 156, 166);
                else if (v == "系统") e.CellStyle.ForeColor = Color.FromArgb(160, 166, 176);
                else e.CellStyle.ForeColor = Color.FromArgb(165, 171, 180);
                if (string.IsNullOrEmpty(v)) { }
                return;
            }

            string tag = Convert.ToString(g.Rows[e.RowIndex].Tag);

            // 分区标题行：加粗 + 浅底，视觉上和数据行分开
            if (tag != null && tag.StartsWith("s:", StringComparison.Ordinal))
            {
                e.CellStyle.BackColor = Color.FromArgb(236, 239, 244);
                e.CellStyle.ForeColor = Color.FromArgb(90, 99, 112);
                e.CellStyle.Font = SectionFont;
                return;
            }

            // Windows 进程行整体弱化
            if (tag != null && _sysTags.Contains(tag))
            {
                e.CellStyle.ForeColor = Color.FromArgb(163, 169, 178);
                return;
            }

            // 子进程行整体弱化。放在格式化里统一处理，避免给每行单独建样式对象吃内存。
            if (tag != null && tag.StartsWith("c:", StringComparison.Ordinal))
            {
                e.CellStyle.ForeColor = Color.FromArgb(145, 152, 163);
                e.CellStyle.Font = ChildFont;
            }
        }

        /// <summary>子进程行和系统进程行的「限制」格不画复选框。</summary>
        private void OnGridCellPainting(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            if (_grid.Columns[e.ColumnIndex].Name != "On") return;

            string tag = Convert.ToString(_grid.Rows[e.RowIndex].Tag);
            if (tag == null) return;
            if (!tag.StartsWith("c:", StringComparison.Ordinal) &&
                !tag.StartsWith("s:", StringComparison.Ordinal) &&
                !_sysTags.Contains(tag)) return;

            e.PaintBackground(e.CellBounds, true);
            e.Handled = true;
        }

        private void OnDefaultLimitChanged(object sender, EventArgs e)
        {
            _cfg.DefaultLimitMB = (int)_numDefault.Value;
            ConfigIO.Save(_cfg);
            RefreshProcGrid(Snapshot());
        }

        private void ResetOverrides()
        {
            if (_cfg.Rules.Count == 0) return;
            if (MessageBox.Show("将清除你对各个软件单独设置的上限与排除项，恢复为「全部按统一上限限制」。继续？",
                    "MemoryGuard", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                return;

            _cfg.Rules.Clear();
            ConfigIO.Save(_cfg);
            DoTick(null);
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
                if (_idleTrim != null) { _idleTrim.Stop(); _idleTrim.Dispose(); }
                _monitor.Shutdown();
                ConfigIO.Save(_cfg);
                if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
            }
            catch { }
        }
    }
}
