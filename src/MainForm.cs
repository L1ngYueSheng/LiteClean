using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace LiteClean
{
    internal sealed class BufferedListView : ListView
    {
        public BufferedListView()
        {
            DoubleBuffered = true;
        }
    }

    internal sealed class MainForm : Form
    {
        private readonly TrayAppContext _appContext;
        private readonly AppConfig _config;
        private List<CacheRule> _allRules;
        private readonly Dictionary<string, ScanResult> _scanCache;
        private CancellationTokenSource _cts;
        private bool _isBusy;
        private bool _suppressItemChecked;

        // UI Controls
        private Panel _topPanel;
        private Panel _barPanel;
        private Panel _bottomPanel;

        private Label _lblTotalSpace;
        private Label _lblFileCount;
        private Label _lblMemory;
        private Label _lblAdminStatus;
        private Button _btnElevate;

        private ComboBox _cmbFilter;
        private Button _btnCheckAll;
        private Button _btnUncheckAll;
        private Button _btnSafePreset;
        private Button _btnMemOpt;
        private Button _btnScan;
        private Button _btnClean;
        private Button _btnAddCustom;
        private Button _btnCancel;

        private BufferedListView _listRules;
        private ListViewGroup _grpSystem;
        private ListViewGroup _grpApp;
        private ListViewGroup _grpCustom;

        private CheckBox _chkAutoClean;
        private ComboBox _cmbInterval;
        private NumericUpDown _numThreshold;
        private Label _lblNextRun;
        private CheckBox _chkCloseToTray;
        private CheckBox _chkAutoStart;
        private CheckBox _chkBalloon;
        private CheckBox _chkUseRecycleBin;
        private Button _btnExclusions;
        private Button _btnHistory;

        private ProgressBar _progressBar;
        private Label _lblStatus;
        private System.Windows.Forms.Timer _memRefreshTimer;

        private ContextMenuStrip _itemMenu;
        private ToolStripMenuItem _miCleanOne;
        private ToolStripMenuItem _miOpenFolder;
        private ToolStripMenuItem _miEditCustom;
        private ToolStripMenuItem _miDeleteCustom;

        public MainForm(TrayAppContext appContext, AppConfig config)
        {
            _appContext = appContext;
            _config = config;
            _scanCache = new Dictionary<string, ScanResult>(StringComparer.OrdinalIgnoreCase);

            Text = "LiteClean 轻清 · 低占用系统与应用缓存清理";
            Font = new Font("Microsoft YaHei UI", 9F);
            ClientSize = new Size(980, 640);
            MinimumSize = new Size(900, 560);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(247, 249, 252);
            ShowIcon = true;
            ShowInTaskbar = true;
            Icon = IconFactory.GetWindowIcon();

            BuildLayout();
            ReloadRules();
            SyncConfigToControls();
            UpdateMemoryAndAdminBanner();

            _memRefreshTimer = new System.Windows.Forms.Timer();
            _memRefreshTimer.Interval = 2500;
            _memRefreshTimer.Tick += delegate { UpdateMemoryAndAdminBanner(); };
            _memRefreshTimer.Start();
        }

        private void BuildLayout()
        {
            SuspendLayout();

            // Top summary panel
            _topPanel = new Panel();
            _topPanel.Dock = DockStyle.Top;
            _topPanel.Width = ClientSize.Width;
            _topPanel.Height = 64;
            _topPanel.BackColor = Color.White;
            _topPanel.SizeChanged += delegate { LayoutHeader(); };
            _topPanel.VisibleChanged += delegate { LayoutHeader(); };

            _lblTotalSpace = new Label();
            _lblTotalSpace.Text = "待扫描缓存: --";
            _lblTotalSpace.Font = new Font("Microsoft YaHei UI", 12.5F, FontStyle.Bold);
            _lblTotalSpace.ForeColor = Color.FromArgb(14, 108, 178);
            _lblTotalSpace.Location = new Point(14, 10);
            _lblTotalSpace.Size = new Size(340, 26);

            _lblFileCount = new Label();
            _lblFileCount.Text = "勾选后点击「扫描缓存」预览可释放体积";
            _lblFileCount.ForeColor = Color.DimGray;
            _lblFileCount.Location = new Point(16, 37);
            _lblFileCount.Size = new Size(380, 20);

            _lblMemory = new Label();
            _lblMemory.Text = "内存占用: --";
            _lblMemory.ForeColor = Color.FromArgb(16, 138, 118);
            _lblMemory.TextAlign = ContentAlignment.MiddleRight;
            _lblMemory.Size = new Size(210, 20);

            _lblAdminStatus = new Label();
            _lblAdminStatus.Text = "权限: 普通用户";
            _lblAdminStatus.ForeColor = Color.DimGray;
            _lblAdminStatus.TextAlign = ContentAlignment.MiddleRight;
            _lblAdminStatus.Size = new Size(210, 20);

            _btnElevate = new Button();
            _btnElevate.Text = "管理员提权";
            _btnElevate.FlatStyle = FlatStyle.System;
            _btnElevate.Size = new Size(108, 30);
            _btnElevate.Click += OnElevateClick;

            _topPanel.Controls.Add(_lblTotalSpace);
            _topPanel.Controls.Add(_lblFileCount);
            _topPanel.Controls.Add(_lblMemory);
            _topPanel.Controls.Add(_lblAdminStatus);
            _topPanel.Controls.Add(_btnElevate);

            // Toolbar panel
            _barPanel = new Panel();
            _barPanel.Dock = DockStyle.Top;
            _barPanel.Width = ClientSize.Width;
            _barPanel.Height = 46;
            _barPanel.BackColor = Color.FromArgb(241, 245, 249);
            _barPanel.SizeChanged += delegate { LayoutToolbar(); };
            _barPanel.VisibleChanged += delegate { LayoutToolbar(); };

            Label lblFilter = new Label();
            lblFilter.Text = "分类:";
            lblFilter.Location = new Point(14, 14);
            lblFilter.Size = new Size(38, 20);

            _cmbFilter = new ComboBox();
            _cmbFilter.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbFilter.Location = new Point(54, 10);
            _cmbFilter.Size = new Size(112, 24);
            _cmbFilter.Items.AddRange(new object[] { "全部分类", "系统缓存", "应用缓存", "自定义规则" });
            _cmbFilter.SelectedIndex = 0;
            _cmbFilter.SelectedIndexChanged += delegate { PopulateRuleList(); };

            _btnCheckAll = new Button();
            _btnCheckAll.Text = "全选";
            _btnCheckAll.Location = new Point(174, 9);
            _btnCheckAll.Size = new Size(56, 28);
            _btnCheckAll.Click += delegate { SetVisibleRulesChecked(true); };

            _btnUncheckAll = new Button();
            _btnUncheckAll.Text = "全不选";
            _btnUncheckAll.Location = new Point(236, 9);
            _btnUncheckAll.Size = new Size(64, 28);
            _btnUncheckAll.Click += delegate { SetVisibleRulesChecked(false); };

            _btnSafePreset = new Button();
            _btnSafePreset.Text = "安全推荐";
            _btnSafePreset.Location = new Point(306, 9);
            _btnSafePreset.Size = new Size(76, 28);
            _btnSafePreset.Click += OnSafePresetClick;

            _btnCancel = new Button();
            _btnCancel.Text = "停止";
            _btnCancel.Size = new Size(62, 28);
            _btnCancel.Enabled = false;
            _btnCancel.Click += OnCancelTaskClick;

            _btnAddCustom = new Button();
            _btnAddCustom.Text = "+ 自定义目录";
            _btnAddCustom.Size = new Size(102, 28);
            _btnAddCustom.Click += OnAddCustomClick;

            _btnClean = new Button();
            _btnClean.Text = "立即清理";
            _btnClean.BackColor = Color.FromArgb(14, 108, 178);
            _btnClean.ForeColor = Color.White;
            _btnClean.FlatStyle = FlatStyle.Flat;
            _btnClean.FlatAppearance.BorderSize = 0;
            _btnClean.Size = new Size(96, 28);
            _btnClean.Click += OnCleanClick;

            _btnScan = new Button();
            _btnScan.Text = "扫描缓存";
            _btnScan.BackColor = Color.FromArgb(16, 148, 128);
            _btnScan.ForeColor = Color.White;
            _btnScan.FlatStyle = FlatStyle.Flat;
            _btnScan.FlatAppearance.BorderSize = 0;
            _btnScan.Size = new Size(96, 28);
            _btnScan.Click += OnScanClick;

            _btnMemOpt = new Button();
            _btnMemOpt.Text = "内存优化";
            _btnMemOpt.BackColor = Color.FromArgb(51, 65, 85);
            _btnMemOpt.ForeColor = Color.White;
            _btnMemOpt.FlatStyle = FlatStyle.Flat;
            _btnMemOpt.FlatAppearance.BorderSize = 0;
            _btnMemOpt.Size = new Size(88, 28);
            _btnMemOpt.Click += delegate { _appContext.ShowMemoryOptimizer(); };

            _barPanel.Controls.Add(lblFilter);
            _barPanel.Controls.Add(_cmbFilter);
            _barPanel.Controls.Add(_btnCheckAll);
            _barPanel.Controls.Add(_btnUncheckAll);
            _barPanel.Controls.Add(_btnSafePreset);
            _barPanel.Controls.Add(_btnMemOpt);
            _barPanel.Controls.Add(_btnScan);
            _barPanel.Controls.Add(_btnClean);
            _barPanel.Controls.Add(_btnAddCustom);
            _barPanel.Controls.Add(_btnCancel);

            // Bottom settings & status panel
            _bottomPanel = new Panel();
            _bottomPanel.Dock = DockStyle.Bottom;
            _bottomPanel.Width = ClientSize.Width;
            _bottomPanel.Height = 118;
            _bottomPanel.BackColor = Color.White;
            _bottomPanel.SizeChanged += delegate { LayoutBottomPanel(); };
            _bottomPanel.VisibleChanged += delegate { LayoutBottomPanel(); };

            _chkAutoClean = new CheckBox();
            _chkAutoClean.Text = "开启后台定时自动清理";
            _chkAutoClean.Location = new Point(14, 10);
            _chkAutoClean.Size = new Size(172, 22);
            _chkAutoClean.CheckedChanged += OnSettingsChanged;

            Label lblEvery = new Label();
            lblEvery.Text = "间隔:";
            lblEvery.Location = new Point(192, 12);
            lblEvery.Size = new Size(38, 20);

            _cmbInterval = new ComboBox();
            _cmbInterval.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbInterval.Location = new Point(232, 9);
            _cmbInterval.Size = new Size(88, 24);
            _cmbInterval.Items.AddRange(new object[] { "1 小时", "3 小时", "6 小时", "12 小时", "24 小时" });
            _cmbInterval.SelectedIndexChanged += OnSettingsChanged;

            Label lblThresh = new Label();
            lblThresh.Text = "仅缓存大于(MB):";
            lblThresh.Location = new Point(330, 12);
            lblThresh.Size = new Size(106, 20);

            _numThreshold = new NumericUpDown();
            _numThreshold.Location = new Point(438, 9);
            _numThreshold.Size = new Size(68, 24);
            _numThreshold.Minimum = 0;
            _numThreshold.Maximum = 51200;
            _numThreshold.Increment = 50;
            _numThreshold.ValueChanged += OnSettingsChanged;

            _lblNextRun = new Label();
            _lblNextRun.Text = "定时未开启";
            _lblNextRun.ForeColor = Color.DimGray;
            _lblNextRun.Location = new Point(518, 12);
            _lblNextRun.Size = new Size(388, 20);

            _chkCloseToTray = new CheckBox();
            _chkCloseToTray.Text = "关闭窗口驻留托盘(极低占用)";
            _chkCloseToTray.Location = new Point(14, 42);
            _chkCloseToTray.Size = new Size(198, 22);
            _chkCloseToTray.CheckedChanged += OnSettingsChanged;

            _chkAutoStart = new CheckBox();
            _chkAutoStart.Text = "开机静默自启";
            _chkAutoStart.Location = new Point(216, 42);
            _chkAutoStart.Size = new Size(112, 22);
            _chkAutoStart.CheckedChanged += OnAutoStartChanged;

            _chkBalloon = new CheckBox();
            _chkBalloon.Text = "托盘通知";
            _chkBalloon.Location = new Point(332, 42);
            _chkBalloon.Size = new Size(84, 22);
            _chkBalloon.CheckedChanged += OnSettingsChanged;

            _chkUseRecycleBin = new CheckBox();
            _chkUseRecycleBin.Text = "先移入回收站";
            _chkUseRecycleBin.Location = new Point(420, 42);
            _chkUseRecycleBin.Size = new Size(112, 22);
            _chkUseRecycleBin.CheckedChanged += OnSettingsChanged;

            _btnExclusions = new Button();
            _btnExclusions.Text = "白名单...";
            _btnExclusions.Size = new Size(84, 26);
            _btnExclusions.Click += OnExclusionsClick;

            _btnHistory = new Button();
            _btnHistory.Text = "清理记录";
            _btnHistory.Size = new Size(84, 26);
            _btnHistory.Click += OnHistoryClick;

            _progressBar = new ProgressBar();
            _progressBar.Location = new Point(14, 78);
            _progressBar.Size = new Size(300, 20);
            _progressBar.Style = ProgressBarStyle.Continuous;

            _lblStatus = new Label();
            _lblStatus.Text = "就绪 — 安全只读模式，清理前会自动跳过被占用文件与白名单路径。";
            _lblStatus.ForeColor = Color.FromArgb(55, 65, 81);
            _lblStatus.Location = new Point(324, 80);
            _lblStatus.Size = new Size(582, 20);

            _bottomPanel.Controls.Add(_chkAutoClean);
            _bottomPanel.Controls.Add(lblEvery);
            _bottomPanel.Controls.Add(_cmbInterval);
            _bottomPanel.Controls.Add(lblThresh);
            _bottomPanel.Controls.Add(_numThreshold);
            _bottomPanel.Controls.Add(_lblNextRun);
            _bottomPanel.Controls.Add(_chkCloseToTray);
            _bottomPanel.Controls.Add(_chkAutoStart);
            _bottomPanel.Controls.Add(_chkBalloon);
            _bottomPanel.Controls.Add(_chkUseRecycleBin);
            _bottomPanel.Controls.Add(_btnExclusions);
            _bottomPanel.Controls.Add(_btnHistory);
            _bottomPanel.Controls.Add(_progressBar);
            _bottomPanel.Controls.Add(_lblStatus);

            // ListView
            _listRules = new BufferedListView();
            _listRules.Dock = DockStyle.Fill;
            _listRules.View = View.Details;
            _listRules.CheckBoxes = true;
            _listRules.FullRowSelect = true;
            _listRules.GridLines = true;
            _listRules.ShowGroups = true;
            _listRules.BorderStyle = BorderStyle.None;
            _listRules.Columns.Add("清理项", 240);
            _listRules.Columns.Add("分类", 78);
            _listRules.Columns.Add("可释放大小", 104, HorizontalAlignment.Right);
            _listRules.Columns.Add("文件数", 74, HorizontalAlignment.Right);
            _listRules.Columns.Add("说明与状态", 430);

            _grpSystem = new ListViewGroup("Windows 系统缓存", HorizontalAlignment.Left);
            _grpApp = new ListViewGroup("常见应用缓存 (不触碰个人数据)", HorizontalAlignment.Left);
            _grpCustom = new ListViewGroup("自定义清理规则", HorizontalAlignment.Left);
            _listRules.Groups.Add(_grpSystem);
            _listRules.Groups.Add(_grpApp);
            _listRules.Groups.Add(_grpCustom);
            _listRules.ItemChecked += OnRuleItemChecked;

            BuildContextMenu();
            _listRules.ContextMenuStrip = _itemMenu;

            Controls.Add(_listRules);
            Controls.Add(_barPanel);
            Controls.Add(_topPanel);
            Controls.Add(_bottomPanel);

            ResumeLayout(false);
            LayoutHeader();
            LayoutToolbar();
            LayoutBottomPanel();
        }

        private void LayoutHeader()
        {
            if (_topPanel == null)
            {
                return;
            }
            int w = _topPanel.ClientSize.Width;
            int rightEdge = w - 14;
            if (!ConfigStore.IsAdministrator())
            {
                _btnElevate.Location = new Point(rightEdge - _btnElevate.Width, 17);
                rightEdge = _btnElevate.Left - 12;
            }
            _lblMemory.Location = new Point(rightEdge - _lblMemory.Width, 12);
            _lblAdminStatus.Location = new Point(rightEdge - _lblAdminStatus.Width, 36);

            int leftMax = Math.Max(180, _lblMemory.Left - 24);
            _lblTotalSpace.Width = leftMax;
            _lblFileCount.Width = leftMax;
        }

        private void LayoutToolbar()
        {
            if (_barPanel == null)
            {
                return;
            }
            int w = _barPanel.ClientSize.Width;
            int x = w - 14;
            x -= _btnCancel.Width;
            _btnCancel.Location = new Point(x, 9);

            x -= 8 + _btnAddCustom.Width;
            _btnAddCustom.Location = new Point(x, 9);

            x -= 8 + _btnClean.Width;
            _btnClean.Location = new Point(x, 9);

            x -= 8 + _btnScan.Width;
            _btnScan.Location = new Point(x, 9);

            x -= 8 + _btnMemOpt.Width;
            _btnMemOpt.Location = new Point(x, 9);
        }

        private void LayoutBottomPanel()
        {
            if (_bottomPanel == null)
            {
                return;
            }
            int w = _bottomPanel.ClientSize.Width;
            int rightEdge = w - 14;

            _btnHistory.Location = new Point(rightEdge - _btnHistory.Width, 39);
            _btnExclusions.Location = new Point(_btnHistory.Left - 8 - _btnExclusions.Width, 39);

            int nextWidth = Math.Max(120, rightEdge - _lblNextRun.Left);
            _lblNextRun.Width = nextWidth;

            int statusWidth = Math.Max(120, rightEdge - _lblStatus.Left);
            _lblStatus.Width = statusWidth;
        }

        private void BuildContextMenu()
        {
            _itemMenu = new ContextMenuStrip();
            _miCleanOne = new ToolStripMenuItem("仅清理此项");
            _miOpenFolder = new ToolStripMenuItem("打开首个目录");
            _miEditCustom = new ToolStripMenuItem("编辑自定义规则");
            _miDeleteCustom = new ToolStripMenuItem("删除自定义规则");

            _miCleanOne.Click += OnCleanSingleRuleClick;
            _miOpenFolder.Click += OnOpenFolderClick;
            _miEditCustom.Click += OnEditCustomClick;
            _miDeleteCustom.Click += OnDeleteCustomClick;

            _itemMenu.Items.Add(_miCleanOne);
            _itemMenu.Items.Add(_miOpenFolder);
            _itemMenu.Items.Add(new ToolStripSeparator());
            _itemMenu.Items.Add(_miEditCustom);
            _itemMenu.Items.Add(_miDeleteCustom);
            _itemMenu.Opening += OnContextMenuOpening;
        }

        private void ReloadRules()
        {
            _allRules = RuleRegistry.BuildAllRules(_config);
            PopulateRuleList();
        }

        private void PopulateRuleList()
        {
            _suppressItemChecked = true;
            _listRules.BeginUpdate();
            _listRules.Items.Clear();

            int filterIdx = _cmbFilter.SelectedIndex;
            for (int i = 0; i < _allRules.Count; i++)
            {
                CacheRule rule = _allRules[i];
                if (filterIdx == 1 && rule.Category != CacheCategory.System)
                {
                    continue;
                }
                if (filterIdx == 2 && rule.Category != CacheCategory.App)
                {
                    continue;
                }
                if (filterIdx == 3 && rule.Category != CacheCategory.Custom)
                {
                    continue;
                }

                ListViewItem item = new ListViewItem(rule.Name);
                item.Tag = rule;
                item.Checked = rule.Enabled;
                item.Group = GetGroup(rule.Category);

                string catText = rule.Category == CacheCategory.System ? "系统缓存" :
                                 (rule.Category == CacheCategory.App ? "应用缓存" : "自定义");
                item.SubItems.Add(catText);

                ScanResult sr;
                if (_scanCache.TryGetValue(rule.Id, out sr))
                {
                    item.SubItems.Add(rule.Kind == RuleKind.DnsCache ? "已就绪" : ConfigStore.FormatBytes(sr.TotalBytes));
                    item.SubItems.Add(sr.FileCount.ToString());
                    item.SubItems.Add(BuildRuleStatusText(rule, sr));
                }
                else
                {
                    item.SubItems.Add("--");
                    item.SubItems.Add("--");
                    item.SubItems.Add(BuildRuleBaseDesc(rule));
                }

                _listRules.Items.Add(item);
            }

            _listRules.EndUpdate();
            _suppressItemChecked = false;
            UpdateSummaryHeader();
        }

        private ListViewGroup GetGroup(CacheCategory cat)
        {
            if (cat == CacheCategory.System)
            {
                return _grpSystem;
            }
            if (cat == CacheCategory.App)
            {
                return _grpApp;
            }
            return _grpCustom;
        }

        private string BuildRuleBaseDesc(CacheRule rule)
        {
            if (rule.RequiresAdmin && !ConfigStore.IsAdministrator())
            {
                return "[建议管理员] " + rule.Description;
            }
            return rule.Description;
        }

        private string BuildRuleStatusText(CacheRule rule, ScanResult sr)
        {
            if (!string.IsNullOrEmpty(sr.ErrorMessage))
            {
                return "[提示] " + sr.ErrorMessage + " — " + rule.Description;
            }
            if (!sr.Detected && rule.Kind == RuleKind.DirectoryPaths)
            {
                return "[未检测到目录] " + rule.Description;
            }
            return BuildRuleBaseDesc(rule);
        }

        private void SyncConfigToControls()
        {
            _suppressItemChecked = true;
            _chkAutoClean.Checked = _config.AutoCleanEnabled;
            _cmbInterval.SelectedIndex = IntervalMinutesToIndex(_config.AutoCleanIntervalMinutes);
            _numThreshold.Value = Math.Min(51200, Math.Max(0, _config.AutoCleanThresholdMB));
            _chkCloseToTray.Checked = _config.CloseToTray;
            _chkAutoStart.Checked = _config.AutoStartWithWindows;
            _chkBalloon.Checked = _config.ShowTrayNotifications;
            _chkUseRecycleBin.Checked = _config.UseRecycleBinForFiles;
            _suppressItemChecked = false;
            UpdateAutoCleanLabel();
        }

        private void UpdateAutoCleanLabel()
        {
            if (!_config.AutoCleanEnabled)
            {
                _lblNextRun.Text = "定时自动清理未启用";
                _lblNextRun.ForeColor = Color.DimGray;
            }
            else
            {
                DateTime next = _appContext.NextAutoCleanUtc.ToLocalTime();
                _lblNextRun.Text = string.Format("下次自动清理: {0:MM-dd HH:mm} (静默跳过近期占用)", next);
                _lblNextRun.ForeColor = Color.FromArgb(16, 138, 118);
            }
        }

        private void UpdateMemoryAndAdminBanner()
        {
            try
            {
                using (Process proc = Process.GetCurrentProcess())
                {
                    proc.Refresh();
                    _lblMemory.Text = "当前内存占用: " + ConfigStore.FormatBytes(proc.WorkingSet64);
                }
            }
            catch
            {
                // Ignore
            }

            bool isAdmin = ConfigStore.IsAdministrator();
            _lblAdminStatus.Text = isAdmin ? "权限: 管理员 (完全访问)" : "权限: 普通用户";
            _lblAdminStatus.ForeColor = isAdmin ? Color.FromArgb(16, 138, 118) : Color.DimGray;
            _btnElevate.Visible = !isAdmin;
            LayoutHeader();
        }

        private void UpdateSummaryHeader()
        {
            long checkedBytes = 0;
            int checkedFiles = 0;
            int checkedRules = 0;
            int scannedCount = 0;

            for (int i = 0; i < _allRules.Count; i++)
            {
                CacheRule r = _allRules[i];
                if (!r.Enabled)
                {
                    continue;
                }
                checkedRules++;
                ScanResult sr;
                if (_scanCache.TryGetValue(r.Id, out sr))
                {
                    scannedCount++;
                    checkedBytes += sr.TotalBytes;
                    checkedFiles += sr.FileCount;
                }
            }

            if (scannedCount == 0)
            {
                _lblTotalSpace.Text = "已勾选 " + checkedRules.ToString() + " 项缓存";
                _lblFileCount.Text = "点击「扫描缓存」可精确统计占用体积";
            }
            else
            {
                _lblTotalSpace.Text = "可释放: " + ConfigStore.FormatBytes(checkedBytes);
                _lblFileCount.Text = string.Format("已勾选 {0} 项 · 共 {1} 个可清理文件", checkedRules, checkedFiles);
            }
        }

        private void OnRuleItemChecked(object sender, ItemCheckedEventArgs e)
        {
            if (_suppressItemChecked || e.Item == null)
            {
                return;
            }
            CacheRule rule = e.Item.Tag as CacheRule;
            if (rule == null)
            {
                return;
            }
            rule.Enabled = e.Item.Checked;
            _config.RuleEnabledOverrides[rule.Id] = rule.Enabled;
            ConfigStore.Save(_config);
            UpdateSummaryHeader();
        }

        private void SetVisibleRulesChecked(bool check)
        {
            _suppressItemChecked = true;
            for (int i = 0; i < _listRules.Items.Count; i++)
            {
                ListViewItem lvi = _listRules.Items[i];
                lvi.Checked = check;
                CacheRule rule = lvi.Tag as CacheRule;
                if (rule != null)
                {
                    rule.Enabled = check;
                    _config.RuleEnabledOverrides[rule.Id] = check;
                }
            }
            _suppressItemChecked = false;
            ConfigStore.Save(_config);
            UpdateSummaryHeader();
        }

        private void OnSafePresetClick(object sender, EventArgs e)
        {
            _suppressItemChecked = true;
            for (int i = 0; i < _allRules.Count; i++)
            {
                CacheRule rule = _allRules[i];
                bool target = rule.Category == CacheCategory.Custom ? true : rule.DefaultChecked;
                rule.Enabled = target;
                _config.RuleEnabledOverrides[rule.Id] = target;
            }
            for (int i = 0; i < _listRules.Items.Count; i++)
            {
                CacheRule rule = _listRules.Items[i].Tag as CacheRule;
                if (rule != null)
                {
                    _listRules.Items[i].Checked = rule.Enabled;
                }
            }
            _suppressItemChecked = false;
            ConfigStore.Save(_config);
            UpdateSummaryHeader();
            _lblStatus.Text = "已恢复默认安全推荐勾选项（不含 Windows 更新、包缓存及回收站）。";
        }

        private void OnScanClick(object sender, EventArgs e)
        {
            if (_isBusy)
            {
                return;
            }
            StartScanAsync(_allRules);
        }

        private void StartScanAsync(IList<CacheRule> targets)
        {
            SetBusy(true);
            if (_cts != null)
            {
                _cts.Dispose();
            }
            _cts = new CancellationTokenSource();
            CancellationToken ct = _cts.Token;
            List<CacheRule> snapshot;
            List<string> exclusions;
            lock (ConfigStore.SyncLock)
            {
                snapshot = new List<CacheRule>(targets);
                exclusions = new List<string>(_config.ExclusionPaths);
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                Dictionary<string, ScanResult> results = null;
                string errMsg = null;
                try
                {
                    results = CacheEngine.ScanRules(
                        snapshot,
                        exclusions,
                        0,
                        ct,
                        delegate(int idx, int total, string msg)
                        {
                            SafeInvoke(delegate
                            {
                                _progressBar.Maximum = Math.Max(1, total);
                                _progressBar.Value = Math.Min(total, idx);
                                _lblStatus.Text = msg;
                            });
                        }
                    );
                }
                catch (Exception ex)
                {
                    errMsg = ex.Message;
                }

                SafeInvoke(delegate
                {
                    if (results != null)
                    {
                        foreach (KeyValuePair<string, ScanResult> kv in results)
                        {
                            _scanCache[kv.Key] = kv.Value;
                        }
                        PopulateRuleList();
                    }
                    _progressBar.Value = _progressBar.Maximum;
                    if (!string.IsNullOrEmpty(errMsg))
                    {
                        _lblStatus.Text = "扫描出错：" + errMsg;
                    }
                    else
                    {
                        _lblStatus.Text = ct.IsCancellationRequested ? "扫描已取消。" : "扫描完成，请确认勾选项后点击「立即清理」。";
                    }
                    SetBusy(false);
                    _appContext.TrimMemory();
                    UpdateMemoryAndAdminBanner();
                });
            });
        }

        private void OnCleanClick(object sender, EventArgs e)
        {
            if (_isBusy)
            {
                return;
            }
            List<CacheRule> checkedRules = GetCheckedRules();
            if (checkedRules.Count == 0)
            {
                MessageBox.Show(this, "请先勾选至少一项要清理的缓存。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            StartCleanAsync(checkedRules, "手动清理");
        }

        private void StartCleanAsync(List<CacheRule> targets, string scopeLabel)
        {
            if (!_appContext.TryBeginClean())
            {
                MessageBox.Show(this, "后台正在执行清理任务，请稍候再试。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            SetBusy(true);
            if (_cts != null)
            {
                _cts.Dispose();
            }
            _cts = new CancellationTokenSource();
            CancellationToken ct = _cts.Token;
            bool useRecycleBin;
            List<string> exclusions;
            lock (ConfigStore.SyncLock)
            {
                useRecycleBin = _config.UseRecycleBinForFiles;
                exclusions = new List<string>(_config.ExclusionPaths);
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                CleanSummary summary = null;
                Dictionary<string, ScanResult> afterScan = null;
                string errMsg = null;
                try
                {
                    summary = CacheEngine.CleanRules(
                        targets,
                        exclusions,
                        useRecycleBin,
                        0,
                        ct,
                        delegate(int idx, int total, string msg)
                        {
                            SafeInvoke(delegate
                            {
                                _progressBar.Maximum = Math.Max(1, total);
                                _progressBar.Value = Math.Min(total, idx);
                                _lblStatus.Text = msg;
                            });
                        }
                    );

                    if (!ct.IsCancellationRequested)
                    {
                        afterScan = CacheEngine.ScanRules(targets, exclusions, 0, ct, null);
                    }
                }
                catch (Exception ex)
                {
                    errMsg = ex.Message;
                }
                finally
                {
                    _appContext.EndClean();
                }

                SafeInvoke(delegate
                {
                    if (afterScan != null)
                    {
                        foreach (KeyValuePair<string, ScanResult> kv in afterScan)
                        {
                            _scanCache[kv.Key] = kv.Value;
                        }
                    }

                    if (summary != null)
                    {
                        CleanHistoryItem hist = new CleanHistoryItem();
                        hist.TimeText = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                        hist.Trigger = "手动";
                        hist.Scope = scopeLabel;
                        hist.FreedBytes = summary.TotalFreedBytes;
                        hist.DeletedFiles = summary.TotalDeletedFiles;
                        hist.SkippedFiles = summary.TotalSkippedFiles;
                        ConfigStore.AppendHistory(_config, hist);
                        ConfigStore.Save(_config);
                    }

                    PopulateRuleList();
                    _progressBar.Value = _progressBar.Maximum;
                    string statusMsg;
                    if (!string.IsNullOrEmpty(errMsg))
                    {
                        statusMsg = "清理失败：" + errMsg;
                    }
                    else if (ct.IsCancellationRequested)
                    {
                        statusMsg = summary != null
                            ? string.Format("清理已取消：已释放 {0}，删除 {1} 个文件。", ConfigStore.FormatBytes(summary.TotalFreedBytes), summary.TotalDeletedFiles)
                            : "清理已取消。";
                    }
                    else if (summary != null)
                    {
                        statusMsg = string.Format(
                            "清理完成: 释放 {0}，删除 {1} 个文件，跳过占用 {2} 个，耗时 {3:0.0} 秒。",
                            ConfigStore.FormatBytes(summary.TotalFreedBytes),
                            summary.TotalDeletedFiles,
                            summary.TotalSkippedFiles,
                            summary.ElapsedMs / 1000.0
                        );
                    }
                    else
                    {
                        statusMsg = "清理已结束。";
                    }
                    _lblStatus.Text = statusMsg;
                    SetBusy(false);
                    _appContext.TrimMemory();
                    UpdateMemoryAndAdminBanner();

                    if (string.IsNullOrEmpty(errMsg) && !ct.IsCancellationRequested && _config.ShowTrayNotifications)
                    {
                        _appContext.ShowBalloon("LiteClean 清理完成", statusMsg);
                    }
                });
            });
        }

        private List<CacheRule> GetCheckedRules()
        {
            List<CacheRule> list = new List<CacheRule>();
            for (int i = 0; i < _allRules.Count; i++)
            {
                if (_allRules[i].Enabled)
                {
                    list.Add(_allRules[i]);
                }
            }
            return list;
        }

        private void OnCancelTaskClick(object sender, EventArgs e)
        {
            if (_cts != null && !_cts.IsCancellationRequested)
            {
                _cts.Cancel();
                _lblStatus.Text = "正在停止当前任务...";
            }
        }

        private void OnAddCustomClick(object sender, EventArgs e)
        {
            using (CustomRuleDialog dlg = new CustomRuleDialog(null))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _config.CustomRules.Add(dlg.RuleResult);
                    _config.RuleEnabledOverrides[dlg.RuleResult.Id] = true;
                    ConfigStore.Save(_config);
                    ReloadRules();
                }
            }
        }

        private void OnContextMenuOpening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_listRules.SelectedItems.Count == 0 || _isBusy)
            {
                e.Cancel = true;
                return;
            }
            CacheRule rule = _listRules.SelectedItems[0].Tag as CacheRule;
            if (rule == null)
            {
                e.Cancel = true;
                return;
            }
            bool isCustom = rule.Category == CacheCategory.Custom;
            _miEditCustom.Visible = isCustom;
            _miDeleteCustom.Visible = isCustom;
            _miOpenFolder.Enabled = rule.Kind == RuleKind.DirectoryPaths && rule.Paths.Count > 0;
        }

        private void OnCleanSingleRuleClick(object sender, EventArgs e)
        {
            if (_isBusy || _listRules.SelectedItems.Count == 0)
            {
                return;
            }
            CacheRule rule = _listRules.SelectedItems[0].Tag as CacheRule;
            if (rule == null)
            {
                return;
            }
            List<CacheRule> single = new List<CacheRule>();
            single.Add(rule);
            StartCleanAsync(single, rule.Name);
        }

        private void OnOpenFolderClick(object sender, EventArgs e)
        {
            if (_listRules.SelectedItems.Count == 0)
            {
                return;
            }
            CacheRule rule = _listRules.SelectedItems[0].Tag as CacheRule;
            if (rule == null || rule.Paths.Count == 0)
            {
                return;
            }
            for (int i = 0; i < rule.Paths.Count; i++)
            {
                string dir = Environment.ExpandEnvironmentVariables(rule.Paths[i]);
                if (Directory.Exists(dir))
                {
                    try
                    {
                        Process.Start("explorer.exe", "\"" + dir + "\"");
                        return;
                    }
                    catch
                    {
                        break;
                    }
                }
            }
            MessageBox.Show(this, "当前系统未检测到该缓存目录。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void OnEditCustomClick(object sender, EventArgs e)
        {
            if (_listRules.SelectedItems.Count == 0)
            {
                return;
            }
            CacheRule rule = _listRules.SelectedItems[0].Tag as CacheRule;
            if (rule == null || rule.Category != CacheCategory.Custom)
            {
                return;
            }
            using (CustomRuleDialog dlg = new CustomRuleDialog(rule))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    ConfigStore.Save(_config);
                    _scanCache.Remove(rule.Id);
                    ReloadRules();
                }
            }
        }

        private void OnDeleteCustomClick(object sender, EventArgs e)
        {
            if (_listRules.SelectedItems.Count == 0)
            {
                return;
            }
            CacheRule rule = _listRules.SelectedItems[0].Tag as CacheRule;
            if (rule == null || rule.Category != CacheCategory.Custom)
            {
                return;
            }
            if (MessageBox.Show(this, "确定移除自定义规则 \"" + rule.Name + "\" 吗？", "确认", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                for (int i = _config.CustomRules.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(_config.CustomRules[i].Id, rule.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        _config.CustomRules.RemoveAt(i);
                    }
                }
                _config.RuleEnabledOverrides.Remove(rule.Id);
                _scanCache.Remove(rule.Id);
                ConfigStore.Save(_config);
                ReloadRules();
            }
        }

        private void OnSettingsChanged(object sender, EventArgs e)
        {
            if (_suppressItemChecked)
            {
                return;
            }
            _config.AutoCleanEnabled = _chkAutoClean.Checked;
            _config.AutoCleanIntervalMinutes = IndexToIntervalMinutes(_cmbInterval.SelectedIndex);
            _config.AutoCleanThresholdMB = (int)_numThreshold.Value;
            _config.CloseToTray = _chkCloseToTray.Checked;
            _config.ShowTrayNotifications = _chkBalloon.Checked;
            _config.UseRecycleBinForFiles = _chkUseRecycleBin.Checked;
            ConfigStore.Save(_config);
            _appContext.RefreshAutoCleanSchedule();
            UpdateAutoCleanLabel();
        }

        private void OnAutoStartChanged(object sender, EventArgs e)
        {
            if (_suppressItemChecked)
            {
                return;
            }
            bool target = _chkAutoStart.Checked;
            if (ConfigStore.SetAutoStart(target))
            {
                _config.AutoStartWithWindows = target;
                ConfigStore.Save(_config);
            }
            else
            {
                _suppressItemChecked = true;
                _chkAutoStart.Checked = !target;
                _suppressItemChecked = false;
                MessageBox.Show(this, "写入开机自启注册表失败。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnExclusionsClick(object sender, EventArgs e)
        {
            using (ExclusionsDialog dlg = new ExclusionsDialog(_config.ExclusionPaths))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _config.ExclusionPaths = dlg.Exclusions;
                    ConfigStore.Save(_config);
                }
            }
        }

        private void OnHistoryClick(object sender, EventArgs e)
        {
            using (HistoryDialog dlg = new HistoryDialog(_config.History))
            {
                dlg.ShowDialog(this);
                if (dlg.Cleared)
                {
                    _config.History.Clear();
                    ConfigStore.Save(_config);
                }
            }
        }

        private void OnElevateClick(object sender, EventArgs e)
        {
            if (ConfigStore.RestartAsAdministrator(string.Empty))
            {
                _appContext.ExitApplication();
            }
        }

        private void SetBusy(bool busy)
        {
            _isBusy = busy;
            _btnScan.Enabled = !busy;
            _btnClean.Enabled = !busy;
            _btnAddCustom.Enabled = !busy;
            _btnCheckAll.Enabled = !busy;
            _btnUncheckAll.Enabled = !busy;
            _btnSafePreset.Enabled = !busy;
            _cmbFilter.Enabled = !busy;
            _btnCancel.Enabled = busy;
        }

        private void SafeInvoke(Action action)
        {
            if (IsDisposed || Disposing || !IsHandleCreated)
            {
                return;
            }
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (IsDisposed || Disposing)
                    {
                        return;
                    }
                    action();
                });
            }
            catch
            {
                // Form disposed while background task completing
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_cts != null && _isBusy)
            {
                _cts.Cancel();
            }
            if (_memRefreshTimer != null)
            {
                _memRefreshTimer.Stop();
                _memRefreshTimer.Dispose();
                _memRefreshTimer = null;
            }

            if (e.CloseReason == CloseReason.UserClosing && !_config.CloseToTray)
            {
                base.OnFormClosing(e);
                _appContext.ExitApplication(true);
                return;
            }

            base.OnFormClosing(e);
        }

        private static int IntervalMinutesToIndex(int minutes)
        {
            if (minutes <= 60) return 0;
            if (minutes <= 180) return 1;
            if (minutes <= 360) return 2;
            if (minutes <= 720) return 3;
            return 4;
        }

        private static int IndexToIntervalMinutes(int idx)
        {
            switch (idx)
            {
                case 0: return 60;
                case 1: return 180;
                case 2: return 360;
                case 3: return 720;
                default: return 1440;
            }
        }
    }
}
