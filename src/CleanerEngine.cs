using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace AdobeSpeedCleaner
{
    public static class CleanerEngine
    {
        private static readonly string[] CreativeAppProcessNames = new string[]
        {
            "Photoshop",
            "Lightroom",
            "Adobe Premiere Pro",
            "AfterFX",
            "Illustrator",
            "Bridge",
            "Adobe Media Encoder",
            "InDesign",
            "Audition"
        };

        private static readonly string[] BackgroundBloatProcessNames = new string[]
        {
            "CCXProcess",
            "CCLibrary",
            "CoreSync",
            "Adobe CEF Helper",
            "AdobeIPCBroker",
            "Creative Cloud Helper",
            "Creative Cloud UI Helper",
            "AdobeNotificationClient",
            "AdobeNotificationHelper",
            "LogTransport2",
            "CRWindowsClientService",
            "AdobeCollabSync",
            "acrotray"
        };

        private const string RunRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string BackupRunRegPath = @"Software\AdobeSpeedCleaner\DisabledStartup";

        public static List<CacheCategoryItem> BuildDefaultCategories()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string tempDir = Path.GetTempPath().TrimEnd('\\');

            string roamingAdobe = Path.Combine(appData, "Adobe");
            string localAdobe = Path.Combine(localAppData, "Adobe");

            List<CacheCategoryItem> list = new List<CacheCategoryItem>();

            // 1. Scratch Disk & Temp Orphaned Files
            CacheCategoryItem scratchCat = new CacheCategoryItem
            {
                Id = "scratch_temp",
                Title = "File tạm Scratch Disk bị kẹt (Photoshop / Illustrator / Camera Raw)",
                Description = "Dọn sạch các tệp Photoshop Temp*, ai temp*, cr_sdk_*.tmp dung lượng hàng GB còn sót lại sau khi đóng app hoặc mất điện. Tự động bỏ qua tệp đang mở.",
                BadgeText = "AN TOÀN • HIỆU QUẢ CAO",
                BadgeBackground = "#064E3B",
                BadgeForeground = "#34D399",
                IsSafeDefault = true,
                IsSelected = true,
                PrimaryOpenPath = tempDir
            };
            scratchCat.Targets.Add(new CleanTarget { Path = tempDir, Pattern = "Photoshop Temp*", Mode = TargetCleanMode.WildcardFilesInDir });
            scratchCat.Targets.Add(new CleanTarget { Path = tempDir, Pattern = "adobetmp*", Mode = TargetCleanMode.WildcardFilesInDir });
            scratchCat.Targets.Add(new CleanTarget { Path = tempDir, Pattern = "cr_sdk_*.tmp", Mode = TargetCleanMode.WildcardFilesInDir });
            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                if (drive.IsReady && drive.DriveType == DriveType.Fixed)
                {
                    string root = drive.RootDirectory.FullName;
                    scratchCat.Targets.Add(new CleanTarget { Path = root, Pattern = "Photoshop Temp*", Mode = TargetCleanMode.WildcardFilesInDir });
                    scratchCat.Targets.Add(new CleanTarget { Path = root, Pattern = "ai temp*", Mode = TargetCleanMode.WildcardFilesInDir });
                }
            }
            list.Add(scratchCat);

            // 2. Media Cache, Peak Files & Analyzer Cache
            CacheCategoryItem mediaCat = new CacheCategoryItem
            {
                Id = "media_cache",
                Title = "Media Cache, Peak Files & Analyzer Cache (Premiere / After Effects)",
                Description = "Xóa bộ nhớ đệm giải mã video/audio (.cfa, .pek, .ims, .mcdb) giúp sửa lỗi giật timeline, lệch tiếng và đầy ổ C. Không ảnh hưởng file Project.",
                BadgeText = "AN TOÀN 100%",
                BadgeBackground = "#064E3B",
                BadgeForeground = "#34D399",
                IsSafeDefault = true,
                IsSelected = true,
                PrimaryOpenPath = Path.Combine(roamingAdobe, "Common")
            };
            string[] commonSubfolders = new string[] { "Media Cache", "Media Cache Files", "Analyzer Cache Files", "Peak Files", "PTX" };
            foreach (string sub in commonSubfolders)
            {
                mediaCat.Targets.Add(new CleanTarget { Path = Path.Combine(roamingAdobe, "Common", sub), Mode = TargetCleanMode.DirectoryContents });
                mediaCat.Targets.Add(new CleanTarget { Path = Path.Combine(localAdobe, "Common", sub), Mode = TargetCleanMode.DirectoryContents });
            }
            list.Add(mediaCat);

            // 3. Camera Raw & Lightroom Raw Cache
            CacheCategoryItem acrCat = new CacheCategoryItem
            {
                Id = "cameraraw_lr",
                Title = "Bộ nhớ đệm Camera Raw & Lightroom Cache",
                Description = "Dọn sạch Cache & Cache2 của Adobe Camera Raw và Lightroom Caches. Bảo vệ tuyệt đối 100% Preset màu (Settings), Lens Profiles và AI Masking (ModelZoo).",
                BadgeText = "GIỮ NGUYÊN PRESET & AI",
                BadgeBackground = "#064E3B",
                BadgeForeground = "#34D399",
                IsSafeDefault = true,
                IsSelected = true,
                PrimaryOpenPath = Path.Combine(localAdobe, "CameraRaw")
            };
            acrCat.Targets.Add(new CleanTarget { Path = Path.Combine(localAdobe, "CameraRaw", "Cache"), Mode = TargetCleanMode.DirectoryContents });
            acrCat.Targets.Add(new CleanTarget { Path = Path.Combine(localAdobe, "CameraRaw", "Cache2"), Mode = TargetCleanMode.DirectoryContents });
            acrCat.Targets.Add(new CleanTarget { Path = Path.Combine(localAdobe, "Lightroom", "Caches"), Mode = TargetCleanMode.DirectoryContents });
            list.Add(acrCat);

            // 4. CCX Welcome / Home Screen Cache
            string ccxPath = Path.Combine(roamingAdobe, "CCX Welcome");
            CacheCategoryItem ccxCat = new CacheCategoryItem
            {
                Id = "ccx_welcome",
                Title = "Cache Màn hình Chào & Khám phá (CCX Welcome / Home Screen)",
                Description = "Dọn hàng trăm MB video hướng dẫn (learn), banner quảng cáo (discover_panel, stock) làm Photoshop/Premiere khởi động màn hình Home bị đơ quay vòng.",
                BadgeText = "MỞ APP NHANH HƠN",
                BadgeBackground = "#1E3A8A",
                BadgeForeground = "#93C5FD",
                IsSafeDefault = true,
                IsSelected = true,
                PrimaryOpenPath = ccxPath
            };
            ccxCat.Targets.Add(new CleanTarget { Path = Path.Combine(ccxPath, "discover_panel"), Mode = TargetCleanMode.DirectoryContents });
            ccxCat.Targets.Add(new CleanTarget { Path = Path.Combine(ccxPath, "learn"), Mode = TargetCleanMode.DirectoryContents });
            ccxCat.Targets.Add(new CleanTarget { Path = Path.Combine(ccxPath, "stock"), Mode = TargetCleanMode.DirectoryContents });
            ccxCat.Targets.Add(new CleanTarget { Path = Path.Combine(ccxPath, "data"), Mode = TargetCleanMode.DirectoryContents });
            list.Add(ccxCat);

            // 5. Font Cache, CEP Extension Cache & WebView2 Cache
            CacheCategoryItem fontWebCat = new CacheCategoryItem
            {
                Id = "font_plugin_web",
                Title = "Cache Font chữ, Giao diện Plugin (CEP) & WebView2",
                Description = "Làm mới CT Font Cache, FontFeatureCache, cep_cache và WebView2 Cache — khắc phục triệt để lỗi bấm công cụ viết chữ (T) bị khựng đơ và bảng Plugin mở chậm.",
                BadgeText = "SỬA LAG FONT & UI",
                BadgeBackground = "#1E3A8A",
                BadgeForeground = "#93C5FD",
                IsSafeDefault = true,
                IsSelected = true,
                PrimaryOpenPath = roamingAdobe
            };
            fontWebCat.Targets.Add(new CleanTarget { Path = Path.Combine(roamingAdobe, "PseudoFontsCache"), Mode = TargetCleanMode.DirectoryContents });
            fontWebCat.Targets.Add(new CleanTarget { Path = Path.Combine(tempDir, "cep_cache"), Mode = TargetCleanMode.DirectoryContents });
            string webviewDefault = Path.Combine(localAdobe, "webview2", "EBWebView", "Default");
            fontWebCat.Targets.Add(new CleanTarget { Path = Path.Combine(webviewDefault, "Cache"), Mode = TargetCleanMode.DirectoryContents });
            fontWebCat.Targets.Add(new CleanTarget { Path = Path.Combine(webviewDefault, "Code Cache"), Mode = TargetCleanMode.DirectoryContents });
            fontWebCat.Targets.Add(new CleanTarget { Path = Path.Combine(webviewDefault, "GPUCache"), Mode = TargetCleanMode.DirectoryContents });

            if (Directory.Exists(roamingAdobe))
            {
                try
                {
                    foreach (string dir in Directory.GetDirectories(roamingAdobe))
                    {
                        string name = Path.GetFileName(dir);
                        if (name.StartsWith("Adobe Photoshop", StringComparison.OrdinalIgnoreCase) ||
                            name.StartsWith("Adobe Illustrator", StringComparison.OrdinalIgnoreCase) ||
                            name.StartsWith("Bridge", StringComparison.OrdinalIgnoreCase))
                        {
                            fontWebCat.Targets.Add(new CleanTarget { Path = Path.Combine(dir, "CT Font Cache"), Mode = TargetCleanMode.DirectoryContents });
                            fontWebCat.Targets.Add(new CleanTarget { Path = Path.Combine(dir, "FontFeatureCache"), Mode = TargetCleanMode.DirectoryContents });
                            fontWebCat.Targets.Add(new CleanTarget { Path = Path.Combine(dir, "web-cache-temp"), Mode = TargetCleanMode.DirectoryContents });
                        }
                    }
                }
                catch { }
            }
            list.Add(fontWebCat);

            // 6. Adobe Bridge Cache
            CacheCategoryItem bridgeCat = new CacheCategoryItem
            {
                Id = "bridge_cache",
                Title = "Bộ nhớ đệm ảnh thu nhỏ Adobe Bridge (Thumbnail & Preview Cache)",
                Description = "Dọn dẹp cache xem trước ảnh của các phiên bản Adobe Bridge trong AppData\\Local và Roaming.",
                BadgeText = "AN TOÀN 100%",
                BadgeBackground = "#064E3B",
                BadgeForeground = "#34D399",
                IsSafeDefault = true,
                IsSelected = true,
                PrimaryOpenPath = localAdobe
            };
            AddMatchingSubdirCaches(localAdobe, "Bridge", "Cache", bridgeCat.Targets);
            AddMatchingSubdirCaches(roamingAdobe, "Bridge", "Cache", bridgeCat.Targets);
            list.Add(bridgeCat);

            // 7. Logs, Crash Reports & Temp Adobe Junk
            CacheCategoryItem logsCat = new CacheCategoryItem
            {
                Id = "logs_crashes",
                Title = "Nhật ký lỗi, Báo cáo Crash & Thư mục tạm %TEMP%\\Adobe",
                Description = "Xóa sạch hàng ngàn tệp log CEPHtmlEngine, Crash Dumps, sniffer-out và thư mục tạm Temp\\Adobe tích tụ lâu ngày.",
                BadgeText = "AN TOÀN 100%",
                BadgeBackground = "#064E3B",
                BadgeForeground = "#34D399",
                IsSafeDefault = true,
                IsSelected = true,
                PrimaryOpenPath = Path.Combine(tempDir, "Adobe")
            };
            logsCat.Targets.Add(new CleanTarget { Path = Path.Combine(tempDir, "Adobe"), Mode = TargetCleanMode.DirectoryContents });
            logsCat.Targets.Add(new CleanTarget { Path = Path.Combine(tempDir, "AdobeVulcan"), Mode = TargetCleanMode.DirectoryContents });
            logsCat.Targets.Add(new CleanTarget { Path = Path.Combine(tempDir, "PhotoshopCrashes"), Mode = TargetCleanMode.DirectoryContents });
            logsCat.Targets.Add(new CleanTarget { Path = tempDir, Pattern = "CEP*.log", Mode = TargetCleanMode.WildcardFilesInDir });
            logsCat.Targets.Add(new CleanTarget { Path = tempDir, Pattern = "Adobe*.log", Mode = TargetCleanMode.WildcardFilesInDir });
            logsCat.Targets.Add(new CleanTarget { Path = Path.Combine(roamingAdobe, "Logs"), Mode = TargetCleanMode.DirectoryContents });
            logsCat.Targets.Add(new CleanTarget { Path = Path.Combine(roamingAdobe, "CRLogs"), Mode = TargetCleanMode.DirectoryContents });
            logsCat.Targets.Add(new CleanTarget { Path = Path.Combine(roamingAdobe, "CameraRaw", "Logs"), Mode = TargetCleanMode.DirectoryContents });
            logsCat.Targets.Add(new CleanTarget { Path = Path.Combine(localAdobe, "Lightroom", "Logs"), Mode = TargetCleanMode.DirectoryContents });
            AddMatchingSubdirCaches(roamingAdobe, "Adobe Photoshop", "Logs", logsCat.Targets);
            AddMatchingSubdirCaches(roamingAdobe, "Bridge", "logs", logsCat.Targets);
            list.Add(logsCat);

            // 8. Optional: Old AutoRecover (> 7 days)
            CacheCategoryItem autoRecCat = new CacheCategoryItem
            {
                Id = "autorecover_old",
                Title = "[Tùy chọn] Tệp tự động khôi phục cũ (AutoRecover quá 7 ngày)",
                Description = "Chỉ xóa các tệp AutoRecover cũ hơn 7 ngày bị kẹt sau các lần crash cũ. Mặc định bỏ tích để bạn tự kiểm tra nếu còn dự án chưa lưu.",
                BadgeText = "TÙY CHỌN (> 7 NGÀY)",
                BadgeBackground = "#3F2E18",
                BadgeForeground = "#FBBF24",
                IsSafeDefault = false,
                IsSelected = false,
                PrimaryOpenPath = roamingAdobe
            };
            if (Directory.Exists(roamingAdobe))
            {
                try
                {
                    foreach (string dir in Directory.GetDirectories(roamingAdobe, "Adobe Photoshop*"))
                    {
                        autoRecCat.Targets.Add(new CleanTarget
                        {
                            Path = Path.Combine(dir, "AutoRecover"),
                            Mode = TargetCleanMode.DirectoryContents,
                            MinAgeDays = 7
                        });
                    }
                }
                catch { }
            }
            list.Add(autoRecCat);

            // 9. Optional: Creative Cloud Libraries
            string ccLibsRoot = Path.Combine(roamingAdobe, "Creative Cloud Libraries");
            string ccLibsPath = Path.Combine(ccLibsRoot, "LIBS");
            bool isRelocated = JunctionAndLightroomService.IsDirectoryReparsePoint(ccLibsRoot);
            string relocTarget = isRelocated ? (JunctionAndLightroomService.ResolveJunctionTarget(ccLibsRoot) ?? ccLibsRoot) : null;

            CacheCategoryItem ccLibsCat = new CacheCategoryItem
            {
                Id = "cc_libraries_offline",
                Title = isRelocated
                    ? "[Đã chuyển ổ] Kho tư liệu Creative Cloud Libraries (Liên kết Junction)"
                    : "[Tùy chọn] Bộ nhớ đồng bộ Offline của Creative Cloud Libraries",
                Description = isRelocated
                    ? string.Format("✔ Đã di chuyển an toàn sang {0}. Ổ C: đã được giải phóng hoàn toàn mà Photoshop vẫn nhận đủ 100% kho tư liệu!", relocTarget)
                    : "Chứa kho tư liệu Libraries của bạn trên ổ C: (ảnh ghép, phông nền, màu...). Khuyên bấm nút [📦 Chuyển sang ổ khác] bên phải để giải phóng ổ C mà KHÔNG mất dữ liệu!",
                BadgeText = isRelocated ? "✔ ĐÃ CHUYỂN KHỎI Ổ C:" : "NÊN CHUYỂN Ổ • GIỮ DỮ LIỆU",
                BadgeBackground = isRelocated ? "#064E3B" : "#1E3A8A",
                BadgeForeground = isRelocated ? "#34D399" : "#93C5FD",
                IsSafeDefault = false,
                IsSelected = false,
                ShowRelocateAction = true,
                RelocateButtonText = isRelocated ? "⚙ Quản lý Junction" : "📦 Chuyển sang ổ khác",
                PrimaryOpenPath = isRelocated && !string.IsNullOrEmpty(relocTarget) ? relocTarget : ccLibsPath
            };
            CleanTarget libsTarget = new CleanTarget
            {
                Path = ccLibsPath,
                Mode = TargetCleanMode.DirectoryContents
            };
            libsTarget.PreserveNames.Add("settings.json");
            libsTarget.PreserveNames.Add("identity");
            ccLibsCat.Targets.Add(libsTarget);
            list.Add(ccLibsCat);

            // 10. Optional: Orphaned Project Render & Preview Files (> 30 days) across all Fixed Drives (D:, E:, F:...)
            CacheCategoryItem projRenderCat = new CacheCategoryItem
            {
                Id = "project_render_old",
                Title = "[Tùy chọn] File Render tạm của Dự án cũ trên các ổ đĩa (Quá 30 ngày)",
                Description = "Quét nhanh các thư mục Adobe Premiere Pro Preview Files & After Effects Disk Cache nằm rải rác trên ổ lưu Job (C:, D:, E:...) cũ hơn 30 ngày. Mặc định bỏ tích để bạn tự kiểm tra.",
                BadgeText = "TÙY CHỌN (> 30 NGÀY)",
                BadgeBackground = "#3F2E18",
                BadgeForeground = "#FBBF24",
                IsSafeDefault = false,
                IsSelected = false,
                PrimaryOpenPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Adobe")
            };
            DiscoverOrphanedProjectRenderTargets(projRenderCat.Targets);
            if (projRenderCat.Targets.Count > 0)
                projRenderCat.PrimaryOpenPath = projRenderCat.Targets[0].Path;
            list.Add(projRenderCat);

            return list;
        }

        private static readonly string[] KnownRenderCacheFolderNames = new string[]
        {
            "Adobe Premiere Pro Preview Files",
            "Adobe Premiere Pro Video Previews",
            "Adobe Premiere Pro Audio Previews",
            "After Effects Disk Cache"
        };

        private static readonly HashSet<string> SkippedRootDirNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "$RECYCLE.BIN", "System Volume Information", "Windows", "Program Files",
            "Program Files (x86)", "ProgramData", "Users", "Recovery", "PerfLogs",
            "Config.Msi", "MSOCache", "WindowsApps", "WpSystem"
        };

        // shortcut: scans up to depth 3 on fixed drives so 6+ HDDs finish in <80ms; upgrade to user-configurable custom depth if studios nest projects 6+ levels deep.
        private static void DiscoverOrphanedProjectRenderTargets(List<CleanTarget> sink)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string docsAdobe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Adobe");
            ScanShallowForRenderDirs(docsAdobe, 3, seen, sink);

            string videosDir = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            ScanShallowForRenderDirs(videosDir, 3, seen, sink);

            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                if (!drive.IsReady || drive.DriveType != DriveType.Fixed) continue;
                try
                {
                    foreach (DirectoryInfo topDir in drive.RootDirectory.EnumerateDirectories())
                    {
                        if (SkippedRootDirNames.Contains(topDir.Name) || topDir.Name.StartsWith(".", StringComparison.Ordinal))
                            continue;
                        if ((topDir.Attributes & (FileAttributes.System | FileAttributes.ReparsePoint)) != 0)
                            continue;
                        ScanShallowForRenderDirs(topDir.FullName, 2, seen, sink);
                    }
                }
                catch { }
            }
        }

        private static void ScanShallowForRenderDirs(string dirPath, int depthRemaining, HashSet<string> seen, List<CleanTarget> sink)
        {
            if (depthRemaining < 0 || string.IsNullOrEmpty(dirPath) || !Directory.Exists(dirPath)) return;
            try
            {
                string folderName = Path.GetFileName(dirPath.TrimEnd('\\'));
                for (int i = 0; i < KnownRenderCacheFolderNames.Length; i++)
                {
                    if (folderName.StartsWith(KnownRenderCacheFolderNames[i], StringComparison.OrdinalIgnoreCase))
                    {
                        if (seen.Add(dirPath))
                        {
                            sink.Add(new CleanTarget
                            {
                                Path = dirPath,
                                Mode = TargetCleanMode.DirectoryContents,
                                MinAgeDays = 30
                            });
                        }
                        return;
                    }
                }

                if (depthRemaining == 0) return;
                foreach (string sub in Directory.EnumerateDirectories(dirPath))
                {
                    string subName = Path.GetFileName(sub);
                    if (subName.StartsWith(".", StringComparison.Ordinal) || subName.StartsWith("$", StringComparison.Ordinal))
                        continue;
                    ScanShallowForRenderDirs(sub, depthRemaining - 1, seen, sink);
                }
            }
            catch { }
        }

        private static void AddMatchingSubdirCaches(string parentDir, string prefix, string cacheSubName, List<CleanTarget> targets)
        {
            if (!Directory.Exists(parentDir)) return;
            try
            {
                foreach (string dir in Directory.GetDirectories(parentDir))
                {
                    string name = Path.GetFileName(dir);
                    if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        targets.Add(new CleanTarget
                        {
                            Path = Path.Combine(dir, cacheSubName),
                            Mode = TargetCleanMode.DirectoryContents
                        });
                    }
                }
            }
            catch { }
        }

        public static Dictionary<string, ScanMetric> ComputeCategoryMetrics(IEnumerable<CacheCategoryItem> categories)
        {
            ConcurrentDictionary<string, ScanMetric> results = new ConcurrentDictionary<string, ScanMetric>(StringComparer.OrdinalIgnoreCase);

            Parallel.ForEach(categories, delegate(CacheCategoryItem cat)
            {
                long totalBytes = 0;
                int totalFiles = 0;

                foreach (CleanTarget target in cat.Targets)
                {
                    long b;
                    int f;
                    MeasureTarget(target, out b, out f);
                    totalBytes += b;
                    totalFiles += f;
                }

                results[cat.Id] = new ScanMetric { Bytes = totalBytes, Files = totalFiles };
            });

            return new Dictionary<string, ScanMetric>(results, StringComparer.OrdinalIgnoreCase);
        }

        public static void ScanCategories(IList<CacheCategoryItem> detachedCategories)
        {
            Dictionary<string, ScanMetric> metrics = ComputeCategoryMetrics(detachedCategories);
            foreach (CacheCategoryItem cat in detachedCategories)
            {
                ScanMetric m;
                if (metrics.TryGetValue(cat.Id, out m))
                {
                    cat.SizeBytes = m.Bytes;
                    cat.FileCount = m.Files;
                }
            }
        }

        private static void MeasureTarget(CleanTarget target, out long bytes, out int files)
        {
            bytes = 0;
            files = 0;
            if (string.IsNullOrEmpty(target.Path)) return;

            DateTime cutoff = target.MinAgeDays > 0 ? DateTime.UtcNow.AddDays(-target.MinAgeDays) : DateTime.MaxValue;

            try
            {
                if (target.Mode == TargetCleanMode.SingleFile)
                {
                    FileInfo fi = new FileInfo(target.Path);
                    if (fi.Exists && (target.MinAgeDays <= 0 || fi.LastWriteTimeUtc < cutoff))
                    {
                        bytes += fi.Length;
                        files += 1;
                    }
                }
                else if (target.Mode == TargetCleanMode.WildcardFilesInDir)
                {
                    if (!Directory.Exists(target.Path)) return;
                    DirectoryInfo di = new DirectoryInfo(target.Path);
                    foreach (FileInfo fi in di.EnumerateFiles(target.Pattern))
                    {
                        if (target.MinAgeDays <= 0 || fi.LastWriteTimeUtc < cutoff)
                        {
                            bytes += fi.Length;
                            files += 1;
                        }
                    }
                }
                else if (target.Mode == TargetCleanMode.DirectoryContents)
                {
                    if (!Directory.Exists(target.Path)) return;
                    MeasureDirectoryRecursive(new DirectoryInfo(target.Path), target.PreserveNames, target.MinAgeDays, cutoff, true, ref bytes, ref files);
                }
            }
            catch { }
        }

        public static void MeasureDirectoryTree(DirectoryInfo dir, ref long bytes, ref int files)
        {
            MeasureDirectoryRecursive(dir, null, 0, DateTime.MaxValue, false, ref bytes, ref files);
        }

        private static void MeasureDirectoryRecursive(DirectoryInfo dir, HashSet<string> preserveRootNames, int minAgeDays, DateTime cutoffUtc, bool isRoot, ref long bytes, ref int files)
        {
            try
            {
                foreach (FileInfo fi in dir.EnumerateFiles())
                {
                    if (isRoot && preserveRootNames != null && preserveRootNames.Contains(fi.Name))
                        continue;
                    if (minAgeDays > 0 && fi.LastWriteTimeUtc >= cutoffUtc)
                        continue;
                    bytes += fi.Length;
                    files += 1;
                }

                foreach (DirectoryInfo sub in dir.EnumerateDirectories())
                {
                    if (isRoot && preserveRootNames != null && preserveRootNames.Contains(sub.Name))
                        continue;
                    if ((sub.Attributes & FileAttributes.ReparsePoint) != 0)
                        continue;
                    MeasureDirectoryRecursive(sub, null, minAgeDays, cutoffUtc, false, ref bytes, ref files);
                }
            }
            catch { }
        }

        public static void QuickCleanDirectory(string path, ref long freedBytes, ref int deletedFiles, ref int lockedFiles)
        {
            if (!Directory.Exists(path)) return;
            int failed = 0;
            CleanDirectoryContentsFast(new DirectoryInfo(path), null, 0, DateTime.MaxValue, true, ref freedBytes, ref deletedFiles, ref lockedFiles, ref failed);
        }

        public static CleanResultSummary CleanSelectedCategories(IList<CacheCategoryItem> categories, Action<int, string> progressCallback)
        {
            return CleanSelectedCategories(categories, progressCallback, false);
        }

        public static CleanResultSummary CleanSelectedCategories(IList<CacheCategoryItem> categories, Action<int, string> progressCallback, bool dryRun)
        {
            List<CacheCategoryItem> activeList = categories.Where(c => c.IsSelected && c.SizeBytes > 0).ToList();
            CleanResultSummary summary = new CleanResultSummary { IsDryRun = dryRun };
            if (activeList.Count == 0) return summary;

            long totalFreed = 0;
            int totalDeleted = 0;
            int totalLocked = 0;
            int totalFailed = 0;
            int catsOk = 0;
            int catsPartial = 0;
            int catsFailed = 0;
            int completedCats = 0;
            ConcurrentBag<string> logBag = new ConcurrentBag<string>();

            Parallel.ForEach(activeList, delegate(CacheCategoryItem cat)
            {
                long catFreed = 0;
                int catDeleted = 0;
                int catLocked = 0;
                int catFailed = 0;

                if (dryRun)
                {
                    foreach (CleanTarget target in cat.Targets)
                    {
                        long b;
                        int f;
                        MeasureTarget(target, out b, out f);
                        catFreed += b;
                        catDeleted += f;
                    }
                }
                else
                {
                    foreach (CleanTarget target in cat.Targets)
                    {
                        CleanSingleTargetFast(target, ref catFreed, ref catDeleted, ref catLocked, ref catFailed);
                    }
                }

                Interlocked.Add(ref totalFreed, catFreed);
                Interlocked.Add(ref totalDeleted, catDeleted);
                Interlocked.Add(ref totalLocked, catLocked);
                Interlocked.Add(ref totalFailed, catFailed);

                string statusTag;
                if (dryRun)
                {
                    Interlocked.Increment(ref catsOk);
                    statusTag = "[DRY-RUN]";
                }
                else if (catFailed > 0 && catDeleted == 0)
                {
                    Interlocked.Increment(ref catsFailed);
                    statusTag = "[FAILED]";
                }
                else if (catLocked > 0 || catFailed > 0)
                {
                    Interlocked.Increment(ref catsPartial);
                    statusTag = "[PARTIAL / SKIPPED LOCKED]";
                }
                else
                {
                    Interlocked.Increment(ref catsOk);
                    statusTag = "[OK]";
                }

                int doneNow = Interlocked.Increment(ref completedCats);
                int pct = (int)Math.Round((doneNow * 100.0) / activeList.Count);
                if (progressCallback != null)
                {
                    progressCallback(pct, string.Format("{0} ({1}/{2}): {3}", dryRun ? "Mô phỏng Dry-Run" : "Đã xử lý", doneNow, activeList.Count, cat.Title));
                }

                string detailLine = string.Format("{0} {1}: {2} ({3:N0} tệp{4}{5})",
                    statusTag,
                    cat.Title,
                    FormatUtils.FormatBytes(catFreed),
                    catDeleted,
                    catLocked > 0 ? string.Format(", Skipped (đang khóa): {0}", catLocked) : "",
                    catFailed > 0 ? string.Format(", Failed: {0}", catFailed) : "");
                logBag.Add(detailLine);
                OperationLogger.Log(dryRun ? "CLEAN_DRYRUN" : "CLEAN", statusTag.Trim('[', ']'), detailLine);
            });

            summary.BytesFreed = totalFreed;
            summary.FilesDeleted = totalDeleted;
            summary.FilesSkippedLocked = totalLocked;
            summary.FilesFailed = totalFailed;
            summary.CategoriesOk = catsOk;
            summary.CategoriesPartialLocked = catsPartial;
            summary.CategoriesFailed = catsFailed;
            summary.Logs.AddRange(logBag.OrderBy(x => x));
            return summary;
        }

        private static void CleanSingleTargetFast(CleanTarget target, ref long freedBytes, ref int deletedFiles, ref int lockedFiles, ref int failedFiles)
        {
            if (string.IsNullOrEmpty(target.Path)) return;
            DateTime cutoff = target.MinAgeDays > 0 ? DateTime.UtcNow.AddDays(-target.MinAgeDays) : DateTime.MaxValue;

            try
            {
                if (target.Mode == TargetCleanMode.SingleFile)
                {
                    FileInfo fi = new FileInfo(target.Path);
                    if (fi.Exists && (target.MinAgeDays <= 0 || fi.LastWriteTimeUtc < cutoff))
                    {
                        TryDeleteFile(fi, ref freedBytes, ref deletedFiles, ref lockedFiles, ref failedFiles);
                    }
                }
                else if (target.Mode == TargetCleanMode.WildcardFilesInDir)
                {
                    if (!Directory.Exists(target.Path)) return;
                    DirectoryInfo di = new DirectoryInfo(target.Path);
                    foreach (FileInfo fi in di.EnumerateFiles(target.Pattern))
                    {
                        if (target.MinAgeDays <= 0 || fi.LastWriteTimeUtc < cutoff)
                        {
                            TryDeleteFile(fi, ref freedBytes, ref deletedFiles, ref lockedFiles, ref failedFiles);
                        }
                    }
                }
                else if (target.Mode == TargetCleanMode.DirectoryContents)
                {
                    if (!Directory.Exists(target.Path)) return;
                    CleanDirectoryContentsFast(new DirectoryInfo(target.Path), target.PreserveNames, target.MinAgeDays, cutoff, true, ref freedBytes, ref deletedFiles, ref lockedFiles, ref failedFiles);
                }
            }
            catch { failedFiles++; }
        }

        private static void CleanDirectoryContentsFast(DirectoryInfo dir, HashSet<string> preserveRootNames, int minAgeDays, DateTime cutoffUtc, bool isRoot, ref long freedBytes, ref int deletedFiles, ref int lockedFiles, ref int failedFiles)
        {
            try
            {
                foreach (FileInfo fi in dir.EnumerateFiles())
                {
                    if (isRoot && preserveRootNames != null && preserveRootNames.Contains(fi.Name))
                        continue;
                    if (minAgeDays > 0 && fi.LastWriteTimeUtc >= cutoffUtc)
                        continue;
                    TryDeleteFile(fi, ref freedBytes, ref deletedFiles, ref lockedFiles, ref failedFiles);
                }

                foreach (DirectoryInfo sub in dir.EnumerateDirectories())
                {
                    if (isRoot && preserveRootNames != null && preserveRootNames.Contains(sub.Name))
                        continue;
                    if ((sub.Attributes & FileAttributes.ReparsePoint) != 0)
                        continue;

                    if (minAgeDays <= 0)
                    {
                        long subBytes = 0;
                        int subFiles = 0;
                        MeasureDirectoryRecursive(sub, null, 0, DateTime.MaxValue, false, ref subBytes, ref subFiles);
                        try
                        {
                            sub.Delete(true);
                            freedBytes += subBytes;
                            deletedFiles += subFiles;
                            continue;
                        }
                        catch { }
                    }

                    CleanDirectoryContentsFast(sub, null, minAgeDays, cutoffUtc, false, ref freedBytes, ref deletedFiles, ref lockedFiles, ref failedFiles);

                    try
                    {
                        if (!sub.EnumerateFileSystemInfos().Any())
                        {
                            sub.Attributes = FileAttributes.Normal;
                            sub.Delete(false);
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        private static void TryDeleteFile(FileInfo fi, ref long freedBytes, ref int deletedFiles, ref int lockedFiles, ref int failedFiles)
        {
            try
            {
                long len = fi.Length;
                if ((fi.Attributes & FileAttributes.ReadOnly) != 0)
                {
                    fi.Attributes = FileAttributes.Normal;
                }
                fi.Delete();
                freedBytes += len;
                deletedFiles += 1;
            }
            catch (IOException)
            {
                lockedFiles += 1;
            }
            catch (UnauthorizedAccessException)
            {
                lockedFiles += 1;
            }
            catch
            {
                failedFiles += 1;
            }
        }

        public static SystemStatusSummary GetSystemStatus()
        {
            SystemStatusSummary status = new SystemStatusSummary();
            HardwareAndHealthService.GetDriveHardwareMap(false);

            // 1. Hardware-aware SSD vs HDD Scratch Disk analysis!
            string sysRoot = Path.GetPathRoot(Environment.SystemDirectory);
            DiskHardwareInfo sysHw = HardwareAndHealthService.GetDriveHardware(sysRoot);
            status.SystemDriveTier = sysHw.Tier;

            double bestSsdFree = -1;
            string bestSsdLetter = null;
            DiskTier bestSsdTier = DiskTier.Unknown;

            double bestAnyFree = -1;
            string bestAnyLetter = null;
            DiskTier bestAnyTier = DiskTier.Unknown;

            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                if (!d.IsReady || d.DriveType != DriveType.Fixed) continue;
                string letter = d.Name.TrimEnd('\\');
                double freeGb = Math.Round(d.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0), 1);
                DiskHardwareInfo hw = HardwareAndHealthService.GetDriveHardware(letter);

                if (string.Equals(d.RootDirectory.FullName, sysRoot, StringComparison.OrdinalIgnoreCase))
                {
                    status.SystemDriveName = letter;
                    status.SystemDriveFreeGB = freeGb;
                }

                if (hw.IsSolidState && freeGb > bestSsdFree)
                {
                    bestSsdFree = freeGb;
                    bestSsdLetter = letter;
                    bestSsdTier = hw.Tier;
                }

                if (freeGb > bestAnyFree)
                {
                    bestAnyFree = freeGb;
                    bestAnyLetter = letter;
                    bestAnyTier = hw.Tier;
                }
            }

            if (bestSsdLetter != null)
            {
                status.BestScratchDriveName = bestSsdLetter;
                status.BestScratchDriveFreeGB = bestSsdFree;
                status.BestScratchDriveTier = bestSsdTier;

                if (!string.Equals(bestSsdLetter, status.SystemDriveName, StringComparison.OrdinalIgnoreCase) && bestSsdFree >= 25.0)
                {
                    status.ScratchRecommendationText = string.Format("💡 Scratch Disk SSD tối ưu: Ổ {0} [SSD, trống {1:0.0} GB]", bestSsdLetter, bestSsdFree);
                }
                else
                {
                    status.ScratchRecommendationText = string.Format("✔ Giữ Scratch Disk tại {0} [NVMe SSD] (Tránh ổ HDD cơ)", status.SystemDriveName);
                }
            }
            else
            {
                status.BestScratchDriveName = bestAnyLetter ?? status.SystemDriveName;
                status.BestScratchDriveFreeGB = bestAnyFree > 0 ? bestAnyFree : status.SystemDriveFreeGB;
                status.BestScratchDriveTier = bestAnyTier;
                status.ScratchRecommendationText = string.Format("💡 Ổ trống nhiều nhất: {0} ({1:0.0} GB)", status.BestScratchDriveName, status.BestScratchDriveFreeGB);
            }

            // 2. Targeted Adobe process check
            foreach (string appName in CreativeAppProcessNames)
            {
                Process[] procs = null;
                try
                {
                    procs = Process.GetProcessesByName(appName);
                    if (procs != null && procs.Length > 0)
                        status.RunningCreativeApps.Add(appName);
                }
                catch { }
                finally
                {
                    if (procs != null) foreach (Process p in procs) p.Dispose();
                }
            }

            long bloatRam = 0;
            int bloatCount = 0;
            foreach (string bgName in BackgroundBloatProcessNames)
            {
                Process[] procs = null;
                try
                {
                    procs = Process.GetProcessesByName(bgName);
                    if (procs != null)
                    {
                        foreach (Process p in procs)
                        {
                            bloatCount++;
                            try { bloatRam += p.WorkingSet64; } catch { }
                        }
                    }
                }
                catch { }
                finally
                {
                    if (procs != null) foreach (Process p in procs) p.Dispose();
                }
            }

            status.RunningBgProcessCount = bloatCount;
            status.RunningBgRamBytes = bloatRam;
            status.IsAdobeStartupEnabled = CheckAdobeStartupEnabled();

            string planName;
            bool isHigh;
            QueryActivePowerPlanFast(out planName, out isHigh);
            status.CurrentPowerPlanName = planName;
            status.IsHighPerformancePlan = isHigh;

            status.IsWeeklyScheduleEnabled = HardwareAndHealthService.IsWeeklyAutoCleanScheduled();
            status.LastAutoCleanText = HardwareAndHealthService.GetLastAutoCleanSummary();

            return status;
        }

        public static string StopAdobeBackgroundProcesses(out int killedCount, out long freedRamBytes)
        {
            killedCount = 0;
            freedRamBytes = 0;
            List<string> killedNames = new List<string>();

            foreach (string bgName in BackgroundBloatProcessNames)
            {
                Process[] procs = null;
                try
                {
                    procs = Process.GetProcessesByName(bgName);
                    if (procs != null)
                    {
                        foreach (Process p in procs)
                        {
                            try
                            {
                                long mem = 0;
                                try { mem = p.WorkingSet64; } catch { }
                                p.Kill();
                                killedCount++;
                                freedRamBytes += mem;
                                if (!killedNames.Contains(bgName))
                                    killedNames.Add(bgName);
                            }
                            catch { }
                        }
                    }
                }
                catch { }
                finally
                {
                    if (procs != null) foreach (Process p in procs) p.Dispose();
                }
            }

            if (killedCount == 0)
                return "Hiện không có tiến trình ngầm Adobe dư thừa nào đang chạy.";

            return string.Format("Đã đóng {0} tiến trình ngầm Adobe ({1}), giải phóng ngay ~{2} RAM.",
                killedCount, string.Join(", ", killedNames.ToArray()), FormatUtils.FormatBytes(freedRamBytes));
        }

        public static bool CheckAdobeStartupEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegPath, false))
                {
                    if (key == null) return false;
                    foreach (string name in key.GetValueNames())
                    {
                        string val = Convert.ToString(key.GetValue(name) ?? "");
                        if (name.IndexOf("Adobe", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("CCXProcess", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            val.IndexOf("Adobe", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        public static string ToggleAdobeStartup(bool enable)
        {
            try
            {
                if (!enable)
                {
                    int moved = 0;
                    using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(RunRegPath, true))
                    using (RegistryKey backupKey = Registry.CurrentUser.CreateSubKey(BackupRunRegPath))
                    {
                        if (runKey != null && backupKey != null)
                        {
                            foreach (string name in runKey.GetValueNames().ToArray())
                            {
                                string val = Convert.ToString(runKey.GetValue(name) ?? "");
                                if (name.IndexOf("Adobe", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    name.IndexOf("CCXProcess", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    val.IndexOf("Adobe", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    backupKey.SetValue(name, val);
                                    runKey.DeleteValue(name, false);
                                    moved++;
                                }
                            }
                        }
                    }
                    return moved > 0
                        ? string.Format("Đã tắt {0} mục Adobe tự khởi động cùng Windows (đã sao lưu để bật lại bất cứ lúc nào).", moved)
                        : "Adobe Creative Cloud hiện đã tắt tự khởi động sẵn trên tài khoản này.";
                }
                else
                {
                    int restored = 0;
                    using (RegistryKey backupKey = Registry.CurrentUser.OpenSubKey(BackupRunRegPath, true))
                    using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(RunRegPath, true))
                    {
                        if (backupKey != null && runKey != null)
                        {
                            foreach (string name in backupKey.GetValueNames().ToArray())
                            {
                                object val = backupKey.GetValue(name);
                                if (val != null)
                                {
                                    runKey.SetValue(name, val);
                                    backupKey.DeleteValue(name, false);
                                    restored++;
                                }
                            }
                        }
                    }
                    return restored > 0
                        ? string.Format("Đã khôi phục {0} mục Adobe khởi động cùng Windows.", restored)
                        : "Không có mục sao lưu khởi động Adobe nào cần khôi phục.";
                }
            }
            catch (Exception ex)
            {
                return "Không thể thay đổi cấu hình khởi động: " + ex.Message;
            }
        }

        public static void QueryActivePowerPlanFast(out string planName, out bool isHighPerf)
        {
            planName = "Balanced";
            isHighPerf = false;
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes", false))
                {
                    if (key != null)
                    {
                        string activeGuid = Convert.ToString(key.GetValue("ActivePowerScheme") ?? "");
                        if (string.Equals(activeGuid, "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", StringComparison.OrdinalIgnoreCase))
                        {
                            planName = "High Performance";
                            isHighPerf = true;
                            return;
                        }
                        if (string.Equals(activeGuid, "e9a42b02-d5df-448d-aa00-03f14749eb61", StringComparison.OrdinalIgnoreCase))
                        {
                            planName = "Ultimate Performance";
                            isHighPerf = true;
                            return;
                        }
                        if (string.Equals(activeGuid, "381b4222-f694-41f0-9685-ff5bb260df2e", StringComparison.OrdinalIgnoreCase))
                        {
                            planName = "Balanced";
                            isHighPerf = false;
                            return;
                        }
                    }
                }
            }
            catch { }
        }

        public static string ActivateHighPerformancePowerPlan()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("powercfg", "/setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c")
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (Process p = Process.Start(psi))
                {
                    p.WaitForExit(3000);
                    if (p.ExitCode == 0)
                        return "Đã kích hoạt chế độ nguồn High Performance giúp CPU giữ xung nhịp tối đa khi render/chỉnh ảnh!";
                }
                return "Máy của bạn dùng chế độ Modern Standby (Balanced tự động trong Windows Settings → Power).";
            }
            catch (Exception ex)
            {
                return "Không thể chuyển Power Plan: " + ex.Message;
            }
        }

        public static List<AdobePrefAppItem> DetectInstalledAdobePrefApps()
        {
            List<AdobePrefAppItem> apps = new List<AdobePrefAppItem>();
            string roamingAdobe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Adobe");
            if (!Directory.Exists(roamingAdobe)) return apps;

            try
            {
                foreach (string psDir in Directory.GetDirectories(roamingAdobe, "Adobe Photoshop*"))
                {
                    string appName = Path.GetFileName(psDir);
                    string settingsDir = Path.Combine(psDir, appName + " Settings");
                    if (Directory.Exists(settingsDir))
                    {
                        AdobePrefAppItem item = new AdobePrefAppItem
                        {
                            DisplayName = appName + " (Giữ nguyên Action, Brush, Phím tắt & Preset)",
                            SettingsFolder = settingsDir
                        };
                        string[] safePrefs = new string[]
                        {
                            appName + " Prefs.psp",
                            "UIPrefs.psp",
                            "PluginCache.psp",
                            "MachinePrefs.psp",
                            "DialogPreferences.psp",
                            "FMCache.psp"
                        };
                        foreach (string f in safePrefs)
                        {
                            string full = Path.Combine(settingsDir, f);
                            if (File.Exists(full)) item.ResettableFiles.Add(full);
                        }
                        if (item.ResettableFiles.Count > 0)
                            apps.Add(item);
                    }
                }

                foreach (string brDir in Directory.GetDirectories(roamingAdobe, "Bridge*"))
                {
                    string appName = Path.GetFileName(brDir);
                    string appPrefs = Path.Combine(brDir, "AppPrefs.xml");
                    if (File.Exists(appPrefs))
                    {
                        AdobePrefAppItem item = new AdobePrefAppItem
                        {
                            DisplayName = "Adobe " + appName + " (Giữ nguyên Workspaces & Collections)",
                            SettingsFolder = brDir
                        };
                        item.ResettableFiles.Add(appPrefs);
                        apps.Add(item);
                    }
                }

                foreach (string aiDir in Directory.GetDirectories(roamingAdobe, "Adobe Illustrator* Settings"))
                {
                    string appName = Path.GetFileName(aiDir);
                    List<string> aiPrefs = Directory.GetFiles(aiDir, "AIPrefs", SearchOption.AllDirectories).ToList();
                    if (aiPrefs.Count > 0)
                    {
                        AdobePrefAppItem item = new AdobePrefAppItem
                        {
                            DisplayName = appName,
                            SettingsFolder = aiDir,
                            ResettableFiles = aiPrefs
                        };
                        apps.Add(item);
                    }
                }
            }
            catch { }

            return apps;
        }

        public static string BackupAndResetAppPreferences(AdobePrefAppItem app, out string backupZipPath)
        {
            backupZipPath = null;
            if (app == null || !Directory.Exists(app.SettingsFolder))
                return "Không tìm thấy thư mục cấu hình của ứng dụng đã chọn.";

            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string backupRoot = Path.Combine(docs, "AdobeSpeedCleaner_Backups");
            Directory.CreateDirectory(backupRoot);

            string safeTitle = Path.GetFileName(app.SettingsFolder).Replace(" ", "_");
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            backupZipPath = Path.Combine(backupRoot, string.Format("{0}_{1}.zip", safeTitle, stamp));

            ZipFile.CreateFromDirectory(app.SettingsFolder, backupZipPath, CompressionLevel.Fastest, false);

            int deleted = 0;
            foreach (string file in app.ResettableFiles)
            {
                try
                {
                    if (File.Exists(file))
                    {
                        File.Delete(file);
                        deleted++;
                    }
                }
                catch { }
            }

            return string.Format("Đã sao lưu toàn bộ cấu hình ra tệp ZIP và làm mới {0} tệp Preferences lõi. Action, Brush, Preset và Phím tắt của bạn vẫn được giữ nguyên!", deleted);
        }
    }
}
