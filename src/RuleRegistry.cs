using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace LiteClean
{
    internal static class RuleRegistry
    {
        public static List<CacheRule> BuildAllRules(AppConfig config)
        {
            List<CacheRule> list = new List<CacheRule>();
            AddSystemRules(list);
            AddAppRules(list);

            if (config != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    CacheRule r = list[i];
                    bool enabled;
                    if (config.RuleEnabledOverrides.TryGetValue(r.Id, out enabled))
                    {
                        r.Enabled = enabled;
                    }
                    else
                    {
                        r.Enabled = r.DefaultChecked;
                    }
                }

                for (int i = 0; i < config.CustomRules.Count; i++)
                {
                    CacheRule custom = config.CustomRules[i];
                    custom.Category = CacheCategory.Custom;
                    custom.Kind = RuleKind.DirectoryPaths;
                    bool enabled;
                    if (config.RuleEnabledOverrides.TryGetValue(custom.Id, out enabled))
                    {
                        custom.Enabled = enabled;
                    }
                    list.Add(custom);
                }
            }

            return list;
        }

        private static void AddSystemRules(List<CacheRule> list)
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            string userTemp = Path.GetTempPath().TrimEnd('\\');

            // 1. User Temp
            CacheRule userTempRule = new CacheRule();
            userTempRule.Id = "sys_user_temp";
            userTempRule.Name = "用户临时文件 (TEMP)";
            userTempRule.Category = CacheCategory.System;
            userTempRule.Kind = RuleKind.DirectoryPaths;
            userTempRule.Description = "清理当前用户的临时安装包与软件残留临时文件";
            AddPathIfValid(userTempRule.Paths, userTemp);
            userTempRule.DefaultChecked = true;
            userTempRule.Enabled = true;
            list.Add(userTempRule);

            // 2. Windows Temp
            CacheRule winTempRule = new CacheRule();
            winTempRule.Id = "sys_win_temp";
            winTempRule.Name = "Windows 系统临时文件";
            winTempRule.Category = CacheCategory.System;
            winTempRule.Kind = RuleKind.DirectoryPaths;
            winTempRule.Description = "系统服务及安装程序产生的临时文件（建议管理员权限）";
            AddPathIfValid(winTempRule.Paths, CombineSafe(winDir, "Temp"));
            winTempRule.RequiresAdmin = true;
            winTempRule.DefaultChecked = true;
            winTempRule.Enabled = true;
            list.Add(winTempRule);

            // 3. Thumbnail & Icon Cache
            CacheRule thumbRule = new CacheRule();
            thumbRule.Id = "sys_thumb_cache";
            thumbRule.Name = "缩略图与图标缓存";
            thumbRule.Category = CacheCategory.System;
            thumbRule.Kind = RuleKind.DirectoryPaths;
            thumbRule.Description = "资源管理器图片/视频预览与图标缓存，清理后按需自动重建";
            AddPathIfValid(thumbRule.Paths, CombineSafe(localAppData, @"Microsoft\Windows\Explorer"));
            thumbRule.Patterns = "thumbcache_*.db;iconcache_*.db";
            thumbRule.Recursive = false;
            thumbRule.DefaultChecked = true;
            thumbRule.Enabled = true;
            list.Add(thumbRule);

            // 4. GPU & DirectX Shader Cache
            CacheRule shaderRule = new CacheRule();
            shaderRule.Id = "sys_shader_cache";
            shaderRule.Name = "显卡与 DirectX 着色器缓存";
            shaderRule.Category = CacheCategory.System;
            shaderRule.Kind = RuleKind.DirectoryPaths;
            shaderRule.Description = "DirectX / NVIDIA / AMD / Intel 编译的图形着色器缓存";
            AddPathIfValid(shaderRule.Paths, CombineSafe(localAppData, "D3DSCache"));
            AddPathIfValid(shaderRule.Paths, CombineSafe(localAppData, @"NVIDIA\DXCache"));
            AddPathIfValid(shaderRule.Paths, CombineSafe(localAppData, @"NVIDIA\GLCache"));
            AddPathIfValid(shaderRule.Paths, CombineSafe(localAppData, @"AMD\DxCache"));
            AddPathIfValid(shaderRule.Paths, CombineSafe(localAppData, @"AMD\GLCache"));
            AddPathIfValid(shaderRule.Paths, CombineSafe(localAppData, @"Intel\ShaderCache"));
            shaderRule.DefaultChecked = true;
            shaderRule.Enabled = true;
            list.Add(shaderRule);

            // 5. WER & Crash Dumps
            CacheRule werRule = new CacheRule();
            werRule.Id = "sys_wer_dumps";
            werRule.Name = "错误报告与崩溃转储";
            werRule.Category = CacheCategory.System;
            werRule.Kind = RuleKind.DirectoryPaths;
            werRule.Description = "Windows 错误报告队列(WER)及程序崩溃转储文件(CrashDumps)";
            AddPathIfValid(werRule.Paths, CombineSafe(localAppData, @"Microsoft\Windows\WER"));
            AddPathIfValid(werRule.Paths, CombineSafe(programData, @"Microsoft\Windows\WER"));
            AddPathIfValid(werRule.Paths, CombineSafe(localAppData, "CrashDumps"));
            werRule.DefaultChecked = true;
            werRule.Enabled = true;
            list.Add(werRule);

            // 6. DNS Cache
            CacheRule dnsRule = new CacheRule();
            dnsRule.Id = "sys_dns_cache";
            dnsRule.Name = "DNS 解析缓存";
            dnsRule.Category = CacheCategory.System;
            dnsRule.Kind = RuleKind.DnsCache;
            dnsRule.Description = "刷新系统本地域名解析缓存（等效 ipconfig /flushdns）";
            dnsRule.DefaultChecked = true;
            dnsRule.Enabled = true;
            list.Add(dnsRule);

            // 7. Windows Update Cache
            CacheRule wuRule = new CacheRule();
            wuRule.Id = "sys_win_update";
            wuRule.Name = "Windows 更新下载缓存";
            wuRule.Category = CacheCategory.System;
            wuRule.Kind = RuleKind.DirectoryPaths;
            wuRule.Description = "已下载的系统更新安装包缓存（需管理员权限）";
            AddPathIfValid(wuRule.Paths, CombineSafe(winDir, @"SoftwareDistribution\Download"));
            wuRule.RequiresAdmin = true;
            wuRule.DefaultChecked = false;
            wuRule.Enabled = false;
            list.Add(wuRule);

            // 8. Delivery Optimization
            CacheRule doRule = new CacheRule();
            doRule.Id = "sys_delivery_opt";
            doRule.Name = "Windows 传递优化缓存";
            doRule.Category = CacheCategory.System;
            doRule.Kind = RuleKind.DirectoryPaths;
            doRule.Description = "系统更新与商店应用 P2P 分发缓存（需管理员权限）";
            AddPathIfValid(doRule.Paths, CombineSafe(winDir, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache"));
            doRule.RequiresAdmin = true;
            doRule.DefaultChecked = false;
            doRule.Enabled = false;
            list.Add(doRule);

            // 9. Prefetch
            CacheRule prefetchRule = new CacheRule();
            prefetchRule.Id = "sys_prefetch";
            prefetchRule.Name = "系统预读取缓存 (Prefetch)";
            prefetchRule.Category = CacheCategory.System;
            prefetchRule.Kind = RuleKind.DirectoryPaths;
            prefetchRule.Description = "Windows 程序启动预读取文件 *.pf（需管理员，清理后按需重建）";
            AddPathIfValid(prefetchRule.Paths, CombineSafe(winDir, "Prefetch"));
            prefetchRule.Patterns = "*.pf";
            prefetchRule.Recursive = false;
            prefetchRule.RequiresAdmin = true;
            prefetchRule.DefaultChecked = false;
            prefetchRule.Enabled = false;
            list.Add(prefetchRule);

            // 10. Recycle Bin
            CacheRule rbRule = new CacheRule();
            rbRule.Id = "sys_recycle_bin";
            rbRule.Name = "Windows 回收站";
            rbRule.Category = CacheCategory.System;
            rbRule.Kind = RuleKind.RecycleBin;
            rbRule.Description = "清空所有驱动器的回收站文件（默认不参与定时自动清理）";
            rbRule.DefaultChecked = false;
            rbRule.Enabled = false;
            rbRule.ExcludeFromAutoClean = true;
            list.Add(rbRule);
        }

        private static void AddAppRules(List<CacheRule> list)
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

            // 1. Microsoft Edge
            CacheRule edgeRule = new CacheRule();
            edgeRule.Id = "app_edge";
            edgeRule.Name = "Microsoft Edge 缓存";
            edgeRule.Category = CacheCategory.App;
            edgeRule.Kind = RuleKind.DirectoryPaths;
            edgeRule.Description = "仅清理网页/代码/GPU/着色器缓存，保留书签、历史、密码与 Cookie";
            AddChromiumUserDataCachePaths(edgeRule.Paths, CombineSafe(localAppData, @"Microsoft\Edge\User Data"));
            edgeRule.DefaultChecked = true;
            edgeRule.Enabled = true;
            list.Add(edgeRule);

            // 2. Google Chrome
            CacheRule chromeRule = new CacheRule();
            chromeRule.Id = "app_chrome";
            chromeRule.Name = "Google Chrome 缓存";
            chromeRule.Category = CacheCategory.App;
            chromeRule.Kind = RuleKind.DirectoryPaths;
            chromeRule.Description = "仅清理网页/代码/GPU/着色器缓存，保留书签、历史、密码与 Cookie";
            AddChromiumUserDataCachePaths(chromeRule.Paths, CombineSafe(localAppData, @"Google\Chrome\User Data"));
            chromeRule.DefaultChecked = true;
            chromeRule.Enabled = true;
            list.Add(chromeRule);

            // 3. Firefox
            CacheRule ffRule = new CacheRule();
            ffRule.Id = "app_firefox";
            ffRule.Name = "Mozilla Firefox 缓存";
            ffRule.Category = CacheCategory.App;
            ffRule.Kind = RuleKind.DirectoryPaths;
            ffRule.Description = "仅清理各配置档下 cache2 网页缓存，保留个人配置与扩展数据";
            AddFirefoxCachePaths(ffRule.Paths, CombineSafe(localAppData, @"Mozilla\Firefox\Profiles"));
            ffRule.DefaultChecked = true;
            ffRule.Enabled = true;
            list.Add(ffRule);

            // 4. Other Chromium Browsers
            CacheRule otherBrowsersRule = new CacheRule();
            otherBrowsersRule.Id = "app_other_browsers";
            otherBrowsersRule.Name = "其他 Chromium 浏览器缓存";
            otherBrowsersRule.Category = CacheCategory.App;
            otherBrowsersRule.Kind = RuleKind.DirectoryPaths;
            otherBrowsersRule.Description = "Brave / Vivaldi / Opera 网页与 GPU 缓存目录";
            AddChromiumUserDataCachePaths(otherBrowsersRule.Paths, CombineSafe(localAppData, @"BraveSoftware\Brave-Browser\User Data"));
            AddChromiumUserDataCachePaths(otherBrowsersRule.Paths, CombineSafe(localAppData, @"Vivaldi\User Data"));
            AddChromiumUserDataCachePaths(otherBrowsersRule.Paths, CombineSafe(localAppData, @"Opera Software\Opera Stable"));
            AddChromiumDirectProfileCachePaths(otherBrowsersRule.Paths, CombineSafe(localAppData, @"Opera Software\Opera Stable"));
            otherBrowsersRule.DefaultChecked = true;
            otherBrowsersRule.Enabled = true;
            list.Add(otherBrowsersRule);

            // 5. WeChat (Safe Cache Only)
            CacheRule wechatRule = new CacheRule();
            wechatRule.Id = "app_wechat";
            wechatRule.Name = "微信缓存 (安全模式)";
            wechatRule.Category = CacheCategory.App;
            wechatRule.Kind = RuleKind.DirectoryPaths;
            wechatRule.Description = "仅清理 CEF/XWeb 缓存与 FileStorage\\Cache，绝不触碰聊天记录与收发文件";
            AddWeChatSafeCachePaths(wechatRule.Paths, appData);
            wechatRule.DefaultChecked = true;
            wechatRule.Enabled = true;
            list.Add(wechatRule);

            // 6. QQ / QQNT / TIM
            CacheRule qqRule = new CacheRule();
            qqRule.Id = "app_qq_tim";
            qqRule.Name = "QQ / QQNT / TIM 缓存";
            qqRule.Category = CacheCategory.App;
            qqRule.Kind = RuleKind.DirectoryPaths;
            qqRule.Description = "仅清理 Temp、Cache、GPUCache、Code Cache 目录，不触碰聊天数据库";
            AddElectronSubCaches(qqRule.Paths, CombineSafe(appData, "QQ"));
            AddElectronSubCaches(qqRule.Paths, CombineSafe(appData, @"Tencent\QQ"));
            AddElectronSubCaches(qqRule.Paths, CombineSafe(appData, @"Tencent\TIM"));
            AddPathIfValid(qqRule.Paths, CombineSafe(appData, @"Tencent\QQ\Temp"));
            AddPathIfValid(qqRule.Paths, CombineSafe(appData, @"Tencent\TIM\Temp"));
            AddPathIfValid(qqRule.Paths, CombineSafe(localAppData, @"Tencent\QQ\Temp"));
            qqRule.DefaultChecked = true;
            qqRule.Enabled = true;
            list.Add(qqRule);

            // 7. DingTalk & Lark
            CacheRule officeRule = new CacheRule();
            officeRule.Id = "app_dingtalk_lark";
            officeRule.Name = "钉钉 / 飞书缓存";
            officeRule.Category = CacheCategory.App;
            officeRule.Kind = RuleKind.DirectoryPaths;
            officeRule.Description = "清理钉钉与飞书客户端的 Web/GPU/代码缓存";
            AddElectronSubCaches(officeRule.Paths, CombineSafe(appData, "DingTalk"));
            AddElectronSubCaches(officeRule.Paths, CombineSafe(localAppData, "DingTalk"));
            AddElectronSubCaches(officeRule.Paths, CombineSafe(appData, "LarkShell"));
            AddElectronSubCaches(officeRule.Paths, CombineSafe(localAppData, "LarkShell"));
            officeRule.DefaultChecked = true;
            officeRule.Enabled = true;
            list.Add(officeRule);

            // 8. VS Code / Cursor
            CacheRule ideRule = new CacheRule();
            ideRule.Id = "app_vscode_cursor";
            ideRule.Name = "VS Code / Cursor 缓存";
            ideRule.Category = CacheCategory.App;
            ideRule.Kind = RuleKind.DirectoryPaths;
            ideRule.Description = "清理编辑器 Cache、CachedData、Code Cache 与 GPUCache（保留插件与设置）";
            AddIdeCachePaths(ideRule.Paths, CombineSafe(appData, "Code"));
            AddIdeCachePaths(ideRule.Paths, CombineSafe(appData, "Cursor"));
            ideRule.DefaultChecked = true;
            ideRule.Enabled = true;
            list.Add(ideRule);

            // 9. Dev Package Caches
            CacheRule devRule = new CacheRule();
            devRule.Id = "app_dev_pkg";
            devRule.Name = "开发包缓存 (npm / pip / NuGet / Yarn)";
            devRule.Category = CacheCategory.App;
            devRule.Kind = RuleKind.DirectoryPaths;
            devRule.Description = "清理本地包管理器下载缓存（默认不勾选，清理后下次安装需重新拉取）";
            AddPathIfValid(devRule.Paths, CombineSafe(localAppData, "npm-cache"));
            AddPathIfValid(devRule.Paths, CombineSafe(appData, "npm-cache"));
            AddPathIfValid(devRule.Paths, CombineSafe(localAppData, @"pip\cache"));
            AddPathIfValid(devRule.Paths, CombineSafe(localAppData, @"NuGet\v3-cache"));
            AddPathIfValid(devRule.Paths, CombineSafe(localAppData, @"NuGet\plugins-cache"));
            AddPathIfValid(devRule.Paths, CombineSafe(localAppData, @"Yarn\Cache"));
            devRule.DefaultChecked = false;
            devRule.Enabled = false;
            list.Add(devRule);

            // 10. Steam / Discord Web Cache
            CacheRule mediaRule = new CacheRule();
            mediaRule.Id = "app_media_chat";
            mediaRule.Name = "Steam / Discord 网页缓存";
            mediaRule.Category = CacheCategory.App;
            mediaRule.Kind = RuleKind.DirectoryPaths;
            mediaRule.Description = "清理 Steam htmlcache 与 Discord Cache / Code Cache / GPUCache";
            AddPathIfValid(mediaRule.Paths, CombineSafe(localAppData, @"Steam\htmlcache"));
            AddElectronSubCaches(mediaRule.Paths, CombineSafe(appData, "Discord"));
            mediaRule.DefaultChecked = true;
            mediaRule.Enabled = true;
            list.Add(mediaRule);
        }

        private static void AddChromiumUserDataCachePaths(List<string> target, string userDataDir)
        {
            if (string.IsNullOrEmpty(userDataDir) || !Directory.Exists(userDataDir))
            {
                return;
            }

            AddChromiumDirectProfileCachePaths(target, Path.Combine(userDataDir, "Default"));

            try
            {
                string[] subDirs = Directory.GetDirectories(userDataDir, "Profile *");
                for (int i = 0; i < subDirs.Length; i++)
                {
                    if ((File.GetAttributes(subDirs[i]) & FileAttributes.ReparsePoint) != 0)
                    {
                        continue;
                    }
                    AddChromiumDirectProfileCachePaths(target, subDirs[i]);
                }
            }
            catch
            {
                // Ignore enumeration error
            }

            AddPathIfValid(target, Path.Combine(userDataDir, "GrShaderCache"));
            AddPathIfValid(target, Path.Combine(userDataDir, "ShaderCache"));
            AddPathIfValid(target, Path.Combine(userDataDir, "GraphiteDawnCache"));
        }

        private static void AddChromiumDirectProfileCachePaths(List<string> target, string profileDir)
        {
            if (string.IsNullOrEmpty(profileDir) || !Directory.Exists(profileDir))
            {
                return;
            }
            AddPathIfValid(target, Path.Combine(profileDir, @"Cache\Cache_Data"));
            AddPathIfValid(target, Path.Combine(profileDir, "Code Cache"));
            AddPathIfValid(target, Path.Combine(profileDir, "GPUCache"));
            AddPathIfValid(target, Path.Combine(profileDir, @"Service Worker\CacheStorage"));
            AddPathIfValid(target, Path.Combine(profileDir, @"Service Worker\ScriptCache"));
        }

        private static void AddFirefoxCachePaths(List<string> target, string profilesRoot)
        {
            if (string.IsNullOrEmpty(profilesRoot) || !Directory.Exists(profilesRoot))
            {
                return;
            }
            try
            {
                string[] profiles = Directory.GetDirectories(profilesRoot);
                for (int i = 0; i < profiles.Length; i++)
                {
                    if ((File.GetAttributes(profiles[i]) & FileAttributes.ReparsePoint) != 0)
                    {
                        continue;
                    }
                    AddPathIfValid(target, Path.Combine(profiles[i], "cache2"));
                }
            }
            catch
            {
                // Ignore
            }
        }

        private static void AddWeChatSafeCachePaths(List<string> target, string appData)
        {
            AddPathIfValid(target, CombineSafe(appData, @"Tencent\WeChat\All Users\cef_cache"));
            AddPathIfValid(target, CombineSafe(appData, @"Tencent\WeChat\xweb\cache"));
            AddPathIfValid(target, CombineSafe(appData, @"Tencent\xwechat\cache"));
            AddPathIfValid(target, CombineSafe(appData, @"Tencent\xwechat\net_cache"));

            List<string> wechatBases = new List<string>();
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (!string.IsNullOrEmpty(docs))
            {
                wechatBases.Add(Path.Combine(docs, "WeChat Files"));
                wechatBases.Add(Path.Combine(docs, "xwechat_files"));
            }

            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Tencent\WeChat", false))
                {
                    if (key != null)
                    {
                        object savePathObj = key.GetValue("FileSavePath");
                        if (savePathObj != null)
                        {
                            string savePath = savePathObj.ToString().Trim();
                            if (!string.IsNullOrEmpty(savePath) &&
                                !string.Equals(savePath, "MyDocument:", StringComparison.OrdinalIgnoreCase))
                            {
                                wechatBases.Add(Path.Combine(savePath, "WeChat Files"));
                            }
                        }
                    }
                }
            }
            catch
            {
                // Ignore registry error
            }

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < wechatBases.Count; i++)
            {
                string baseDir = wechatBases[i];
                if (string.IsNullOrEmpty(baseDir) || !Directory.Exists(baseDir))
                {
                    continue;
                }
                if (!seen.Add(baseDir))
                {
                    continue;
                }
                try
                {
                    string[] accountDirs = Directory.GetDirectories(baseDir);
                    for (int j = 0; j < accountDirs.Length; j++)
                    {
                        if ((File.GetAttributes(accountDirs[j]) & FileAttributes.ReparsePoint) != 0)
                        {
                            continue;
                        }
                        // Strictly target FileStorage\Cache and never Msg/File/Image/Video
                        AddPathIfValid(target, Path.Combine(accountDirs[j], @"FileStorage\Cache"));
                        AddPathIfValid(target, Path.Combine(accountDirs[j], @"FileStorage\Temp"));
                    }
                }
                catch
                {
                    // Ignore
                }
            }
        }

        private static void AddElectronSubCaches(List<string> target, string rootDir)
        {
            if (string.IsNullOrEmpty(rootDir))
            {
                return;
            }
            AddPathIfValid(target, Path.Combine(rootDir, "Cache"));
            AddPathIfValid(target, Path.Combine(rootDir, "Code Cache"));
            AddPathIfValid(target, Path.Combine(rootDir, "GPUCache"));
            AddPathIfValid(target, Path.Combine(rootDir, "Temp"));
        }

        private static string CombineSafe(string baseDir, string relativePath)
        {
            if (string.IsNullOrEmpty(baseDir) || string.IsNullOrEmpty(relativePath))
            {
                return string.Empty;
            }
            return Path.Combine(baseDir, relativePath);
        }

        private static void AddIdeCachePaths(List<string> target, string rootDir)
        {
            if (string.IsNullOrEmpty(rootDir))
            {
                return;
            }
            AddPathIfValid(target, Path.Combine(rootDir, "Cache"));
            AddPathIfValid(target, Path.Combine(rootDir, "CachedData"));
            AddPathIfValid(target, Path.Combine(rootDir, "CachedExtensionVSIXs"));
            AddPathIfValid(target, Path.Combine(rootDir, "Code Cache"));
            AddPathIfValid(target, Path.Combine(rootDir, "GPUCache"));
        }

        private static void AddPathIfValid(List<string> target, string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return;
            }
            string trimmed = path.TrimEnd('\\');
            for (int i = 0; i < target.Count; i++)
            {
                if (string.Equals(target[i], trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }
            target.Add(trimmed);
        }
    }
}
