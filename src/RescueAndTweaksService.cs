using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;

namespace AdobeSpeedCleaner
{
    public class AutoRecoverFileItem
    {
        public string AppLabel { get; set; }
        public string FileName { get; set; }
        public string FullPath { get; set; }
        public long SizeBytes { get; set; }
        public DateTime LastModified { get; set; }

        public string SizeText
        {
            get { return FormatUtils.FormatBytes(SizeBytes); }
        }

        public string SubInfo
        {
            get { return string.Format("{0}  •  Lưu lúc: {1:dd/MM/yyyy HH:mm:ss}  •  {2}", AppLabel, LastModified, FullPath); }
        }
    }

    public class LiveAdobeProcessItem
    {
        public int Pid { get; set; }
        public string ProcessName { get; set; }
        public string WindowTitle { get; set; }
        public long RamBytes { get; set; }
        public bool IsResponding { get; set; }

        public string RamText
        {
            get { return FormatUtils.FormatBytes(RamBytes); }
        }

        public string StatusBadge
        {
            get { return IsResponding ? "✔ HOẠT ĐỘNG TỐT" : "🚨 TREO (NOT RESPONDING)"; }
        }

        public string BadgeBg
        {
            get { return IsResponding ? "#064E3B" : "#7F1D1D"; }
        }

        public string BadgeFg
        {
            get { return IsResponding ? "#34D399" : "#FCA5A5"; }
        }

        public string SubTitle
        {
            get
            {
                return string.Format("PID: {0}{1}",
                    Pid,
                    string.IsNullOrWhiteSpace(WindowTitle) ? "" : ("  •  Cửa sổ: " + WindowTitle));
            }
        }
    }

    public class GitHubUpdateInfo
    {
        public bool HasNewerVersion { get; set; }
        public string LatestTag { get; set; }
        public string LatestVersionClean { get; set; }
        public string DownloadUrl { get; set; }
        public string ChecksumsAssetUrl { get; set; }
        public string ExpectedSha256 { get; set; }
        public string ReleaseHtmlUrl { get; set; }
    }

    public static class RescueAndTweaksService
    {
        public const string CurrentAppVersion = "2.8.0";
        private const string GitHubLatestReleaseApi = "https://api.github.com/repos/hoangdiep99/adobe-speed-cleaner/releases/latest";

        private static readonly string[] MonitoredAdobeApps = new string[]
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

        // =========================================================================
        // 0. FIX PHOTOSHOP REMOVE TOOL, NEURAL FILTERS & CLOUDAI (2024-2026 / BETA)
        // =========================================================================

        public static List<string> DetectInstalledPhotoshopExes()
        {
            List<string> exes = new List<string>();
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string adobeDir = Path.Combine(pf, "Adobe");
            if (Directory.Exists(adobeDir))
            {
                try
                {
                    foreach (string dir in Directory.GetDirectories(adobeDir, "Adobe Photoshop*").OrderByDescending(x => x))
                    {
                        string exe = Path.Combine(dir, "Photoshop.exe");
                        if (File.Exists(exe)) exes.Add(exe);
                    }
                }
                catch { }
            }
            return exes;
        }

