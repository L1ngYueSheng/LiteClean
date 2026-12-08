using System;
using System.Collections.Generic;

namespace LiteClean
{
    internal enum CacheCategory
    {
        System = 0,
        App = 1,
        Custom = 2
    }

    internal enum RuleKind
    {
        DirectoryPaths = 0,
        DnsCache = 1,
        RecycleBin = 2
    }

    internal sealed class CacheRule
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public CacheCategory Category { get; set; }
        public RuleKind Kind { get; set; }
        public string Description { get; set; }
        public List<string> Paths { get; set; }
        public string Patterns { get; set; }
        public bool Recursive { get; set; }
        public int MinAgeDays { get; set; }
        public bool RequiresAdmin { get; set; }
        public bool DefaultChecked { get; set; }
        public bool Enabled { get; set; }
        public bool ExcludeFromAutoClean { get; set; }

        public CacheRule()
        {
            Id = string.Empty;
            Name = string.Empty;
            Description = string.Empty;
            Paths = new List<string>();
            Patterns = "*";
            Recursive = true;
            MinAgeDays = 0;
            RequiresAdmin = false;
            DefaultChecked = true;
            Enabled = true;
            ExcludeFromAutoClean = false;
        }
    }

    internal sealed class ScanResult
    {
        public string RuleId { get; set; }
        public long TotalBytes { get; set; }
        public int FileCount { get; set; }
        public int SkippedCount { get; set; }
        public bool Detected { get; set; }
        public string ErrorMessage { get; set; }

        public ScanResult()
        {
            RuleId = string.Empty;
            ErrorMessage = string.Empty;
        }
    }

    internal sealed class CleanResult
    {
        public string RuleId { get; set; }
        public string RuleName { get; set; }
        public long FreedBytes { get; set; }
        public int DeletedFiles { get; set; }
        public int SkippedFiles { get; set; }
        public string ErrorMessage { get; set; }

        public CleanResult()
        {
            RuleId = string.Empty;
            RuleName = string.Empty;
            ErrorMessage = string.Empty;
        }
    }

    internal sealed class CleanSummary
    {
        public long TotalFreedBytes { get; set; }
        public int TotalDeletedFiles { get; set; }
        public int TotalSkippedFiles { get; set; }
        public long ElapsedMs { get; set; }
        public bool Cancelled { get; set; }
        public List<CleanResult> Results { get; set; }

        public CleanSummary()
        {
            Results = new List<CleanResult>();
        }
    }

    internal sealed class CleanHistoryItem
    {
        public string TimeText { get; set; }
        public string Trigger { get; set; }
        public string Scope { get; set; }
        public long FreedBytes { get; set; }
        public int DeletedFiles { get; set; }
        public int SkippedFiles { get; set; }

        public CleanHistoryItem()
        {
            TimeText = string.Empty;
            Trigger = string.Empty;
            Scope = string.Empty;
        }
    }

    internal sealed class AppConfig
    {
        public bool CloseToTray { get; set; }
        public bool ShowTrayNotifications { get; set; }
        public bool AutoStartWithWindows { get; set; }
        public bool UseRecycleBinForFiles { get; set; }
        public bool AutoCleanEnabled { get; set; }
        public int AutoCleanIntervalMinutes { get; set; }
        public int AutoCleanThresholdMB { get; set; }
        public int AutoCleanSkipRecentMinutes { get; set; }
        public bool AutoCleanIncludeRecycleBin { get; set; }
        public bool AutoMemCleanEnabled { get; set; }
        public int AutoMemCleanThresholdPercent { get; set; }
        public int AutoMemCleanCooldownMinutes { get; set; }
        public Dictionary<string, bool> RuleEnabledOverrides { get; set; }
        public List<CacheRule> CustomRules { get; set; }
        public List<string> ExclusionPaths { get; set; }
        public List<CleanHistoryItem> History { get; set; }

        public AppConfig()
        {
            CloseToTray = true;
            ShowTrayNotifications = true;
            AutoStartWithWindows = false;
            UseRecycleBinForFiles = false;
            AutoCleanEnabled = false;
            AutoCleanIntervalMinutes = 360;
            AutoCleanThresholdMB = 200;
            AutoCleanSkipRecentMinutes = 10;
            AutoCleanIncludeRecycleBin = false;
            AutoMemCleanEnabled = false;
            AutoMemCleanThresholdPercent = 80;
            AutoMemCleanCooldownMinutes = 5;
            RuleEnabledOverrides = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            CustomRules = new List<CacheRule>();
            ExclusionPaths = new List<string>();
            History = new List<CleanHistoryItem>();
        }
    }
}
