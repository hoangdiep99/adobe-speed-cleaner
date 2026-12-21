using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AdobeSpeedCleaner
{
    public enum SafePatchStatus
    {
        Success,
        AlreadyOptimal,
        SkippedSchemaMismatch,
        FailedIo
    }

    public class RegistrySnapshotEntry
    {
        public string SubKey { get; set; }
        public string ValueName { get; set; }
        public bool ExistedBefore { get; set; }
        public string ValueKind { get; set; }
        public string OldValue { get; set; }
    }

    public class FileSnapshotEntry
    {
        public string OriginalPath { get; set; }
        public string BackupFileName { get; set; }
        public bool ExistedBefore { get; set; }
        public string Sha256Before { get; set; }
    }

    public class ConfigSnapshotBuilder
    {
        public string FindingId { get; private set; }
        public string AppLabel { get; private set; }
        public string SnapshotDir { get; private set; }
        private readonly List<FileSnapshotEntry> _files = new List<FileSnapshotEntry>();
        private readonly List<RegistrySnapshotEntry> _regs = new List<RegistrySnapshotEntry>();

        public ConfigSnapshotBuilder(string findingId, string appLabel)
        {
            FindingId = SanitizeId(findingId);
            AppLabel = appLabel ?? "Adobe";
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
            SnapshotDir = Path.Combine(SnapshotEngine.GetSnapshotRootDirectory(), stamp + "_" + FindingId);
            Directory.CreateDirectory(SnapshotDir);
            Directory.CreateDirectory(Path.Combine(SnapshotDir, "files"));
        }

        private static string SanitizeId(string id)
        {
            if (string.IsNullOrEmpty(id)) return "general";
            StringBuilder sb = new StringBuilder(id.Length);
            foreach (char c in id)
            {
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-') sb.Append(c);
                else sb.Append('_');
            }
            return sb.ToString();
        }

        public void CaptureFile(string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return;
            bool exists = File.Exists(filePath);
            string backupName = string.Format("{0:D2}_{1}", _files.Count + 1, Path.GetFileName(filePath));
            string sha = "";

            if (exists)
            {
                string dst = Path.Combine(SnapshotDir, "files", backupName);
                File.Copy(filePath, dst, true);
                sha = SnapshotEngine.ComputeSha256Hex(dst);
            }

            _files.Add(new FileSnapshotEntry
            {
                OriginalPath = filePath,
                BackupFileName = exists ? backupName : "",
                ExistedBefore = exists,
                Sha256Before = sha
            });
        }

        public void CaptureHkcuValue(string subKeyPath, string valueName)
        {
            bool existed = false;
            string kindStr = "String";
            string oldValStr = "";

            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(subKeyPath, false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue(valueName, null);
                        if (val != null)
                        {
                            existed = true;
                            RegistryValueKind kind = key.GetValueKind(valueName);
                            kindStr = kind.ToString();
                            oldValStr = Convert.ToString(val);
                        }
                    }
                }
            }
            catch { }

            _regs.Add(new RegistrySnapshotEntry
            {
                SubKey = subKeyPath,
                ValueName = valueName,
                ExistedBefore = existed,
                ValueKind = kindStr,
                OldValue = oldValStr
            });
        }

        public string CommitManifest(string summaryNote)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine(string.Format("  \"schema_version\": \"2.7.0\","));
            sb.AppendLine(string.Format("  \"timestamp_local\": \"{0:yyyy-MM-dd HH:mm:ss}\",", DateTime.Now));
            sb.AppendLine(string.Format("  \"timestamp_utc\": \"{0:yyyy-MM-ddTHH:mm:ssZ}\",", DateTime.UtcNow));
            sb.AppendLine(string.Format("  \"finding_id\": \"{0}\",", EscapeJson(FindingId)));
            sb.AppendLine(string.Format("  \"raw_finding_id\": \"{0}\",", EscapeJson(summaryNote ?? FindingId)));
            sb.AppendLine(string.Format("  \"app_label\": \"{0}\",", EscapeJson(AppLabel)));
            sb.AppendLine("  \"files\": [");
            for (int i = 0; i < _files.Count; i++)
            {
                FileSnapshotEntry f = _files[i];
                sb.Append(string.Format("    {{\"original_path\":\"{0}\",\"backup_file\":\"{1}\",\"existed_before\":{2},\"sha256_before\":\"{3}\"}}",
                    EscapeJson(f.OriginalPath), EscapeJson(f.BackupFileName), f.ExistedBefore ? "true" : "false", EscapeJson(f.Sha256Before)));
                sb.AppendLine(i + 1 < _files.Count ? "," : "");
            }
            sb.AppendLine("  ],");
            sb.AppendLine("  \"registry\": [");
            for (int i = 0; i < _regs.Count; i++)
            {
                RegistrySnapshotEntry r = _regs[i];
                sb.Append(string.Format("    {{\"hive\":\"HKCU\",\"sub_key\":\"{0}\",\"value_name\":\"{1}\",\"existed_before\":{2},\"value_kind\":\"{3}\",\"old_value\":\"{4}\"}}",
                    EscapeJson(r.SubKey), EscapeJson(r.ValueName), r.ExistedBefore ? "true" : "false", EscapeJson(r.ValueKind), EscapeJson(r.OldValue)));
                sb.AppendLine(i + 1 < _regs.Count ? "," : "");
            }
            sb.AppendLine("  ]");
            sb.AppendLine("}");

            string manifestPath = Path.Combine(SnapshotDir, "manifest.json");
            File.WriteAllText(manifestPath, sb.ToString(), Encoding.UTF8);
            OperationLogger.Log("SNAPSHOT", "OK", string.Format("Created snapshot [{0}] at {1}", FindingId, SnapshotDir));
            return SnapshotDir;
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", " ");
        }
    }

    public static class SnapshotEngine
    {
        public static string CustomSnapshotRoot { get; set; }

        public static string GetSnapshotRootDirectory()
        {
            string root = !string.IsNullOrWhiteSpace(CustomSnapshotRoot)
                ? CustomSnapshotRoot
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AdobeSpeedCleaner", "Snapshots");
            Directory.CreateDirectory(root);
            return root;
        }

        public static string ComputeSha256Hex(string filePath)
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

        public static string ComputeBytesSha256Hex(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(data);
                StringBuilder sb = new StringBuilder(64);
                for (int i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        private static string NormalizeId(string findingId)
        {
            if (string.IsNullOrEmpty(findingId)) return "general";
            StringBuilder sb = new StringBuilder(findingId.Length);
            foreach (char c in findingId)
            {
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-') sb.Append(c);
                else sb.Append('_');
            }
            return sb.ToString();
        }

        public static string FindLatestActiveSnapshotDir(string findingId)
        {
            try
            {
                string root = GetSnapshotRootDirectory();
                if (!Directory.Exists(root)) return null;
                string suffix = "_" + NormalizeId(findingId);

                foreach (string dir in Directory.GetDirectories(root).OrderByDescending(d => d))
                {
                    string folderName = Path.GetFileName(dir);
                    if (!folderName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
                    if (File.Exists(Path.Combine(dir, "reverted.flag"))) continue;
                    if (File.Exists(Path.Combine(dir, "manifest.json"))) return dir;
                }
            }
            catch { }
            return null;
        }

        public static bool HasActiveSnapshot(string findingId, out string timestampLabel)
        {
            timestampLabel = null;
            string dir = FindLatestActiveSnapshotDir(findingId);
            if (string.IsNullOrEmpty(dir)) return false;

            try
            {
                string json = File.ReadAllText(Path.Combine(dir, "manifest.json"), Encoding.UTF8);
                Match m = Regex.Match(json, "\"timestamp_local\"\\s*:\\s*\"([^\"]+)\"");
                timestampLabel = m.Success ? m.Groups[1].Value : Directory.GetCreationTime(dir).ToString("yyyy-MM-dd HH:mm");
            }
            catch
            {
                timestampLabel = "Gần nhất";
            }
            return true;
        }

        public static string RevertLatestSnapshotForFinding(string findingId)
        {
            string snapDir = FindLatestActiveSnapshotDir(findingId);
            if (string.IsNullOrEmpty(snapDir))
                throw new InvalidOperationException("Không tìm thấy bản chụp Snapshot nào để hoàn tác cho mục này.");

            string manifestPath = Path.Combine(snapDir, "manifest.json");
            string json = File.ReadAllText(manifestPath, Encoding.UTF8);

            int restoredFiles = 0;
            int restoredRegs = 0;

            // 1. Parse and verify file entries before restoring
            MatchCollection fileMatches = Regex.Matches(json,
                "\\{\\s*\"original_path\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"\\s*,\\s*\"backup_file\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"\\s*,\\s*\"existed_before\"\\s*:\\s*(true|false)\\s*,\\s*\"sha256_before\"\\s*:\\s*\"([a-fA-F0-9]*)\"\\s*\\}");

            foreach (Match fm in fileMatches)
            {
                string origPath = UnescapeJson(fm.Groups[1].Value);
                string bakName = UnescapeJson(fm.Groups[2].Value);
                bool existed = string.Equals(fm.Groups[3].Value, "true", StringComparison.OrdinalIgnoreCase);
                string expectedSha = fm.Groups[4].Value;

                if (existed)
                {
                    string bakFull = Path.Combine(snapDir, "files", bakName);
                    if (!File.Exists(bakFull))
                        throw new FileNotFoundException("Thiếu tệp sao lưu trong Snapshot: " + bakFull);

                    if (!string.IsNullOrEmpty(expectedSha))
                    {
                        string actualSha = ComputeSha256Hex(bakFull);
                        if (!string.Equals(actualSha, expectedSha, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException("Mã kiểm tra SHA-256 của bản sao lưu Snapshot không khớp! Đã hủy hoàn tác an toàn.");
                    }

                    string parent = Path.GetDirectoryName(origPath);
                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                    File.Copy(bakFull, origPath, true);
                    restoredFiles++;
                }
                else
                {
                    if (File.Exists(origPath))
                    {
                        File.Delete(origPath);
                        restoredFiles++;
                    }
                }
            }

            // 2. Parse and restore HKCU registry entries
            MatchCollection regMatches = Regex.Matches(json,
                "\\{\\s*\"hive\"\\s*:\\s*\"HKCU\"\\s*,\\s*\"sub_key\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"\\s*,\\s*\"value_name\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"\\s*,\\s*\"existed_before\"\\s*:\\s*(true|false)\\s*,\\s*\"value_kind\"\\s*:\\s*\"([^\"]*)\"\\s*,\\s*\"old_value\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"\\s*\\}");

            foreach (Match rm in regMatches)
            {
                string subKey = UnescapeJson(rm.Groups[1].Value);
                string valName = UnescapeJson(rm.Groups[2].Value);
                bool existed = string.Equals(rm.Groups[3].Value, "true", StringComparison.OrdinalIgnoreCase);
                string kindStr = rm.Groups[4].Value;
                string oldVal = UnescapeJson(rm.Groups[5].Value);

                if (existed)
                {
                    using (RegistryKey key = Registry.CurrentUser.CreateSubKey(subKey))
                    {
                        if (key != null)
                        {
                            if (string.Equals(kindStr, "DWord", StringComparison.OrdinalIgnoreCase))
                            {
                                int dw;
                                if (int.TryParse(oldVal, out dw))
                                    key.SetValue(valName, dw, RegistryValueKind.DWord);
                            }
                            else if (string.Equals(kindStr, "QWord", StringComparison.OrdinalIgnoreCase))
                            {
                                long qw;
                                if (long.TryParse(oldVal, out qw))
                                    key.SetValue(valName, qw, RegistryValueKind.QWord);
                            }
                            else
                            {
                                key.SetValue(valName, oldVal, RegistryValueKind.String);
                            }
                            restoredRegs++;
                        }
                    }
                }
                else
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(subKey, true))
                    {
                        if (key != null && key.GetValue(valName, null) != null)
                        {
                            key.DeleteValue(valName, false);
                            restoredRegs++;
                        }
                    }
                }
            }

            File.WriteAllText(Path.Combine(snapDir, "reverted.flag"), DateTime.UtcNow.ToString("o"), Encoding.UTF8);
            OperationLogger.Log("REVERT", "OK", string.Format("Reverted snapshot [{0}] ({1} files, {2} reg keys)", findingId, restoredFiles, restoredRegs));
            return string.Format("↩ Đã hoàn tác riêng mục [{0}] về đúng trạng thái gốc từ Snapshot ({1} tệp, {2} khóa Registry)!",
                findingId, restoredFiles, restoredRegs);
        }

        private static string UnescapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\\"", "\"").Replace("\\\\", "\\");
        }
    }

    // =========================================================================
    // SCHEMA-VALIDATED SAFE BINARY PATCHER (READ-ONLY FALLBACK ON SCHEMA DRIFT)
    // =========================================================================

    public static class SafeBinaryPatcher
    {
        public static bool ValidatePhotoshopMachinePrefsSchema(byte[] bytes, out string schemaReason)
        {
            schemaReason = "";
            if (bytes == null || bytes.Length < 32)
            {
                schemaReason = "File quá nhỏ (< 32 bytes), không đúng cấu trúc ActionDescriptor.";
                return false;
            }

            // Adobe MachinePrefs.psp uses big-endian Photoshop ActionDescriptor / 8B64 preference container.
            // Verify presence of known descriptor header markers ('null' root descriptor or '8B64' signature)
            string raw = Encoding.GetEncoding(28591).GetString(bytes);
            bool hasDescriptorHeader = raw.IndexOf("null", StringComparison.Ordinal) >= 0 ||
                                       raw.IndexOf("8B64", StringComparison.Ordinal) >= 0 ||
                                       raw.IndexOf("GeneralPreferences", StringComparison.Ordinal) >= 0 ||
                                       raw.IndexOf("ScrDVlLs", StringComparison.Ordinal) >= 0;
            if (!hasDescriptorHeader)
            {
                schemaReason = "Không nhận diện được chữ ký Adobe ActionDescriptor trong MachinePrefs.psp (chuyển sang chế độ Read-Only).";
                return false;
            }

            // Validate bool token uniqueness & strict 0x00/0x01 value byte
            int gpuIdx;
            if (!ValidateUniqueBoolToken(bytes, raw, "openglEnabledbool", out gpuIdx, out schemaReason))
                return false;

            return true;
        }

        public static bool ValidateUniqueBoolToken(byte[] bytes, string raw, string token, out int valueOffset, out string reason)
        {
            valueOffset = -1;
            reason = "";
            int first = raw.IndexOf(token, StringComparison.Ordinal);
            if (first < 0)
            {
                reason = "Không tìm thấy khóa '" + token + "' trong cấu trúc tệp.";
                return false;
            }

            int second = raw.IndexOf(token, first + token.Length, StringComparison.Ordinal);
            if (second >= 0)
            {
                reason = "Khóa '" + token + "' xuất hiện nhiều lần (không xác định chắc chắn offset -> bỏ qua Read-Only để an toàn).";
                return false;
            }

            int off = first + token.Length;
            if (off >= bytes.Length)
            {
                reason = "Offset khóa '" + token + "' vượt quá kích thước tệp.";
                return false;
            }

            byte b = bytes[off];
            if (b != 0x00 && b != 0x01)
            {
                reason = string.Format("Byte giá trị sau '{0}' là 0x{1:X2} (không phải kiểu bool 0x00/0x01 -> chuyển sang Read-Only).", token, b);
                return false;
            }

            valueOffset = off;
            return true;
        }

        public static bool ValidateUniqueInt32BEToken(byte[] bytes, string raw, string token, int minSane, int maxSane, out int valueOffset, out string reason)
        {
            valueOffset = -1;
            reason = "";
            int first = raw.IndexOf(token, StringComparison.Ordinal);
            if (first < 0)
            {
                reason = "Không tìm thấy khóa '" + token + "'.";
                return false;
            }

            int second = raw.IndexOf(token, first + token.Length, StringComparison.Ordinal);
            if (second >= 0)
            {
                reason = "Khóa '" + token + "' xuất hiện nhiều hơn 1 lần.";
                return false;
            }

            int off = first + token.Length;
            if (off + 4 > bytes.Length)
            {
                reason = "Offset Int32BE vượt quá độ dài tệp.";
                return false;
            }

            int curVal = (bytes[off] << 24) | (bytes[off + 1] << 16) | (bytes[off + 2] << 8) | bytes[off + 3];
            if (curVal < minSane || curVal > maxSane)
            {
                reason = string.Format("Giá trị hiện tại của '{0}' ({1}) nằm ngoài ngưỡng hợp lệ [{2}..{3}].", token, curVal, minSane, maxSane);
                return false;
            }

            valueOffset = off;
            return true;
        }

        public static SafePatchStatus TryPatchMachinePrefsBuffer(byte[] bytes, out string detailMessage)
        {
            string schemaReason;
            if (!ValidatePhotoshopMachinePrefsSchema(bytes, out schemaReason))
            {
                detailMessage = "[Read-Only / Skip] " + schemaReason;
                return SafePatchStatus.SkippedSchemaMismatch;
            }

            string raw = Encoding.GetEncoding(28591).GetString(bytes);
            int changed = 0;

            int gpuOff;
            string r1;
            if (ValidateUniqueBoolToken(bytes, raw, "openglEnabledbool", out gpuOff, out r1))
            {
                if (bytes[gpuOff] != 1) { bytes[gpuOff] = 1; changed++; }
            }
            else
            {
                detailMessage = "[Read-Only / Skip] " + r1;
                return SafePatchStatus.SkippedSchemaMismatch;
            }

            // Optional secondary tokens: patch ONLY if they pass strict schema validation; never blind-write!
            int clOff;
            string r2;
            if (raw.IndexOf("CLComputebool", StringComparison.Ordinal) >= 0)
            {
                if (!ValidateUniqueBoolToken(bytes, raw, "CLComputebool", out clOff, out r2))
                {
                    detailMessage = "[Read-Only / Skip] " + r2;
                    return SafePatchStatus.SkippedSchemaMismatch;
                }
                if (bytes[clOff] != 1) { bytes[clOff] = 1; changed++; }
            }

            int crashOff;
            string r3;
            if (raw.IndexOf("SnifferCrasheslong", StringComparison.Ordinal) >= 0)
            {
                if (!ValidateUniqueInt32BEToken(bytes, raw, "SnifferCrasheslong", 0, 100000, out crashOff, out r3))
                {
                    detailMessage = "[Read-Only / Skip] " + r3;
                    return SafePatchStatus.SkippedSchemaMismatch;
                }
                int cur = (bytes[crashOff] << 24) | (bytes[crashOff + 1] << 16) | (bytes[crashOff + 2] << 8) | bytes[crashOff + 3];
                if (cur != 0)
                {
                    bytes[crashOff] = 0;
                    bytes[crashOff + 1] = 0;
                    bytes[crashOff + 2] = 0;
                    bytes[crashOff + 3] = 0;
                    changed++;
                }
            }

            if (changed == 0)
            {
                detailMessage = "Các cờ GPU/OpenCL trong MachinePrefs.psp đã ở trạng thái tối ưu sẵn.";
                return SafePatchStatus.AlreadyOptimal;
            }

            detailMessage = string.Format("Safe Patch thành công ({0} cờ nhị phân được kiểm chứng và cập nhật an toàn).", changed);
            return SafePatchStatus.Success;
        }
    }

    // =========================================================================
    // WIN32 RESTART MANAGER (rstrtmgr.dll) FILE & FOLDER LOCK DETECTOR
    // =========================================================================

    public static class FileLockDetector
    {
        private const int RmRebootReasonNone = 0;
        private const int CCH_RM_MAX_APP_NAME = 255;
        private const int CCH_RM_MAX_SVC_NAME = 63;
        private const int ERROR_MORE_DATA = 234;

        [StructLayout(LayoutKind.Sequential)]
        private struct RM_UNIQUE_PROCESS
        {
            public int dwProcessId;
            public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct RM_PROCESS_INFO
        {
            public RM_UNIQUE_PROCESS Process;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CCH_RM_MAX_APP_NAME + 1)]
            public string strAppName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CCH_RM_MAX_SVC_NAME + 1)]
            public string strServiceShortName;
            public int ApplicationType;
            public uint AppStatus;
            public uint TSSessionId;
            [MarshalAs(UnmanagedType.Bool)]
            public bool bRestartable;
        }

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        private static extern int RmStartSession(out uint pSessionHandle, int dwSessionFlags, string strSessionKey);

        [DllImport("rstrtmgr.dll")]
        private static extern int RmEndSession(uint pSessionHandle);

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        private static extern int RmRegisterResources(uint pSessionHandle, uint nFiles, string[] rgsFilenames,
            uint nApplications, [In] RM_UNIQUE_PROCESS[] rgApplications, uint nServices, string[] rgsServiceNames);

        [DllImport("rstrtmgr.dll")]
        private static extern int RmGetList(uint dwSessionHandle, out uint pnProcInfoNeeded,
            ref uint pnProcInfo, [In, Out] RM_PROCESS_INFO[] rgAffectedApps, ref uint lpdwRebootReasons);

        private static readonly string[] KnownAdobeLockingProcessNames = new string[]
        {
            "Photoshop",
            "Lightroom",
            "Bridge",
            "Adobe Premiere Pro",
            "AfterFX",
            "Illustrator",
            "Adobe Media Encoder",
            "Adobe Desktop Service",
            "CCLibrary",
            "CoreSync",
            "CCXProcess"
        };

        public static List<string> DetectLockingProcessesForDirectory(string dirPath)
        {
            List<string> results = new List<string>();
            if (string.IsNullOrEmpty(dirPath) || !Directory.Exists(dirPath)) return results;

            // 1. Sample up to 64 files inside the target directory (prioritizing .lockfile, .db, .sqlite, .json, recent files)
            List<string> sampleFiles = new List<string>();
            try
            {
                foreach (string f in Directory.EnumerateFiles(dirPath, "*", SearchOption.AllDirectories))
                {
                    string ext = Path.GetExtension(f) ?? "";
                    if (f.IndexOf("lock", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        ext.Equals(".db", StringComparison.OrdinalIgnoreCase) ||
                        ext.Equals(".sqlite", StringComparison.OrdinalIgnoreCase) ||
                        ext.Equals(".mcdb", StringComparison.OrdinalIgnoreCase) ||
                        sampleFiles.Count < 45)
                    {
                        sampleFiles.Add(f);
                    }
                    if (sampleFiles.Count >= 64) break;
                }
            }
            catch { }

            if (sampleFiles.Count > 0)
            {
                uint handle;
                string key = Guid.NewGuid().ToString("N");
                if (RmStartSession(out handle, 0, key) == 0)
                {
                    try
                    {
                        if (RmRegisterResources(handle, (uint)sampleFiles.Count, sampleFiles.ToArray(), 0, null, 0, null) == 0)
                        {
                            uint needed = 0;
                            uint count = 0;
                            uint reason = RmRebootReasonNone;
                            int res = RmGetList(handle, out needed, ref count, null, ref reason);
                            if (res == ERROR_MORE_DATA && needed > 0)
                            {
                                RM_PROCESS_INFO[] infos = new RM_PROCESS_INFO[needed];
                                count = needed;
                                if (RmGetList(handle, out needed, ref count, infos, ref reason) == 0)
                                {
                                    int myPid = Process.GetCurrentProcess().Id;
                                    for (int i = 0; i < count; i++)
                                    {
                                        int pid = infos[i].Process.dwProcessId;
                                        if (pid == myPid) continue;
                                        string procLabel = FormatProcessLabel(pid, infos[i].strAppName);
                                        if (!results.Contains(procLabel))
                                            results.Add(procLabel);
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                    finally
                    {
                        RmEndSession(handle);
                    }
                }
            }

            return results;
        }

        public static List<string> GetRunningAdobeHandleHolders()
        {
            List<string> active = new List<string>();
            foreach (string name in KnownAdobeLockingProcessNames)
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
                                string item = string.Format("{0}.exe (PID {1})", p.ProcessName, p.Id);
                                if (!active.Contains(item)) active.Add(item);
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
            return active;
        }

        private static string FormatProcessLabel(int pid, string fallbackName)
        {
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    return string.Format("{0}.exe (PID {1})", p.ProcessName, pid);
                }
            }
            catch
            {
                return string.Format("{0} (PID {1})", string.IsNullOrEmpty(fallbackName) ? "Process" : fallbackName, pid);
            }
        }
    }

    // =========================================================================
    // PERSISTENT STRUCTURED OPERATION AUDIT LOGGER
    // =========================================================================

    public static class OperationLogger
    {
        public static string GetLogFilePath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AdobeSpeedCleaner", "Logs");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "operations.log");
        }

        public static void Log(string module, string status, string detail)
        {
            try
            {
                string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] [{1}] [{2}] {3}{4}",
                    DateTime.Now, module, status, detail, Environment.NewLine);
                File.AppendAllText(GetLogFilePath(), line, Encoding.UTF8);
            }
            catch { }
        }
    }
}
