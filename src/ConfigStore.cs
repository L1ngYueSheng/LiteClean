using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace LiteClean
{
    internal static class ConfigStore
    {
        private const string RunRegistryKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "LiteClean";
        private const int MaxHistoryCount = 30;
        private static readonly object _syncLock = new object();
        private static string _cachedConfigPath;
        private static bool? _cachedIsAdmin;

        public static object SyncLock
        {
            get { return _syncLock; }
        }

        public static string GetConfigFilePath()
        {
            lock (_syncLock)
            {
                if (!string.IsNullOrEmpty(_cachedConfigPath))
                {
                    return _cachedConfigPath;
                }

                string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                string portablePath = Path.Combine(exeDir, "LiteClean.ini");
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string appDir = Path.Combine(localAppData, "LiteClean");
                string localPath = Path.Combine(appDir, "LiteClean.ini");

                if (File.Exists(portablePath))
                {
                    bool accessDenied;
                    if (CanWriteToFile(portablePath, out accessDenied) || !accessDenied)
                    {
                        _cachedConfigPath = portablePath;
                        return _cachedConfigPath;
                    }
                }
                else if (!File.Exists(localPath) && CanWriteToDirectory(exeDir))
                {
                    _cachedConfigPath = portablePath;
                    return _cachedConfigPath;
                }

                if (!Directory.Exists(appDir))
                {
                    Directory.CreateDirectory(appDir);
                }
                _cachedConfigPath = localPath;
                return _cachedConfigPath;
            }
        }

        private static bool CanWriteToDirectory(string dir)
        {
            try
            {
                string probe = Path.Combine(dir, ".liteclean_write_probe_" + Guid.NewGuid().ToString("N"));
                using (FileStream fs = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.WriteByte(0x20);
                }
                File.Delete(probe);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool CanWriteToFile(string filePath, out bool accessDenied)
        {
            accessDenied = false;
            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite))
                {
                    return fs.CanWrite;
                }
            }
            catch (UnauthorizedAccessException)
            {
                accessDenied = true;
                return false;
            }
            catch
            {
                return false;
            }
        }

        public static AppConfig Load()
        {
            AppConfig config = new AppConfig();
            string path = GetConfigFilePath();

            lock (_syncLock)
            {
                if (File.Exists(path))
                {
                    try
                    {
                        string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                        ParseIniLines(lines, config);
                    }
                    catch
                    {
                        // Fallback to defaults on parse error
                    }
                }
            }

            // Sync auto-start status with registry
            config.AutoStartWithWindows = IsAutoStartRegistered();
            return config;
        }

        public static void Save(AppConfig config)
        {
            if (config == null)
            {
                return;
            }

            lock (_syncLock)
            {
                StringBuilder sb = new StringBuilder(2048);
                sb.AppendLine("; LiteClean UTF-8 Configuration");
                sb.AppendLine("[Settings]");
                sb.AppendLine("CloseToTray=" + BoolToStr(config.CloseToTray));
                sb.AppendLine("ShowTrayNotifications=" + BoolToStr(config.ShowTrayNotifications));
                sb.AppendLine("AutoStartWithWindows=" + BoolToStr(config.AutoStartWithWindows));
                sb.AppendLine("UseRecycleBinForFiles=" + BoolToStr(config.UseRecycleBinForFiles));
                sb.AppendLine("AutoCleanEnabled=" + BoolToStr(config.AutoCleanEnabled));
                sb.AppendLine("AutoCleanIntervalMinutes=" + config.AutoCleanIntervalMinutes.ToString());
                sb.AppendLine("AutoCleanThresholdMB=" + config.AutoCleanThresholdMB.ToString());
                sb.AppendLine("AutoCleanSkipRecentMinutes=" + config.AutoCleanSkipRecentMinutes.ToString());
                sb.AppendLine("AutoCleanIncludeRecycleBin=" + BoolToStr(config.AutoCleanIncludeRecycleBin));
                sb.AppendLine("AutoMemCleanEnabled=" + BoolToStr(config.AutoMemCleanEnabled));
                sb.AppendLine("AutoMemCleanThresholdPercent=" + config.AutoMemCleanThresholdPercent.ToString());
                sb.AppendLine("AutoMemCleanCooldownMinutes=" + config.AutoMemCleanCooldownMinutes.ToString());
                sb.AppendLine();

                sb.AppendLine("[Rules]");
                foreach (KeyValuePair<string, bool> kv in config.RuleEnabledOverrides)
                {
                    sb.AppendLine(EscapeValue(kv.Key) + "=" + BoolToStr(kv.Value));
                }
                sb.AppendLine();

                for (int i = 0; i < config.CustomRules.Count; i++)
                {
                    CacheRule rule = config.CustomRules[i];
                    sb.AppendLine("[CustomRule." + i.ToString() + "]");
                    sb.AppendLine("Id=" + EscapeValue(rule.Id));
                    sb.AppendLine("Name=" + EscapeValue(rule.Name));
                    sb.AppendLine("Paths=" + EscapeValue(string.Join("|", rule.Paths.ToArray())));
                    sb.AppendLine("Patterns=" + EscapeValue(rule.Patterns));
                    sb.AppendLine("Recursive=" + BoolToStr(rule.Recursive));
                    sb.AppendLine("MinAgeDays=" + rule.MinAgeDays.ToString());
                    sb.AppendLine("Enabled=" + BoolToStr(rule.Enabled));
                    sb.AppendLine("Description=" + EscapeValue(rule.Description));
                    sb.AppendLine();
                }

                sb.AppendLine("[Exclusions]");
                for (int i = 0; i < config.ExclusionPaths.Count; i++)
                {
                    sb.AppendLine("Path" + i.ToString() + "=" + EscapeValue(config.ExclusionPaths[i]));
                }
                sb.AppendLine();

                sb.AppendLine("[History]");
                int start = 0;
                if (config.History.Count > MaxHistoryCount)
                {
                    start = config.History.Count - MaxHistoryCount;
                }
                int idx = 0;
                for (int i = start; i < config.History.Count; i++)
                {
                    CleanHistoryItem item = config.History[i];
                    string packed = string.Format(
                        "{0}\t{1}\t{2}\t{3}\t{4}\t{5}",
                        EscapeValue(item.TimeText),
                        EscapeValue(item.Trigger),
                        EscapeValue(item.Scope),
                        item.FreedBytes.ToString(),
                        item.DeletedFiles.ToString(),
                        item.SkippedFiles.ToString()
                    );
                    sb.AppendLine("Item" + idx.ToString() + "=" + packed);
                    idx++;
                }

                string path = GetConfigFilePath();
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string tempPath = path + ".tmp." + Guid.NewGuid().ToString("N");
                try
                {
                    File.WriteAllText(tempPath, sb.ToString(), new UTF8Encoding(false));
                    if (File.Exists(path))
                    {
                        File.Replace(tempPath, path, null, true);
                    }
                    else
                    {
                        File.Move(tempPath, path);
                    }
                }
                finally
                {
                    if (File.Exists(tempPath))
                    {
                        try { File.Delete(tempPath); } catch { }
                    }
                }
            }
        }

        private static void ParseIniLines(string[] lines, AppConfig config)
        {
            string currentSection = string.Empty;
            Dictionary<string, CacheRule> customMap = new Dictionary<string, CacheRule>(StringComparer.OrdinalIgnoreCase);
            List<string> customOrder = new List<string>();

            for (int i = 0; i < lines.Length; i++)
            {
                string raw = lines[i];
                if (raw == null)
                {
                    continue;
                }
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#"))
                {
                    continue;
                }

                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    currentSection = line.Substring(1, line.Length - 2).Trim();
                    if (currentSection.StartsWith("CustomRule.", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!customMap.ContainsKey(currentSection))
                        {
                            CacheRule cr = new CacheRule();
                            cr.Category = CacheCategory.Custom;
                            cr.Kind = RuleKind.DirectoryPaths;
                            customMap[currentSection] = cr;
                            customOrder.Add(currentSection);
                        }
                    }
                    continue;
                }

                int eq = line.IndexOf('=');
                if (eq <= 0)
                {
                    continue;
                }

                string key = UnescapeValue(line.Substring(0, eq).Trim());
                string val = UnescapeValue(line.Substring(eq + 1).Trim());

                if (string.Equals(currentSection, "Settings", StringComparison.OrdinalIgnoreCase))
                {
                    ApplySetting(config, key, val);
                }
                else if (string.Equals(currentSection, "Rules", StringComparison.OrdinalIgnoreCase))
                {
                    config.RuleEnabledOverrides[key] = ParseBool(val, true);
                }
                else if (currentSection.StartsWith("CustomRule.", StringComparison.OrdinalIgnoreCase))
                {
                    CacheRule cr = customMap[currentSection];
                    ApplyCustomRuleProperty(cr, key, val);
                }
                else if (string.Equals(currentSection, "Exclusions", StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.IsNullOrEmpty(val))
                    {
                        config.ExclusionPaths.Add(val);
                    }
                }
                else if (string.Equals(currentSection, "History", StringComparison.OrdinalIgnoreCase))
                {
                    CleanHistoryItem item = ParseHistoryItem(val);
                    if (item != null)
                    {
                        config.History.Add(item);
                    }
                }
            }

            for (int i = 0; i < customOrder.Count; i++)
            {
                CacheRule cr = customMap[customOrder[i]];
                if (!string.IsNullOrEmpty(cr.Name) && cr.Paths.Count > 0)
                {
                    if (string.IsNullOrEmpty(cr.Id))
                    {
                        cr.Id = "custom_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                    }
                    config.CustomRules.Add(cr);
                }
            }
        }

        private static void ApplySetting(AppConfig config, string key, string val)
        {
            if (string.Equals(key, "CloseToTray", StringComparison.OrdinalIgnoreCase))
            {
                config.CloseToTray = ParseBool(val, true);
            }
            else if (string.Equals(key, "ShowTrayNotifications", StringComparison.OrdinalIgnoreCase))
            {
                config.ShowTrayNotifications = ParseBool(val, true);
            }
            else if (string.Equals(key, "AutoStartWithWindows", StringComparison.OrdinalIgnoreCase))
            {
                config.AutoStartWithWindows = ParseBool(val, false);
            }
            else if (string.Equals(key, "UseRecycleBinForFiles", StringComparison.OrdinalIgnoreCase))
            {
                config.UseRecycleBinForFiles = ParseBool(val, false);
            }
            else if (string.Equals(key, "AutoCleanEnabled", StringComparison.OrdinalIgnoreCase))
            {
                config.AutoCleanEnabled = ParseBool(val, false);
            }
            else if (string.Equals(key, "AutoCleanIntervalMinutes", StringComparison.OrdinalIgnoreCase))
            {
                config.AutoCleanIntervalMinutes = ClampInt(ParseInt(val, 360), 15, 10080);
            }
            else if (string.Equals(key, "AutoCleanThresholdMB", StringComparison.OrdinalIgnoreCase))
            {
                config.AutoCleanThresholdMB = ClampInt(ParseInt(val, 200), 0, 102400);
            }
            else if (string.Equals(key, "AutoCleanSkipRecentMinutes", StringComparison.OrdinalIgnoreCase))
            {
                config.AutoCleanSkipRecentMinutes = ClampInt(ParseInt(val, 10), 0, 1440);
            }
            else if (string.Equals(key, "AutoCleanIncludeRecycleBin", StringComparison.OrdinalIgnoreCase))
            {
                config.AutoCleanIncludeRecycleBin = ParseBool(val, false);
            }
            else if (string.Equals(key, "AutoMemCleanEnabled", StringComparison.OrdinalIgnoreCase))
            {
                config.AutoMemCleanEnabled = ParseBool(val, false);
            }
            else if (string.Equals(key, "AutoMemCleanThresholdPercent", StringComparison.OrdinalIgnoreCase))
            {
                config.AutoMemCleanThresholdPercent = ClampInt(ParseInt(val, 80), 50, 95);
            }
            else if (string.Equals(key, "AutoMemCleanCooldownMinutes", StringComparison.OrdinalIgnoreCase))
            {
                config.AutoMemCleanCooldownMinutes = ClampInt(ParseInt(val, 5), 1, 120);
            }
        }

        private static void ApplyCustomRuleProperty(CacheRule rule, string key, string val)
        {
            if (string.Equals(key, "Id", StringComparison.OrdinalIgnoreCase))
            {
                rule.Id = val;
            }
            else if (string.Equals(key, "Name", StringComparison.OrdinalIgnoreCase))
            {
                rule.Name = val;
            }
            else if (string.Equals(key, "Paths", StringComparison.OrdinalIgnoreCase))
            {
                rule.Paths.Clear();
                string[] parts = val.Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                {
                    string p = parts[i].Trim();
                    if (!string.IsNullOrEmpty(p))
                    {
                        rule.Paths.Add(p);
                    }
                }
            }
            else if (string.Equals(key, "Patterns", StringComparison.OrdinalIgnoreCase))
            {
                rule.Patterns = string.IsNullOrEmpty(val) ? "*" : val;
            }
            else if (string.Equals(key, "Recursive", StringComparison.OrdinalIgnoreCase))
            {
                rule.Recursive = ParseBool(val, true);
            }
            else if (string.Equals(key, "MinAgeDays", StringComparison.OrdinalIgnoreCase))
            {
                rule.MinAgeDays = ClampInt(ParseInt(val, 0), 0, 3650);
            }
            else if (string.Equals(key, "Enabled", StringComparison.OrdinalIgnoreCase))
            {
                rule.Enabled = ParseBool(val, true);
            }
            else if (string.Equals(key, "Description", StringComparison.OrdinalIgnoreCase))
            {
                rule.Description = val;
            }
        }

        private static CleanHistoryItem ParseHistoryItem(string val)
        {
            if (string.IsNullOrEmpty(val))
            {
                return null;
            }
            string[] parts = val.Split('\t');
            if (parts.Length < 6)
            {
                return null;
            }
            CleanHistoryItem item = new CleanHistoryItem();
            item.TimeText = UnescapeValue(parts[0]);
            item.Trigger = UnescapeValue(parts[1]);
            item.Scope = UnescapeValue(parts[2]);
            item.FreedBytes = ParseLong(parts[3], 0);
            item.DeletedFiles = ParseInt(parts[4], 0);
            item.SkippedFiles = ParseInt(parts[5], 0);
            return item;
        }

        public static void AppendHistory(AppConfig config, CleanHistoryItem item)
        {
            if (config == null || item == null)
            {
                return;
            }
            lock (_syncLock)
            {
                config.History.Add(item);
                while (config.History.Count > MaxHistoryCount)
                {
                    config.History.RemoveAt(0);
                }
            }
        }

        public static bool IsAutoStartRegistered()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryKeyPath, false))
                {
                    if (key == null)
                    {
                        return false;
                    }
                    object val = key.GetValue(RunValueName);
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetAutoStart(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunRegistryKeyPath))
                {
                    if (key == null)
                    {
                        return false;
                    }
                    if (enable)
                    {
                        using (Process cur = Process.GetCurrentProcess())
                        {
                            string exePath = cur.MainModule.FileName;
                            key.SetValue(RunValueName, "\"" + exePath + "\" --tray");
                        }
                    }
                    else
                    {
                        key.DeleteValue(RunValueName, false);
                    }
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool IsDangerousPath(string rawPath)
        {
            if (string.IsNullOrEmpty(rawPath))
            {
                return true;
            }

            string expanded = Environment.ExpandEnvironmentVariables(rawPath.Trim());
            if (expanded.Length == 0)
            {
                return true;
            }

            if (expanded.StartsWith(@"\\?\", StringComparison.Ordinal) ||
                expanded.StartsWith(@"\\.\", StringComparison.Ordinal))
            {
                return true;
            }

            bool isUnc = expanded.StartsWith(@"\\", StringComparison.Ordinal);
            bool isDriveAbs = expanded.Length >= 3 &&
                char.IsLetter(expanded[0]) &&
                expanded[1] == ':' &&
                (expanded[2] == '\\' || expanded[2] == '/');
            if (!isUnc && !isDriveAbs)
            {
                return true;
            }

            string normalized;
            try
            {
                normalized = Path.GetFullPath(expanded).TrimEnd('\\', '/');
                if (normalized.Length == 2 && normalized[1] == ':')
                {
                    normalized += "\\";
                }
            }
            catch
            {
                return true;
            }

            if (normalized.Length <= 3)
            {
                return true;
            }

            if (normalized.StartsWith(@"\\", StringComparison.Ordinal))
            {
                string[] uncParts = normalized.TrimStart('\\').Split(new char[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
                if (uncParts.Length <= 2)
                {
                    return true;
                }
                if (uncParts[1].EndsWith("$", StringComparison.Ordinal) ||
                    string.Equals(uncParts[0], "localhost", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(uncParts[0], "127.0.0.1", StringComparison.Ordinal))
                {
                    return true;
                }
            }

            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string usersRoot = !string.IsNullOrEmpty(userProfile) && Directory.GetParent(userProfile) != null
                ? Directory.GetParent(userProfile).FullName
                : string.Empty;
            string appDataParent = !string.IsNullOrEmpty(localAppData) && Directory.GetParent(localAppData) != null
                ? Directory.GetParent(localAppData).FullName
                : string.Empty;
            string downloads = !string.IsNullOrEmpty(userProfile) ? Path.Combine(userProfile, "Downloads") : string.Empty;
            string oneDrive = Environment.GetEnvironmentVariable("OneDrive");
            string rootDrive = !string.IsNullOrEmpty(winDir) ? Path.GetPathRoot(winDir) : "C:\\";

            string[] protectedExact = new string[]
            {
                winDir,
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                Environment.GetFolderPath(Environment.SpecialFolder.SystemX86),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86),
                usersRoot,
                userProfile,
                appDataParent,
                downloads,
                oneDrive,
                Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
                Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                localAppData,
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                !string.IsNullOrEmpty(rootDrive) ? Path.Combine(rootDrive, "Boot") : string.Empty,
                !string.IsNullOrEmpty(rootDrive) ? Path.Combine(rootDrive, "Recovery") : string.Empty
            };

            for (int i = 0; i < protectedExact.Length; i++)
            {
                string p = protectedExact[i];
                if (string.IsNullOrEmpty(p))
                {
                    continue;
                }
                string normP = Path.GetFullPath(p).TrimEnd('\\', '/');
                if (IsSameOrChildPath(normP, normalized))
                {
                    return true;
                }
            }

            if (!string.IsNullOrEmpty(winDir))
            {
                string[] protectedSubtrees = new string[]
                {
                    "System32", "SysWOW64", "WinSxS", "Boot", "Installer",
                    "Microsoft.NET", "assembly", "Fonts", "SystemApps", "servicing"
                };
                for (int i = 0; i < protectedSubtrees.Length; i++)
                {
                    string sub = Path.Combine(winDir, protectedSubtrees[i]).TrimEnd('\\');
                    if (IsSameOrChildPath(normalized, sub))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public static bool IsSameOrChildPath(string candidate, string parent)
        {
            if (string.IsNullOrEmpty(candidate) || string.IsNullOrEmpty(parent))
            {
                return false;
            }
            string c = candidate.TrimEnd('\\', '/');
            string p = parent.TrimEnd('\\', '/');
            if (string.Equals(c, p, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return c.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsAdministrator()
        {
            if (_cachedIsAdmin.HasValue)
            {
                return _cachedIsAdmin.Value;
            }
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal principal = new WindowsPrincipal(id);
                    bool res = principal.IsInRole(WindowsBuiltInRole.Administrator);
                    _cachedIsAdmin = res;
                    return res;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool RestartAsAdministrator(string args)
        {
            try
            {
                string combinedArgs = string.IsNullOrEmpty(args) ? "--elevated-wait" : (args.Trim() + " --elevated-wait");
                ProcessStartInfo psi = new ProcessStartInfo();
                using (Process cur = Process.GetCurrentProcess())
                {
                    psi.FileName = cur.MainModule.FileName;
                }
                psi.Arguments = combinedArgs;
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                using (Process started = Process.Start(psi))
                {
                    return started != null;
                }
            }
            catch
            {
                return false;
            }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes <= 0)
            {
                return "0 B";
            }
            if (bytes < 1024L)
            {
                return bytes.ToString() + " B";
            }
            if (bytes < 1024L * 1024L)
            {
                return string.Format("{0:0.0} KB", bytes / 1024.0);
            }
            if (bytes < 1024L * 1024L * 1024L)
            {
                return string.Format("{0:0.0} MB", bytes / (1024.0 * 1024.0));
            }
            return string.Format("{0:0.00} GB", bytes / (1024.0 * 1024.0 * 1024.0));
        }

        private static string BoolToStr(bool v)
        {
            return v ? "1" : "0";
        }

        private static bool ParseBool(string val, bool defaultValue)
        {
            if (string.IsNullOrEmpty(val))
            {
                return defaultValue;
            }
            if (string.Equals(val, "1", StringComparison.Ordinal) ||
                string.Equals(val, "true", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(val, "yes", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (string.Equals(val, "0", StringComparison.Ordinal) ||
                string.Equals(val, "false", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(val, "no", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            return defaultValue;
        }

        private static int ParseInt(string val, int defaultValue)
        {
            int n;
            if (int.TryParse(val, out n))
            {
                return n;
            }
            return defaultValue;
        }

        private static long ParseLong(string val, long defaultValue)
        {
            long n;
            if (long.TryParse(val, out n))
            {
                return n;
            }
            return defaultValue;
        }

        private static int ClampInt(int value, int min, int max)
        {
            if (value < min)
            {
                return min;
            }
            if (value > max)
            {
                return max;
            }
            return value;
        }

        private static string EscapeValue(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return string.Empty;
            }
            return s.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
        }

        private static string UnescapeValue(string s)
        {
            return s ?? string.Empty;
        }
    }
}
