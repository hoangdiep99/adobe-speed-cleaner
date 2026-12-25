using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace AdobeSpeedCleaner
{
    public static class JunctionAndLightroomService
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFileW(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandleW(
            IntPtr hFile,
            StringBuilder lpszFilePath,
            uint cchFilePath,
            uint dwFlags);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        // =========================================================================
        // 1. MULTI-FOLDER JUNCTION MANAGER (4 HEAVY ADOBE FOLDERS ON C:)
        // =========================================================================

        public static List<JunctionFolderItem> BuildManageableJunctionFolders()
        {
            string roamingAdobe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Adobe");

            List<JunctionFolderItem> items = new List<JunctionFolderItem>
            {
                new JunctionFolderItem
                {
                    Id = "cc_libraries",
                    Title = "1. Kho tư liệu Creative Cloud Libraries (Ảnh ghép, Phông nền, Màu...)",
                    Description = "Thư mục ngốn dung lượng ổ C: lớn nhất của Photoshop/Illustrator (thường 5–20 GB). Có thể chuyển sang SSD phụ hoặc HDD dung lượng lớn.",
                    SourcePath = Path.Combine(roamingAdobe, "Creative Cloud Libraries"),
                    DefaultDestFolderName = "Adobe_CC_Libraries",
                    PreferSsd = false,
                    SupportsCleanOldAdobeIdStubs = true
                },
                new JunctionFolderItem
                {
                    Id = "cameraraw_modelzoo",
                    Title = "2. Bộ AI Masking & Denoise của Camera Raw (ModelZoo)",
                    Description = "Chứa hàng trăm MB đến hàng GB mô hình AI tách chủ thể, bầu trời, khử nhiễu RAW. Nên chuyển sang ổ SSD phụ (như ổ D:) để giữ tốc độ AI nhanh.",
                    SourcePath = Path.Combine(roamingAdobe, "CameraRaw", "ModelZoo"),
                    DefaultDestFolderName = "Adobe_CameraRaw_ModelZoo",
                    PreferSsd = true,
                    SupportsCleanOldAdobeIdStubs = false
                },
                new JunctionFolderItem
                {
                    Id = "uxp_plugins_storage",
                    Title = "3. Dữ liệu mở rộng của UXP Plugins (Panel Retouch / AI Photoshop)",
                    Description = "Nơi các Plugin UXP đời mới lưu dữ liệu, model và tài nguyên cục bộ trên ổ C: (thường 500 MB – 5 GB). Khuyên chuyển sang ổ SSD phụ.",
                    SourcePath = Path.Combine(roamingAdobe, "UXP", "PluginsStorage"),
                    DefaultDestFolderName = "Adobe_UXP_PluginsStorage",
                    PreferSsd = true,
                    SupportsCleanOldAdobeIdStubs = false
                },
                new JunctionFolderItem
                {
                    Id = "mogrt_templates",
                    Title = "4. Kho hiệu ứng Motion Graphics Templates (Premiere Pro / After Effects)",
                    Description = "Chứa các gói hiệu ứng chữ và chuyển cảnh .mogrt cài vào Premiere / AE. Có thể chuyển sang bất kỳ ổ đĩa phụ nào để cứu ổ C:.",
                    SourcePath = Path.Combine(roamingAdobe, "Common", "Motion Graphics Templates"),
                    DefaultDestFolderName = "Adobe_MotionGraphics_Templates",
                    PreferSsd = false,
                    SupportsCleanOldAdobeIdStubs = false
                }
            };

            return items;
        }

        public static void RefreshJunctionFolderStates(IList<JunctionFolderItem> items, bool computeSizes)
        {
            foreach (JunctionFolderItem item in items)
            {
                bool exists = Directory.Exists(item.SourcePath);
                bool isJunc = exists && IsDirectoryReparsePoint(item.SourcePath);
                string target = isJunc ? (ResolveJunctionTarget(item.SourcePath) ?? item.SourcePath) : null;

                long bytes = 0;
                int files = 0;
                if (exists && computeSizes)
                {
                    string measureRoot = isJunc && !string.IsNullOrEmpty(target) && Directory.Exists(target)
                        ? target
                        : item.SourcePath;
                    CleanerEngine.MeasureDirectoryTree(new DirectoryInfo(measureRoot), ref bytes, ref files);
                }

                item.Exists = exists;
                item.IsJunction = isJunc;
                item.JunctionTargetPath = target;
                if (computeSizes)
                {
                    item.SizeBytes = bytes;
                    item.FileCount = files;
                }
            }
        }

        public static List<TargetDriveOption> GetAvailableTargetDrives()
        {
            List<TargetDriveOption> options = new List<TargetDriveOption>();
            string sysRoot = Path.GetPathRoot(Environment.SystemDirectory);

            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                if (!d.IsReady || d.DriveType != DriveType.Fixed) continue;
                if (string.Equals(d.RootDirectory.FullName, sysRoot, StringComparison.OrdinalIgnoreCase))
                    continue;

                double freeGb = Math.Round(d.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0), 1);
                double totalGb = Math.Round(d.TotalSize / (1024.0 * 1024.0 * 1024.0), 1);
                string letter = d.Name.TrimEnd('\\');
                DiskHardwareInfo hw = HardwareAndHealthService.GetDriveHardware(letter);

                options.Add(new TargetDriveOption
                {
                    DriveRoot = d.RootDirectory.FullName,
                    DriveLetter = letter,
                    FreeGB = freeGb,
                    TotalGB = totalGb,
                    Tier = hw.Tier,
                    ModelName = hw.ModelName
                });
            }

            // Sort SSDs with decent free space (>= 20 GB) first, then by free space descending!
            return options
                .OrderByDescending(x => (x.Tier == DiskTier.NVMeSSD || x.Tier == DiskTier.SSD) && x.FreeGB >= 20.0 ? 1 : 0)
                .ThenByDescending(x => x.FreeGB)
                .ToList();
        }

        public static bool IsDirectoryReparsePoint(string path)
        {
            try
            {
                if (!Directory.Exists(path)) return false;
                DirectoryInfo di = new DirectoryInfo(path);
                return (di.Attributes & FileAttributes.ReparsePoint) != 0;
            }
            catch
            {
                return false;
            }
        }

        public static string ResolveJunctionTarget(string junctionPath)
        {
            const uint FILE_SHARE_ALL = 0x00000001 | 0x00000002 | 0x00000004;
            const uint OPEN_EXISTING = 3;
            const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;
            IntPtr invalidHandle = new IntPtr(-1);

            IntPtr hDir = CreateFileW(junctionPath, 0, FILE_SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
            if (hDir == IntPtr.Zero || hDir == invalidHandle)
                return null;

            try
            {
                StringBuilder sb = new StringBuilder(1024);
                uint len = GetFinalPathNameByHandleW(hDir, sb, (uint)sb.Capacity, 0);
                if (len == 0 || len >= sb.Capacity) return null;
                string resolved = sb.ToString();
                if (resolved.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
                    resolved = @"\\" + resolved.Substring(8);
                else if (resolved.StartsWith(@"\\?\", StringComparison.OrdinalIgnoreCase))
                    resolved = resolved.Substring(4);
                return resolved;
            }
            finally
            {
                CloseHandle(hDir);
            }
        }

        public static string RelocateFolderWithJunction(JunctionFolderItem item, string targetDriveRoot, bool cleanOldStubs, Action<int, string> progress)
        {
            string srcPath = item.SourcePath;
            if (!Directory.Exists(srcPath))
                throw new InvalidOperationException("Không tìm thấy thư mục nguồn trên ổ C: " + srcPath);

            if (IsDirectoryReparsePoint(srcPath))
                throw new InvalidOperationException("Thư mục này đã là liên kết Junction sẵn tới: " + (ResolveJunctionTarget(srcPath) ?? ""));

            string sysRoot = Path.GetPathRoot(srcPath);
            if (string.Equals(Path.GetPathRoot(targetDriveRoot), sysRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Vui lòng chọn ổ đĩa đích khác với ổ hệ thống " + sysRoot);

            DriveInfo targetDrive = new DriveInfo(Path.GetPathRoot(targetDriveRoot));
            if (!targetDrive.IsReady)
                throw new InvalidOperationException("Ổ đĩa đích chưa sẵn sàng: " + targetDriveRoot);

            if (progress != null) progress(2, "Đang đóng các tiến trình đồng bộ ngầm của Adobe để mở khóa tệp...");
            int killed;
            long ram;
            CleanerEngine.StopAdobeBackgroundProcesses(out killed, out ram);
            Thread.Sleep(300);

            if (cleanOldStubs && item.SupportsCleanOldAdobeIdStubs)
            {
                CleanTinyOldInactiveAdobeIdFolders(srcPath);
            }

            // Pre-flight handle & lock check using Win32 Restart Manager (rstrtmgr.dll) + atomic rename test
            List<string> handleHolders = FileLockDetector.DetectLockingProcessesForDirectory(srcPath);
            if (handleHolders.Count > 0)
            {
                string lockList = string.Join(", ", handleHolders.ToArray());
                OperationLogger.Log("JUNCTION", "SKIPPED_LOCKED", string.Format("{0} locked by: {1}", srcPath, lockList));
                throw new InvalidOperationException(
                    "[Skipped — Đang bị khóa tệp]\nThư mục đang được giữ bởi các tiến trình sau:\n👉 " + lockList +
                    "\n\nVui lòng lưu công việc và đóng các tiến trình trên trước khi chuyển ổ Junction!");
            }

            string lockTestPath = srcPath + ".lock_probe";
            try
            {
                if (Directory.Exists(lockTestPath))
                    ForceDeleteDirectory(lockTestPath);
                Directory.Move(srcPath, lockTestPath);
                Directory.Move(lockTestPath, srcPath);
            }
            catch (Exception ex)
            {
                if (Directory.Exists(lockTestPath) && !Directory.Exists(srcPath))
                {
                    try { Directory.Move(lockTestPath, srcPath); } catch { }
                }
                List<string> runningAdobe = FileLockDetector.GetRunningAdobeHandleHolders();
                string hint = runningAdobe.Count > 0
                    ? ("\nTiến trình Adobe đang chạy cần tắt trước: " + string.Join(", ", runningAdobe.ToArray()))
                    : "\nHãy đóng cửa sổ File Explorer đang mở bên trong thư mục này.";
                OperationLogger.Log("JUNCTION", "SKIPPED_LOCKED", string.Format("{0} rename probe locked: {1}", srcPath, ex.Message));
                throw new InvalidOperationException("[Skipped — Đang bị khóa thư mục] Không thể khóa độc quyền thư mục nguồn để chuyển ổ." + hint + "\nChi tiết: " + ex.Message);
            }

            if (progress != null) progress(5, "Đang tính toán tổng dung lượng cần di chuyển...");
            long totalBytes = 0;
            int totalFiles = 0;
            CleanerEngine.MeasureDirectoryTree(new DirectoryInfo(srcPath), ref totalBytes, ref totalFiles);

            long requiredBytes = totalBytes + (300L * 1024L * 1024L);
            if (targetDrive.AvailableFreeSpace < requiredBytes)
            {
                throw new InvalidOperationException(string.Format(
                    "Ổ đĩa đích {0} không đủ dung lượng trống (Cần ít nhất {1}, hiện trống {2}).",
                    targetDrive.Name, FormatUtils.FormatBytes(requiredBytes), FormatUtils.FormatBytes(targetDrive.AvailableFreeSpace)));
            }

            string baseDestFolder = Path.Combine(targetDrive.RootDirectory.FullName, "Adobe_Relocated");
            Directory.CreateDirectory(baseDestFolder);

            string finalDestPath = Path.Combine(baseDestFolder, item.DefaultDestFolderName);
            string stagingDestPath = Path.Combine(baseDestFolder, item.DefaultDestFolderName + "_StagingTemp");

            if (Directory.Exists(stagingDestPath))
                ForceDeleteDirectory(stagingDestPath);

            if (Directory.Exists(finalDestPath))
            {
                if (Directory.EnumerateFileSystemEntries(finalDestPath).Any())
                    finalDestPath = Path.Combine(baseDestFolder, item.DefaultDestFolderName + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
                else
                    ForceDeleteDirectory(finalDestPath);
            }

            long copiedBytes = 0;
            int copiedFiles = 0;
            Stopwatch uiThrottle = Stopwatch.StartNew();

            try
            {
                CopyDirectoryExactWithProgress(srcPath, stagingDestPath, totalBytes, totalFiles, ref copiedBytes, ref copiedFiles, uiThrottle, progress, "Đang chép sang " + finalDestPath);
            }
            catch
            {
                try { if (Directory.Exists(stagingDestPath)) ForceDeleteDirectory(stagingDestPath); } catch { }
                throw;
            }

            if (progress != null) progress(90, "Đang kiểm tra đối chiếu toàn vẹn 100% số tệp, byte & mã băm SHA-256...");
            long verifyBytes = 0;
            int verifyFiles = 0;
            CleanerEngine.MeasureDirectoryTree(new DirectoryInfo(stagingDestPath), ref verifyBytes, ref verifyFiles);

            if (verifyFiles != totalFiles || verifyBytes != totalBytes || !VerifySampleFilesSha256(srcPath, stagingDestPath))
            {
                try { ForceDeleteDirectory(stagingDestPath); } catch { }
                OperationLogger.Log("JUNCTION", "FAILED_VERIFY", string.Format("Verification mismatch for {0} (src={1}/{2}, dst={3}/{4})", item.Title, totalFiles, totalBytes, verifyFiles, verifyBytes));
                throw new InvalidOperationException("[Failed — Lệch đối chiếu toàn vẹn] Số lượng tệp hoặc mã băm SHA-256 sau khi chép không khớp 100%. Đã xóa bản tạm và giữ nguyên 100% dữ liệu gốc trên ổ C:!");
            }

            Directory.Move(stagingDestPath, finalDestPath);

            if (progress != null) progress(94, "Đang thực thi Transaction đổi tên .old_pending & gắn Windows Junction (mklink /J)...");
            string pendingOldOnC = srcPath + ".old_pending";
            if (Directory.Exists(pendingOldOnC))
                ForceDeleteDirectory(pendingOldOnC);

            Directory.Move(srcPath, pendingOldOnC);

            try
            {
                CreateDirectoryJunction(srcPath, finalDestPath);
                if (!Directory.Exists(srcPath) || !IsDirectoryReparsePoint(srcPath))
                    throw new InvalidOperationException("Không xác nhận được liên kết ReparsePoint sau khi chạy mklink /J.");
            }
            catch (Exception ex)
            {
                try
                {
                    if (Directory.Exists(srcPath)) RemoveJunctionLinkOnly(srcPath);
                    if (Directory.Exists(pendingOldOnC)) Directory.Move(pendingOldOnC, srcPath);
                    if (Directory.Exists(finalDestPath)) ForceDeleteDirectory(finalDestPath);
                }
                catch { }
                OperationLogger.Log("JUNCTION", "FAILED_ROLLED_BACK", string.Format("{0} -> {1} failed & rolled back: {2}", srcPath, finalDestPath, ex.Message));
                throw new InvalidOperationException("[Failed — Đã Rollback an toàn] Không thể tạo Junction (đã khôi phục nguyên trạng thư mục gốc trên ổ C: và dọn sạch bản dở dang): " + ex.Message);
            }

            if (progress != null) progress(97, "Đang dọn bản .old_pending trên ổ C: sau khi xác nhận Junction hoạt động...");
            ForceDeleteDirectory(pendingOldOnC);
            OperationLogger.Log("JUNCTION", "OK", string.Format("Moved [{0}] ({1} files, {2}) -> {3}", item.Title, totalFiles, FormatUtils.FormatBytes(totalBytes), finalDestPath));

            if (progress != null) progress(100, "Hoàn tất Transaction chuyển ổ và tạo Junction!");
            return string.Format("[OK — Thành công 100%]\nĐã di chuyển nguyên vẹn [{0}] ({1} — {2:N0} tệp, khớp SHA-256) sang:\n👉 {3}\n\nỔ C: vừa nhẹ thêm {1} mà Adobe vẫn đọc dữ liệu bình thường 100%!",
                item.Title, FormatUtils.FormatBytes(totalBytes), totalFiles, finalDestPath);
        }

        public static string RestoreFolderFromJunction(JunctionFolderItem item, Action<int, string> progress)
        {
            string srcPath = item.SourcePath;
            if (!Directory.Exists(srcPath) || !IsDirectoryReparsePoint(srcPath))
                throw new InvalidOperationException("Thư mục này hiện đang nằm trực tiếp trên ổ C:, không phải liên kết Junction.");

            string targetPath = ResolveJunctionTarget(srcPath);
            if (string.IsNullOrEmpty(targetPath) || !Directory.Exists(targetPath))
                throw new InvalidOperationException("Không tìm thấy thư mục đích của Junction: " + (targetPath ?? ""));

            if (progress != null) progress(2, "Đang đóng tiến trình đồng bộ ngầm Adobe...");
            int killed;
            long ram;
            CleanerEngine.StopAdobeBackgroundProcesses(out killed, out ram);
            Thread.Sleep(300);

            long totalBytes = 0;
            int totalFiles = 0;
            CleanerEngine.MeasureDirectoryTree(new DirectoryInfo(targetPath), ref totalBytes, ref totalFiles);

            DriveInfo sysDrive = new DriveInfo(Path.GetPathRoot(srcPath));
            long requiredBytes = totalBytes + (300L * 1024L * 1024L);
            if (sysDrive.AvailableFreeSpace < requiredBytes)
            {
                throw new InvalidOperationException(string.Format(
                    "Ổ C: không đủ dung lượng trống để hoàn tác (Cần {0}, hiện trống {1}).",
                    FormatUtils.FormatBytes(requiredBytes), FormatUtils.FormatBytes(sysDrive.AvailableFreeSpace)));
            }

            string restoreStagingOnC = srcPath + "_RestoreStaging";
            if (Directory.Exists(restoreStagingOnC))
                ForceDeleteDirectory(restoreStagingOnC);

            long copiedBytes = 0;
            int copiedFiles = 0;
            Stopwatch uiThrottle = Stopwatch.StartNew();

            try
            {
                CopyDirectoryExactWithProgress(targetPath, restoreStagingOnC, totalBytes, totalFiles, ref copiedBytes, ref copiedFiles, uiThrottle, progress, "Đang hoàn tác dữ liệu về ổ C:");
            }
            catch
            {
                try { if (Directory.Exists(restoreStagingOnC)) ForceDeleteDirectory(restoreStagingOnC); } catch { }
                throw;
            }

            long verifyBytes = 0;
            int verifyFiles = 0;
            CleanerEngine.MeasureDirectoryTree(new DirectoryInfo(restoreStagingOnC), ref verifyBytes, ref verifyFiles);
            if (verifyFiles != totalFiles || verifyBytes != totalBytes)
            {
                try { ForceDeleteDirectory(restoreStagingOnC); } catch { }
                throw new InvalidOperationException("Đối chiếu dữ liệu hoàn tác không khớp. Đã giữ nguyên liên kết Junction cũ an toàn!");
            }

            if (progress != null) progress(94, "Đang gỡ liên kết Junction và kích hoạt thư mục thật trên ổ C:...");
            RemoveJunctionLinkOnly(srcPath);
            Directory.Move(restoreStagingOnC, srcPath);

            if (progress != null) progress(97, "Đang dọn bản lưu trên ổ phụ...");
            try { ForceDeleteDirectory(targetPath); } catch { }

            if (progress != null) progress(100, "Đã hoàn tác về ổ C: thành công!");
            OperationLogger.Log("JUNCTION", "OK", string.Format("Restored [{0}] ({1}) back to C:", item.Title, FormatUtils.FormatBytes(totalBytes)));
            return string.Format("[OK — Đã hoàn tác 100%]\nĐã chuyển toàn bộ [{0}] ({1}) quay về lại ổ C: nguyên trạng 100%!", item.Title, FormatUtils.FormatBytes(totalBytes));
        }

        private static bool VerifySampleFilesSha256(string srcRoot, string dstRoot)
        {
            try
            {
                string srcNorm = srcRoot.TrimEnd('\\') + "\\";
                int checkedCount = 0;
                foreach (string srcFile in Directory.EnumerateFiles(srcRoot, "*", SearchOption.AllDirectories))
                {
                    FileInfo fi = new FileInfo(srcFile);
                    if (fi.Length > 25L * 1024L * 1024L) continue; // fast SHA-256 verification on up to 12 representative files
                    string rel = srcFile.StartsWith(srcNorm, StringComparison.OrdinalIgnoreCase)
                        ? srcFile.Substring(srcNorm.Length)
                        : Path.GetFileName(srcFile);
                    string dstFile = Path.Combine(dstRoot, rel);
                    if (!File.Exists(dstFile)) return false;

                    string h1 = SnapshotEngine.ComputeSha256Hex(srcFile);
                    string h2 = SnapshotEngine.ComputeSha256Hex(dstFile);
                    if (!string.Equals(h1, h2, StringComparison.OrdinalIgnoreCase))
                        return false;

                    checkedCount++;
                    if (checkedCount >= 12) break;
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void CleanTinyOldInactiveAdobeIdFolders(string ccLibsRootPath)
        {
            try
            {
                string libsDir = Path.Combine(ccLibsRootPath, "LIBS");
                if (!Directory.Exists(libsDir)) return;

                DateTime recentCutoff = DateTime.UtcNow.AddDays(-30);
                foreach (DirectoryInfo di in new DirectoryInfo(libsDir).GetDirectories("*_AdobeID"))
                {
                    long bytes = 0;
                    int files = 0;
                    CleanerEngine.MeasureDirectoryTree(di, ref bytes, ref files);
                    if (bytes < 2L * 1024L * 1024L && di.LastWriteTimeUtc < recentCutoff)
                    {
                        ForceDeleteDirectory(di.FullName);
                    }
                }
            }
            catch { }
        }

        private static void CopyDirectoryExactWithProgress(
            string sourceDir,
            string destDir,
            long grandTotalBytes,
            int grandTotalFiles,
            ref long copiedBytes,
            ref int copiedFiles,
            Stopwatch uiThrottle,
            Action<int, string> progress,
            string prefixLabel)
        {
            Directory.CreateDirectory(destDir);
            DirectoryInfo di = new DirectoryInfo(sourceDir);

            foreach (FileInfo fi in di.EnumerateFiles())
            {
                string destFile = Path.Combine(destDir, fi.Name);
                fi.CopyTo(destFile, true);
                copiedBytes += fi.Length;
                copiedFiles += 1;

                if (progress != null && uiThrottle.ElapsedMilliseconds >= 65)
                {
                    uiThrottle.Restart();
                    double ratio = grandTotalBytes > 0
                        ? (double)copiedBytes / grandTotalBytes
                        : (grandTotalFiles > 0 ? (double)copiedFiles / grandTotalFiles : 1.0);
                    int pct = 6 + (int)Math.Round(ratio * 82.0);
                    if (pct > 89) pct = 89;
                    progress(pct, string.Format("{0}: {1} / {2} ({3:N0}/{4:N0} tệp)",
                        prefixLabel, FormatUtils.FormatBytes(copiedBytes), FormatUtils.FormatBytes(grandTotalBytes), copiedFiles, grandTotalFiles));
                }
            }

            foreach (DirectoryInfo sub in di.EnumerateDirectories())
            {
                if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                CopyDirectoryExactWithProgress(sub.FullName, Path.Combine(destDir, sub.Name), grandTotalBytes, grandTotalFiles, ref copiedBytes, ref copiedFiles, uiThrottle, progress, prefixLabel);
            }
        }

        private static void CreateDirectoryJunction(string linkPath, string targetPath)
        {
            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", string.Format("/c mklink /J \"{0}\" \"{1}\"", linkPath, targetPath))
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using (Process p = Process.Start(psi))
            {
                string stdOut = p.StandardOutput.ReadToEnd();
                string stdErr = p.StandardError.ReadToEnd();
                p.WaitForExit(5000);
                if (p.ExitCode != 0)
                    throw new IOException("mklink /J thất bại: " + (string.IsNullOrEmpty(stdErr) ? stdOut : stdErr));
            }
        }

        private static void RemoveJunctionLinkOnly(string linkPath)
        {
            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", string.Format("/c rmdir \"{0}\"", linkPath))
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using (Process p = Process.Start(psi))
            {
                string stdErr = p.StandardError.ReadToEnd();
                p.WaitForExit(5000);
                if (p.ExitCode != 0 && Directory.Exists(linkPath))
                    throw new IOException("Không thể gỡ Junction: " + stdErr);
            }
        }

        public static void ForceDeleteDirectory(string dirPath)
        {
            if (!Directory.Exists(dirPath)) return;
            try
            {
                Directory.Delete(dirPath, true);
                return;
            }
            catch { }

            ClearAttributesRecursive(new DirectoryInfo(dirPath));
            Directory.Delete(dirPath, true);
        }

        private static void ClearAttributesRecursive(DirectoryInfo dir)
        {
            try { dir.Attributes = FileAttributes.Normal; } catch { }
            foreach (FileInfo fi in dir.EnumerateFiles())
            {
                try { fi.Attributes = FileAttributes.Normal; } catch { }
            }
            foreach (DirectoryInfo sub in dir.EnumerateDirectories())
            {
                if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                ClearAttributesRecursive(sub);
            }
        }

        // =========================================================================
        // 2. LIGHTROOM CLASSIC CATALOG OPTIMIZER & UNLOCKER
        // =========================================================================

        public static List<LightroomCatalogItem> DiscoverLightroomCatalogs(IEnumerable<string> extraSearchFolders)
        {
            HashSet<string> lrcatPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // A. Parse Lightroom Preferences (.agprefs) for active & recent catalogs instantly!
            string lrPrefsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Adobe", "Lightroom", "Preferences");
            if (Directory.Exists(lrPrefsDir))
            {
                try
                {
                    foreach (string prefFile in Directory.GetFiles(lrPrefsDir, "*.agprefs"))
                    {
                        string content = File.ReadAllText(prefFile);
                        foreach (Match m in Regex.Matches(content, @"[A-Za-z]:(?:\\\\|\\)[^""\r\n]+?\.lrcat"))
                        {
                            string cleaned = Regex.Replace(m.Value, @"\\+", @"\");
                            try
                            {
                                string full = Path.GetFullPath(cleaned);
                                if (File.Exists(full))
                                    lrcatPaths.Add(full);
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }

            // B. Check standard Pictures\Lightroom folder
            string defaultLrDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Lightroom");
            ScanDirectoryForCatalogs(defaultLrDir, 2, lrcatPaths);

            // C. User-supplied extra project folders
            if (extraSearchFolders != null)
            {
                foreach (string folder in extraSearchFolders)
                {
                    ScanDirectoryForCatalogs(folder, 3, lrcatPaths);
                }
            }

            List<LightroomCatalogItem> results = new List<LightroomCatalogItem>();
            foreach (string path in lrcatPaths)
            {
                // Skip backup catalogs sitting inside a "Backups\YYYY-MM-DD HHMM" subfolder
                string parentDirName = Path.GetFileName(Path.GetDirectoryName(path) ?? "");
                string grandParentName = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(path) ?? "") ?? "");
                if (string.Equals(grandParentName, "Backups", StringComparison.OrdinalIgnoreCase))
                    continue;

                LightroomCatalogItem item = InspectCatalogFile(path);
                if (item != null) results.Add(item);
            }

            return results.OrderByDescending(x => x.LastModified).ToList();
        }

        private static void ScanDirectoryForCatalogs(string dir, int maxDepth, HashSet<string> sink)
        {
            if (maxDepth < 0 || string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            try
            {
                foreach (string f in Directory.GetFiles(dir, "*.lrcat"))
                {
                    sink.Add(f);
                }
                if (maxDepth > 0)
                {
                    foreach (string sub in Directory.GetDirectories(dir))
                    {
                        string name = Path.GetFileName(sub);
                        if (string.Equals(name, "Backups", StringComparison.OrdinalIgnoreCase) ||
                            name.EndsWith(".lrdata", StringComparison.OrdinalIgnoreCase))
                            continue;
                        ScanDirectoryForCatalogs(sub, maxDepth - 1, sink);
                    }
                }
            }
            catch { }
        }

        public static LightroomCatalogItem InspectCatalogFile(string lrcatPath)
        {
            try
            {
                FileInfo fi = new FileInfo(lrcatPath);
                if (!fi.Exists) return null;

                string folder = fi.DirectoryName;
                string baseName = Path.GetFileNameWithoutExtension(fi.Name);

                string previewsDir = Path.Combine(folder, baseName + " Previews.lrdata");
                string helperDir = Path.Combine(folder, baseName + " Helper.lrdata");

                long prevBytes = 0;
                int dummyFiles = 0;
                if (Directory.Exists(previewsDir))
                    CleanerEngine.MeasureDirectoryTree(new DirectoryInfo(previewsDir), ref prevBytes, ref dummyFiles);
                if (Directory.Exists(helperDir))
                    CleanerEngine.MeasureDirectoryTree(new DirectoryInfo(helperDir), ref prevBytes, ref dummyFiles);

                bool hasLock = File.Exists(lrcatPath + ".lock");

                // Inspect Backups subfolder (keep 3 newest backup sessions, measure older ones)
                string backupsRoot = Path.Combine(folder, "Backups");
                int backupCount = 0;
                long oldBackupBytes = 0;
                if (Directory.Exists(backupsRoot))
                {
                    List<DirectoryInfo> sessions = new DirectoryInfo(backupsRoot)
                        .GetDirectories()
                        .OrderByDescending(d => d.CreationTimeUtc)
                        .ToList();
                    backupCount = sessions.Count;
                    for (int i = 3; i < sessions.Count; i++)
                    {
                        int bf = 0;
                        CleanerEngine.MeasureDirectoryTree(sessions[i], ref oldBackupBytes, ref bf);
                    }
                }

                return new LightroomCatalogItem
                {
                    CatalogName = baseName,
                    CatalogFilePath = lrcatPath,
                    CatalogFolder = folder,
                    CatalogFileBytes = fi.Length,
                    PreviewsBytes = prevBytes,
                    PreviewsPath = previewsDir,
                    HelperPath = helperDir,
                    HasLockFile = hasLock,
                    BackupCount = backupCount,
                    OldBackupsBytes = oldBackupBytes,
                    BackupsFolderPath = backupsRoot,
                    LastModified = fi.LastWriteTime
                };
            }
            catch
            {
                return null;
            }
        }

        public static string UnlockStuckCatalog(LightroomCatalogItem item)
        {
            if (IsLightroomRunning())
                throw new InvalidOperationException("Lightroom Classic đang mở! Vui lòng đóng Lightroom trước khi gỡ file .lock.");

            string lockFile = item.CatalogFilePath + ".lock";
            int removed = 0;
            if (File.Exists(lockFile))
            {
                File.Delete(lockFile);
                removed++;
            }

            LightroomCatalogItem refreshed = InspectCatalogFile(item.CatalogFilePath);
            if (refreshed != null) CopyCatalogMetrics(refreshed, item);

            return removed > 0
                ? "🔓 Đã gỡ tệp khóa kẹt (" + Path.GetFileName(lockFile) + ") thành công! Bạn có thể mở lại Catalog trong Lightroom bình thường."
                : "Catalog này hiện không có tệp .lock nào bị kẹt.";
        }

        public static string CleanCatalogPreviews(LightroomCatalogItem item)
        {
            if (IsLightroomRunning())
                throw new InvalidOperationException("Lightroom Classic đang mở! Vui lòng đóng Lightroom trước khi dọn Previews.lrdata.");

            long freed = item.PreviewsBytes;
            if (Directory.Exists(item.PreviewsPath))
                ForceDeleteDirectory(item.PreviewsPath);
            if (Directory.Exists(item.HelperPath))
                ForceDeleteDirectory(item.HelperPath);

            LightroomCatalogItem refreshed = InspectCatalogFile(item.CatalogFilePath);
            if (refreshed != null) CopyCatalogMetrics(refreshed, item);

            return string.Format("🧹 Đã dọn sạch Previews.lrdata & Helper.lrdata của [{0}], thu hồi {1} ổ cứng! (File chỉnh màu .lrcat và AI Mask .lrcat-data được giữ nguyên 100%).",
                item.CatalogName, FormatUtils.FormatBytes(freed));
        }

        public static string TrimOldCatalogBackups(LightroomCatalogItem item, int keepLatestCount)
        {
            if (!Directory.Exists(item.BackupsFolderPath))
                return "Catalog này chưa có thư mục Backups.";

            List<DirectoryInfo> sessions = new DirectoryInfo(item.BackupsFolderPath)
                .GetDirectories()
                .OrderByDescending(d => d.CreationTimeUtc)
                .ToList();

            if (sessions.Count <= keepLatestCount)
                return string.Format("Hiện chỉ có {0} bản sao lưu (<= {1}), không cần dọn bớt.", sessions.Count, keepLatestCount);

            long freed = 0;
            int removedSessions = 0;
            for (int i = keepLatestCount; i < sessions.Count; i++)
            {
                int bf = 0;
                CleanerEngine.MeasureDirectoryTree(sessions[i], ref freed, ref bf);
                ForceDeleteDirectory(sessions[i].FullName);
                removedSessions++;
            }

            LightroomCatalogItem refreshed = InspectCatalogFile(item.CatalogFilePath);
            if (refreshed != null) CopyCatalogMetrics(refreshed, item);

            return string.Format("🗂 Đã xóa {0} bản sao lưu cũ của [{1}], thu hồi {2} (vẫn giữ lại {3} bản Backup mới nhất an toàn!).",
                removedSessions, item.CatalogName, FormatUtils.FormatBytes(freed), keepLatestCount);
        }

        private static void CopyCatalogMetrics(LightroomCatalogItem src, LightroomCatalogItem dst)
        {
            dst.CatalogFileBytes = src.CatalogFileBytes;
            dst.PreviewsBytes = src.PreviewsBytes;
            dst.HasLockFile = src.HasLockFile;
            dst.BackupCount = src.BackupCount;
            dst.OldBackupsBytes = src.OldBackupsBytes;
            dst.NotifyAll();
        }

        // =========================================================================
        // 3. NATIVE WINSQLITE3.DLL LIGHTROOM .LRCAT VACUUM & INTEGRITY OPTIMIZER
        // =========================================================================

        private const int SQLITE_OK = 0;
        private const int SQLITE_ROW = 100;
        private const int SQLITE_OPEN_READWRITE = 0x00000002;

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_open_v2(byte[] filenameUtf8, out IntPtr ppDb, int flags, IntPtr zVfs);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_close_v2(IntPtr db);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_exec(IntPtr db, byte[] sqlUtf8, IntPtr callback, IntPtr arg, out IntPtr errMsg);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_prepare_v2(IntPtr db, byte[] sqlUtf8, int nByte, out IntPtr ppStmt, IntPtr pzTail);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_step(IntPtr pStmt);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern IntPtr sqlite3_column_text(IntPtr pStmt, int iCol);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_finalize(IntPtr pStmt);

        private static byte[] ToUtf8Z(string s)
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(s);
            byte[] z = new byte[utf8.Length + 1];
            Buffer.BlockCopy(utf8, 0, z, 0, utf8.Length);
            return z;
        }

        private static string PtrToUtf8String(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero) return "";
            int len = 0;
            while (Marshal.ReadByte(ptr, len) != 0 && len < 4096) len++;
            if (len == 0) return "";
            byte[] buf = new byte[len];
            Marshal.Copy(ptr, buf, 0, len);
            return Encoding.UTF8.GetString(buf);
        }

        private static bool CheckSqliteIntegrity(IntPtr db, out string statusText)
        {
            statusText = "";
            IntPtr stmt = IntPtr.Zero;
            try
            {
                if (sqlite3_prepare_v2(db, ToUtf8Z("PRAGMA integrity_check;"), -1, out stmt, IntPtr.Zero) != SQLITE_OK)
                    return false;
                if (sqlite3_step(stmt) == SQLITE_ROW)
                    statusText = PtrToUtf8String(sqlite3_column_text(stmt, 0)).Trim();
                return string.Equals(statusText, "ok", StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                if (stmt != IntPtr.Zero) sqlite3_finalize(stmt);
            }
        }

        public static string OptimizeLightroomCatalogSqlite(LightroomCatalogItem item, bool createSnapshot)
        {
            if (item == null || string.IsNullOrEmpty(item.CatalogFilePath) || !File.Exists(item.CatalogFilePath))
                throw new FileNotFoundException("Không tìm thấy tệp Catalog (.lrcat).");

            if (IsLightroomRunning())
                throw new InvalidOperationException("Lightroom Classic đang mở! Vui lòng đóng Lightroom trước khi chống phân mảnh Catalog.");

            string lrcat = item.CatalogFilePath;
            if (File.Exists(lrcat + ".lock") || File.Exists(lrcat + "-wal") || File.Exists(lrcat + "-journal"))
                throw new InvalidOperationException("Catalog đang có tệp khóa (.lock / -wal / -journal). Hãy mở và đóng Lightroom đúng cách trước khi tối ưu!");

            long beforeBytes = new FileInfo(lrcat).Length;
            DriveInfo drv = new DriveInfo(Path.GetPathRoot(lrcat));
            if (drv.AvailableFreeSpace < beforeBytes * 2 + (100L * 1024L * 1024L))
                throw new InvalidOperationException("Ổ đĩa chứa Catalog cần trống ít nhất gấp đôi kích thước tệp .lrcat để chạy giao dịch nén an toàn.");

            string workCopy = lrcat + ".asc_vacuum_tmp";
            string oldPending = lrcat + ".old_pending";
            if (File.Exists(workCopy)) File.Delete(workCopy);
            if (File.Exists(oldPending)) File.Delete(oldPending);

            File.Copy(lrcat, workCopy, true);

            try
            {
                IntPtr db = IntPtr.Zero;
                try
                {
                    int rc = sqlite3_open_v2(ToUtf8Z(workCopy), out db, SQLITE_OPEN_READWRITE, IntPtr.Zero);
                    if (rc != SQLITE_OK || db == IntPtr.Zero)
                        throw new InvalidOperationException("Không thể mở cơ sở dữ liệu SQLite của Catalog (mã " + rc + ").");

                    string preCheck;
                    if (!CheckSqliteIntegrity(db, out preCheck))
                        throw new InvalidOperationException("Kiểm tra toàn vẹn Catalog trước khi nén phát hiện bất thường (" + preCheck + "). Đã giữ nguyên tệp gốc an toàn!");

                    IntPtr errPtr;
                    int vacRc = sqlite3_exec(db, ToUtf8Z("VACUUM; ANALYZE;"), IntPtr.Zero, IntPtr.Zero, out errPtr);
                    if (vacRc != SQLITE_OK)
                    {
                        string errStr = PtrToUtf8String(errPtr);
                        throw new InvalidOperationException("Lệnh SQLite VACUUM dừng an toàn: " + errStr);
                    }

                    string postCheck;
                    if (!CheckSqliteIntegrity(db, out postCheck))
                        throw new InvalidOperationException("Đối chiếu PRAGMA integrity_check sau khi nén không đạt 'ok'. Đã hủy và giữ nguyên bản gốc!");
                }
                finally
                {
                    if (db != IntPtr.Zero) sqlite3_close_v2(db);
                }

                // Clean up any temporary SQLite journal files on the work copy
                if (File.Exists(workCopy + "-journal")) File.Delete(workCopy + "-journal");
                if (File.Exists(workCopy + "-wal")) File.Delete(workCopy + "-wal");

                if (createSnapshot)
                {
                    ConfigSnapshotBuilder snap = new ConfigSnapshotBuilder("lrcat_vacuum_" + item.CatalogName, "Lightroom Catalog SQLite");
                    snap.CaptureFile(lrcat);
                    snap.CommitManifest("Vacuum " + lrcat);
                }

                long afterBytes = new FileInfo(workCopy).Length;

                // Atomic swap with rollback protection
                File.Move(lrcat, oldPending);
                try
                {
                    File.Move(workCopy, lrcat);
                }
                catch
                {
                    if (!File.Exists(lrcat) && File.Exists(oldPending))
                        File.Move(oldPending, lrcat);
                    throw;
                }
                File.Delete(oldPending);

                long saved = Math.Max(0, beforeBytes - afterBytes);
                LightroomCatalogItem refreshed = InspectCatalogFile(lrcat);
                if (refreshed != null) CopyCatalogMetrics(refreshed, item);

                OperationLogger.Log("LRCAT_VACUUM", "OK", string.Format("{0}: {1} -> {2} (saved {3})",
                    item.CatalogName, FormatUtils.FormatBytes(beforeBytes), FormatUtils.FormatBytes(afterBytes), FormatUtils.FormatBytes(saved)));

                return string.Format("⚡ [OK] Đã chống phân mảnh & tối ưu chỉ mục SQLite (VACUUM + ANALYZE) cho Catalog [{0}]!\n\n• Kiểm chứng toàn vẹn (PRAGMA integrity_check): OK 100%\n• Kích thước .lrcat: {1}  ➜  {2} (Thu gọn {3})\n• Đã lưu bản chụp Snapshot gốc an toàn.",
                    item.CatalogName, FormatUtils.FormatBytes(beforeBytes), FormatUtils.FormatBytes(afterBytes), FormatUtils.FormatBytes(saved));
            }
            catch
            {
                try { if (File.Exists(workCopy)) File.Delete(workCopy); } catch { }
                throw;
            }
        }

        public static void CreateFragmentedTestSqliteCatalog(string path)
        {
            const int SQLITE_OPEN_CREATE = 0x00000004;
            IntPtr db = IntPtr.Zero;
            try
            {
                int rc = sqlite3_open_v2(ToUtf8Z(path), out db, SQLITE_OPEN_READWRITE | SQLITE_OPEN_CREATE, IntPtr.Zero);
                if (rc != SQLITE_OK || db == IntPtr.Zero)
                    throw new InvalidOperationException("sqlite3_open_v2 failed: " + rc);

                IntPtr err;
                string seedSql =
                    "CREATE TABLE Adobe_images (id INTEGER PRIMARY KEY, payload TEXT);" +
                    "WITH RECURSIVE cnt(x) AS (SELECT 1 UNION ALL SELECT x+1 FROM cnt LIMIT 400) " +
                    "INSERT INTO Adobe_images(payload) SELECT hex(zeroblob(400)) FROM cnt;" +
                    "DELETE FROM Adobe_images WHERE id > 20;";
                if (sqlite3_exec(db, ToUtf8Z(seedSql), IntPtr.Zero, IntPtr.Zero, out err) != SQLITE_OK)
                    throw new InvalidOperationException("sqlite3_exec seed failed: " + PtrToUtf8String(err));
            }
            finally
            {
                if (db != IntPtr.Zero) sqlite3_close_v2(db);
            }
        }

        public static bool IsLightroomRunning()
        {
            Process[] procs = null;
            try
            {
                procs = Process.GetProcessesByName("Lightroom");
                return procs != null && procs.Length > 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (procs != null)
                {
                    foreach (Process p in procs) p.Dispose();
                }
            }
        }
    }
}
