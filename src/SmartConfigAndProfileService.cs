using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using Microsoft.Win32;

namespace AdobeSpeedCleaner
{
    public enum ConfigSeverity
    {
        Optimal,
        Advisory,
        Critical
    }

    public class SmartConfigFinding : INotifyPropertyChanged
    {
        public string Id { get; set; }
        public string AppCategory { get; set; }
        public string Title { get; set; }
        public string CurrentValueText { get; set; }
        public string RecommendationText { get; set; }
        public ConfigSeverity Severity { get; set; }
        public bool CanAutoFix { get; set; }
        public string AutoFixButtonText { get; set; }
        public string FixContextData { get; set; }

        public string BadgeText
        {
            get
            {
                if (Severity == ConfigSeverity.Critical) return "🚨 LỆCH CHUẨN • GÂY LAG";
                if (Severity == ConfigSeverity.Advisory) return "💡 CÓ THỂ TỐI ƯU HƠN";
                return "✔ CHUẨN PHẦN CỨNG";
            }
        }

        public string BadgeBg
        {
            get
            {
                if (Severity == ConfigSeverity.Critical) return "#7F1D1D";
                if (Severity == ConfigSeverity.Advisory) return "#3F2E18";
                return "#064E3B";
            }
        }

        public string BadgeFg
        {
            get
            {
                if (Severity == ConfigSeverity.Critical) return "#FCA5A5";
                if (Severity == ConfigSeverity.Advisory) return "#FBBF24";
                return "#34D399";
            }
        }

        public Visibility FixButtonVisibility
        {
            get { return CanAutoFix ? Visibility.Visible : Visibility.Collapsed; }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        public void NotifyAll()
        {
            PropertyChangedEventHandler h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(string.Empty));
        }
    }

    public class WorkspaceProfilePreset
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public bool IsBuiltIn { get; set; }
        public List<string> EnabledEntryKeys { get; set; }

        public WorkspaceProfilePreset()
        {
            EnabledEntryKeys = new List<string>();
        }

