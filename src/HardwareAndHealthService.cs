using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace AdobeSpeedCleaner
{
    public static class HardwareAndHealthService
    {
        private static Dictionary<string, DiskHardwareInfo> _cachedDiskMap;
        private static readonly object _diskMapLock = new object();

        public const string ScheduledTaskName = "AdobeSpeedCleaner_WeeklyAutoClean";

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private class MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
            public MEMORYSTATUSEX()
            {
                this.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        public static Dictionary<string, DiskHardwareInfo> GetDriveHardwareMap(bool forceRefresh)
        {
            lock (_diskMapLock)
            {
                if (_cachedDiskMap != null && !forceRefresh)
                    return _cachedDiskMap;

                Dictionary<string, DiskHardwareInfo> map = new Dictionary<string, DiskHardwareInfo>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    // Query MSFT_PhysicalDisk & MSFT_Partition in root\Microsoft\Windows\Storage
                    Dictionary<int, DiskHardwareInfo> diskByNumber = new Dictionary<int, DiskHardwareInfo>();
                    ManagementScope scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
                    scope.Connect();

                    using (ManagementObjectSearcher diskSearcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT DeviceId, FriendlyName, MediaType, BusType FROM MSFT_PhysicalDisk")))
                    {
                        foreach (ManagementObject mo in diskSearcher.Get())
                        {
                            int devId;
                            if (int.TryParse(Convert.ToString(mo["DeviceId"] ?? ""), out devId))
                            {
                                ushort mediaType = 0;
                                ushort busType = 0;
                                ushort.TryParse(Convert.ToString(mo["MediaType"] ?? "0"), out mediaType);
                                ushort.TryParse(Convert.ToString(mo["BusType"] ?? "0"), out busType);

                                DiskTier tier = DiskTier.Unknown;
                                if (mediaType == 4)
                                    tier = (busType == 17) ? DiskTier.NVMeSSD : DiskTier.SSD;
                                else if (mediaType == 3)
                                    tier = DiskTier.HDD;
                                else if (busType == 17)
                                    tier = DiskTier.NVMeSSD;

                                diskByNumber[devId] = new DiskHardwareInfo
                                {
                                    ModelName = Convert.ToString(mo["FriendlyName"] ?? "").Trim(),
                                    Tier = tier
                                };
                            }
                        }
                    }

                    using (ManagementObjectSearcher partSearcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT DiskNumber, DriveLetter FROM MSFT_Partition")))
                    {
                        foreach (ManagementObject mo in partSearcher.Get())
                        {
                            object dlObj = mo["DriveLetter"];
                            if (dlObj == null) continue;
                            char dlChar = Convert.ToChar(dlObj);
                            if (!char.IsLetter(dlChar)) continue;

                            int diskNum;
                            if (int.TryParse(Convert.ToString(mo["DiskNumber"] ?? ""), out diskNum))
                            {
                                DiskHardwareInfo phys;
                                if (diskByNumber.TryGetValue(diskNum, out phys))
                                {
                                    string key = char.ToUpperInvariant(dlChar) + ":";
                                    map[key] = new DiskHardwareInfo
                                    {
                                        DriveLetter = key,
                                        ModelName = phys.ModelName,
                                        Tier = phys.Tier
                                    };
                                }
                            }
                        }
                    }
                }
                catch { }

                _cachedDiskMap = map;
                return map;
            }
        }

        public static DiskHardwareInfo GetDriveHardware(string driveNameOrRoot)
        {
            if (string.IsNullOrEmpty(driveNameOrRoot))
                return new DiskHardwareInfo { DriveLetter = "", Tier = DiskTier.Unknown, ModelName = "" };

            string letter = driveNameOrRoot.Substring(0, 1).ToUpperInvariant() + ":";
            Dictionary<string, DiskHardwareInfo> map = GetDriveHardwareMap(false);
            DiskHardwareInfo info;
            if (map.TryGetValue(letter, out info))
                return info;

            return new DiskHardwareInfo { DriveLetter = letter, Tier = DiskTier.Unknown, ModelName = "" };
        }

        public static void GetPhysicalRamStats(out double totalRamGB, out double availRamGB, out uint memoryLoadPct)
        {
            totalRamGB = 0;
            availRamGB = 0;
            memoryLoadPct = 0;
            try
            {
                MEMORYSTATUSEX mem = new MEMORYSTATUSEX();
                if (GlobalMemoryStatusEx(mem))
                {
                    totalRamGB = Math.Round(mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0), 1);
                    availRamGB = Math.Round(mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0), 1);
                    memoryLoadPct = mem.dwMemoryLoad;
                }
            }
            catch { }
        }

        public static List<HealthCheckItem> RunAdobeHealthDiagnostics(SystemStatusSummary sysStatus)
        {
            List<HealthCheckItem> list = new List<HealthCheckItem>();

            // 1. GPU & NVIDIA Driver Version Diagnostic
            list.Add(BuildGpuDiagnostic());

            // 2. SSD NVMe vs HDD Scratch Disk Topology Diagnostic
            list.Add(BuildStorageDiagnostic());

            // 3. Physical RAM & Windows Pagefile (Virtual Memory) Diagnostic
            list.Add(BuildMemoryAndPagefileDiagnostic());

            // 4. Windows Power Plan & Background Adobe Startup Diagnostic
            bool perfGood = sysStatus.IsHighPerformancePlan && !sysStatus.IsAdobeStartupEnabled;
            list.Add(new HealthCheckItem
            {
                Title = "⚡ Nguồn CPU & Tiến trình khởi động cùng Windows",
                StatusBadge = perfGood ? "✔ ĐÃ TỐI ƯU MƯỢT" : "CÓ THỂ TỐI ƯU THÊM",
                BadgeBg = perfGood ? "#064E3B" : "#1E3A8A",
                BadgeFg = perfGood ? "#34D399" : "#93C5FD",
                Detail = string.Format("Chế độ nguồn: {0}  |  Creative Cloud tự chạy khi mở máy: {1}  |  RAM ngầm Adobe hiện tại: {2}",
                    sysStatus.CurrentPowerPlanName,
                    sysStatus.IsAdobeStartupEnabled ? "Đang BẬT (Nên tắt để nhẹ máy)" : "Đã TẮT (Tốt)",
                    FormatUtils.FormatBytes(sysStatus.RunningBgRamBytes))
            });

            return list;
        }

        private static HealthCheckItem BuildGpuDiagnostic()
        {
            string gpuName = "Chưa xác định";
            string rawVer = "";
            string drvDate = "";

            try
            {
                using (RegistryKey baseKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}", false))
                {
                    if (baseKey != null)
                    {
                        foreach (string subName in baseKey.GetSubKeyNames())
                        {
                            if (subName.Length != 4 || !char.IsDigit(subName[0])) continue;
                            using (RegistryKey sub = baseKey.OpenSubKey(subName, false))
                            {
                                if (sub == null) continue;
                                string desc = Convert.ToString(sub.GetValue("DriverDesc") ?? "");
                                if (string.IsNullOrEmpty(desc)) continue;

                                gpuName = desc;
                                rawVer = Convert.ToString(sub.GetValue("DriverVersion") ?? "");
                                drvDate = Convert.ToString(sub.GetValue("DriverDate") ?? "");
                                // Prefer discrete NVIDIA / AMD GPU if multiple adapters exist
                                if (desc.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    desc.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    break;
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            string prettyVer = rawVer;
            if (gpuName.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 && !string.IsNullOrEmpty(rawVer))
            {
                string digitsOnly = new string(rawVer.Where(char.IsDigit).ToArray());
                if (digitsOnly.Length >= 5)
                {
                    string last5 = digitsOnly.Substring(digitsOnly.Length - 5);
                    prettyVer = string.Format("NVIDIA {0}.{1} (WDDM {2})", last5.Substring(0, 3), last5.Substring(3, 2), rawVer);
                }
            }

            bool hasDiscrete = gpuName.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 ||
                               gpuName.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                               gpuName.IndexOf("Arc", StringComparison.OrdinalIgnoreCase) >= 0;

            return new HealthCheckItem
            {
                Title = "🎮 Card Đồ Họa (GPU Acceleration) & Driver",
                StatusBadge = hasDiscrete ? "✔ GPU RỜI MẠNH MẼ" : "GPU TÍCH HỢP",
                BadgeBg = hasDiscrete ? "#064E3B" : "#3F2E18",
                BadgeFg = hasDiscrete ? "#34D399" : "#FBBF24",
                Detail = string.Format("{0}  •  Phiên bản: {1}{2}. Khuyên dùng bản NVIDIA Studio Driver và bật GPU Acceleration (CUDA) trong Photoshop / Premiere.",
                    gpuName,
                    string.IsNullOrEmpty(prettyVer) ? "Mặc định" : prettyVer,
                    string.IsNullOrEmpty(drvDate) ? "" : (" (Ngày: " + drvDate + ")"))
            };
        }

        private static HealthCheckItem BuildStorageDiagnostic()
        {
            Dictionary<string, DiskHardwareInfo> map = GetDriveHardwareMap(false);
            List<string> ssdList = new List<string>();
            List<string> hddList = new List<string>();

            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                if (!d.IsReady || d.DriveType != DriveType.Fixed) continue;
                string letter = d.Name.TrimEnd('\\');
                double freeGb = Math.Round(d.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0), 1);
                DiskHardwareInfo hw = GetDriveHardware(letter);

                if (hw.IsSolidState)
                    ssdList.Add(string.Format("{0} [{1}, trống {2:0.0} GB]", letter, hw.TierTag, freeGb));
                else if (hw.Tier == DiskTier.HDD)
                    hddList.Add(letter);
            }

            DiskHardwareInfo sysHw = GetDriveHardware(Environment.SystemDirectory);
            bool cIsSsd = sysHw.IsSolidState;

            string detail = string.Format("Ổ SSD tốc độ cao: {0}.{1}",
                ssdList.Count > 0 ? string.Join(", ", ssdList.ToArray()) : "Không xác định",
                hddList.Count > 0
                    ? string.Format("  ⚠ Phát hiện các phân vùng ổ HDD cơ ({0}): Tuyệt đối KHÔNG đặt Scratch Disk hoặc Media Cache vào các ổ cơ này vì sẽ gây đơ lag nặng!", string.Join(", ", hddList.ToArray()))
                    : " Toàn bộ ổ cứng đều là SSD tối ưu.");

            return new HealthCheckItem
            {
                Title = "💿 Phân Tích Kiến Trúc Ổ Cứng (NVMe SSD vs HDD Cơ)",
                StatusBadge = cIsSsd ? "✔ ĐÃ NHẬN DIỆN SSD / HDD" : "⚠ CẢNH BÁO Ổ ĐĨA",
                BadgeBg = cIsSsd ? "#064E3B" : "#451A1A",
                BadgeFg = cIsSsd ? "#34D399" : "#F87171",
                Detail = detail
            };
        }

        private static HealthCheckItem BuildMemoryAndPagefileDiagnostic()
        {
            double totalGb, availGb;
            uint loadPct;
            GetPhysicalRamStats(out totalGb, out availGb, out loadPct);

            bool hasPagefile = true;
            string pagefileCfg = "Tự động bởi Windows (System Managed — Khuyên dùng)";
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", false))
                {
                    if (key != null)
                    {
                        string[] pf = key.GetValue("PagingFiles") as string[];
                        if (pf == null || pf.Length == 0 || (pf.Length == 1 && string.IsNullOrWhiteSpace(pf[0])))
                        {
                            hasPagefile = false;
                            pagefileCfg = "⚠ ĐANG TẮT PAGEFILE (RAM ẢO)! Rất dễ làm Photoshop / After Effects văng ngang (Crash Out of Memory).";
                        }
                        else if (pf[0].IndexOf("?:\\pagefile.sys", StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            pagefileCfg = "Tùy chỉnh thủ công (" + string.Join("; ", pf) + ")";
                        }
                    }
                }
            }
            catch { }

            bool ok = hasPagefile && totalGb >= 15.0;
            return new HealthCheckItem
            {
                Title = "🧠 Bộ Nhớ RAM Vật Lý & Windows Pagefile (RAM Ảo)",
                StatusBadge = !hasPagefile ? "⚠ ĐANG TẮT RAM ẢO" : (ok ? "✔ ĐỦ RAM & PAGEFILE" : "RAM HƠI THẤP"),
                BadgeBg = !hasPagefile ? "#451A1A" : (ok ? "#064E3B" : "#3F2E18"),
                BadgeFg = !hasPagefile ? "#F87171" : (ok ? "#34D399" : "#FBBF24"),
                Detail = string.Format("Tổng RAM: {0:0.0} GB (Đang trống {1:0.0} GB — Mức dùng {2}%)  •  Pagefile: {3}",
                    totalGb, availGb, loadPct, pagefileCfg)
            };
        }

        /// <summary>
        /// Studio Turbo Mode: One-click pre-work optimization (closes background bloat, activates High Performance power plan, cleans quick temp logs, optionally elevates to pause Adobe background update/telemetry services).
        /// </summary>
        public static string RunStudioTurboMode(bool alsoStopWindowsServicesAdmin)
        {
            List<string> steps = new List<string>();

            // 1. Kill Adobe background bloat processes
            int killed;
            long ramFreed;
            CleanerEngine.StopAdobeBackgroundProcesses(out killed, out ramFreed);
            steps.Add(killed > 0
                ? string.Format("• Đã đóng {0} tiến trình ngầm Adobe (giải phóng ~{1} RAM).", killed, FormatUtils.FormatBytes(ramFreed))
                : "• Tiến trình ngầm Adobe: Đã sạch sẵn (0 MB RAM thừa).");

            // 2. Quick clean %TEMP%\Adobe & cep_cache
            long tempFreed = 0;
            int tempDeleted = 0;
            int tempLocked = 0;
            string tempDir = Path.GetTempPath().TrimEnd('\\');
            CleanerEngine.QuickCleanDirectory(Path.Combine(tempDir, "Adobe"), ref tempFreed, ref tempDeleted, ref tempLocked);
            CleanerEngine.QuickCleanDirectory(Path.Combine(tempDir, "cep_cache"), ref tempFreed, ref tempDeleted, ref tempLocked);
            if (tempDeleted > 0)
            {
                steps.Add(string.Format("• Đã dọn tức thì {0} ({1} tệp tạm) trong Temp\\Adobe & cep_cache.", FormatUtils.FormatBytes(tempFreed), tempDeleted));
            }

            // 3. Switch to High Performance Power Plan
            CleanerEngine.ActivateHighPerformancePowerPlan();
            steps.Add("• Đã kích hoạt xung nhịp CPU tối đa (High Performance Power Plan).");

            // 4. Optional: Pause Adobe background Windows Services via elevated cmd
            if (alsoStopWindowsServicesAdmin)
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo("cmd.exe",
                        "/c net stop AdobeUpdateService & net stop AGMService & net stop AGSService & net stop AdobeARMservice")
                    {
                        Verb = "runas",
                        UseShellExecute = true,
                        WindowStyle = ProcessWindowStyle.Hidden
                    };
                    using (Process p = Process.Start(psi))
                    {
                        if (p != null) p.WaitForExit(8000);
                    }
                    steps.Add("• Đã tạm dừng các Windows Services cập nhật/telemetry ngầm của Adobe (AGS, AGM, AdobeUpdate).");
                }
                catch
                {
                    steps.Add("• Bỏ qua bước tạm dừng Windows Services (bạn đã hủy hộp thoại UAC Admin).");
                }
            }

            // 5. Force .NET GC cleanup
            GC.Collect();
            GC.WaitForPendingFinalizers();

            return "🚀 ĐÃ BẬT CHẾ ĐỘ STUDIO TURBO MODE THÀNH CÔNG!\n\n" + string.Join("\n", steps.ToArray()) +
                   "\n\nMáy đã sẵn sàng dồn tối đa RAM & CPU cho Photoshop / Lightroom / Premiere!";
        }

        // =========================================================================
        // WEEKLY AUTO-CLEAN SCHEDULER (WINDOWS TASK SCHEDULER, NO CONSOLE POPUP)
        // =========================================================================

        public static bool IsWeeklyAutoCleanScheduled()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("schtasks.exe", string.Format("/Query /TN \"{0}\"", ScheduledTaskName))
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (Process p = Process.Start(psi))
                {
                    p.WaitForExit(2500);
                    return p.ExitCode == 0;
                }
            }
            catch
            {
                return false;
            }
        }

        public static string SetWeeklyAutoCleanSchedule(bool enable, string exePath)
        {
            try
            {
                if (enable)
                {
                    string tr = string.Format("\\\"{0}\\\" --auto-clean-if-idle", exePath);
                    string args = string.Format("/Create /SC WEEKLY /D SUN /ST 12:00 /TN \"{0}\" /TR \"{1}\" /F", ScheduledTaskName, tr);
                    ProcessStartInfo psi = new ProcessStartInfo("schtasks.exe", args)
                    {
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    using (Process p = Process.Start(psi))
                    {
                        string err = p.StandardError.ReadToEnd();
                        p.WaitForExit(4000);
                        if (p.ExitCode != 0)
                            return "Không thể tạo lịch tự động: " + err.Trim();
                    }
                    return "✔ Đã bật lịch tự động dọn Cache an toàn vào 12:00 trưa Chủ Nhật hàng tuần (Chạy ẩn 100%, tự động bỏ qua nếu bạn đang mở ứng dụng Adobe!).";
                }
                else
                {
                    ProcessStartInfo psi = new ProcessStartInfo("schtasks.exe", string.Format("/Delete /TN \"{0}\" /F", ScheduledTaskName))
                    {
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    using (Process p = Process.Start(psi))
                    {
                        p.WaitForExit(4000);
                    }
                    return "Đã tắt lịch tự động dọn Cache hàng tuần.";
                }
            }
            catch (Exception ex)
            {
                return "Lỗi Task Scheduler: " + ex.Message;
            }
        }

        public static string GetAutoCleanLogPath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AdobeSpeedCleaner");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "autoclean_history.log");
        }

        public static string GetLastAutoCleanSummary()
        {
            try
            {
                string logFile = GetAutoCleanLogPath();
                if (!File.Exists(logFile)) return "Chưa có phiên tự dọn ngầm nào.";
                string[] lines = File.ReadAllLines(logFile);
                for (int i = lines.Length - 1; i >= 0; i--)
                {
                    if (!string.IsNullOrWhiteSpace(lines[i])) return lines[i].Trim();
                }
            }
            catch { }
            return "Chưa có phiên tự dọn ngầm nào.";
        }
    }
}