        public static string FixPhotoshopRemoveToolAndAiCache(bool preserveExternalPluginLogins, bool relaunchPhotoshop, out long freedBytes)
        {
            freedBytes = 0;
            int deletedFiles = 0;
            int lockedFiles = 0;
            List<string> steps = new List<string>();

            // 1. Force close Photoshop.exe cleanly if running
            Process[] psProcs = null;
            int killedPs = 0;
            try
            {
                psProcs = Process.GetProcessesByName("Photoshop");
                if (psProcs != null && psProcs.Length > 0)
                {
                    foreach (Process p in psProcs)
                    {
                        try
                        {
                            p.Kill();
                            p.WaitForExit(3000);
                            killedPs++;
                        }
                        catch { }
                    }
                    System.Threading.Thread.Sleep(600);
                }
            }
            catch { }
            finally
            {
                if (psProcs != null) foreach (Process p in psProcs) p.Dispose();
            }
            if (killedPs > 0)
                steps.Add(string.Format("• Đã đóng {0} tiến trình Photoshop.exe để mở khóa tệp AI.", killedPs));

            string roamingAdobe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Adobe");

            // 2. Clean UXP\PluginsStorage\PHSP & PHSPBETA
            string[] uxpHosts = new string[] { "PHSP", "PHSPBETA" };
            int cleanedUxpDirs = 0;
            foreach (string host in uxpHosts)
            {
                string hostPath = Path.Combine(roamingAdobe, "UXP", "PluginsStorage", host);
                if (!Directory.Exists(hostPath)) continue;

                if (!preserveExternalPluginLogins)
                {
                    CleanerEngine.MeasureDirectoryTree(new DirectoryInfo(hostPath), ref freedBytes, ref deletedFiles);
                    try
                    {
                        JunctionAndLightroomService.ForceDeleteDirectory(hostPath);
                        cleanedUxpDirs++;
                    }
                    catch { }
                }
                else
                {
                    // Smart mode: delete Internal (Remove Tool / Neural Filters / NFP), WebView, Shared, Settings
                    // while preserving External (keeps user's 3rd-party plugin logins & API keys intact!)
                    foreach (DirectoryInfo verDir in new DirectoryInfo(hostPath).GetDirectories())
                    {
                        foreach (DirectoryInfo sub in verDir.GetDirectories())
                        {
                            if (string.Equals(sub.Name, "External", StringComparison.OrdinalIgnoreCase))
                                continue;
                            CleanerEngine.MeasureDirectoryTree(sub, ref freedBytes, ref deletedFiles);
                            try
                            {
                                JunctionAndLightroomService.ForceDeleteDirectory(sub.FullName);
                                cleanedUxpDirs++;
                            }
                            catch { }
                        }
                    }
                }
            }
            steps.Add(preserveExternalPluginLogins
                ? string.Format("• Đã làm mới {0} nhánh UXP AI Cache (PHSP / PHSPBETA) — Giữ nguyên đăng nhập Plugin ngoài (External)!", cleanedUxpDirs)
                : "• Đã xóa trắng toàn bộ UXP PluginsStorage\\PHSP & PHSPBETA (chế độ giống file .bat gốc).");

            // 3. Clean CloudAI Cache across all installed Photoshop versions (2024, 2025, 2026, Beta)
            int cloudAiCleaned = 0;
            if (Directory.Exists(roamingAdobe))
            {
                foreach (string psDir in Directory.GetDirectories(roamingAdobe, "Adobe Photoshop*"))
                {
                    string psName = Path.GetFileName(psDir);
                    string cloudAiPath = Path.Combine(psDir, psName + " Settings", "CloudAI");
                    if (Directory.Exists(cloudAiPath))
                    {
                        CleanerEngine.MeasureDirectoryTree(new DirectoryInfo(cloudAiPath), ref freedBytes, ref deletedFiles);
                        try
                        {
                            JunctionAndLightroomService.ForceDeleteDirectory(cloudAiPath);
                            cloudAiCleaned++;
                        }
                        catch { }
                    }
                }
            }
            steps.Add(cloudAiCleaned > 0
                ? string.Format("• Đã xóa sạch {0} thư mục CloudAI Cache bị kẹt.", cloudAiCleaned)
                : "• Đã kiểm tra CloudAI Cache (hiện sạch).");

            // 4. Fast clean %TEMP%\*.tmp & Photoshop Temp* to unblock Scratch Disk
            string tempDir = Path.GetTempPath().TrimEnd('\\');
            try
            {
                DirectoryInfo tdi = new DirectoryInfo(tempDir);
                foreach (FileInfo fi in tdi.EnumerateFiles("*.tmp"))
                {
                    try
                    {
                        long len = fi.Length;
                        fi.Attributes = FileAttributes.Normal;
                        fi.Delete();
                        freedBytes += len;
                        deletedFiles++;
                    }
                    catch { lockedFiles++; }
                }
                foreach (FileInfo fi in tdi.EnumerateFiles("Photoshop Temp*"))
                {
                    try
                    {
                        long len = fi.Length;
                        fi.Attributes = FileAttributes.Normal;
                        fi.Delete();
                        freedBytes += len;
                        deletedFiles++;
                    }
                    catch { lockedFiles++; }
                }
            }
            catch { }
            steps.Add(string.Format("• Đã dọn sạch {0} tệp tạm (%TEMP%\\*.tmp & Scratch Disk).", FormatUtils.FormatBytes(freedBytes)));

            // 5. Optional automatic relaunch of latest Photoshop (e.g. Photoshop 2026)
            if (relaunchPhotoshop)
            {
                List<string> exes = DetectInstalledPhotoshopExes();
                if (exes.Count > 0)
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo(exes[0]) { UseShellExecute = true });
                        steps.Add("• Đã tự động khởi động lại: " + Path.GetFileName(Path.GetDirectoryName(exes[0])));
                    }
                    catch { }
                }
            }

            return "🪄 ĐÃ SỬA LỖI REMOVE TOOL & AI PHOTOSHOP THÀNH CÔNG!\n\n" + string.Join("\n", steps.ToArray());
        }

        // =========================================================================
        // 1. AUTORECOVER CRASH RESCUE FINDER (PS, AI, PREMIERE, AE)
        // =========================================================================

        public static List<AutoRecoverFileItem> FindCrashAutoRecoverFiles()
        {
            List<AutoRecoverFileItem> items = new List<AutoRecoverFileItem>();
            string roamingAdobe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Adobe");
            string docsAdobe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Adobe");

            if (Directory.Exists(roamingAdobe))
            {
                // Photoshop AutoRecover
                try
                {
                    foreach (string psDir in Directory.GetDirectories(roamingAdobe, "Adobe Photoshop*"))
                    {
                        string appName = Path.GetFileName(psDir);
                        CollectRecoveryFiles(Path.Combine(psDir, "AutoRecover"), appName, items);
                    }
                }
                catch { }

                // Illustrator DataRecovery
                try
                {
                    foreach (string aiDir in Directory.GetDirectories(roamingAdobe, "Adobe Illustrator*"))
                    {
                        string appName = Path.GetFileName(aiDir);
                        foreach (string sub in Directory.GetDirectories(aiDir, "*Recovery*", SearchOption.AllDirectories))
                        {
                            CollectRecoveryFiles(sub, appName, items);
                        }
                    }
                }
                catch { }
            }

            if (Directory.Exists(docsAdobe))
            {
                // Premiere Pro & After Effects Auto-Save
                try
                {
                    foreach (string prDir in Directory.GetDirectories(docsAdobe, "Premiere Pro*"))
                    {
                        foreach (string autoDir in Directory.GetDirectories(prDir, "*Auto-Save*", SearchOption.AllDirectories))
                            CollectRecoveryFiles(autoDir, "Premiere Pro Auto-Save", items);
                    }
                    foreach (string aeDir in Directory.GetDirectories(docsAdobe, "After Effects*"))
                    {
                        foreach (string autoDir in Directory.GetDirectories(aeDir, "*Auto-Save*", SearchOption.AllDirectories))
                            CollectRecoveryFiles(autoDir, "After Effects Auto-Save", items);
                    }
                }
                catch { }
            }

            return items
                .OrderByDescending(x => x.LastModified)
                .Take(40)
                .ToList();
        }

        private static void CollectRecoveryFiles(string dir, string appLabel, List<AutoRecoverFileItem> sink)
        {
            if (!Directory.Exists(dir)) return;
            try
            {
                foreach (FileInfo fi in new DirectoryInfo(dir).GetFiles())
                {
                    if (fi.Length <= 0) continue;
                    sink.Add(new AutoRecoverFileItem
                    {
                        AppLabel = appLabel,
                        FileName = fi.Name,
                        FullPath = fi.FullName,
                        SizeBytes = fi.Length,
                        LastModified = fi.LastWriteTime
                    });
                }
            }
            catch { }
        }

        public static string CopyRecoveredFileToDesktop(AutoRecoverFileItem item)
        {
            if (item == null || !File.Exists(item.FullPath))
                throw new FileNotFoundException("Tệp cứu hộ này không còn tồn tại.");

            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string rescueDir = Path.Combine(desktop, "Adobe_CuuHo_FileCrash");
            Directory.CreateDirectory(rescueDir);

            string dstPath = Path.Combine(rescueDir, item.FileName);
            if (File.Exists(dstPath))
            {
                string nameOnly = Path.GetFileNameWithoutExtension(item.FileName);
                string ext = Path.GetExtension(item.FileName);
                dstPath = Path.Combine(rescueDir, string.Format("{0}_{1:HHmmss}{2}", nameOnly, DateTime.Now, ext));
            }

            File.Copy(item.FullPath, dstPath, true);
            return "💾 Đã chép an toàn tệp cứu hộ ra màn hình Desktop tại:\n👉 " + dstPath;
        }

        // =========================================================================
        // 2. LIVE ADOBE PROCESS MONITOR & TARGETED "NOT RESPONDING" KILLER
        // =========================================================================

        public static List<LiveAdobeProcessItem> GetLiveRunningAdobeApps()
        {
            List<LiveAdobeProcessItem> list = new List<LiveAdobeProcessItem>();
            foreach (string name in MonitoredAdobeApps)
            {
                Process[] procs = null;
                try
                {
                    procs = Process.GetProcessesByName(name);
                    if (procs != null)
                    {
                        foreach (Process p in procs)
                        {
                            try
                            {
                                list.Add(new LiveAdobeProcessItem
                                {
                                    Pid = p.Id,
                                    ProcessName = p.ProcessName,
                                    WindowTitle = p.MainWindowTitle ?? "",
                                    RamBytes = p.WorkingSet64,
                                    IsResponding = p.Responding
                                });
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

            return list
                .OrderBy(x => x.IsResponding ? 1 : 0) // Put frozen apps at the very top!
                .ThenByDescending(x => x.RamBytes)
                .ToList();
        }

        public static string ForceKillSingleProcess(int pid, string procName)
        {
            using (Process p = Process.GetProcessById(pid))
            {
                p.Kill();
                p.WaitForExit(3000);
            }
            return string.Format("🛑 Đã buộc đóng riêng tiến trình [{0} — PID {1}] thành công! Các ứng dụng Adobe khác vẫn được giữ nguyên.", procName, pid);
        }

        // =========================================================================
        // 3. STUDIO QUICK TWEAKS: WACOM WINDOWS INK FIX & AGS/TELEMETRY LOCKER
        // =========================================================================

        public static bool IsWacomWindowsInkFixApplied()
        {
            string roamingAdobe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Adobe");
            if (!Directory.Exists(roamingAdobe)) return false;

            int psCount = 0;
            int fixedCount = 0;
            foreach (string psDir in Directory.GetDirectories(roamingAdobe, "Adobe Photoshop*"))
            {
                string appName = Path.GetFileName(psDir);
                string setDir = Path.Combine(psDir, appName + " Settings");
                if (!Directory.Exists(setDir)) continue;
                psCount++;
                string cfg = Path.Combine(setDir, "PSUserConfig.txt");
                if (File.Exists(cfg))
                {
                    string txt = File.ReadAllText(cfg);
                    if (txt.IndexOf("UseSystemStylus 0", StringComparison.OrdinalIgnoreCase) >= 0)
                        fixedCount++;
                }
            }
            return psCount > 0 && fixedCount == psCount;
        }

        public static string SetWacomWindowsInkFix(bool enableFix)
        {
            string roamingAdobe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Adobe");
            if (!Directory.Exists(roamingAdobe))
                return "Chưa phát hiện thư mục cấu hình Photoshop trên máy.";

            List<string> targetConfigs = new List<string>();
            foreach (string psDir in Directory.GetDirectories(roamingAdobe, "Adobe Photoshop*"))
            {
                string appName = Path.GetFileName(psDir);
                string setDir = Path.Combine(psDir, appName + " Settings");
                if (!Directory.Exists(setDir)) continue;
                targetConfigs.Add(Path.Combine(setDir, "PSUserConfig.txt"));
            }

            if (targetConfigs.Count == 0)
                return "Chưa phát hiện thư mục Settings của Photoshop trên máy.";

            // Snapshot every PSUserConfig.txt before writing so custom flags (e.g. Overscroll, LegacyCompositing) are never lost!
            ConfigSnapshotBuilder snap = new ConfigSnapshotBuilder("wacom_stylus_config", "Photoshop PSUserConfig.txt");
            foreach (string cfg in targetConfigs)
                snap.CaptureFile(cfg);
            string snapDir = snap.CommitManifest(enableFix ? "Enable UseSystemStylus 0" : "Disable UseSystemStylus 0");

            int touched = 0;
            foreach (string cfg in targetConfigs)
            {
                if (enableFix)
                {
                    string existing = File.Exists(cfg) ? File.ReadAllText(cfg, Encoding.UTF8) : "";
                    if (Regex.IsMatch(existing, @"^\s*UseSystemStylus\s+\d+", RegexOptions.Multiline | RegexOptions.IgnoreCase))
                    {
                        string updated = Regex.Replace(existing, @"^\s*UseSystemStylus\s+\d+.*$", "UseSystemStylus 0", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                        File.WriteAllText(cfg, updated, Encoding.UTF8);
                    }
                    else
                    {
                        string prefix = string.IsNullOrWhiteSpace(existing) ? "" : (existing.TrimEnd() + "\r\n");
                        File.WriteAllText(cfg, prefix + "# Use WinTab (Tắt vòng tròn trễ Windows Ink cho bảng vẽ Wacom/Huion)\r\nUseSystemStylus 0\r\n", Encoding.UTF8);
                    }
                    touched++;
                }
                else
                {
                    if (File.Exists(cfg))
                    {
                        string[] lines = File.ReadAllLines(cfg, Encoding.UTF8);
                        List<string> kept = lines
                            .Where(l => !Regex.IsMatch(l, @"^\s*UseSystemStylus\s+0\b", RegexOptions.IgnoreCase) &&
                                        l.IndexOf("Tắt vòng tròn trễ Windows Ink", StringComparison.OrdinalIgnoreCase) < 0)
                            .ToList();

                        if (kept.All(string.IsNullOrWhiteSpace))
                            File.Delete(cfg);
                        else
                            File.WriteAllLines(cfg, kept.ToArray(), Encoding.UTF8);
                        touched++;
                    }
                }
            }

            OperationLogger.Log("WACOM_CONFIG", "OK", string.Format("enable={0}, touched={1}, snapshot={2}", enableFix, touched, snapDir));
            return enableFix
                ? string.Format("🖊️ [User] Đã lưu Snapshot & bật cấu hình mượt bút Wacom/Huion (UseSystemStylus 0) cho {0} bản Photoshop (giữ nguyên các dòng cấu hình riêng khác trong PSUserConfig.txt)!", touched)
                : string.Format("↩ [User] Đã lưu Snapshot & gỡ riêng cờ UseSystemStylus 0 trên {0} bản Photoshop (quay về mặc định Windows Ink).", touched);
        }

        public static string GetAdobeBackgroundServicesStatusText(out bool anyRunning)
        {
            anyRunning = false;
            string[] svcNames = new string[] { "AGSService", "AGMService", "AdobeUpdateService", "AdobeARMservice" };
            List<string> runningList = new List<string>();
            int foundTotal = 0;

            foreach (string name in svcNames)
            {
                try
                {
                    using (ServiceController sc = new ServiceController(name))
                    {
                        ServiceControllerStatus st = sc.Status;
                        foundTotal++;
                        if (st == ServiceControllerStatus.Running)
                        {
                            anyRunning = true;
                            runningList.Add(name);
                        }
                    }
                }
                catch { }
            }

            if (foundTotal == 0)
                return "✔ Máy không có Windows Services quét ngầm nào của Adobe.";
            if (!anyRunning)
                return "✔ Toàn bộ Windows Services quét ngầm của Adobe (AGS, AGM, Update) hiện ĐANG DỪNG.";
            return "Đang chạy ngầm: " + string.Join(", ", runningList.ToArray()) + " — Lưu ý: Khóa vĩnh viễn có thể ảnh hưởng cập nhật Creative Cloud / kiểm tra bản quyền; khuyên dùng [⏸ Tạm dừng theo phiên].";
        }

        public static string StopAdobeServicesSessionOnlyAdmin()
        {
            string cmd = "/c net stop AGSService /y & net stop AGMService /y & net stop AdobeARMservice /y";
            RunElevatedCmd(cmd);
            OperationLogger.Log("SERVICE_CTRL", "OK", "Session-only stop for AGSService/AGMService/AdobeARMservice");
            return "⏸ [Admin] Đã TẠM DỪNG các dịch vụ AGSService / AGMService trong phiên làm việc hiện tại!\n\n• Không thay đổi StartupType gốc nên hoàn toàn KHÔNG ảnh hưởng cập nhật Creative Cloud hay kiểm tra bản quyền ở lần mở máy sau.";
        }

        public static string DisableAdobeTelemetryServicesAdmin()
        {
            string cmd = "/c sc stop AGSService & sc config AGSService start= disabled" +
                         " & sc stop AGMService & sc config AGMService start= disabled" +
                         " & sc stop AdobeUpdateService & sc config AdobeUpdateService start= demand" +
                         " & sc stop AdobeARMservice & sc config AdobeARMservice start= demand";

            RunElevatedCmd(cmd);
            OperationLogger.Log("SERVICE_CTRL", "OK", "Disabled AGSService/AGMService permanently, set Update services to Manual");
            return "🔒 [Admin] Đã dừng & khóa cố định AGSService / AGMService (chuyển AdobeUpdateService sang Manual)!\n\n💡 Nếu sau này cần cập nhật app qua Creative Cloud Desktop, bạn chỉ cần bấm nút [↩ Khôi phục Service] ngay bên cạnh.";
        }

        public static string RestoreAdobeServicesDefaultAdmin()
        {
            string cmd = "/c sc config AGSService start= demand" +
                         " & sc config AGMService start= demand" +
                         " & sc config AdobeUpdateService start= auto & net start AdobeUpdateService" +
                         " & sc config AdobeARMservice start= demand";

            RunElevatedCmd(cmd);
            OperationLogger.Log("SERVICE_CTRL", "OK", "Restored Adobe background services to default Manual/Auto");
            return "↩ [Admin] Đã khôi phục các dịch vụ nền Adobe & Creative Cloud Update về trạng thái hoạt động mặc định!";
        }

        private static void RunElevatedCmd(string arguments)
        {
            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", arguments)
            {
                Verb = "runas",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using (Process p = Process.Start(psi))
            {
                if (p != null) p.WaitForExit(10000);
            }
        }

        // =========================================================================
        // 4. 1-CLICK GITHUB AUTO-UPDATER (PURE C# RENAME + SHA-256 VERIFICATION)
        // =========================================================================

        public static void CleanupOldSelfUpdateFile()
        {
            try
            {
                string currentExe = Assembly.GetExecutingAssembly().Location;
                string oldExe = currentExe + ".old";
                if (File.Exists(oldExe))
                    File.Delete(oldExe);
            }
            catch { }
        }

        public static GitHubUpdateInfo CheckForGitHubUpdate()
        {
            GitHubUpdateInfo info = new GitHubUpdateInfo
            {
                HasNewerVersion = false,
                LatestTag = "v" + CurrentAppVersion,
                LatestVersionClean = CurrentAppVersion,
                ReleaseHtmlUrl = "https://github.com/hoangdiep99/adobe-speed-cleaner/releases/latest"
            };

            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(GitHubLatestReleaseApi);
            req.Method = "GET";
            req.UserAgent = "AdobeSpeedCleaner/" + CurrentAppVersion;
            req.Accept = "application/vnd.github+json";
            req.Timeout = 5000;
            req.ReadWriteTimeout = 5000;

            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                string json = sr.ReadToEnd();
                Match mTag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
                if (mTag.Success)
                {
                    info.LatestTag = mTag.Groups[1].Value.Trim();
                    info.LatestVersionClean = info.LatestTag.TrimStart('v', 'V');
                }

                Match mUrl = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]*AdobeSpeedCleaner\\.exe)\"");
                if (mUrl.Success)
                {
                    info.DownloadUrl = mUrl.Groups[1].Value.Trim();
                }

                Match mSums = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]*SHA256SUMS\\.txt)\"");
                if (mSums.Success)
                {
                    info.ChecksumsAssetUrl = mSums.Groups[1].Value.Trim();
                }

                // Prefer exact hash from SHA256SUMS.txt asset if published; fallback to release body SHA-256
                if (!string.IsNullOrEmpty(info.ChecksumsAssetUrl))
                {
                    try
                    {
                        string sumsText = DownloadSmallTextHttps(info.ChecksumsAssetUrl);
                        Match mExact = Regex.Match(sumsText, @"([a-fA-F0-9]{64})\s+\*?AdobeSpeedCleaner\.exe\b", RegexOptions.IgnoreCase);
                        if (mExact.Success)
                            info.ExpectedSha256 = mExact.Groups[1].Value.ToLowerInvariant();
                    }
                    catch { }
                }

                if (string.IsNullOrEmpty(info.ExpectedSha256))
                {
                    Match mSha = Regex.Match(json, "([a-fA-F0-9]{64})");
                    if (mSha.Success)
                        info.ExpectedSha256 = mSha.Groups[1].Value.ToLowerInvariant();
                }

                Version curVer, latVer;
                if (Version.TryParse(CurrentAppVersion, out curVer) && Version.TryParse(info.LatestVersionClean, out latVer))
                {
                    info.HasNewerVersion = latVer > curVer && !string.IsNullOrEmpty(info.DownloadUrl);
                }
            }

            return info;
        }

        private static string DownloadSmallTextHttps(string url)
        {
            if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Chỉ chấp nhận đường dẫn cập nhật HTTPS an toàn.");

            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "AdobeSpeedCleaner/" + CurrentAppVersion;
            req.Timeout = 6000;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                return sr.ReadToEnd();
            }
        }

        public static bool VerifyExecutablePeAndOptionalAuthenticode(string filePath, out string signatureInfo)
        {
            signatureInfo = "Unsigned Portable PE";
            if (!File.Exists(filePath)) return false;

            FileInfo fi = new FileInfo(filePath);
            if (fi.Length < 64 * 1024) return false; // Reject truncated / corrupted binary

            byte[] header = new byte[2];
            using (FileStream fs = File.OpenRead(filePath))
            {
                if (fs.Read(header, 0, 2) != 2 || header[0] != (byte)'M' || header[1] != (byte)'Z')
                    return false;
            }

            try
            {
                X509Certificate cert = X509Certificate.CreateFromSignedFile(filePath);
                if (cert != null)
                {
                    X509Certificate2 cert2 = new X509Certificate2(cert);
                    bool chainOk = cert2.Verify();
                    signatureInfo = string.Format("Authenticode Signed ({0}, Verified={1})", cert2.GetNameInfo(X509NameType.SimpleName, false), chainOk);
                    if (!chainOk) return false; // If signed with invalid/tampered cert, fail closed!
                }
            }
            catch (CryptographicException)
            {
                // Open-source portable build without commercial Authenticode certificate — relies on mandatory SHA-256 verification
                signatureInfo = "Open-Source Portable Build (SHA-256 Verified)";
            }

            return true;
        }

        public static void DownloadAndApplySelfUpdate(GitHubUpdateInfo update, Action<int, string> progress)
        {
            if (update == null || string.IsNullOrEmpty(update.DownloadUrl))
                throw new InvalidOperationException("Không tìm thấy đường dẫn tải bản cập nhật.");

            if (!update.DownloadUrl.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase) &&
                !update.DownloadUrl.StartsWith("https://objects.githubusercontent.com/", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Từ chối cập nhật từ nguồn ngoài GitHub HTTPS chính thức.");
            }

            // Fail-closed requirement: ExpectedSha256 MUST exist in release metadata / SHA256SUMS.txt
            if (string.IsNullOrEmpty(update.ExpectedSha256) || update.ExpectedSha256.Length != 64)
            {
                OperationLogger.Log("AUTO_UPDATE", "FAILED_NO_HASH", "Missing SHA-256 in GitHub Release metadata -> aborted");
                throw new InvalidOperationException("Bản phát hành trên GitHub thiếu mã xác thực SHA-256 (SHA256SUMS.txt). Đã tự động hủy cập nhật để bảo vệ an toàn!");
            }

            string currentExe = Assembly.GetExecutingAssembly().Location;
            string stageDir = Path.Combine(Path.GetTempPath(), "AdobeSpeedCleaner_UpdateStage");
            Directory.CreateDirectory(stageDir);
            string tempNewExe = Path.Combine(stageDir, "AdobeSpeedCleaner_" + update.LatestVersionClean + ".exe.tmp");

            if (File.Exists(tempNewExe)) File.Delete(tempNewExe);

            if (progress != null) progress(15, "Đang tải bản mới " + update.LatestTag + " về thư mục tạm an toàn...");
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(update.DownloadUrl);
            req.UserAgent = "AdobeSpeedCleaner/" + CurrentAppVersion;
            req.Timeout = 15000;

            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream inStream = resp.GetResponseStream())
            using (FileStream outStream = new FileStream(tempNewExe, FileMode.Create, FileAccess.Write))
            {
                long totalLen = resp.ContentLength;
                byte[] buffer = new byte[16384];
                long readSoFar = 0;
                int read;
                while ((read = inStream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    outStream.Write(buffer, 0, read);
                    readSoFar += read;
                    if (totalLen > 0 && progress != null)
                    {
                        int pct = 15 + (int)Math.Round((readSoFar * 65.0) / totalLen);
                        progress(pct, string.Format("Đang tải {0}: {1} / {2}...",
                            update.LatestTag, FormatUtils.FormatBytes(readSoFar), FormatUtils.FormatBytes(totalLen)));
                    }
                }
            }

            // 1. Mandatory SHA-256 verification (Fail-closed)
            if (progress != null) progress(85, "Đang đối chiếu mã băm SHA-256 từ SHA256SUMS.txt...");
            string actualSha = ComputeFileSha256(tempNewExe);
            if (!string.Equals(actualSha, update.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(tempNewExe);
                OperationLogger.Log("AUTO_UPDATE", "HASH_MISMATCH", string.Format("Expected={0}, Actual={1}", update.ExpectedSha256, actualSha));
                throw new InvalidOperationException("Mã kiểm tra SHA-256 KHÔNG KHỚP! Đã xóa tệp tải về và giữ nguyên phiên bản hiện tại an toàn.");
            }

            // 2. PE Header & Authenticode signature integrity check
            if (progress != null) progress(91, "Đang kiểm tra cấu trúc PE & chữ ký số...");
            string sigInfo;
            if (!VerifyExecutablePeAndOptionalAuthenticode(tempNewExe, out sigInfo))
            {
                File.Delete(tempNewExe);
                OperationLogger.Log("AUTO_UPDATE", "INVALID_SIGNATURE_OR_PE", sigInfo);
                throw new InvalidOperationException("Tệp thực thi không hợp lệ hoặc chữ ký số bị lỗi. Đã hủy cập nhật an toàn!");
            }

            // 3. Atomic Post-Exit Swap Script (waits for current PID to exit cleanly, swaps atomically with rollback on error, relaunches)
            if (progress != null) progress(96, "Xác thực SHA-256 hoàn tất! Đang tráo đổi Atomic sau khi thoát ứng dụng...");
            int currentPid = Process.GetCurrentProcess().Id;
            string swapScriptPath = Path.Combine(stageDir, "atomic_swap_update.cmd");
            string oldBackupExe = currentExe + ".old";

            string cmdContent = string.Join("\r\n", new string[]
            {
                "@echo off",
                "setlocal",
                "set \"CUR=" + currentExe + "\"",
                "set \"OLD=" + oldBackupExe + "\"",
                "set \"NEW=" + tempNewExe + "\"",
                "for /L %%i in (1,1,25) do (",
                "    tasklist /FI \"PID eq " + currentPid + "\" 2>NUL | find /I \"" + currentPid + "\" >NUL",
                "    if errorlevel 1 goto :DO_SWAP",
                "    ping 127.0.0.1 -n 2 >NUL",
                ")",
                ":DO_SWAP",
                "if exist \"%OLD%\" del /F /Q \"%OLD%\" >NUL 2>&1",
                "move /Y \"%CUR%\" \"%OLD%\" >NUL 2>&1",
                "if errorlevel 1 goto :ABORT",
                "move /Y \"%NEW%\" \"%CUR%\" >NUL 2>&1",
                "if errorlevel 1 (",
                "    move /Y \"%OLD%\" \"%CUR%\" >NUL 2>&1",
                "    goto :ABORT",
                ")",
                "del /F /Q \"%OLD%\" >NUL 2>&1",
                "start \"\" \"%CUR%\"",
                "goto :END",
                ":ABORT",
                "if exist \"%NEW%\" del /F /Q \"%NEW%\" >NUL 2>&1",
                ":END",
                "del /F /Q \"%~f0\" >NUL 2>&1"
            });

            File.WriteAllText(swapScriptPath, cmdContent, Encoding.Default);
            OperationLogger.Log("AUTO_UPDATE", "OK_SWAP_SCHEDULED", string.Format("Updating to {0} (SHA256={1}, {2})", update.LatestTag, actualSha, sigInfo));

            Process.Start(new ProcessStartInfo("cmd.exe", "/c \"" + swapScriptPath + "\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            });
        }

        private static string ComputeFileSha256(string filePath)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = File.OpenRead(filePath))
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(64);
                for (int i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
