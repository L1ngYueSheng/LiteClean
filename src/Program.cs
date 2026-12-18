using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace LiteClean
{
    internal static class Program
    {
        private const string MutexName = @"Local\LiteClean_SingleInstance_Mutex";
        private const string ShowEventName = @"Local\LiteClean_ShowMain_Event";

        [STAThread]
        internal static void Main(string[] args)
        {
            NativeMethods.EnableDpiAwareness();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (HasCliCommand(args))
            {
                int exitCode = RunCliMode(args);
                Environment.ExitCode = exitCode;
                return;
            }

            bool startMinimized = HasArg(args, "--tray");
            bool waitForMutex = HasArg(args, "--elevated-wait");

            Mutex instanceMutex = null;
            bool hasMutex = false;
            try
            {
                try
                {
                    MutexSecurity mSec = new MutexSecurity();
                    SecurityIdentifier userSid = WindowsIdentity.GetCurrent().User;
                    mSec.AddAccessRule(new MutexAccessRule(userSid, MutexRights.FullControl, AccessControlType.Allow));
                    bool createdNew;
                    instanceMutex = new Mutex(false, MutexName, out createdNew, mSec);
                }
                catch (UnauthorizedAccessException)
                {
                    if (!startMinimized)
                    {
                        SignalExistingInstance();
                    }
                    return;
                }

                try
                {
                    hasMutex = instanceMutex.WaitOne(waitForMutex ? 10000 : 0, false);
                }
                catch (AbandonedMutexException)
                {
                    hasMutex = true;
                }

                if (!hasMutex)
                {
                    if (!startMinimized)
                    {
                        SignalExistingInstance();
                    }
                    return;
                }

                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                {
                    MessageBox.Show(
                        "操作遇到意外异常：\n" + e.Exception.GetType().Name + ": " + e.Exception.Message,
                        "LiteClean 提示",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning
                    );
                };

                EventWaitHandleSecurity eSec = new EventWaitHandleSecurity();
                SecurityIdentifier evtUserSid = WindowsIdentity.GetCurrent().User;
                eSec.AddAccessRule(new EventWaitHandleAccessRule(evtUserSid, EventWaitHandleRights.Modify | EventWaitHandleRights.Synchronize, AccessControlType.Allow));
                bool evtCreated;
                using (EventWaitHandle showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName, out evtCreated, eSec))
                using (TrayAppContext ctx = new TrayAppContext(startMinimized, showEvent))
                {
                    Application.Run(ctx);
                }
            }
            finally
            {
                if (hasMutex && instanceMutex != null)
                {
                    try { instanceMutex.ReleaseMutex(); } catch { }
                }
                if (instanceMutex != null)
                {
                    instanceMutex.Dispose();
                }
            }
        }

        private static bool HasCliCommand(string[] args)
        {
            if (args == null || args.Length == 0)
            {
                return false;
            }
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (string.Equals(a, "--scan", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--clean", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--clean-system", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--clean-app", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--clean-custom", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--clean-all", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--optimize-mem", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--help", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "-h", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool HasArg(string[] args, string flag)
        {
            if (args == null)
            {
                return false;
            }
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static void SignalExistingInstance()
        {
            try
            {
                using (EventWaitHandle evt = EventWaitHandle.OpenExisting(ShowEventName))
                {
                    evt.Set();
                }
            }
            catch
            {
                // Ignore if already exiting
            }
        }

        private static int RunCliMode(string[] args)
        {
            NativeMethods.AttachConsole(NativeMethods.ATTACH_PARENT_PROCESS);
            try
            {
                Console.OutputEncoding = Encoding.UTF8;
            }
            catch
            {
                // Ignore when output is redirected or console unavailable
            }

            if (HasArg(args, "--help") || HasArg(args, "-h"))
            {
                Console.WriteLine("LiteClean 轻清 - 命令行用法:");
                Console.WriteLine("  LiteClean.exe                 打开图形界面");
                Console.WriteLine("  LiteClean.exe --tray          静默启动并常驻系统托盘");
                Console.WriteLine("  LiteClean.exe --scan          只读扫描并输出各规则体积统计");
                Console.WriteLine("  LiteClean.exe --clean         清理当前已勾选的缓存规则");
                Console.WriteLine("  LiteClean.exe --clean-system  仅清理已启用的系统缓存");
                Console.WriteLine("  LiteClean.exe --clean-app     仅清理已启用的应用缓存");
                Console.WriteLine("  LiteClean.exe --clean-custom  仅清理已启用的自定义规则");
                Console.WriteLine("  LiteClean.exe --clean-all     清理全部已启用规则");
                Console.WriteLine("  LiteClean.exe --optimize-mem  独立执行内存优化并输出前后对比");
                return 0;
            }

            AppConfig config = ConfigStore.Load();

            if (HasArg(args, "--optimize-mem"))
            {
                MemoryOptimizeResult res = MemoryOptimizer.OptimizeMemory();
                CleanHistoryItem memHist = new CleanHistoryItem();
                memHist.TimeText = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                memHist.Trigger = "命令行";
                memHist.Scope = "内存优化";
                memHist.FreedBytes = res.FreedPhysBytes;
                memHist.DeletedFiles = res.TrimmedProcessCount;
                memHist.SkippedFiles = 0;
                ConfigStore.AppendHistory(config, memHist);
                ConfigStore.Save(config);

                Console.WriteLine("=== LiteClean 内存优化报告 ===");
                Console.WriteLine(string.Format(
                    "物理内存: {0} -> {1} 可用 (使用率 {2}% -> {3}%)",
                    MemoryOptimizer.FormatMemoryGB(res.Before.AvailPhysBytes),
                    MemoryOptimizer.FormatMemoryGB(res.After.AvailPhysBytes),
                    res.Before.PhysUsagePercent,
                    res.After.PhysUsagePercent
                ));
                Console.WriteLine(string.Format(
                    "虚拟内存: {0} -> {1} 可用 (使用率 {2}% -> {3}%)",
                    MemoryOptimizer.FormatMemoryGB(res.Before.AvailVirtualBytes),
                    MemoryOptimizer.FormatMemoryGB(res.After.AvailVirtualBytes),
                    res.Before.VirtualUsagePercent,
                    res.After.VirtualUsagePercent
                ));
                Console.WriteLine(string.Format(
                    "释放物理内存: {0}, 优化进程: {1} 个, 模式: {2}, 耗时: {3} ms",
                    ConfigStore.FormatBytes(res.FreedPhysBytes),
                    res.TrimmedProcessCount,
                    res.UsedAdminMode ? "管理员深度" : "标准工作集",
                    res.ElapsedMs
                ));
                return 0;
            }

            List<CacheRule> allRules = RuleRegistry.BuildAllRules(config);

            if (HasArg(args, "--scan"))
            {
                Dictionary<string, ScanResult> results = CacheEngine.ScanRules(
                    allRules,
                    config.ExclusionPaths,
                    0,
                    CancellationToken.None,
                    null
                );

                long totalBytes = 0;
                int totalFiles = 0;
                Console.WriteLine("=== LiteClean 只读扫描报告 ===");
                for (int i = 0; i < allRules.Count; i++)
                {
                    CacheRule r = allRules[i];
                    ScanResult sr;
                    if (results.TryGetValue(r.Id, out sr))
                    {
                        totalBytes += sr.TotalBytes;
                        totalFiles += sr.FileCount;
                        Console.WriteLine(string.Format(
                            "[{0}] {1,-26} | {2,10} | {3,6} 文件",
                            r.Enabled ? "ON " : "OFF",
                            r.Name,
                            ConfigStore.FormatBytes(sr.TotalBytes),
                            sr.FileCount
                        ));
                    }
                }
                Console.WriteLine(string.Format("总计可释放: {0} ({1} 个文件)", ConfigStore.FormatBytes(totalBytes), totalFiles));
                return 0;
            }

            List<CacheRule> targets = new List<CacheRule>();
            string scope = "已勾选";
            if (HasArg(args, "--clean-system"))
            {
                scope = "系统缓存";
                for (int i = 0; i < allRules.Count; i++)
                {
                    if (allRules[i].Category == CacheCategory.System && allRules[i].Enabled)
                    {
                        targets.Add(allRules[i]);
                    }
                }
            }
            else if (HasArg(args, "--clean-app"))
            {
                scope = "应用缓存";
                for (int i = 0; i < allRules.Count; i++)
                {
                    if (allRules[i].Category == CacheCategory.App && allRules[i].Enabled)
                    {
                        targets.Add(allRules[i]);
                    }
                }
            }
            else if (HasArg(args, "--clean-custom"))
            {
                scope = "自定义规则";
                for (int i = 0; i < allRules.Count; i++)
                {
                    if (allRules[i].Category == CacheCategory.Custom && allRules[i].Enabled)
                    {
                        targets.Add(allRules[i]);
                    }
                }
            }
            else
            {
                scope = HasArg(args, "--clean-all") ? "全部启用项" : "当前勾选项";
                for (int i = 0; i < allRules.Count; i++)
                {
                    if (allRules[i].Enabled)
                    {
                        targets.Add(allRules[i]);
                    }
                }
            }

            CleanSummary summary = CacheEngine.CleanRules(
                targets,
                config.ExclusionPaths,
                config.UseRecycleBinForFiles,
                0,
                CancellationToken.None,
                null
            );

            CleanHistoryItem hist = new CleanHistoryItem();
            hist.TimeText = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            hist.Trigger = "命令行";
            hist.Scope = scope;
            hist.FreedBytes = summary.TotalFreedBytes;
            hist.DeletedFiles = summary.TotalDeletedFiles;
            hist.SkippedFiles = summary.TotalSkippedFiles;
            ConfigStore.AppendHistory(config, hist);
            ConfigStore.Save(config);

            Console.WriteLine(string.Format(
                "清理完成({0}): 释放 {1}, 删除 {2} 个文件, 跳过 {3} 个文件, 耗时 {4} ms",
                scope,
                ConfigStore.FormatBytes(summary.TotalFreedBytes),
                summary.TotalDeletedFiles,
                summary.TotalSkippedFiles,
                summary.ElapsedMs
            ));
            return 0;
        }
    }

    internal sealed class TrayAppContext : ApplicationContext
    {
        private readonly AppConfig _config;
        private readonly NotifyIcon _notifyIcon;
        private readonly Icon _trayIcon;
        private readonly ContextMenuStrip _trayMenu;
        private readonly ToolStripMenuItem _miAutoCleanStatus;
        private readonly ToolStripMenuItem _miAutoMemStatus;
        private readonly ToolStripMenuItem _miAutoStart;
        private readonly ToolStripMenuItem _miElevate;
        private readonly System.Windows.Forms.Timer _scheduleTimer;
        private readonly System.Windows.Forms.Timer _memWatchTimer;
        private readonly SynchronizationContext _uiSync;
        private RegisteredWaitHandle _wakeWaitHandle;
        private MainForm _mainForm;
        private MemoryOptimizerForm _memForm;
        private DateTime _lastAutoMemOptUtc;
        private int _backgroundCleanRunning;
        private int _backgroundMemRunning;
        private bool _isExiting;
        private bool _disposed;

        public DateTime NextAutoCleanUtc { get; private set; }

        public bool TryBeginClean()
        {
            return Interlocked.CompareExchange(ref _backgroundCleanRunning, 1, 0) == 0;
        }

        public void EndClean()
        {
            Interlocked.Exchange(ref _backgroundCleanRunning, 0);
        }

        public bool TryBeginMemOptimize()
        {
            return Interlocked.CompareExchange(ref _backgroundMemRunning, 1, 0) == 0;
        }

        public void EndMemOptimize()
        {
            Interlocked.Exchange(ref _backgroundMemRunning, 0);
        }

        public TrayAppContext(bool startMinimized, EventWaitHandle wakeEvent)
        {
            _uiSync = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            _config = ConfigStore.Load();
            _trayIcon = IconFactory.GetTrayIcon();

            _trayMenu = new ContextMenuStrip();
            ToolStripMenuItem miOpen = new ToolStripMenuItem("打开主界面");
            miOpen.Font = new System.Drawing.Font(miOpen.Font, System.Drawing.FontStyle.Bold);
            miOpen.Click += delegate { ShowMainWindow(); };

            ToolStripMenuItem miOpenMem = new ToolStripMenuItem("内存优化助手...");
            miOpenMem.Click += delegate { ShowMemoryOptimizer(); };

            ToolStripMenuItem miQuickMem = new ToolStripMenuItem("一键优化内存");
            miQuickMem.Click += delegate { RunTrayMemoryOptimizeAsync("托盘"); };

            _miAutoMemStatus = new ToolStripMenuItem();
            _miAutoMemStatus.Click += delegate
            {
                _config.AutoMemCleanEnabled = !_config.AutoMemCleanEnabled;
                ConfigStore.Save(_config);
                UpdateTrayMenuState();
            };

            ToolStripMenuItem miCleanChecked = new ToolStripMenuItem("一键清理 (当前勾选项)");
            miCleanChecked.Click += delegate { RunTrayCleanAsync(null, "一键清理"); };

            ToolStripMenuItem miCleanSystem = new ToolStripMenuItem("仅清理系统缓存");
            miCleanSystem.Click += delegate { RunTrayCleanAsync(CacheCategory.System, "系统缓存"); };

            ToolStripMenuItem miCleanApp = new ToolStripMenuItem("仅清理应用缓存");
            miCleanApp.Click += delegate { RunTrayCleanAsync(CacheCategory.App, "应用缓存"); };

            ToolStripMenuItem miCleanCustom = new ToolStripMenuItem("仅清理自定义规则");
            miCleanCustom.Click += delegate { RunTrayCleanAsync(CacheCategory.Custom, "自定义规则"); };

            _miAutoCleanStatus = new ToolStripMenuItem();
            _miAutoCleanStatus.Click += delegate
            {
                _config.AutoCleanEnabled = !_config.AutoCleanEnabled;
                ConfigStore.Save(_config);
                RefreshAutoCleanSchedule();
            };

            _miAutoStart = new ToolStripMenuItem("开机静默自启");
            _miAutoStart.Click += delegate
            {
                bool target = !_config.AutoStartWithWindows;
                if (ConfigStore.SetAutoStart(target))
                {
                    _config.AutoStartWithWindows = target;
                    ConfigStore.Save(_config);
                    UpdateTrayMenuState();
                }
            };

            _miElevate = new ToolStripMenuItem("以管理员权限重启");
            _miElevate.Visible = !ConfigStore.IsAdministrator();
            _miElevate.Click += delegate
            {
                string args = (_mainForm != null && !_mainForm.IsDisposed) ? string.Empty : "--tray";
                if (ConfigStore.RestartAsAdministrator(args))
                {
                    ExitApplication();
                }
            };

            ToolStripMenuItem miExit = new ToolStripMenuItem("退出程序");
            miExit.Click += delegate { ExitApplication(); };

            _trayMenu.Items.Add(miOpen);
            _trayMenu.Items.Add(miOpenMem);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(miCleanChecked);
            _trayMenu.Items.Add(miCleanSystem);
            _trayMenu.Items.Add(miCleanApp);
            _trayMenu.Items.Add(miCleanCustom);
            _trayMenu.Items.Add(miQuickMem);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(_miAutoCleanStatus);
            _trayMenu.Items.Add(_miAutoMemStatus);
            _trayMenu.Items.Add(_miAutoStart);
            _trayMenu.Items.Add(_miElevate);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(miExit);
            _trayMenu.Opening += delegate { UpdateTrayMenuState(); };

            _notifyIcon = new NotifyIcon();
            _notifyIcon.Icon = _trayIcon;
            _notifyIcon.Text = "LiteClean 轻清 · 低占用缓存清理";
            _notifyIcon.ContextMenuStrip = _trayMenu;
            _notifyIcon.Visible = true;
            _notifyIcon.DoubleClick += delegate { ShowMainWindow(); };

            _wakeWaitHandle = ThreadPool.RegisterWaitForSingleObject(
                wakeEvent,
                delegate(object state, bool timedOut)
                {
                    if (!timedOut)
                    {
                        _uiSync.Post(delegate { ShowMainWindow(); }, null);
                    }
                },
                null,
                -1,
                false
            );

            RefreshAutoCleanSchedule();
            _scheduleTimer = new System.Windows.Forms.Timer();
            _scheduleTimer.Interval = 60000;
            _scheduleTimer.Tick += OnScheduleTimerTick;
            _scheduleTimer.Start();

            _lastAutoMemOptUtc = DateTime.MinValue;
            _memWatchTimer = new System.Windows.Forms.Timer();
            _memWatchTimer.Interval = 15000;
            _memWatchTimer.Tick += OnMemWatchTimerTick;
            _memWatchTimer.Start();

            if (!startMinimized)
            {
                ShowMainWindow();
            }
            else
            {
                TrimMemory();
            }
        }

        public void ShowMainWindow()
        {
            if (_disposed || _isExiting)
            {
                return;
            }
            if (_mainForm == null || _mainForm.IsDisposed)
            {
                _mainForm = new MainForm(this, _config);
                _mainForm.FormClosed += OnMainFormClosed;
                _mainForm.Show();
            }
            else
            {
                if (_mainForm.WindowState == FormWindowState.Minimized)
                {
                    _mainForm.WindowState = FormWindowState.Normal;
                }
                _mainForm.Activate();
            }
        }

        private void OnMainFormClosed(object sender, FormClosedEventArgs e)
        {
            if (_mainForm != null)
            {
                _mainForm.FormClosed -= OnMainFormClosed;
                _mainForm.Dispose();
                _mainForm = null;
            }
            if (!_disposed && !_isExiting)
            {
                TrimMemory();
            }
        }

        public void ShowMemoryOptimizer()
        {
            if (_disposed || _isExiting)
            {
                return;
            }
            if (_memForm == null || _memForm.IsDisposed)
            {
                _memForm = new MemoryOptimizerForm(this, _config);
                _memForm.FormClosed += OnMemoryFormClosed;
                _memForm.Show();
            }
            else
            {
                if (_memForm.WindowState == FormWindowState.Minimized)
                {
                    _memForm.WindowState = FormWindowState.Normal;
                }
                _memForm.Activate();
            }
        }

        private void OnMemoryFormClosed(object sender, FormClosedEventArgs e)
        {
            if (_memForm != null)
            {
                _memForm.FormClosed -= OnMemoryFormClosed;
                _memForm.Dispose();
                _memForm = null;
            }
            if (!_disposed && !_isExiting)
            {
                TrimMemory();
            }
        }

        public void UpdateTrayMenuPublic()
        {
            UpdateTrayMenuState();
        }

        public void RefreshAutoCleanSchedule()
        {
            int mins = Math.Max(15, _config.AutoCleanIntervalMinutes);
            NextAutoCleanUtc = DateTime.UtcNow.AddMinutes(mins);
            UpdateTrayMenuState();
        }

        private void UpdateTrayMenuState()
        {
            _miAutoStart.Checked = _config.AutoStartWithWindows;
            _miAutoCleanStatus.Checked = _config.AutoCleanEnabled;
            if (_config.AutoCleanEnabled)
            {
                _miAutoCleanStatus.Text = string.Format("定时清理: 已开启 (每 {0} 小时)", _config.AutoCleanIntervalMinutes / 60);
            }
            else
            {
                _miAutoCleanStatus.Text = "定时清理: 已关闭 (点击开启)";
            }

            _miAutoMemStatus.Checked = _config.AutoMemCleanEnabled;
            if (_config.AutoMemCleanEnabled)
            {
                _miAutoMemStatus.Text = string.Format("自动内存优化: 已开启 (≥{0}%)", _config.AutoMemCleanThresholdPercent);
            }
            else
            {
                _miAutoMemStatus.Text = "自动内存优化: 已关闭 (点击开启)";
            }
        }

        private void OnMemWatchTimerTick(object sender, EventArgs e)
        {
            if (!_config.AutoMemCleanEnabled)
            {
                return;
            }
            int cooldown = Math.Max(1, _config.AutoMemCleanCooldownMinutes);
            if (_lastAutoMemOptUtc != DateTime.MinValue &&
                (DateTime.UtcNow - _lastAutoMemOptUtc).TotalMinutes < cooldown)
            {
                return;
            }
            MemorySnapshot snap = MemoryOptimizer.GetMemorySnapshot();
            if (snap.PhysUsagePercent >= _config.AutoMemCleanThresholdPercent)
            {
                _lastAutoMemOptUtc = DateTime.UtcNow;
                RunTrayMemoryOptimizeAsync("自动");
            }
        }

        private void RunTrayMemoryOptimizeAsync(string triggerLabel)
        {
            if (!TryBeginMemOptimize())
            {
                if (triggerLabel == "托盘")
                {
                    ShowBalloon("LiteClean 提示", "正在执行内存优化，请稍候。");
                }
                return;
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    MemoryOptimizeResult res = MemoryOptimizer.OptimizeMemory();
                    CleanHistoryItem hist = new CleanHistoryItem();
                    hist.TimeText = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                    hist.Trigger = triggerLabel;
                    hist.Scope = "内存优化";
                    hist.FreedBytes = res.FreedPhysBytes;
                    hist.DeletedFiles = res.TrimmedProcessCount;
                    hist.SkippedFiles = 0;
                    ConfigStore.AppendHistory(_config, hist);
                    ConfigStore.Save(_config);

                    if (_config.ShowTrayNotifications && !_disposed && !_isExiting)
                    {
                        string msg = string.Format(
                            "物理内存 {0}% → {1}%，释放 {2}，已优化 {3} 个进程。",
                            res.Before.PhysUsagePercent,
                            res.After.PhysUsagePercent,
                            ConfigStore.FormatBytes(res.FreedPhysBytes),
                            res.TrimmedProcessCount
                        );
                        _uiSync.Post(delegate { ShowBalloon("LiteClean 内存优化", msg); }, null);
                    }
                }
                catch
                {
                    // Prevent unhandled ThreadPool exception from crashing tray host
                }
                finally
                {
                    EndMemOptimize();
                    if (!_disposed && !_isExiting)
                    {
                        TrimMemory();
                    }
                }
            });
        }

        private void OnScheduleTimerTick(object sender, EventArgs e)
        {
            if (!_config.AutoCleanEnabled)
            {
                return;
            }
            if (DateTime.UtcNow < NextAutoCleanUtc)
            {
                return;
            }
            NextAutoCleanUtc = DateTime.UtcNow.AddMinutes(Math.Max(15, _config.AutoCleanIntervalMinutes));
            RunAutoCleanInBackground();
        }

        private void RunAutoCleanInBackground()
        {
            if (!TryBeginClean())
            {
                return;
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    List<CacheRule> all;
                    List<string> exclusions;
                    bool includeRecycle;
                    bool useRecycleBin;
                    int skipMins;
                    int thresholdMb;
                    bool notify;
                    lock (ConfigStore.SyncLock)
                    {
                        all = RuleRegistry.BuildAllRules(_config);
                        exclusions = new List<string>(_config.ExclusionPaths);
                        includeRecycle = _config.AutoCleanIncludeRecycleBin;
                        useRecycleBin = _config.UseRecycleBinForFiles;
                        skipMins = _config.AutoCleanSkipRecentMinutes;
                        thresholdMb = _config.AutoCleanThresholdMB;
                        notify = _config.ShowTrayNotifications;
                    }

                    List<CacheRule> targets = new List<CacheRule>();
                    for (int i = 0; i < all.Count; i++)
                    {
                        CacheRule r = all[i];
                        if (!r.Enabled)
                        {
                            continue;
                        }
                        if (r.ExcludeFromAutoClean && !includeRecycle)
                        {
                            continue;
                        }
                        targets.Add(r);
                    }

                    if (targets.Count == 0)
                    {
                        return;
                    }

                    if (thresholdMb > 0)
                    {
                        Dictionary<string, ScanResult> scan = CacheEngine.ScanRules(
                            targets,
                            exclusions,
                            skipMins,
                            CancellationToken.None,
                            null
                        );
                        long totalBytes = 0;
                        foreach (ScanResult sr in scan.Values)
                        {
                            totalBytes += sr.TotalBytes;
                        }
                        long thresholdBytes = (long)thresholdMb * 1024L * 1024L;
                        if (totalBytes < thresholdBytes)
                        {
                            return;
                        }
                    }

                    CleanSummary summary = CacheEngine.CleanRules(
                        targets,
                        exclusions,
                        useRecycleBin,
                        skipMins,
                        CancellationToken.None,
                        null
                    );

                    CleanHistoryItem hist = new CleanHistoryItem();
                    hist.TimeText = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                    hist.Trigger = "定时";
                    hist.Scope = "自动清理";
                    hist.FreedBytes = summary.TotalFreedBytes;
                    hist.DeletedFiles = summary.TotalDeletedFiles;
                    hist.SkippedFiles = summary.TotalSkippedFiles;
                    ConfigStore.AppendHistory(_config, hist);
                    ConfigStore.Save(_config);

                    if (notify && summary.TotalFreedBytes > 0 && !_disposed && !_isExiting)
                    {
                        string msg = string.Format(
                            "定时清理完成：释放 {0}（删除 {1} 个文件，跳过 {2} 个）",
                            ConfigStore.FormatBytes(summary.TotalFreedBytes),
                            summary.TotalDeletedFiles,
                            summary.TotalSkippedFiles
                        );
                        _uiSync.Post(delegate { ShowBalloon("LiteClean 定时清理", msg); }, null);
                    }
                }
                catch
                {
                    // Prevent unhandled ThreadPool exception from crashing tray host
                }
                finally
                {
                    EndClean();
                    if (!_disposed && !_isExiting)
                    {
                        TrimMemory();
                    }
                }
            });
        }

        private void RunTrayCleanAsync(CacheCategory? categoryFilter, string scopeLabel)
        {
            if (!TryBeginClean())
            {
                ShowBalloon("LiteClean 提示", "后台正在执行清理任务，请稍候。");
                return;
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    List<CacheRule> all;
                    List<string> exclusions;
                    bool useRecycleBin;
                    bool notify;
                    lock (ConfigStore.SyncLock)
                    {
                        all = RuleRegistry.BuildAllRules(_config);
                        exclusions = new List<string>(_config.ExclusionPaths);
                        useRecycleBin = _config.UseRecycleBinForFiles;
                        notify = _config.ShowTrayNotifications;
                    }

                    List<CacheRule> targets = new List<CacheRule>();
                    for (int i = 0; i < all.Count; i++)
                    {
                        CacheRule r = all[i];
                        if (!r.Enabled)
                        {
                            continue;
                        }
                        if (categoryFilter.HasValue && r.Category != categoryFilter.Value)
                        {
                            continue;
                        }
                        targets.Add(r);
                    }

                    CleanSummary summary = CacheEngine.CleanRules(
                        targets,
                        exclusions,
                        useRecycleBin,
                        0,
                        CancellationToken.None,
                        null
                    );

                    CleanHistoryItem hist = new CleanHistoryItem();
                    hist.TimeText = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                    hist.Trigger = "托盘";
                    hist.Scope = scopeLabel;
                    hist.FreedBytes = summary.TotalFreedBytes;
                    hist.DeletedFiles = summary.TotalDeletedFiles;
                    hist.SkippedFiles = summary.TotalSkippedFiles;
                    ConfigStore.AppendHistory(_config, hist);
                    ConfigStore.Save(_config);

                    if (notify && !_disposed && !_isExiting)
                    {
                        string msg = string.Format(
                            "{0}完成：释放 {1}，删除 {2} 个文件，跳过 {3} 个",
                            scopeLabel,
                            ConfigStore.FormatBytes(summary.TotalFreedBytes),
                            summary.TotalDeletedFiles,
                            summary.TotalSkippedFiles
                        );
                        _uiSync.Post(delegate { ShowBalloon("LiteClean 快捷清理", msg); }, null);
                    }
                }
                catch
                {
                    // Prevent unhandled ThreadPool exception from crashing tray host
                }
                finally
                {
                    EndClean();
                    if (!_disposed && !_isExiting)
                    {
                        TrimMemory();
                    }
                }
            });
        }

        public void ShowBalloon(string title, string text)
        {
            if (!_disposed && !_isExiting && _notifyIcon != null && _notifyIcon.Visible)
            {
                _notifyIcon.ShowBalloonTip(3000, title, text, ToolTipIcon.Info);
            }
        }

        public void TrimMemory()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                {
                    NativeMethods.SetProcessWorkingSetSize(
                        NativeMethods.GetCurrentProcess(),
                        new IntPtr(-1),
                        new IntPtr(-1)
                    );
                }
            }
            catch
            {
                // Ignore trim failure
            }
        }

        public void ExitApplication()
        {
            ExitApplication(false);
        }

        public void ExitApplication(bool fromMainFormClosing)
        {
            if (_isExiting)
            {
                return;
            }
            _isExiting = true;

            if (_scheduleTimer != null)
            {
                _scheduleTimer.Stop();
            }
            if (_memWatchTimer != null)
            {
                _memWatchTimer.Stop();
            }
            if (_memForm != null && !_memForm.IsDisposed)
            {
                _memForm.Close();
            }
            if (!fromMainFormClosing && _mainForm != null && !_mainForm.IsDisposed)
            {
                _mainForm.Close();
            }
            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
            }
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_disposed)
            {
                _disposed = true;
                if (_wakeWaitHandle != null)
                {
                    using (ManualResetEvent done = new ManualResetEvent(false))
                    {
                        if (_wakeWaitHandle.Unregister(done))
                        {
                            done.WaitOne(1000);
                        }
                    }
                    _wakeWaitHandle = null;
                }
                if (_scheduleTimer != null)
                {
                    _scheduleTimer.Dispose();
                }
                if (_memWatchTimer != null)
                {
                    _memWatchTimer.Dispose();
                }
                if (_notifyIcon != null)
                {
                    _notifyIcon.Visible = false;
                    _notifyIcon.Dispose();
                }
                if (_trayMenu != null)
                {
                    _trayMenu.Dispose();
                }
                if (_trayIcon != null)
                {
                    _trayIcon.Dispose();
                }
            }
            base.Dispose(disposing);
        }
    }
}
