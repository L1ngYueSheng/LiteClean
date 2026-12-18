using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace LiteClean
{
    internal sealed class MemoryOptimizerForm : Form
    {
        private readonly TrayAppContext _appContext;
        private readonly AppConfig _config;
        private System.Windows.Forms.Timer _refreshTimer;
        private bool _isOptimizing;
        private bool _suppressEvents;

        private Label _lblPhysTotal;
        private Label _lblPhysAvail;
        private Label _lblPhysPercent;
        private ProgressBar _barPhys;

        private Label _lblVirtTotal;
        private Label _lblVirtAvail;
        private Label _lblVirtPercent;
        private ProgressBar _barVirt;

        private CheckBox _chkAutoClean;
        private NumericUpDown _numThreshold;
        private Button _btnOptimize;
        private Button _btnElevate;
        private Label _lblResult;

        public MemoryOptimizerForm(TrayAppContext appContext, AppConfig config)
        {
            _appContext = appContext;
            _config = config;

            Text = "内存优化助手 · LiteClean";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(460, 290);
            Font = new Font("Microsoft YaHei UI", 9F);
            BackColor = Color.FromArgb(247, 249, 252);
            ShowIcon = true;
            ShowInTaskbar = true;
            Icon = IconFactory.GetWindowIcon();

            BuildUi();
            SyncConfigToControls();
            RefreshMemoryStats();

            _refreshTimer = new System.Windows.Forms.Timer();
            _refreshTimer.Interval = 1000;
            _refreshTimer.Tick += delegate { RefreshMemoryStats(); };
            _refreshTimer.Start();
        }

        private void BuildUi()
        {
            Panel cardPanel = new Panel();
            cardPanel.Location = new Point(14, 14);
            cardPanel.Size = new Size(432, 140);
            cardPanel.BackColor = Color.White;
            cardPanel.BorderStyle = BorderStyle.FixedSingle;

            Label lblColType = CreateHeaderLabel("内存类型", 16, 12, 90, ContentAlignment.MiddleLeft);
            Label lblColTotal = CreateHeaderLabel("总内存", 122, 12, 86, ContentAlignment.MiddleRight);
            Label lblColAvail = CreateHeaderLabel("可用内存", 224, 12, 86, ContentAlignment.MiddleRight);
            Label lblColUsage = CreateHeaderLabel("使用率", 332, 12, 78, ContentAlignment.MiddleRight);

            Panel divider = new Panel();
            divider.Location = new Point(14, 38);
            divider.Size = new Size(402, 1);
            divider.BackColor = Color.FromArgb(229, 231, 235);

            // Physical Memory Row
            Label lblPhysName = new Label();
            lblPhysName.Text = "物理内存";
            lblPhysName.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
            lblPhysName.ForeColor = Color.FromArgb(31, 41, 55);
            lblPhysName.Location = new Point(16, 48);
            lblPhysName.Size = new Size(92, 22);

            _lblPhysTotal = CreateValueLabel("--", 122, 48, 86);
            _lblPhysAvail = CreateValueLabel("--", 224, 48, 86);
            _lblPhysPercent = CreateValueLabel("--%", 332, 48, 78);
            _lblPhysPercent.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);

            _barPhys = new ProgressBar();
            _barPhys.Location = new Point(16, 73);
            _barPhys.Size = new Size(394, 8);
            _barPhys.Maximum = 100;
            _barPhys.Style = ProgressBarStyle.Continuous;

            // Virtual Memory Row
            Label lblVirtName = new Label();
            lblVirtName.Text = "虚拟内存";
            lblVirtName.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
            lblVirtName.ForeColor = Color.FromArgb(31, 41, 55);
            lblVirtName.Location = new Point(16, 94);
            lblVirtName.Size = new Size(92, 22);

            _lblVirtTotal = CreateValueLabel("--", 122, 94, 86);
            _lblVirtAvail = CreateValueLabel("--", 224, 94, 86);
            _lblVirtPercent = CreateValueLabel("--%", 332, 94, 78);
            _lblVirtPercent.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);

            _barVirt = new ProgressBar();
            _barVirt.Location = new Point(16, 119);
            _barVirt.Size = new Size(394, 8);
            _barVirt.Maximum = 100;
            _barVirt.Style = ProgressBarStyle.Continuous;

            cardPanel.Controls.Add(lblColType);
            cardPanel.Controls.Add(lblColTotal);
            cardPanel.Controls.Add(lblColAvail);
            cardPanel.Controls.Add(lblColUsage);
            cardPanel.Controls.Add(divider);
            cardPanel.Controls.Add(lblPhysName);
            cardPanel.Controls.Add(_lblPhysTotal);
            cardPanel.Controls.Add(_lblPhysAvail);
            cardPanel.Controls.Add(_lblPhysPercent);
            cardPanel.Controls.Add(_barPhys);
            cardPanel.Controls.Add(lblVirtName);
            cardPanel.Controls.Add(_lblVirtTotal);
            cardPanel.Controls.Add(_lblVirtAvail);
            cardPanel.Controls.Add(_lblVirtPercent);
            cardPanel.Controls.Add(_barVirt);

            // Auto-clean controls
            _chkAutoClean = new CheckBox();
            _chkAutoClean.Text = "开启后台自动清理";
            _chkAutoClean.Location = new Point(16, 168);
            _chkAutoClean.Size = new Size(140, 24);
            _chkAutoClean.CheckedChanged += OnAutoSettingsChanged;

            Label lblThreshPrefix = new Label();
            lblThreshPrefix.Text = "当物理内存 ≥";
            lblThreshPrefix.ForeColor = Color.FromArgb(75, 85, 99);
            lblThreshPrefix.Location = new Point(164, 170);
            lblThreshPrefix.Size = new Size(94, 20);

            _numThreshold = new NumericUpDown();
            _numThreshold.Location = new Point(260, 167);
            _numThreshold.Size = new Size(56, 24);
            _numThreshold.Minimum = 50;
            _numThreshold.Maximum = 95;
            _numThreshold.Increment = 5;
            _numThreshold.ValueChanged += OnAutoSettingsChanged;

            Label lblThreshSuffix = new Label();
            lblThreshSuffix.Text = "% 时自动优化";
            lblThreshSuffix.ForeColor = Color.FromArgb(75, 85, 99);
            lblThreshSuffix.Location = new Point(320, 170);
            lblThreshSuffix.Size = new Size(106, 20);

            // Action row
            _btnElevate = new Button();
            _btnElevate.Text = "管理员深度模式";
            _btnElevate.FlatStyle = FlatStyle.System;
            _btnElevate.Location = new Point(14, 208);
            _btnElevate.Size = new Size(122, 34);
            _btnElevate.Visible = !ConfigStore.IsAdministrator();
            _btnElevate.Click += OnElevateClick;

            _btnOptimize = new Button();
            _btnOptimize.Text = "优化内存";
            _btnOptimize.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            _btnOptimize.BackColor = Color.FromArgb(16, 148, 128);
            _btnOptimize.ForeColor = Color.White;
            _btnOptimize.FlatStyle = FlatStyle.Flat;
            _btnOptimize.FlatAppearance.BorderSize = 0;
            _btnOptimize.Location = new Point(306, 206);
            _btnOptimize.Size = new Size(140, 36);
            _btnOptimize.Click += OnOptimizeClick;

            _lblResult = new Label();
            _lblResult.Text = ConfigStore.IsAdministrator()
                ? "当前为管理员模式：支持清理进程工作集及系统待机缓存。"
                : "普通模式可清理进程工作集；提权后可额外清理系统待机缓存。";
            _lblResult.ForeColor = Color.DimGray;
            _lblResult.Location = new Point(14, 254);
            _lblResult.Size = new Size(432, 22);

            Controls.Add(cardPanel);
            Controls.Add(_chkAutoClean);
            Controls.Add(lblThreshPrefix);
            Controls.Add(_numThreshold);
            Controls.Add(lblThreshSuffix);
            Controls.Add(_btnElevate);
            Controls.Add(_btnOptimize);
            Controls.Add(_lblResult);
        }

        private static Label CreateHeaderLabel(string text, int x, int y, int w, ContentAlignment align)
        {
            Label lbl = new Label();
            lbl.Text = text;
            lbl.ForeColor = Color.DimGray;
            lbl.Location = new Point(x, y);
            lbl.Size = new Size(w, 20);
            lbl.TextAlign = align;
            return lbl;
        }

        private static Label CreateValueLabel(string text, int x, int y, int w)
        {
            Label lbl = new Label();
            lbl.Text = text;
            lbl.ForeColor = Color.FromArgb(31, 41, 55);
            lbl.Location = new Point(x, y);
            lbl.Size = new Size(w, 22);
            lbl.TextAlign = ContentAlignment.MiddleRight;
            return lbl;
        }

        private void SyncConfigToControls()
        {
            _suppressEvents = true;
            _chkAutoClean.Checked = _config.AutoMemCleanEnabled;
            int threshold = Math.Min(95, Math.Max(50, _config.AutoMemCleanThresholdPercent));
            _numThreshold.Value = threshold;
            _suppressEvents = false;
        }

        private void RefreshMemoryStats()
        {
            MemorySnapshot snap = MemoryOptimizer.GetMemorySnapshot();
            _lblPhysTotal.Text = MemoryOptimizer.FormatMemoryGB(snap.TotalPhysBytes);
            _lblPhysAvail.Text = MemoryOptimizer.FormatMemoryGB(snap.AvailPhysBytes);
            _lblPhysPercent.Text = snap.PhysUsagePercent.ToString() + "%";
            _lblPhysPercent.ForeColor = GetUsageColor(snap.PhysUsagePercent);
            _barPhys.Value = Math.Min(100, Math.Max(0, snap.PhysUsagePercent));

            _lblVirtTotal.Text = MemoryOptimizer.FormatMemoryGB(snap.TotalVirtualBytes);
            _lblVirtAvail.Text = MemoryOptimizer.FormatMemoryGB(snap.AvailVirtualBytes);
            _lblVirtPercent.Text = snap.VirtualUsagePercent.ToString() + "%";
            _lblVirtPercent.ForeColor = GetUsageColor(snap.VirtualUsagePercent);
            _barVirt.Value = Math.Min(100, Math.Max(0, snap.VirtualUsagePercent));
        }

        private static Color GetUsageColor(int percent)
        {
            if (percent >= 85)
            {
                return Color.FromArgb(200, 45, 45);
            }
            if (percent >= 70)
            {
                return Color.FromArgb(195, 115, 10);
            }
            return Color.FromArgb(16, 138, 118);
        }

        private void OnAutoSettingsChanged(object sender, EventArgs e)
        {
            if (_suppressEvents)
            {
                return;
            }
            _config.AutoMemCleanEnabled = _chkAutoClean.Checked;
            _config.AutoMemCleanThresholdPercent = (int)_numThreshold.Value;
            ConfigStore.Save(_config);
            _appContext.UpdateTrayMenuPublic();
        }

        private void OnElevateClick(object sender, EventArgs e)
        {
            if (ConfigStore.RestartAsAdministrator(string.Empty))
            {
                _appContext.ExitApplication();
            }
        }

        private void OnOptimizeClick(object sender, EventArgs e)
        {
            if (_isOptimizing)
            {
                return;
            }
            if (!_appContext.TryBeginMemOptimize())
            {
                _lblResult.Text = "后台正在执行内存优化，请稍候...";
                return;
            }
            _isOptimizing = true;
            _btnOptimize.Enabled = false;
            _btnOptimize.Text = "正在优化...";
            _lblResult.Text = "正在回收空闲工作集内存...";
            _lblResult.ForeColor = Color.FromArgb(14, 108, 178);

            ThreadPool.QueueUserWorkItem(delegate
            {
                MemoryOptimizeResult res = null;
                string errMsg = null;
                try
                {
                    res = MemoryOptimizer.OptimizeMemory();
                }
                catch (Exception ex)
                {
                    errMsg = ex.Message;
                }
                finally
                {
                    _appContext.EndMemOptimize();
                }

                SafeInvoke(delegate
                {
                    RefreshMemoryStats();

                    if (res != null)
                    {
                        CleanHistoryItem hist = new CleanHistoryItem();
                        hist.TimeText = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                        hist.Trigger = "手动";
                        hist.Scope = "内存优化";
                        hist.FreedBytes = res.FreedPhysBytes;
                        hist.DeletedFiles = res.TrimmedProcessCount;
                        hist.SkippedFiles = 0;
                        ConfigStore.AppendHistory(_config, hist);
                        ConfigStore.Save(_config);

                        string msg = string.Format(
                            "优化完成：物理内存 {0}% → {1}%（释放 {2}），已优化 {3} 个进程。",
                            res.Before.PhysUsagePercent,
                            res.After.PhysUsagePercent,
                            ConfigStore.FormatBytes(res.FreedPhysBytes),
                            res.TrimmedProcessCount
                        );
                        _lblResult.Text = msg;
                        _lblResult.ForeColor = Color.FromArgb(16, 138, 118);

                        if (_config.ShowTrayNotifications)
                        {
                            _appContext.ShowBalloon("LiteClean 内存优化", msg);
                        }
                    }
                    else
                    {
                        _lblResult.Text = "内存优化失败：" + (errMsg ?? "未知错误");
                        _lblResult.ForeColor = Color.FromArgb(190, 50, 50);
                    }

                    _btnOptimize.Text = "优化内存";
                    _btnOptimize.Enabled = true;
                    _isOptimizing = false;
                    _appContext.TrimMemory();
                });
            });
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
                // Ignore if closing
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_refreshTimer != null)
            {
                _refreshTimer.Stop();
                _refreshTimer.Dispose();
                _refreshTimer = null;
            }
            base.OnFormClosing(e);
        }
    }
}
