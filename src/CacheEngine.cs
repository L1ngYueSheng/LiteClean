using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace LiteClean
{
    internal static class CacheEngine
    {
        public static Dictionary<string, ScanResult> ScanRules(
            IList<CacheRule> rules,
            IList<string> exclusions,
            int skipRecentMinutes,
            CancellationToken ct,
            Action<int, int, string> onProgress)
        {
            Dictionary<string, ScanResult> results = new Dictionary<string, ScanResult>(StringComparer.OrdinalIgnoreCase);
            if (rules == null)
            {
                return results;
            }

            List<string> normExclusions = NormalizeExclusions(exclusions);
            long globalCutoffUtcTicks = GetCutoffTicks(0, skipRecentMinutes);

            for (int i = 0; i < rules.Count; i++)
            {
                if (ct.IsCancellationRequested)
                {
                    break;
                }

                CacheRule rule = rules[i];
                if (onProgress != null)
                {
                    onProgress(i + 1, rules.Count, "正在扫描: " + rule.Name);
                }

                ScanResult sr = ScanSingleRule(rule, normExclusions, globalCutoffUtcTicks, ct);
                results[rule.Id] = sr;
            }

            return results;
        }

        public static ScanResult ScanSingleRule(
            CacheRule rule,
            List<string> normExclusions,
            long globalCutoffUtcTicks,
            CancellationToken ct)
        {
            ScanResult sr = new ScanResult();
            sr.RuleId = rule.Id;

            if (rule.Kind == RuleKind.DnsCache)
            {
                sr.Detected = true;
                sr.TotalBytes = 0;
                sr.FileCount = 1;
                return sr;
            }

            if (rule.Kind == RuleKind.RecycleBin)
            {
                NativeMethods.SHQUERYRBINFO info = new NativeMethods.SHQUERYRBINFO();
                info.cbSize = Marshal.SizeOf(typeof(NativeMethods.SHQUERYRBINFO));
                int hr = NativeMethods.SHQueryRecycleBinW(null, ref info);
                if (hr == 0)
                {
                    sr.Detected = true;
                    sr.TotalBytes = info.i64Size > 0 ? info.i64Size : 0;
                    sr.FileCount = info.i64NumItems > int.MaxValue ? int.MaxValue : (int)Math.Max(0, info.i64NumItems);
                }
                else
                {
                    sr.ErrorMessage = "无法查询回收站";
                }
                return sr;
            }

            long ruleCutoff = GetRuleCutoffTicks(rule.MinAgeDays, globalCutoffUtcTicks);
            string[] patterns = SplitPatterns(rule.Patterns);

            for (int p = 0; p < rule.Paths.Count; p++)
            {
                if (ct.IsCancellationRequested)
                {
                    break;
                }

                string rawRoot = rule.Paths[p];
                if (string.IsNullOrEmpty(rawRoot))
                {
                    continue;
                }

                string root = ExpandAndNormalize(rawRoot);
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                {
                    continue;
                }

                if (ConfigStore.IsDangerousPath(root))
                {
                    sr.ErrorMessage = "已拦截高危系统路径";
                    continue;
                }

                sr.Detected = true;
                ScanDirectoryIterative(root, patterns, rule.Recursive, ruleCutoff, normExclusions, sr, ct);
            }

            return sr;
        }

        public static CleanSummary CleanRules(
            IList<CacheRule> rules,
            IList<string> exclusions,
            bool useRecycleBin,
            int skipRecentMinutes,
            CancellationToken ct,
            Action<int, int, string> onProgress)
        {
            CleanSummary summary = new CleanSummary();
            if (rules == null || rules.Count == 0)
            {
                return summary;
            }

            long startTicks = Environment.TickCount;
            List<string> normExclusions = NormalizeExclusions(exclusions);
            long globalCutoffUtcTicks = GetCutoffTicks(0, skipRecentMinutes);

            for (int i = 0; i < rules.Count; i++)
            {
                if (ct.IsCancellationRequested)
                {
                    summary.Cancelled = true;
                    break;
                }

                CacheRule rule = rules[i];
                if (onProgress != null)
                {
                    onProgress(i + 1, rules.Count, "正在清理: " + rule.Name);
                }

                CleanResult cr = CleanSingleRule(rule, normExclusions, useRecycleBin, globalCutoffUtcTicks, ct);
                summary.Results.Add(cr);
                summary.TotalFreedBytes += cr.FreedBytes;
                summary.TotalDeletedFiles += cr.DeletedFiles;
                summary.TotalSkippedFiles += cr.SkippedFiles;
            }

            summary.ElapsedMs = Math.Max(0, Environment.TickCount - startTicks);
            return summary;
        }

        private static CleanResult CleanSingleRule(
            CacheRule rule,
            List<string> normExclusions,
            bool useRecycleBin,
            long globalCutoffUtcTicks,
            CancellationToken ct)
        {
            CleanResult cr = new CleanResult();
            cr.RuleId = rule.Id;
            cr.RuleName = rule.Name;

            if (rule.Kind == RuleKind.DnsCache)
            {
                try
                {
                    bool ok = NativeMethods.DnsFlushResolverCache();
                    if (ok)
                    {
                        cr.DeletedFiles = 1;
                    }
                    else
                    {
                        cr.ErrorMessage = "刷新 DNS 缓存失败";
                    }
                }
                catch (Exception ex)
                {
                    cr.ErrorMessage = ex.Message;
                }
                return cr;
            }

            if (rule.Kind == RuleKind.RecycleBin)
            {
                try
                {
                    NativeMethods.SHQUERYRBINFO before = new NativeMethods.SHQUERYRBINFO();
                    before.cbSize = Marshal.SizeOf(typeof(NativeMethods.SHQUERYRBINFO));
                    long beforeSize = 0;
                    int beforeCount = 0;
                    if (NativeMethods.SHQueryRecycleBinW(null, ref before) == 0)
                    {
                        beforeSize = Math.Max(0, before.i64Size);
                        beforeCount = before.i64NumItems > int.MaxValue ? int.MaxValue : (int)Math.Max(0, before.i64NumItems);
                    }

                    if (beforeCount > 0 || beforeSize > 0)
                    {
                        uint flags = NativeMethods.SHERB_NOCONFIRMATION |
                                     NativeMethods.SHERB_NOPROGRESSUI |
                                     NativeMethods.SHERB_NOSOUND;
                        int hr = NativeMethods.SHEmptyRecycleBinW(IntPtr.Zero, null, flags);
                        if (hr == 0 || hr == -2147418113)
                        {
                            cr.FreedBytes = beforeSize;
                            cr.DeletedFiles = beforeCount;
                        }
                        else
                        {
                            cr.ErrorMessage = "清空回收站返回错误: 0x" + hr.ToString("X8");
                        }
                    }
                }
                catch (Exception ex)
                {
                    cr.ErrorMessage = ex.Message;
                }
                return cr;
            }

            long ruleCutoff = GetRuleCutoffTicks(rule.MinAgeDays, globalCutoffUtcTicks);
            string[] patterns = SplitPatterns(rule.Patterns);

            for (int p = 0; p < rule.Paths.Count; p++)
            {
                if (ct.IsCancellationRequested)
                {
                    break;
                }

                string rawRoot = rule.Paths[p];
                if (string.IsNullOrEmpty(rawRoot))
                {
                    continue;
                }

                string root = ExpandAndNormalize(rawRoot);
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                {
                    continue;
                }

                if (ConfigStore.IsDangerousPath(root))
                {
                    cr.ErrorMessage = "已阻止高危路径清理";
                    continue;
                }

                CleanDirectoryIterative(root, patterns, rule.Recursive, ruleCutoff, normExclusions, useRecycleBin, cr, ct);
            }

            return cr;
        }

        private static void ScanDirectoryIterative(
            string rootDir,
            string[] patterns,
            bool recursive,
            long cutoffUtcTicks,
            List<string> exclusions,
            ScanResult sr,
            CancellationToken ct)
        {
            if (IsPathExcluded(rootDir, exclusions))
            {
                return;
            }

            Stack<string> stack = new Stack<string>();
            stack.Push(rootDir);

            while (stack.Count > 0)
            {
                if (ct.IsCancellationRequested)
                {
                    break;
                }

                string current = stack.Pop();
                if (IsPathExcluded(current, exclusions))
                {
                    continue;
                }

                string searchPattern = BuildWin32SearchPattern(current);
                NativeMethods.WIN32_FIND_DATAW data;
                IntPtr hFind = NativeMethods.FindFirstFileW(searchPattern, out data);
                if (hFind == NativeMethods.INVALID_HANDLE_VALUE)
                {
                    continue;
                }

                try
                {
                    do
                    {
                        if (ct.IsCancellationRequested)
                        {
                            break;
                        }

                        string name = data.cFileName;
                        if (string.IsNullOrEmpty(name) || name == "." || name == "..")
                        {
                            continue;
                        }

                        if ((data.dwFileAttributes & NativeMethods.FILE_ATTRIBUTE_REPARSE_POINT) != 0)
                        {
                            // Skip symlinks and junctions
                            continue;
                        }

                        string fullPath = CombineCleanPath(current, name);
                        if (IsPathExcluded(fullPath, exclusions))
                        {
                            continue;
                        }

                        if ((data.dwFileAttributes & NativeMethods.FILE_ATTRIBUTE_DIRECTORY) != 0)
                        {
                            if (recursive)
                            {
                                stack.Push(fullPath);
                            }
                            continue;
                        }

                        if (!MatchesAnyPattern(name, patterns))
                        {
                            continue;
                        }

                        if (cutoffUtcTicks > 0)
                        {
                            long writeTicks = NativeMethods.FileTimeToUtcTicks(data.ftLastWriteTime);
                            if (writeTicks > cutoffUtcTicks)
                            {
                                sr.SkippedCount++;
                                continue;
                            }
                        }

                        long fileSize = (((long)data.nFileSizeHigh) << 32) | (uint)data.nFileSizeLow;
                        if (fileSize > 0)
                        {
                            sr.TotalBytes += fileSize;
                        }
                        sr.FileCount++;
                    }
                    while (NativeMethods.FindNextFileW(hFind, out data));
                }
                finally
                {
                    NativeMethods.FindClose(hFind);
                }
            }
        }

        private static void CleanDirectoryIterative(
            string rootDir,
            string[] patterns,
            bool recursive,
            long cutoffUtcTicks,
            List<string> exclusions,
            bool useRecycleBin,
            CleanResult cr,
            CancellationToken ct)
        {
            if (IsPathExcluded(rootDir, exclusions))
            {
                return;
            }

            Stack<string> traverseStack = new Stack<string>();
            List<string> subDirsBottomUp = new List<string>();
            traverseStack.Push(rootDir);

            while (traverseStack.Count > 0)
            {
                if (ct.IsCancellationRequested)
                {
                    break;
                }

                string current = traverseStack.Pop();
                if (IsPathExcluded(current, exclusions))
                {
                    continue;
                }

                string searchPattern = BuildWin32SearchPattern(current);
                NativeMethods.WIN32_FIND_DATAW data;
                IntPtr hFind = NativeMethods.FindFirstFileW(searchPattern, out data);
                if (hFind == NativeMethods.INVALID_HANDLE_VALUE)
                {
                    continue;
                }

                try
                {
                    do
                    {
                        if (ct.IsCancellationRequested)
                        {
                            break;
                        }

                        string name = data.cFileName;
                        if (string.IsNullOrEmpty(name) || name == "." || name == "..")
                        {
                            continue;
                        }

                        if ((data.dwFileAttributes & NativeMethods.FILE_ATTRIBUTE_REPARSE_POINT) != 0)
                        {
                            // Never follow reparse points or junctions
                            continue;
                        }

                        string fullPath = CombineCleanPath(current, name);
                        if (IsPathExcluded(fullPath, exclusions))
                        {
                            continue;
                        }

                        if ((data.dwFileAttributes & NativeMethods.FILE_ATTRIBUTE_DIRECTORY) != 0)
                        {
                            if (recursive)
                            {
                                traverseStack.Push(fullPath);
                                subDirsBottomUp.Add(fullPath);
                            }
                            continue;
                        }

                        if (!MatchesAnyPattern(name, patterns))
                        {
                            continue;
                        }

                        if (cutoffUtcTicks > 0)
                        {
                            long writeTicks = NativeMethods.FileTimeToUtcTicks(data.ftLastWriteTime);
                            if (writeTicks > cutoffUtcTicks)
                            {
                                cr.SkippedFiles++;
                                continue;
                            }
                        }

                        long fileSize = (((long)data.nFileSizeHigh) << 32) | (uint)data.nFileSizeLow;
                        bool deleted = TryDeleteFile(fullPath, (data.dwFileAttributes & NativeMethods.FILE_ATTRIBUTE_READONLY) != 0, useRecycleBin);
                        if (deleted)
                        {
                            cr.DeletedFiles++;
                            if (fileSize > 0)
                            {
                                cr.FreedBytes += fileSize;
                            }
                        }
                        else
                        {
                            cr.SkippedFiles++;
                        }
                    }
                    while (NativeMethods.FindNextFileW(hFind, out data));
                }
                finally
                {
                    NativeMethods.FindClose(hFind);
                }
            }

            // Clean up empty subdirectories inside rootDir (preserve rootDir itself)
            for (int i = subDirsBottomUp.Count - 1; i >= 0; i--)
            {
                if (ct.IsCancellationRequested)
                {
                    break;
                }
                string subDir = subDirsBottomUp[i];
                if (IsPathExcluded(subDir, exclusions))
                {
                    continue;
                }
                try
                {
                    if (Directory.Exists(subDir) && IsDirectoryEmpty(subDir))
                    {
                        Directory.Delete(subDir, false);
                    }
                }
                catch
                {
                    // Ignore locked or non-empty dirs
                }
            }
        }

        private static bool TryDeleteFile(string fullPath, bool isReadOnly, bool useRecycleBin)
        {
            try
            {
                if (useRecycleBin)
                {
                    NativeMethods.SHFILEOPSTRUCTW op = new NativeMethods.SHFILEOPSTRUCTW();
                    op.wFunc = NativeMethods.FO_DELETE;
                    op.pFrom = fullPath + "\0\0";
                    op.fFlags = NativeMethods.FOF_ALLOWUNDO |
                                NativeMethods.FOF_NOCONFIRMATION |
                                NativeMethods.FOF_NOERRORUI |
                                NativeMethods.FOF_SILENT;
                    int ret = NativeMethods.SHFileOperationW(ref op);
                    return ret == 0 && !op.fAnyOperationsAborted && !File.Exists(fullPath);
                }

                if (isReadOnly)
                {
                    FileAttributes attrs = File.GetAttributes(fullPath);
                    File.SetAttributes(fullPath, attrs & ~FileAttributes.ReadOnly);
                }
                File.Delete(fullPath);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsDirectoryEmpty(string dir)
        {
            NativeMethods.WIN32_FIND_DATAW data;
            IntPtr hFind = NativeMethods.FindFirstFileW(BuildWin32SearchPattern(dir), out data);
            if (hFind == NativeMethods.INVALID_HANDLE_VALUE)
            {
                return false;
            }
            try
            {
                do
                {
                    if (data.cFileName != "." && data.cFileName != "..")
                    {
                        return false;
                    }
                }
                while (NativeMethods.FindNextFileW(hFind, out data));
                return true;
            }
            finally
            {
                NativeMethods.FindClose(hFind);
            }
        }

        private static string BuildWin32SearchPattern(string dir)
        {
            string clean = dir.TrimEnd('\\');
            if (clean.Length >= 240 && !clean.StartsWith(@"\\?\", StringComparison.Ordinal))
            {
                if (clean.StartsWith(@"\\", StringComparison.Ordinal))
                {
                    clean = @"\\?\UNC\" + clean.Substring(2);
                }
                else
                {
                    clean = @"\\?\" + clean;
                }
            }
            return clean + @"\*";
        }

        private static string CombineCleanPath(string dir, string name)
        {
            string clean = dir.TrimEnd('\\');
            return clean + "\\" + name;
        }

        private static string ExpandAndNormalize(string rawPath)
        {
            try
            {
                string expanded = Environment.ExpandEnvironmentVariables(rawPath.Trim());
                return Path.GetFullPath(expanded).TrimEnd('\\');
            }
            catch
            {
                return string.Empty;
            }
        }

        private static List<string> NormalizeExclusions(IList<string> exclusions)
        {
            List<string> list = new List<string>();
            if (exclusions == null)
            {
                return list;
            }
            for (int i = 0; i < exclusions.Count; i++)
            {
                string raw = exclusions[i];
                if (string.IsNullOrEmpty(raw))
                {
                    continue;
                }
                string norm = ExpandAndNormalize(raw);
                if (!string.IsNullOrEmpty(norm))
                {
                    list.Add(norm);
                }
            }
            return list;
        }

        private static bool IsPathExcluded(string fullPath, List<string> exclusions)
        {
            if (exclusions == null || exclusions.Count == 0 || string.IsNullOrEmpty(fullPath))
            {
                return false;
            }
            string candidate = fullPath.TrimEnd('\\');
            for (int i = 0; i < exclusions.Count; i++)
            {
                if (ConfigStore.IsSameOrChildPath(candidate, exclusions[i]))
                {
                    return true;
                }
            }
            return false;
        }

        private static long GetCutoffTicks(int minAgeDays, int skipRecentMinutes)
        {
            DateTime nowUtc = DateTime.UtcNow;
            long ticks = 0;
            if (minAgeDays > 0)
            {
                ticks = nowUtc.AddDays(-minAgeDays).Ticks;
            }
            if (skipRecentMinutes > 0)
            {
                long recentTicks = nowUtc.AddMinutes(-skipRecentMinutes).Ticks;
                if (ticks == 0 || recentTicks < ticks)
                {
                    ticks = recentTicks;
                }
            }
            return ticks;
        }

        private static long GetRuleCutoffTicks(int minAgeDays, long globalCutoffUtcTicks)
        {
            if (minAgeDays <= 0)
            {
                return globalCutoffUtcTicks;
            }
            long ruleTicks = DateTime.UtcNow.AddDays(-minAgeDays).Ticks;
            if (globalCutoffUtcTicks == 0 || ruleTicks < globalCutoffUtcTicks)
            {
                return ruleTicks;
            }
            return globalCutoffUtcTicks;
        }

        private static string[] SplitPatterns(string patterns)
        {
            if (string.IsNullOrEmpty(patterns))
            {
                return new string[] { "*" };
            }
            string[] raw = patterns.Split(new char[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries);
            List<string> list = new List<string>();
            for (int i = 0; i < raw.Length; i++)
            {
                string p = raw[i].Trim();
                if (!string.IsNullOrEmpty(p))
                {
                    list.Add(p);
                }
            }
            if (list.Count == 0)
            {
                return new string[] { "*" };
            }
            return list.ToArray();
        }

        private static bool MatchesAnyPattern(string fileName, string[] patterns)
        {
            if (patterns == null || patterns.Length == 0)
            {
                return true;
            }
            for (int i = 0; i < patterns.Length; i++)
            {
                string pat = patterns[i];
                if (pat == "*" || pat == "*.*")
                {
                    return true;
                }
                if (WildcardMatch(fileName, pat))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool WildcardMatch(string text, string pattern)
        {
            int ti = 0;
            int pi = 0;
            int starIdx = -1;
            int matchIdx = 0;

            while (ti < text.Length)
            {
                if (pi < pattern.Length && (pattern[pi] == '?' || char.ToUpperInvariant(pattern[pi]) == char.ToUpperInvariant(text[ti])))
                {
                    ti++;
                    pi++;
                }
                else if (pi < pattern.Length && pattern[pi] == '*')
                {
                    starIdx = pi;
                    matchIdx = ti;
                    pi++;
                }
                else if (starIdx != -1)
                {
                    pi = starIdx + 1;
                    matchIdx++;
                    ti = matchIdx;
                }
                else
                {
                    return false;
                }
            }

            while (pi < pattern.Length && pattern[pi] == '*')
            {
                pi++;
            }

            return pi == pattern.Length;
        }
    }
}