        public override string ToString()
        {
            return Name;
        }
    }

    public static class SmartConfigAndProfileService
    {
        private static readonly string[] RetouchPluginKeywords = new string[]
        {
            "retouch", "drx", "dr5", "skin", "portiar", "portraiture", "pixelius",
            "beauty", "dodge", "burn", "1touch", "light", "infinite", "anhson",
            "ps tools", "fsx", "clean", "portrait"
        };

        // =========================================================================
        // PART 1: SMART CONFIG INSPECTOR (READS REAL PS, LR, MEDIA CACHE & TELEMETRY)
        // =========================================================================

        public static List<SmartConfigFinding> InspectAllAdobeConfigs(out int smartScore)
        {
            List<SmartConfigFinding> list = new List<SmartConfigFinding>();
            HardwareAndHealthService.GetDriveHardwareMap(false);

            double totalRamGb, availRamGb;
            uint memLoad;
            HardwareAndHealthService.GetPhysicalRamStats(out totalRamGb, out availRamGb, out memLoad);

            // 1. Photoshop RAM Allocation (HKCU\Software\Adobe\Photoshop\*\MemoryUsage64)
            InspectPhotoshopRamConfig(totalRamGb, list);

            // 2. Photoshop Binary MachinePrefs.psp (Scratch Disks SSD vs HDD, GPU OpenGL/OpenCL, Sniffer Crashes)
            InspectPhotoshopBinaryMachinePrefs(list);

            // 3. Premiere / After Effects / Common Media Cache Location (SSD vs HDD check!)
            InspectCommonMediaCachePaths(list);

            // 4. Lightroom Classic .agprefs (Catalog on SSD vs HDD, Smart Previews Editing, GPU Compute/Export)
            InspectLightroomAgPrefs(list);

            // 5. Adobe Background UsageCC / Dunamis Telemetry Streaming (optin = 1 check)
            InspectAdobeUsageTelemetryConfig(list);

            // Compute Smart Config Score (0 - 100)
            int score = 100;
            foreach (SmartConfigFinding f in list)
            {
                if (f.Severity == ConfigSeverity.Critical) score -= 18;
                else if (f.Severity == ConfigSeverity.Advisory) score -= 8;
            }
            if (score < 20) score = 20;
            smartScore = score;

            return list
                .OrderByDescending(x => (int)x.Severity)
                .ThenBy(x => x.AppCategory)
                .ToList();
        }

        private static void InspectPhotoshopRamConfig(double totalRamGb, List<SmartConfigFinding> sink)
        {
            int idealPct = totalRamGb >= 48.0 ? 78 : (totalRamGb >= 24.0 ? 75 : 70);
            int minGood = totalRamGb >= 24.0 ? 68 : 62;
            int maxGood = totalRamGb >= 48.0 ? 84 : 80;

            try
            {
                using (RegistryKey psRoot = Registry.CurrentUser.OpenSubKey(@"Software\Adobe\Photoshop", false))
                {
                    if (psRoot == null) return;

                    List<string> verSummaries = new List<string>();
                    bool anyBadHigh = false;
                    bool anySubOptimal = false;

                    foreach (string subName in psRoot.GetSubKeyNames())
                    {
                        using (RegistryKey sub = psRoot.OpenSubKey(subName, false))
                        {
                            if (sub == null) continue;
                            object memVal = sub.GetValue("MemoryUsage64");
                            if (memVal == null) continue;

                            int pct;
                            if (!int.TryParse(Convert.ToString(memVal), out pct)) continue;

                            string settingsPath = Convert.ToString(sub.GetValue("SettingsFilePath") ?? "");
                            string friendlyVer = ExtractPsNameFromSettingsPath(settingsPath, subName);
                            verSummaries.Add(string.Format("{0}: {1}% (~{2:0.0} GB)", friendlyVer, pct, totalRamGb * pct / 100.0));

                            if (pct > 86) anyBadHigh = true;
                            else if (pct < minGood || pct > maxGood) anySubOptimal = true;
                        }
                    }

                    if (verSummaries.Count == 0) return;

                    ConfigSeverity sev = anyBadHigh ? ConfigSeverity.Critical
                        : (anySubOptimal ? ConfigSeverity.Advisory : ConfigSeverity.Optimal);

                    sink.Add(new SmartConfigFinding
                    {
                        Id = "ps_ram_alloc",
                        AppCategory = "Photoshop",
                        Title = "🧠 Phân bổ RAM trong Photoshop (MemoryUsage64)",
                        CurrentValueText = "Đang cài đặt: " + string.Join("  |  ", verSummaries.ToArray()),
                        RecommendationText = anyBadHigh
                            ? string.Format("Máy có {0:0.0} GB RAM nhưng cho PS ăn >86% sẽ làm Windows thiếu RAM, ép tràn sang ổ cứng (Pagefile) gây đơ toàn máy! Nên đưa về mức chuẩn {1}%.", totalRamGb, idealPct)
                            : (anySubOptimal
                                ? string.Format("Với {0:0.0} GB RAM vật lý, mức tối ưu nhất của Adobe là {1}% (~{2:0.0} GB cho PS, chừa {3:0.0} GB cho Windows & GPU VRAM).",
                                    totalRamGb, idealPct, totalRamGb * idealPct / 100.0, totalRamGb * (100 - idealPct) / 100.0)
                                : string.Format("Tỷ lệ phân bổ RAM hiện tại cân đối hoàn hảo với {0:0.0} GB RAM của máy (Có thể bấm tối ưu đồng bộ lên {1}% nếu muốn dồn thêm RAM cho PS).", totalRamGb, idealPct)),
                        Severity = sev,
                        CanAutoFix = sev != ConfigSeverity.Optimal || verSummaries.Any(s => !s.Contains(idealPct + "%")),
                        AutoFixButtonText = string.Format("⚡ Đặt chuẩn {0}% RAM", idealPct),
                        FixContextData = idealPct.ToString()
                    });
                }
            }
            catch { }
        }

        private static string ExtractPsNameFromSettingsPath(string settingsPath, string fallbackKey)
        {
            if (!string.IsNullOrEmpty(settingsPath))
            {
                string trimmed = settingsPath.TrimEnd('\\', '/');
                string parent = Path.GetDirectoryName(trimmed);
                if (!string.IsNullOrEmpty(parent))
                    return Path.GetFileName(parent);
            }
            return "Photoshop (" + fallbackKey + ")";
        }

        private static void InspectPhotoshopBinaryMachinePrefs(List<SmartConfigFinding> sink)
        {
            string roamingAdobe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Adobe");
            if (!Directory.Exists(roamingAdobe)) return;

            Encoding latin1 = Encoding.GetEncoding(28591);
            string sysDriveLetter = Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\').ToUpperInvariant();

            foreach (string psDir in Directory.GetDirectories(roamingAdobe, "Adobe Photoshop*").OrderByDescending(x => x))
            {
                string appName = Path.GetFileName(psDir);
                string mpFile = Path.Combine(psDir, appName + " Settings", "MachinePrefs.psp");
                if (!File.Exists(mpFile)) continue;

                try
                {
                    byte[] bytes = File.ReadAllBytes(mpFile);
                    string raw = latin1.GetString(bytes);

                    // A. Parse Scratch Disk list (ScrDVlLs)
                    List<string> scratchDrives = ParseScratchDrivesFromMachinePrefs(bytes, raw, sysDriveLetter);
                    List<string> hddScratch = new List<string>();
                    List<string> driveTags = new List<string>();

                    foreach (string drv in scratchDrives)
                    {
                        DiskHardwareInfo hw = HardwareAndHealthService.GetDriveHardware(drv);
                        driveTags.Add(string.Format("{0} [{1}]", drv, hw.TierTag));
                        if (hw.Tier == DiskTier.HDD)
                            hddScratch.Add(drv);
                    }

                    bool lowSysFree = false;
                    string secondarySsd = null;
                    foreach (DriveInfo d in DriveInfo.GetDrives())
                    {
                        if (!d.IsReady || d.DriveType != DriveType.Fixed) continue;
                        string dl = d.Name.TrimEnd('\\').ToUpperInvariant();
                        double freeGb = d.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                        if (dl == sysDriveLetter && freeGb < 35.0) lowSysFree = true;
                        if (dl != sysDriveLetter && HardwareAndHealthService.GetDriveHardware(dl).IsSolidState && freeGb >= 20.0)
                            secondarySsd = dl;
                    }

                    if (hddScratch.Count > 0)
                    {
                        sink.Add(new SmartConfigFinding
                        {
                            Id = "ps_scratch_" + appName,
                            AppCategory = appName,
                            Title = string.Format("💿 Scratch Disk của {0}", appName),
                            CurrentValueText = "Đang trỏ vào: " + string.Join(", ", driveTags.ToArray()),
                            RecommendationText = string.Format("🚨 PHÁT HIỆN Ổ HDD CƠ ({0}) TRONG SCRATCH DISK! Khi RAM đầy, Photoshop ghi file tạm sang ổ cơ sẽ làm khựng cọ và đơ máy. Hãy vào Edit → Preferences → Scratch Disks bỏ tích ngay ổ {0} (chỉ tích ổ SSD)!", string.Join(", ", hddScratch.ToArray())),
                            Severity = ConfigSeverity.Critical,
                            CanAutoFix = false
                        });
                    }
                    else if (scratchDrives.Count == 1 && scratchDrives[0] == sysDriveLetter && lowSysFree && secondarySsd != null)
                    {
                        sink.Add(new SmartConfigFinding
                        {
                            Id = "ps_scratch_" + appName,
                            AppCategory = appName,
                            Title = string.Format("💿 Scratch Disk của {0}", appName),
                            CurrentValueText = "Đang dùng duy nhất ổ " + driveTags[0] + " (Dung lượng trống dưới 35 GB)",
                            RecommendationText = string.Format("Máy bạn có thêm ổ SSD phụ [{0}] tốc độ cao. Khuyên tích chọn thêm ổ {0} trong Preferences → Scratch Disks làm ổ đệm thứ 2 để làm file PSD lớn không bao giờ báo đầy!", secondarySsd),
                            Severity = ConfigSeverity.Advisory,
                            CanAutoFix = false
                        });
                    }
                    else
                    {
                        sink.Add(new SmartConfigFinding
                        {
                            Id = "ps_scratch_" + appName,
                            AppCategory = appName,
                            Title = string.Format("💿 Scratch Disk của {0}", appName),
                            CurrentValueText = "Đang đặt trên: " + string.Join(", ", driveTags.ToArray()),
                            RecommendationText = "Toàn bộ ổ đĩa Scratch Disk đều nằm trên ổ SSD tốc độ cao, không bị nghẽn cổ chai bởi ổ HDD cơ.",
                            Severity = ConfigSeverity.Optimal,
                            CanAutoFix = false
                        });
                    }

                    // B. Parse GPU Acceleration (openglEnabledbool, CLComputebool, SnifferCrasheslong)
                    bool? gpuEnabled = ReadDescriptorBool(bytes, raw, "openglEnabledbool");
                    bool? openClEnabled = ReadDescriptorBool(bytes, raw, "CLComputebool");
                    int? snifferCrashes = ReadDescriptorInt32BE(bytes, raw, "SnifferCrasheslong");
                    int? cacheLevels = ReadDescriptorInt32BE(bytes, raw, "NC64long");

                    if (gpuEnabled.HasValue)
                    {
                        bool gpuOff = !gpuEnabled.Value;
                        bool clOff = openClEnabled.HasValue && !openClEnabled.Value;
                        int crashes = snifferCrashes ?? 0;

                        ConfigSeverity gpuSev = gpuOff ? ConfigSeverity.Critical
                            : ((clOff || crashes > 0) ? ConfigSeverity.Advisory : ConfigSeverity.Optimal);

                        sink.Add(new SmartConfigFinding
                        {
                            Id = "ps_gpu_" + appName,
                            AppCategory = appName,
                            Title = string.Format("🎮 Tăng tốc GPU & OpenCL trong {0}", appName),
                            CurrentValueText = string.Format("Graphics Processor: {0}  |  OpenCL Compute: {1}  |  Cache Levels: {2}{3}",
                                gpuEnabled.Value ? "ĐANG BẬT" : "❌ ĐANG TẮT",
                                (!openClEnabled.HasValue || openClEnabled.Value) ? "ĐANG BẬT" : "ĐANG TẮT",
                                cacheLevels ?? 4,
                                crashes > 0 ? string.Format("  |  ⚠ GPUSniffer từng lỗi {0} lần", crashes) : ""),
                            RecommendationText = gpuOff
                                ? "Photoshop đang TẮT tăng tốc Card đồ họa rời (Use Graphics Processor = Off) khiến Zoom/Pan, Liquify và Remove Tool chạy thuần bằng CPU cực giật!"
                                : (clOff || crashes > 0
                                    ? "Nên bật OpenCL Compute và xóa cờ lỗi SnifferCrashes để Photoshop khai thác tối đa sức mạnh card rời."
                                    : "Đã bật đầy đủ GPU Graphics Processor & OpenCL Compute tối ưu."),
                            Severity = gpuSev,
                            CanAutoFix = gpuOff || clOff || crashes > 0,
                            AutoFixButtonText = "⚡ Bật GPU & OpenCL",
                            FixContextData = mpFile
                        });
                    }
                }
                catch { }
            }
        }

        private static List<string> ParseScratchDrivesFromMachinePrefs(byte[] bytes, string raw, string defaultSysDrive)
        {
            List<string> drives = new List<string>();
            try
            {
                int idx = raw.IndexOf("ScrDVlLs", StringComparison.Ordinal);
                if (idx >= 0 && idx + 12 <= bytes.Length)
                {
                    int pos = idx + 8;
                    int count = ReadBE32(bytes, pos);
                    pos += 4;

                    for (int i = 0; i < count && i < 12 && pos + 8 <= bytes.Length; i++)
                    {
                        string tag = Encoding.ASCII.GetString(bytes, pos, 4);
                        pos += 4;
                        if (tag != "TEXT") break;
                        int charLen = ReadBE32(bytes, pos);
                        pos += 4;
                        if (charLen < 0 || charLen > 260 || pos + charLen * 2 > bytes.Length) break;

                        string val = Encoding.BigEndianUnicode.GetString(bytes, pos, charLen * 2).Trim('\0', ' ');
                        pos += charLen * 2;

                        if (string.IsNullOrEmpty(val))
                        {
                            if (!drives.Contains(defaultSysDrive)) drives.Add(defaultSysDrive);
                        }
                        else
                        {
                            Match m = Regex.Match(val, @"([A-Za-z]):");
                            if (m.Success)
                            {
                                string dl = m.Groups[1].Value.ToUpperInvariant() + ":";
                                if (!drives.Contains(dl)) drives.Add(dl);
                            }
                        }
                    }
                }
            }
            catch { }

            if (drives.Count == 0) drives.Add(defaultSysDrive);
            return drives;
        }

        private static bool? ReadDescriptorBool(byte[] bytes, string raw, string keyAndType)
        {
            int idx = raw.IndexOf(keyAndType, StringComparison.Ordinal);
            if (idx < 0 || idx + keyAndType.Length >= bytes.Length) return null;
            return bytes[idx + keyAndType.Length] != 0;
        }

        private static int? ReadDescriptorInt32BE(byte[] bytes, string raw, string keyAndType)
        {
            int idx = raw.IndexOf(keyAndType, StringComparison.Ordinal);
            if (idx < 0 || idx + keyAndType.Length + 4 > bytes.Length) return null;
            return ReadBE32(bytes, idx + keyAndType.Length);
        }

        private static int ReadBE32(byte[] b, int offset)
        {
            return (b[offset] << 24) | (b[offset + 1] << 16) | (b[offset + 2] << 8) | b[offset + 3];
        }

        private static void InspectCommonMediaCachePaths(List<SmartConfigFinding> sink)
        {
            try
            {
                using (RegistryKey adobeKey = Registry.CurrentUser.OpenSubKey(@"Software\Adobe", false))
                {
                    if (adobeKey == null) return;

                    List<string> cachePaths = new List<string>();
                    foreach (string subName in adobeKey.GetSubKeyNames())
                    {
                        if (!subName.StartsWith("Common ", StringComparison.OrdinalIgnoreCase)) continue;
                        using (RegistryKey mcKey = adobeKey.OpenSubKey(subName + @"\Media Cache", false))
                        {
                            if (mcKey != null)
                            {
                                string fp = Convert.ToString(mcKey.GetValue("FolderPath") ?? "").Trim();
                                if (!string.IsNullOrEmpty(fp) && !cachePaths.Contains(fp, StringComparer.OrdinalIgnoreCase))
                                    cachePaths.Add(fp);
                            }
                        }
                    }

                    if (cachePaths.Count == 0) return;

                    string primaryPath = cachePaths[0];
                    string driveRoot = Path.GetPathRoot(primaryPath) ?? "C:\\";
                    string letter = driveRoot.TrimEnd('\\').ToUpperInvariant();
                    DiskHardwareInfo hw = HardwareAndHealthService.GetDriveHardware(letter);

                    // Find best secondary SSD if available
                    string sysLetter = Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\').ToUpperInvariant();
                    string bestSecondarySsd = null;
                    double bestSecFree = 0;
                    foreach (DriveInfo d in DriveInfo.GetDrives())
                    {
                        if (!d.IsReady || d.DriveType != DriveType.Fixed) continue;
                        string dl = d.Name.TrimEnd('\\').ToUpperInvariant();
                        double freeGb = Math.Round(d.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0), 1);
                        if (dl != sysLetter && HardwareAndHealthService.GetDriveHardware(dl).IsSolidState && freeGb >= 20.0 && freeGb > bestSecFree)
                        {
                            bestSecFree = freeGb;
                            bestSecondarySsd = dl;
                        }
                    }

                    if (hw.Tier == DiskTier.HDD)
                    {
                        string targetSsd = bestSecondarySsd ?? sysLetter;
                        sink.Add(new SmartConfigFinding
                        {
                            Id = "media_cache_location",
                            AppCategory = "Premiere / AE / Media",
                            Title = "🎬 Đường dẫn Media Cache Database & Files",
                            CurrentValueText = string.Format("Đang đặt trên ổ HDD Cơ [{0}]: {1}", letter, primaryPath),
                            RecommendationText = string.Format("🚨 Media Cache đang trỏ vào ổ cơ {0} làm Premiere / After Effects load waveform âm thanh và scrub timeline cực kỳ giật! Bấm nút bên phải để chuyển ngay sang ổ SSD [{1}].", letter, targetSsd),
                            Severity = ConfigSeverity.Critical,
                            CanAutoFix = true,
                            AutoFixButtonText = "⚡ Chuyển sang SSD " + targetSsd,
                            FixContextData = targetSsd + @"\Adobe_Media_Cache"
                        });
                    }
                    else if (letter == sysLetter && bestSecondarySsd != null)
                    {
                        sink.Add(new SmartConfigFinding
                        {
                            Id = "media_cache_location",
                            AppCategory = "Premiere / AE / Media",
                            Title = "🎬 Đường dẫn Media Cache Database & Files",
                            CurrentValueText = string.Format("Đang đặt mặc định trên ổ {0} [{1}]: {2}", letter, hw.TierTag, primaryPath),
                            RecommendationText = string.Format("Đang nằm trên SSD tốt, nhưng dùng chung với ổ Windows ({0}). Bạn có thể chuyển Media Cache sang ổ SSD phụ [{1} — trống {2:0.0} GB] để dựng video không bao giờ làm đầy ổ C:!", letter, bestSecondarySsd, bestSecFree),
                            Severity = ConfigSeverity.Advisory,
                            CanAutoFix = true,
                            AutoFixButtonText = "⚡ Dời sang SSD " + bestSecondarySsd,
                            FixContextData = bestSecondarySsd + @"\Adobe_Media_Cache"
                        });
                    }
                    else
                    {
                        sink.Add(new SmartConfigFinding
                        {
                            Id = "media_cache_location",
                            AppCategory = "Premiere / AE / Media",
                            Title = "🎬 Đường dẫn Media Cache Database & Files",
                            CurrentValueText = string.Format("Đang đặt trên ổ {0} [{1}]: {2}", letter, hw.TierTag, primaryPath),
                            RecommendationText = "Media Cache đã nằm trên ổ SSD tốc độ cao tối ưu.",
                            Severity = ConfigSeverity.Optimal,
                            CanAutoFix = false
                        });
                    }
                }
            }
            catch { }
        }

        private static void InspectLightroomAgPrefs(List<SmartConfigFinding> sink)
        {
            string lrPrefsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Adobe", "Lightroom", "Preferences");
            if (!Directory.Exists(lrPrefsDir)) return;

            string prefFile = Directory.GetFiles(lrPrefsDir, "Lightroom Classic*Preferences.agprefs")
                .Where(f => f.IndexOf("Startup", StringComparison.OrdinalIgnoreCase) < 0)
                .OrderByDescending(f => File.GetLastWriteTimeUtc(f))
                .FirstOrDefault();

            if (string.IsNullOrEmpty(prefFile) || !File.Exists(prefFile)) return;

            try
            {
                string content = File.ReadAllText(prefFile, Encoding.UTF8);

                // A. Check active catalog disk tier (SSD vs HDD)
                Match mCat = Regex.Match(content, "libraryToLoad20\\s*=\\s*\"([^\"]+)\"");
                if (mCat.Success)
                {
                    string catPath = Regex.Replace(mCat.Groups[1].Value, @"\\+", @"\");
                    string root = Path.GetPathRoot(catPath);
                    if (!string.IsNullOrEmpty(root))
                    {
                        string dl = root.TrimEnd('\\').ToUpperInvariant();
                        DiskHardwareInfo hw = HardwareAndHealthService.GetDriveHardware(dl);
                        bool onHdd = hw.Tier == DiskTier.HDD;
                        sink.Add(new SmartConfigFinding
                        {
                            Id = "lr_catalog_disk",
                            AppCategory = "Lightroom Classic",
                            Title = "📸 Ổ đĩa chứa Lightroom Catalog (.lrcat)",
                            CurrentValueText = string.Format("Ổ {0} [{1}] — {2}", dl, hw.TierTag, catPath),
                            RecommendationText = onHdd
                                ? "🚨 File Catalog (.lrcat) đang nằm trên ổ HDD cơ! Bạn có thể lưu ảnh RAW gốc trên HDD, nhưng riêng file .lrcat & Previews.lrdata BẮT BUỘC phải để trên ổ SSD (C: hoặc D:) để chuyển ảnh không bị quay vòng!"
                                : "File Catalog (.lrcat) đang nằm trên ổ SSD tốc độ cao — đọc cơ sở dữ liệu ảnh và AI Mask cực nhanh.",
                            Severity = onHdd ? ConfigSeverity.Critical : ConfigSeverity.Optimal,
                            CanAutoFix = false
                        });
                    }
                }

                // B. Check GPU & Smart Previews Develop Acceleration in .agprefs
                bool gpuOff = Regex.IsMatch(content, "GPUManagerPref\\s*=\\s*\"off\"");
                bool gpuCompute = Regex.IsMatch(content, "useGPUCompute\\s*=\\s*true");
                bool gpuExport = Regex.IsMatch(content, "useGPUForExport\\s*=\\s*true");
                bool smartPreviewEdit = Regex.IsMatch(content, "useSmartPreviewsForDevelop\\s*=\\s*true");

                ConfigSeverity lrSev = gpuOff ? ConfigSeverity.Critical
                    : ((!smartPreviewEdit || !gpuCompute || !gpuExport) ? ConfigSeverity.Advisory : ConfigSeverity.Optimal);

                sink.Add(new SmartConfigFinding
                {
                    Id = "lr_perf_tweak",
                    AppCategory = "Lightroom Classic",
                    Title = "🚀 Cấu hình Tăng tốc GPU & Smart Previews trong Lightroom",
                    CurrentValueText = string.Format("GPU Mode: {0}  |  GPU Export/AI: {1}  |  Dùng Smart Previews khi kéo màu: {2}",
                        gpuOff ? "❌ ĐANG TẮT" : "✔ AUTO/ON",
                        (gpuCompute && gpuExport) ? "✔ ĐANG BẬT" : "CHƯA BẬT ĐỦ",
                        smartPreviewEdit ? "✔ ĐANG BẬT" : "⚠ ĐANG TẮT"),
                    RecommendationText = lrSev == ConfigSeverity.Optimal
                        ? "Lightroom Classic đã bật trọn bộ GPU Compute, GPU Export và Smart Previews Editing mượt tối đa."
                        : "Bật 'useSmartPreviewsForDevelop = true' kết hợp Full GPU Compute & Export trong .agprefs giúp kéo thanh trượt màu Develop và xuất ảnh RAW hàng loạt nhanh gấp 2–3 lần!",
                    Severity = lrSev,
                    CanAutoFix = lrSev != ConfigSeverity.Optimal,
                    AutoFixButtonText = "⚡ Tối ưu mượt .agprefs",
                    FixContextData = prefFile
                });
            }
            catch { }
        }

        private static void InspectAdobeUsageTelemetryConfig(List<SmartConfigFinding> sink)
        {
            try
            {
                int optInCount = 0;
                using (RegistryKey usageKey = Registry.CurrentUser.OpenSubKey(@"Software\Adobe\CommonFiles\UsageCC", false))
                {
                    if (usageKey != null)
                    {
                        foreach (string sub in usageKey.GetSubKeyNames())
                        {
                            using (RegistryKey acc = usageKey.OpenSubKey(sub, false))
                            {
                                if (acc != null && Convert.ToInt32(acc.GetValue("optin", 0)) != 0)
                                    optInCount++;
                            }
                        }
                    }
                }

                sink.Add(new SmartConfigFinding
                {
                    Id = "adobe_usage_telemetry",
                    AppCategory = "Hệ thống Adobe",
                    Title = "📡 Gửi dữ liệu theo dõi thao tác ngầm (Adobe UsageCC / Dunamis)",
                    CurrentValueText = optInCount > 0
                        ? string.Format("Đang BẬT theo dõi ngầm (optin = 1) trên {0} hồ sơ AdobeID", optInCount)
                        : "✔ Đã tắt gửi dữ liệu theo dõi thao tác ngầm (optin = 0)",
                    RecommendationText = optInCount > 0
                        ? "Adobe đang âm thầm ghi log mỗi thao tác công cụ và gửi về máy chủ phân tích. Tắt optin = 0 giúp giảm truy xuất Registry/mạng nền hoàn toàn hợp lệ."
                        : "Đã khóa toàn bộ cờ optin theo dõi thao tác nền.",
                    Severity = optInCount > 0 ? ConfigSeverity.Advisory : ConfigSeverity.Optimal,
                    CanAutoFix = optInCount > 0,
                    AutoFixButtonText = "⚡ Tắt Telemetry UsageCC",
                    FixContextData = "usage_optout"
                });
            }
            catch { }
        }

        // =========================================================================
        // AUTO-FIX EXECUTOR FOR SMART CONFIG INSPECTOR
        // =========================================================================

        public static string ApplySmartConfigFix(SmartConfigFinding finding)
        {
            if (finding == null || !finding.CanAutoFix)
                return "Mục này đã tối ưu sẵn.";

            SystemStatusSummary sys = CleanerEngine.GetSystemStatus();

            if (finding.Id == "ps_ram_alloc")
            {
                if (sys.RunningCreativeApps.Any(a => a.IndexOf("Photoshop", StringComparison.OrdinalIgnoreCase) >= 0))
                    throw new InvalidOperationException("Vui lòng đóng Photoshop trước khi áp dụng thông số RAM mới!");

                int targetPct = 75;
                int.TryParse(finding.FixContextData ?? "75", out targetPct);
                int updated = 0;

                using (RegistryKey psRoot = Registry.CurrentUser.OpenSubKey(@"Software\Adobe\Photoshop", true))
                {
                    if (psRoot != null)
                    {
                        foreach (string subName in psRoot.GetSubKeyNames())
                        {
                            using (RegistryKey sub = psRoot.OpenSubKey(subName, true))
                            {
                                if (sub != null && sub.GetValue("MemoryUsage64") != null)
                                {
                                    sub.SetValue("MemoryUsage64", targetPct, RegistryValueKind.DWord);
                                    updated++;
                                }
                            }
                        }
                    }
                }
                return string.Format("🧠 Đã tối ưu mức phân bổ RAM chuẩn vàng ({0}%) cho toàn bộ {1} phiên bản Photoshop!", targetPct, updated);
            }

            if (finding.Id.StartsWith("ps_gpu_", StringComparison.OrdinalIgnoreCase))
            {
                if (sys.RunningCreativeApps.Any(a => a.IndexOf("Photoshop", StringComparison.OrdinalIgnoreCase) >= 0))
                    throw new InvalidOperationException("Vui lòng đóng Photoshop trước khi bật lại GPU trong MachinePrefs.psp!");

                string mpFile = finding.FixContextData;
                if (string.IsNullOrEmpty(mpFile) || !File.Exists(mpFile))
                    throw new FileNotFoundException("Không tìm thấy tệp MachinePrefs.psp.");

                File.Copy(mpFile, mpFile + ".asc_bak", true);
                byte[] bytes = File.ReadAllBytes(mpFile);
                string raw = Encoding.GetEncoding(28591).GetString(bytes);

                PatchDescriptorBool(bytes, raw, "openglEnabledbool", true);
                PatchDescriptorBool(bytes, raw, "CLComputebool", true);
                PatchDescriptorInt32BE(bytes, raw, "SnifferCrasheslong", 0);

                File.WriteAllBytes(mpFile, bytes);
                return "🎮 Đã bật lại Graphics Processor + OpenCL Compute và xóa cờ lỗi SnifferCrashes (đã lưu bản sao lưu .asc_bak)!";
            }

            if (finding.Id == "media_cache_location")
            {
                string newCacheDir = finding.FixContextData;
                Directory.CreateDirectory(newCacheDir);

                int updated = 0;
                using (RegistryKey adobeKey = Registry.CurrentUser.OpenSubKey(@"Software\Adobe", true))
                {
                    if (adobeKey != null)
                    {
                        foreach (string subName in adobeKey.GetSubKeyNames())
                        {
                            if (!subName.StartsWith("Common ", StringComparison.OrdinalIgnoreCase)) continue;
                            using (RegistryKey mcKey = adobeKey.OpenSubKey(subName + @"\Media Cache", true))
                            {
                                if (mcKey != null)
                                {
                                    mcKey.SetValue("FolderPath", newCacheDir, RegistryValueKind.String);
                                    mcKey.SetValue("DatabasePath", newCacheDir, RegistryValueKind.String);
                                    updated++;
                                }
                            }
                        }
                    }
                }
                return string.Format("🎬 Đã chuyển đường dẫn Media Cache của {0} bộ Adobe Common sang ổ SSD tốc độ cao: {1}!", updated, newCacheDir);
            }

            if (finding.Id == "lr_perf_tweak")
            {
                if (JunctionAndLightroomService.IsLightroomRunning())
                    throw new InvalidOperationException("Vui lòng đóng Lightroom Classic trước khi tối ưu tệp .agprefs!");

                string prefFile = finding.FixContextData;
                if (string.IsNullOrEmpty(prefFile) || !File.Exists(prefFile))
                    throw new FileNotFoundException("Không tìm thấy tệp cấu hình Lightroom .agprefs.");

                File.Copy(prefFile, prefFile + ".asc_bak", true);
                string content = File.ReadAllText(prefFile, Encoding.UTF8);

                content = UpsertAgPrefKey(content, "GPUManagerPref", "\"auto\"");
                content = UpsertAgPrefKey(content, "useAutoBahn", "true");
                content = UpsertAgPrefKey(content, "useGPUCompute", "true");
                content = UpsertAgPrefKey(content, "useGPUForExport", "true");
                content = UpsertAgPrefKey(content, "buildPreviewParallely", "true");
                content = UpsertAgPrefKey(content, "useSmartPreviewsForDevelop", "true");

                File.WriteAllText(prefFile, content, Encoding.UTF8);
                return "🚀 Đã tối ưu tệp cấu hình Lightroom Classic (.agprefs): Bật Full GPU Compute/Export, dựng Preview song song & chỉnh màu siêu mượt qua Smart Previews!";
            }

            if (finding.Id == "adobe_usage_telemetry")
            {
                int fixedCnt = 0;
                using (RegistryKey usageKey = Registry.CurrentUser.OpenSubKey(@"Software\Adobe\CommonFiles\UsageCC", true))
                {
                    if (usageKey != null)
                    {
                        foreach (string sub in usageKey.GetSubKeyNames())
                        {
                            using (RegistryKey acc = usageKey.OpenSubKey(sub, true))
                            {
                                if (acc != null)
                                {
                                    acc.SetValue("optin", 0, RegistryValueKind.DWord);
                                    fixedCnt++;
                                }
                            }
                        }
                    }
                }
                return string.Format("📡 Đã tắt theo dõi thao tác ngầm (optin = 0) cho toàn bộ {0} hồ sơ Adobe UsageCC!", fixedCnt);
            }

            return "Đã thực hiện tối ưu.";
        }

        private static void PatchDescriptorBool(byte[] bytes, string raw, string keyAndType, bool value)
        {
            int idx = raw.IndexOf(keyAndType, StringComparison.Ordinal);
            if (idx >= 0 && idx + keyAndType.Length < bytes.Length)
                bytes[idx + keyAndType.Length] = (byte)(value ? 1 : 0);
        }

        private static void PatchDescriptorInt32BE(byte[] bytes, string raw, string keyAndType, int val)
        {
            int idx = raw.IndexOf(keyAndType, StringComparison.Ordinal);
            if (idx >= 0 && idx + keyAndType.Length + 4 <= bytes.Length)
            {
                int o = idx + keyAndType.Length;
                bytes[o] = (byte)((val >> 24) & 0xFF);
                bytes[o + 1] = (byte)((val >> 16) & 0xFF);
                bytes[o + 2] = (byte)((val >> 8) & 0xFF);
                bytes[o + 3] = (byte)(val & 0xFF);
            }
        }

        private static string UpsertAgPrefKey(string content, string key, string luaValue)
        {
            string pattern = @"(\b" + Regex.Escape(key) + @"\s*=\s*)([^,\r\n}]+)";
            if (Regex.IsMatch(content, pattern))
            {
                return Regex.Replace(content, pattern, "${1}" + luaValue);
            }

            int closeBrace = content.LastIndexOf('}');
            if (closeBrace > 0)
            {
                string insertion = string.Format("\t{0} = {1},\r\n", key, luaValue);
                return content.Insert(closeBrace, insertion);
            }
            return content;
        }

        // =========================================================================
        // PART 2: SMART WORKSPACE PROFILES (BATCH SWITCH 30+ PLUGINS IN ONE SHOT!)
        // =========================================================================

        public static string GetPluginUniqueKey(AdobePluginItem item)
        {
            return (item.KindBadge + "::" + item.EntryName).ToLowerInvariant();
        }

        public static bool IsRetouchRelatedPlugin(AdobePluginItem item)
        {
            string combined = (item.DisplayName + " " + item.EntryName).ToLowerInvariant();
            foreach (string kw in RetouchPluginKeywords)
            {
                if (combined.Contains(kw)) return true;
            }
            return false;
        }

        private static string GetCustomProfilesStoragePath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AdobeSpeedCleaner");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "workspace_profiles.txt");
        }

        public static List<WorkspaceProfilePreset> LoadAllWorkspaceProfiles(IList<AdobePluginItem> discoveredPlugins)
        {
            List<WorkspaceProfilePreset> list = new List<WorkspaceProfilePreset>();

            // 1. Built-in: Fast Minimal Mode (0 heavy plugins -> PS opens in 2s!)
            list.Add(new WorkspaceProfilePreset
            {
                Id = "builtin_fast_minimal",
                Name = "⚡ 1. Chế độ Cắt Ghép Nhẹ / Mở PS Siêu Tốc (Tạm ẩn toàn bộ Plugin)",
                Description = "Tạm ẩn toàn bộ Plugin & Panel ngoài giúp Photoshop mở lên trong 2–3 giây, nhẹ RAM tối đa khi chỉ làm ảnh thẻ, cắt ghép cơ bản.",
                IsBuiltIn = true
            });

            // 2. Built-in: Studio Retouch Mode (Enables Retouch/Skin/Light panels, pauses unrelated bloat)
            WorkspaceProfilePreset retouchPreset = new WorkspaceProfilePreset
            {
                Id = "builtin_retouch_studio",
                Name = "💎 2. Chế độ Retouch Chân Dung / Wedding (Chỉ bật nhóm Panel Retouch)",
                Description = "Chỉ bật các Panel chấm da, ánh sáng, làm mịn (Ultimate Retouch, DRX, Portraiture, Retouch4me, Pixelius, Infinite...) + tự mở khóa PlayerDebugMode.",
                IsBuiltIn = true
            };
            foreach (AdobePluginItem p in discoveredPlugins)
            {
                if (IsRetouchRelatedPlugin(p))
                    retouchPreset.EnabledEntryKeys.Add(GetPluginUniqueKey(p));
            }
            list.Add(retouchPreset);

            // 3. Built-in: Video / Lightroom RAW Culling Mode
            list.Add(new WorkspaceProfilePreset
            {
                Id = "builtin_video_lr_focus",
                Name = "🎬 3. Chế độ Dựng Video / Lọc Ảnh Lightroom (Dồn sạch RAM & CPU)",
                Description = "Tạm ẩn các Plugin nặng của Photoshop, đóng sạch tiến trình đồng bộ ngầm và kích hoạt nguồn High Performance cho Lightroom / Premiere.",
                IsBuiltIn = true
            });

            // 4. Built-in: Enable All 100% Plugins
            WorkspaceProfilePreset allPreset = new WorkspaceProfilePreset
            {
                Id = "builtin_enable_all",
                Name = string.Format("🌟 4. Bật Đầy Đủ Tất Cả ({0}/{0} Plugin & Panel)", discoveredPlugins.Count),
                Description = "Khôi phục và bật lại 100% toàn bộ Plugin, Filter .8bf và CEP/UXP Panel đang cài trên máy.",
                IsBuiltIn = true
            };
            foreach (AdobePluginItem p in discoveredPlugins)
            {
                allPreset.EnabledEntryKeys.Add(GetPluginUniqueKey(p));
            }
            list.Add(allPreset);

            // 5. User-saved Custom Profiles from disk
            string path = GetCustomProfilesStoragePath();
            if (File.Exists(path))
            {
                try
                {
                    foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        if (string.IsNullOrWhiteSpace(line) || !line.Contains("|")) continue;
                        string[] parts = line.Split('|');
                        if (parts.Length < 2) continue;
                        string pName = parts[0].Trim();
                        string[] keys = parts[1].Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);

                        list.Add(new WorkspaceProfilePreset
                        {
                            Id = "custom_" + pName.ToLowerInvariant(),
                            Name = "⭐ [Cá nhân] " + pName + string.Format(" ({0} Plugin bật)", keys.Length),
                            Description = "Cấu hình nhóm Plugin yêu thích do bạn tự lưu.",
                            IsBuiltIn = false,
                            EnabledEntryKeys = keys.ToList()
                        });
                    }
                }
                catch { }
            }

            return list;
        }

        public static string SaveCustomWorkspaceProfile(string customName, IList<AdobePluginItem> currentPlugins)
        {
            if (string.IsNullOrWhiteSpace(customName))
                throw new InvalidOperationException("Vui lòng nhập tên cho Profile cá nhân (ví dụ: Ca Cưới VIP, Ca Ảnh Thẻ)!");

            string cleanName = customName.Replace("|", "").Replace(";", "").Trim();
            List<string> enabledKeys = currentPlugins
                .Where(p => p.IsEnabled)
                .Select(p => GetPluginUniqueKey(p))
                .ToList();

            string path = GetCustomProfilesStoragePath();
            List<string> keptLines = new List<string>();
            if (File.Exists(path))
            {
                foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    if (string.IsNullOrWhiteSpace(line) || !line.Contains("|")) continue;
                    string existingName = line.Split('|')[0].Trim();
                    if (!string.Equals(existingName, cleanName, StringComparison.OrdinalIgnoreCase))
                        keptLines.Add(line);
                }
            }

            keptLines.Add(cleanName + "|" + string.Join(";", enabledKeys.ToArray()));
            File.WriteAllLines(path, keptLines.ToArray(), Encoding.UTF8);

            return string.Format("⭐ Đã lưu Profile cá nhân [{0}] (ghi nhớ {1} Plugin đang bật) thành công!", cleanName, enabledKeys.Count);
        }

        public static string DeleteCustomWorkspaceProfile(WorkspaceProfilePreset preset)
        {
            if (preset == null || preset.IsBuiltIn)
                throw new InvalidOperationException("Không thể xóa chế độ mặc định của hệ thống.");

            string path = GetCustomProfilesStoragePath();
            if (!File.Exists(path)) return "Không tìm thấy tệp lưu Profile.";

            string targetId = preset.Id;
            List<string> kept = new List<string>();
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (string.IsNullOrWhiteSpace(line) || !line.Contains("|")) continue;
                string name = line.Split('|')[0].Trim();
                if ("custom_" + name.ToLowerInvariant() != targetId)
                    kept.Add(line);
            }
            File.WriteAllLines(path, kept.ToArray(), Encoding.UTF8);
            return "🗑 Đã xóa Profile cá nhân đã chọn.";
        }

        /// <summary>
        /// Batch switches all 30+ plugins to match the chosen Workspace Profile!
        /// Smart UAC coalescing: User-scope moves happen directly in 1ms; ALL Program Files moves are combined into a SINGLE temporary .cmd script so Windows UAC prompts AT MOST ONCE!
        /// </summary>
        public static string ApplyWorkspaceProfile(WorkspaceProfilePreset preset, IList<AdobePluginItem> plugins)
        {
            if (preset == null) throw new ArgumentNullException("preset");

            SystemStatusSummary sys = CleanerEngine.GetSystemStatus();
            if (sys.RunningCreativeApps.Any(a => a.IndexOf("Photoshop", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                throw new InvalidOperationException("Photoshop đang mở! Vui lòng đóng Photoshop trước khi chuyển Chế độ Workspace Profile để không bị khóa tệp Plugin.");
            }

            HashSet<string> shouldEnableSet = new HashSet<string>(preset.EnabledEntryKeys, StringComparer.OrdinalIgnoreCase);

            List<AdobePluginItem> userMoves = new List<AdobePluginItem>();
            List<AdobePluginItem> adminMoves = new List<AdobePluginItem>();

            foreach (AdobePluginItem p in plugins)
            {
                bool targetState = shouldEnableSet.Contains(GetPluginUniqueKey(p));
                if (p.IsEnabled != targetState)
                {
                    if (p.RequiresAdmin) adminMoves.Add(p);
                    else userMoves.Add(p);
                }
            }

            int changedCount = 0;

            // 1. Apply all User-scope (AppData UXP & CEP) moves instantaneously without UAC
            foreach (AdobePluginItem p in userMoves)
            {
                bool targetEnable = !p.IsEnabled;
                string dstParent = targetEnable ? p.ActiveParentDir : p.DisabledParentDir;
                string dstFull = Path.Combine(dstParent, p.EntryName);
                try
                {
                    Directory.CreateDirectory(dstParent);
                    if (p.IsDirectory) Directory.Move(p.CurrentPath, dstFull);
                    else File.Move(p.CurrentPath, dstFull);
                    p.CurrentPath = dstFull;
                    p.IsEnabled = targetEnable;
                    changedCount++;
                }
                catch { }
            }

            // 2. Coalesce ALL System-scope (Program Files CEP / .8bf) moves into ONE elevated batch script (1 single UAC prompt!)
            if (adminMoves.Count > 0)
            {
                string batchPath = Path.Combine(Path.GetTempPath(), "asc_profile_switch_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".cmd");
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("@echo off");
                sb.AppendLine("chcp 65001 >nul");

                foreach (AdobePluginItem p in adminMoves)
                {
                    bool targetEnable = !p.IsEnabled;
                    string dstParent = targetEnable ? p.ActiveParentDir : p.DisabledParentDir;
                    string dstFull = Path.Combine(dstParent, p.EntryName);
                    sb.AppendLine(string.Format("if not exist \"{0}\" mkdir \"{0}\"", dstParent));
                    sb.AppendLine(string.Format("move /Y \"{0}\" \"{1}\" >nul 2>&1", p.CurrentPath, dstFull));
                }

                File.WriteAllText(batchPath, sb.ToString(), new UTF8Encoding(false));
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c \"" + batchPath + "\"")
                    {
                        Verb = "runas",
                        UseShellExecute = true,
                        WindowStyle = ProcessWindowStyle.Hidden
                    };
                    using (Process proc = Process.Start(psi))
                    {
                        if (proc != null) proc.WaitForExit(12000);
                    }
                }
                finally
                {
                    try { File.Delete(batchPath); } catch { }
                }

                // Verify which Program Files plugins moved
                foreach (AdobePluginItem p in adminMoves)
                {
                    bool targetEnable = !p.IsEnabled;
                    string dstParent = targetEnable ? p.ActiveParentDir : p.DisabledParentDir;
                    string dstFull = Path.Combine(dstParent, p.EntryName);
                    if ((p.IsDirectory && Directory.Exists(dstFull)) || (!p.IsDirectory && File.Exists(dstFull)))
                    {
                        p.CurrentPath = dstFull;
                        p.IsEnabled = targetEnable;
                        changedCount++;
                    }
                }
            }

            // 3. Profile-specific bonus optimizations!
            List<string> extras = new List<string>();
            if (preset.Id == "builtin_retouch_studio")
            {
                GearAndPluginService.EnablePlayerDebugModeAllVersions();
                extras.Add("Đã đảm bảo bật mở khóa chữ ký CEP (PlayerDebugMode = 1).");
            }
            else if (preset.Id == "builtin_video_lr_focus")
            {
                int killed;
                long ram;
                CleanerEngine.StopAdobeBackgroundProcesses(out killed, out ram);
                CleanerEngine.ActivateHighPerformancePowerPlan();
                extras.Add(string.Format("Đã đóng {0} tiến trình đồng bộ nền & bật nguồn High Performance.", killed));
            }

            int activeTotal = plugins.Count(x => x.IsEnabled);
            int pausedTotal = plugins.Count(x => !x.IsEnabled);

            return string.Format("🎭 Đã kích hoạt [{0}]!\n\n• Đã chuyển đổi trạng thái {1} mục (Hiện tại: {2} Plugin đang BẬT, {3} Plugin TẠM TẮT).{4}",
                preset.Name,
                changedCount,
                activeTotal,
                pausedTotal,
                extras.Count > 0 ? ("\n• " + string.Join(" ", extras.ToArray())) : "");
        }
    }
}
