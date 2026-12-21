using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AdobeSpeedCleaner
{
    public class AdobePluginItem : INotifyPropertyChanged
    {
        private bool _isEnabled;

        public string DisplayName { get; set; }
        public string Version { get; set; }
        public string KindBadge { get; set; }
        public string KindBg { get; set; }
        public string KindFg { get; set; }
        public string CurrentPath { get; set; }
        public string ActiveParentDir { get; set; }
        public string DisabledParentDir { get; set; }
        public string EntryName { get; set; }
        public bool IsDirectory { get; set; }
        public bool RequiresAdmin { get; set; }
        public long SizeBytes { get; set; }

        public bool IsEnabled
        {
            get { return _isEnabled; }
            set
            {
                _isEnabled = value;
                NotifyAll();
            }
        }

        public string SizeText
        {
            get { return FormatUtils.FormatBytes(SizeBytes); }
        }

        public string StateBadgeText
        {
            get { return _isEnabled ? "✔ ĐANG BẬT" : "⏸ TẠM TẮT"; }
        }

        public string StateBadgeBg
        {
            get { return _isEnabled ? "#064E3B" : "#334155"; }
        }

        public string StateBadgeFg
        {
            get { return _isEnabled ? "#34D399" : "#CBD5E1"; }
        }

        public string ToggleButtonText
        {
            get { return _isEnabled ? "⏸ Tạm tắt" : "▶ Bật lại"; }
        }

        public string SubText
        {
            get
            {
                string verPart = string.IsNullOrEmpty(Version) ? "" : ("v" + Version + "  •  ");
                string admPart = RequiresAdmin ? "Cần UAC khi bật/tắt  •  " : "";
                return verPart + admPart + CurrentPath;
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        public void NotifyAll()
        {
            PropertyChangedEventHandler h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(string.Empty));
        }
    }

    public class GearBackupSummary
    {
        public long CameraRawPresetsBytes { get; set; }
        public long PhotoshopGearBytes { get; set; }
        public long LutsBytes { get; set; }
        public long UserPluginsBytes { get; set; }
        public List<string> InstalledPhotoshopNames { get; set; }

        public GearBackupSummary()
        {
            InstalledPhotoshopNames = new List<string>();
        }
    }

    public static class GearAndPluginService
    {
        private static readonly string[] BuiltInAdobeExtensionPrefixes = new string[]
        {
            "com.adobe.",
            "CC_LIBRARIES_PANEL_EXTENSION",
            "CCX_CMDN_EXTENSION",
            "CCX_START_EXTENSION"
        };

        private static readonly string[] PhotoshopGearPspFiles = new string[]
        {
            "Actions Palette.psp",
            "Brushes.psp",
            "Gradients.psp",
            "Patterns.psp",
            "Styles.psp",
            "Swatches.psp",
            "CustomShapes.psp",
            "ToolPresets.psp",
            "Keyboard Shortcuts.psp",
            "Keyboard Shortcuts Primary.psp",
            "Toolbar Customization.psp",
            "Color Settings.csf"
        };

        // =========================================================================
        // 1. PLAYERDEBUGMODE (CSXS 7 -> 27) FOR UNSIGNED RETCH PANELS
        // =========================================================================

        public static bool IsPlayerDebugModeEnabled()
        {
            try
            {
                int okCount = 0;
                for (int v = 9; v <= 16; v++)
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Adobe\CSXS." + v, false))
                    {
                        if (key != null && Convert.ToString(key.GetValue("PlayerDebugMode") ?? "") == "1")
                            okCount++;
                    }
                }
                return okCount >= 6;
            }
            catch
            {
                return false;
            }
        }

        public static string EnablePlayerDebugModeAllVersions()
        {
            int updated = 0;
            for (int v = 7; v <= 27; v++)
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Adobe\CSXS." + v))
                {
                    if (key != null)
                    {
                        key.SetValue("PlayerDebugMode", "1", RegistryValueKind.String);
                        updated++;
                    }
                }
            }
            return string.Format("🔓 Đã bật PlayerDebugMode = 1 cho toàn bộ CSXS.7 → CSXS.27 ({0} phiên bản)! Mọi Panel Retouch CEP sẽ mở mượt không còn báo lỗi 'not properly signed'.", updated);
        }

        // =========================================================================
        // 2. THIRD-PARTY PLUGIN & PANEL MANAGER (UXP, CEP, 8BF PLUG-INS)
        // =========================================================================

        public static List<AdobePluginItem> DiscoverThirdPartyPlugins()
        {
            List<AdobePluginItem> list = new List<AdobePluginItem>();
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

            // A. UXP External Plugins (User scope - No Admin required)
            string uxpActive = Path.Combine(appData, "Adobe", "UXP", "Plugins", "External");
            string uxpDisabled = Path.Combine(appData, "Adobe", "UXP", "Plugins", "External_DisabledByASC");
            ScanUxpFolder(uxpActive, uxpActive, uxpDisabled, true, list);
            ScanUxpFolder(uxpDisabled, uxpActive, uxpDisabled, false, list);

            // B. User CEP Extensions (User scope - No Admin required)
            string cepUserActive = Path.Combine(appData, "Adobe", "CEP", "extensions");
            string cepUserDisabled = Path.Combine(appData, "Adobe", "CEP", "extensions_DisabledByASC");
            ScanCepFolder(cepUserActive, cepUserActive, cepUserDisabled, true, false, list);
            ScanCepFolder(cepUserDisabled, cepUserActive, cepUserDisabled, false, false, list);

            // C. System CEP Extensions x86 (Program Files x86 - Admin required to move)
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (!string.IsNullOrEmpty(pf86))
            {
                string cep86Active = Path.Combine(pf86, "Common Files", "Adobe", "CEP", "extensions");
                string cep86Disabled = Path.Combine(pf86, "Common Files", "Adobe", "CEP", "extensions_DisabledByASC");
                ScanCepFolder(cep86Active, cep86Active, cep86Disabled, true, true, list);
                ScanCepFolder(cep86Disabled, cep86Active, cep86Disabled, false, true, list);
            }

            // D. System CEP Extensions x64 (Program Files - Admin required to move)
            string pf64 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (!string.IsNullOrEmpty(pf64))
            {
                string cep64Active = Path.Combine(pf64, "Common Files", "Adobe", "CEP", "extensions");
                string cep64Disabled = Path.Combine(pf64, "Common Files", "Adobe", "CEP", "extensions_DisabledByASC");
                ScanCepFolder(cep64Active, cep64Active, cep64Disabled, true, true, list);
                ScanCepFolder(cep64Disabled, cep64Active, cep64Disabled, false, true, list);

                // E. Shared Native Plug-Ins CC (.8bf / folders)
                string plugCcActive = Path.Combine(pf64, "Common Files", "Adobe", "Plug-Ins", "CC");
                string plugCcDisabled = Path.Combine(pf64, "Common Files", "Adobe", "Plug-Ins", "CC_DisabledByASC");
                ScanNativePlugInsFolder(plugCcActive, plugCcActive, plugCcDisabled, true, true, list);
                ScanNativePlugInsFolder(plugCcDisabled, plugCcActive, plugCcDisabled, false, true, list);
            }

            return list
                .OrderByDescending(x => x.IsEnabled)
                .ThenBy(x => x.KindBadge)
                .ThenBy(x => x.DisplayName)
                .ToList();
        }

        private static bool IsBuiltInAdobeItem(string folderName)
        {
            foreach (string prefix in BuiltInAdobeExtensionPrefixes)
            {
                if (folderName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static void ScanUxpFolder(string scanDir, string activeDir, string disabledDir, bool isEnabled, List<AdobePluginItem> sink)
        {
            if (!Directory.Exists(scanDir)) return;
            try
            {
                foreach (DirectoryInfo sub in new DirectoryInfo(scanDir).GetDirectories())
                {
                    if (IsBuiltInAdobeItem(sub.Name)) continue;

                    string displayName = sub.Name;
                    string version = "";
                    string manifestPath = Path.Combine(sub.FullName, "manifest.json");
                    if (File.Exists(manifestPath))
                    {
                        try
                        {
                            string json = File.ReadAllText(manifestPath, Encoding.UTF8);
                            Match mName = Regex.Match(json, "\"name\"\\s*:\\s*\"([^\"]+)\"");
                            Match mVer = Regex.Match(json, "\"version\"\\s*:\\s*\"([^\"]+)\"");
                            if (mName.Success) displayName = mName.Groups[1].Value.Trim();
                            if (mVer.Success) version = mVer.Groups[1].Value.Trim();
                        }
                        catch { }
                    }

                    long bytes = 0;
                    int files = 0;
                    CleanerEngine.MeasureDirectoryTree(sub, ref bytes, ref files);

                    sink.Add(new AdobePluginItem
                    {
                        DisplayName = displayName,
                        Version = version,
                        KindBadge = "UXP PLUGIN",
                        KindBg = "#3B1D6E",
                        KindFg = "#D8B4FE",
                        CurrentPath = sub.FullName,
                        ActiveParentDir = activeDir,
                        DisabledParentDir = disabledDir,
                        EntryName = sub.Name,
                        IsDirectory = true,
                        RequiresAdmin = false,
                        SizeBytes = bytes,
                        IsEnabled = isEnabled
                    });
                }
            }
            catch { }
        }

        private static void ScanCepFolder(string scanDir, string activeDir, string disabledDir, bool isEnabled, bool requiresAdmin, List<AdobePluginItem> sink)
        {
            if (!Directory.Exists(scanDir)) return;
            try
            {
                foreach (DirectoryInfo sub in new DirectoryInfo(scanDir).GetDirectories())
                {
                    if (IsBuiltInAdobeItem(sub.Name)) continue;

                    string displayName = sub.Name;
                    string version = "";
                    string xmlPath = Path.Combine(sub.FullName, "CSXS", "manifest.xml");
                    if (File.Exists(xmlPath))
                    {
                        try
                        {
                            string xml = File.ReadAllText(xmlPath, Encoding.UTF8);
                            Match mMenu = Regex.Match(xml, "<Menu>([^<]+)</Menu>");
                            Match mBundleName = Regex.Match(xml, "ExtensionBundleName=\"([^\"]+)\"");
                            Match mVer = Regex.Match(xml, "ExtensionBundleVersion=\"([^\"]+)\"");
                            if (mMenu.Success && !string.IsNullOrWhiteSpace(mMenu.Groups[1].Value))
                                displayName = mMenu.Groups[1].Value.Trim();
                            else if (mBundleName.Success && !string.IsNullOrWhiteSpace(mBundleName.Groups[1].Value))
                                displayName = mBundleName.Groups[1].Value.Trim();
                            if (mVer.Success) version = mVer.Groups[1].Value.Trim();
                        }
                        catch { }
                    }

                    long bytes = 0;
                    int files = 0;
                    CleanerEngine.MeasureDirectoryTree(sub, ref bytes, ref files);

                    sink.Add(new AdobePluginItem
                    {
                        DisplayName = displayName,
                        Version = version,
                        KindBadge = requiresAdmin ? "CEP PANEL (SYSTEM)" : "CEP PANEL (USER)",
                        KindBg = "#1E3A8A",
                        KindFg = "#93C5FD",
                        CurrentPath = sub.FullName,
                        ActiveParentDir = activeDir,
                        DisabledParentDir = disabledDir,
                        EntryName = sub.Name,
                        IsDirectory = true,
                        RequiresAdmin = requiresAdmin,
                        SizeBytes = bytes,
                        IsEnabled = isEnabled
                    });
                }
            }
            catch { }
        }

        private static void ScanNativePlugInsFolder(string scanDir, string activeDir, string disabledDir, bool isEnabled, bool requiresAdmin, List<AdobePluginItem> sink)
        {
            if (!Directory.Exists(scanDir)) return;
            try
            {
                DirectoryInfo di = new DirectoryInfo(scanDir);
                foreach (DirectoryInfo sub in di.GetDirectories())
                {
                    // Skip empty default Adobe placeholder folders ("File Formats", "Filters") if empty
                    long bytes = 0;
                    int files = 0;
                    CleanerEngine.MeasureDirectoryTree(sub, ref bytes, ref files);
                    if (files == 0 && (string.Equals(sub.Name, "File Formats", StringComparison.OrdinalIgnoreCase) ||
                                       string.Equals(sub.Name, "Filters", StringComparison.OrdinalIgnoreCase)))
                        continue;

                    sink.Add(new AdobePluginItem
                    {
                        DisplayName = sub.Name,
                        Version = "",
                        KindBadge = "PLUG-IN (8BF/CC)",
                        KindBg = "#3F2E18",
                        KindFg = "#FBBF24",
                        CurrentPath = sub.FullName,
                        ActiveParentDir = activeDir,
                        DisabledParentDir = disabledDir,
                        EntryName = sub.Name,
                        IsDirectory = true,
                        RequiresAdmin = requiresAdmin,
                        SizeBytes = bytes,
                        IsEnabled = isEnabled
                    });
                }

                foreach (FileInfo fi in di.GetFiles("*.8b*"))
                {
                    sink.Add(new AdobePluginItem
                    {
                        DisplayName = fi.Name,
                        Version = "",
                        KindBadge = "FILTER (.8BF)",
                        KindBg = "#3F2E18",
                        KindFg = "#FBBF24",
                        CurrentPath = fi.FullName,
                        ActiveParentDir = activeDir,
                        DisabledParentDir = disabledDir,
                        EntryName = fi.Name,
                        IsDirectory = false,
                        RequiresAdmin = requiresAdmin,
                        SizeBytes = fi.Length,
                        IsEnabled = isEnabled
                    });
                }
            }
            catch { }
        }

        public static string TogglePluginState(AdobePluginItem item)
        {
            bool targetEnable = !item.IsEnabled;
            string dstParent = targetEnable ? item.ActiveParentDir : item.DisabledParentDir;
            string dstFull = Path.Combine(dstParent, item.EntryName);
            string srcFull = item.CurrentPath;

            if (!item.RequiresAdmin)
            {
                Directory.CreateDirectory(dstParent);
                if (item.IsDirectory)
                    Directory.Move(srcFull, dstFull);
                else
                    File.Move(srcFull, dstFull);
            }
            else
            {
                // Run single elevated cmd move for Program Files items
                string cmdArgs = string.Format("/c if not exist \"{0}\" mkdir \"{0}\" & move /Y \"{1}\" \"{2}\"",
                    dstParent, srcFull, dstFull);
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", cmdArgs)
                {
                    Verb = "runas",
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (Process p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(8000);
                }
                if ((item.IsDirectory && !Directory.Exists(dstFull)) || (!item.IsDirectory && !File.Exists(dstFull)))
                {
                    throw new InvalidOperationException("Không thể thay đổi trạng thái Plugin trong Program Files (bạn cần bấm Yes ở hộp thoại quyền Admin hoặc đóng Photoshop trước).");
                }
            }

            item.CurrentPath = dstFull;
            item.IsEnabled = targetEnable;

            return string.Format("{0} Đã {1} [{2}] thành công! Khởi động lại Photoshop/Adobe để áp dụng.",
                targetEnable ? "▶" : "⏸",
                targetEnable ? "BẬT lại" : "TẠM TẮT",
                item.DisplayName);
        }

        // =========================================================================
        // 3. ADOBE "ĐỒ NGHỀ" BACKUP / RESTORE (.ZIP) & CROSS-PHOTOSHOP SYNC
        // =========================================================================

        public static GearBackupSummary InspectUserGear()
        {
            GearBackupSummary sum = new GearBackupSummary();
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string roamingAdobe = Path.Combine(appData, "Adobe");
            int dummy = 0;

            // 1. Camera Raw & Lightroom Presets
            long acrBytes = 0;
            MeasureIfExists(Path.Combine(roamingAdobe, "CameraRaw", "Settings"), ref acrBytes, ref dummy);
            MeasureIfExists(Path.Combine(roamingAdobe, "CameraRaw", "ImportedSettings"), ref acrBytes, ref dummy);
            MeasureIfExists(Path.Combine(roamingAdobe, "Lightroom", "Develop Presets"), ref acrBytes, ref dummy);
            MeasureIfExists(Path.Combine(roamingAdobe, "Lightroom", "Export Presets"), ref acrBytes, ref dummy);
            MeasureIfExists(Path.Combine(roamingAdobe, "Lightroom", "Local Adjustment Presets"), ref acrBytes, ref dummy);
            sum.CameraRawPresetsBytes = acrBytes;

            // 2. Photoshop versions & Actions/Brushes/Shortcuts/Workspaces
            long psBytes = 0;
            if (Directory.Exists(roamingAdobe))
            {
                foreach (string psDir in Directory.GetDirectories(roamingAdobe, "Adobe Photoshop*"))
                {
                    string psName = Path.GetFileName(psDir);
                    if (Directory.Exists(Path.Combine(psDir, "Presets")) || Directory.Exists(Path.Combine(psDir, psName + " Settings")))
                    {
                        sum.InstalledPhotoshopNames.Add(psName);
                        MeasureIfExists(Path.Combine(psDir, "Presets"), ref psBytes, ref dummy);
                        string setDir = Path.Combine(psDir, psName + " Settings");
                        MeasureIfExists(Path.Combine(setDir, "WorkSpaces"), ref psBytes, ref dummy);
                        MeasureIfExists(Path.Combine(setDir, "WorkSpaces (Modified)"), ref psBytes, ref dummy);
                        foreach (string psp in PhotoshopGearPspFiles)
                        {
                            FileInfo fi = new FileInfo(Path.Combine(setDir, psp));
                            if (fi.Exists) psBytes += fi.Length;
                        }
                    }
                }
            }
            sum.PhotoshopGearBytes = psBytes;

            // 3. Common 3D LUTs
            long lutBytes = 0;
            MeasureIfExists(Path.Combine(roamingAdobe, "Common", "LUTs"), ref lutBytes, ref dummy);
            sum.LutsBytes = lutBytes;

            // 4. User-scope CEP & UXP Plugins
            long plugBytes = 0;
            MeasureIfExists(Path.Combine(roamingAdobe, "CEP", "extensions"), ref plugBytes, ref dummy);
            MeasureIfExists(Path.Combine(roamingAdobe, "UXP", "Plugins", "External"), ref plugBytes, ref dummy);
            sum.UserPluginsBytes = plugBytes;

            return sum;
        }

        private static void MeasureIfExists(string dir, ref long bytes, ref int files)
        {
            if (Directory.Exists(dir))
                CleanerEngine.MeasureDirectoryTree(new DirectoryInfo(dir), ref bytes, ref files);
        }

        public static string ExportGearBundleZip(
            string outputZipPath,
            bool incCameraRawLr,
            bool incPhotoshopGear,
            bool incLuts,
            bool incUserPlugins,
            Action<int, string> progress)
        {
            string roamingAdobe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Adobe");
            string stagingRoot = Path.Combine(Path.GetTempPath(), "ASC_GearExport_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(stagingRoot);

            int copiedFiles = 0;
            try
            {
                if (incCameraRawLr)
                {
                    if (progress != null) progress(15, "Đang gom Preset màu Camera Raw & Lightroom...");
                    CopyFolderSafe(Path.Combine(roamingAdobe, "CameraRaw", "Settings"), Path.Combine(stagingRoot, "CameraRaw_Settings"), ref copiedFiles);
                    CopyFolderSafe(Path.Combine(roamingAdobe, "CameraRaw", "ImportedSettings"), Path.Combine(stagingRoot, "CameraRaw_ImportedSettings"), ref copiedFiles);
                    CopyFolderSafe(Path.Combine(roamingAdobe, "Lightroom", "Develop Presets"), Path.Combine(stagingRoot, "Lightroom_DevelopPresets"), ref copiedFiles);
                    CopyFolderSafe(Path.Combine(roamingAdobe, "Lightroom", "Local Adjustment Presets"), Path.Combine(stagingRoot, "Lightroom_LocalAdjustmentPresets"), ref copiedFiles);
                    CopyFolderSafe(Path.Combine(roamingAdobe, "Lightroom", "Export Presets"), Path.Combine(stagingRoot, "Lightroom_ExportPresets"), ref copiedFiles);
                }

                if (incPhotoshopGear && Directory.Exists(roamingAdobe))
                {
                    if (progress != null) progress(40, "Đang gom Actions, Brushes, Phím tắt & Workspaces Photoshop...");
                    foreach (string psDir in Directory.GetDirectories(roamingAdobe, "Adobe Photoshop*"))
                    {
                        string psName = Path.GetFileName(psDir);
                        string dstPs = Path.Combine(stagingRoot, "Photoshop", psName);
                        CopyFolderSafe(Path.Combine(psDir, "Presets"), Path.Combine(dstPs, "Presets"), ref copiedFiles);

                        string setDir = Path.Combine(psDir, psName + " Settings");
                        if (Directory.Exists(setDir))
                        {
                            CopyFolderSafe(Path.Combine(setDir, "WorkSpaces"), Path.Combine(dstPs, "Settings_WorkSpaces"), ref copiedFiles);
                            CopyFolderSafe(Path.Combine(setDir, "WorkSpaces (Modified)"), Path.Combine(dstPs, "Settings_WorkSpaces_Modified"), ref copiedFiles);
                            string pspOut = Path.Combine(dstPs, "Settings_LivePsp");
                            Directory.CreateDirectory(pspOut);
                            foreach (string psp in PhotoshopGearPspFiles)
                            {
                                string srcFile = Path.Combine(setDir, psp);
                                if (File.Exists(srcFile))
                                {
                                    File.Copy(srcFile, Path.Combine(pspOut, psp), true);
                                    copiedFiles++;
                                }
                            }
                        }
                    }
                }

                if (incLuts)
                {
                    if (progress != null) progress(65, "Đang gom kho màu 3D LUTs...");
                    CopyFolderSafe(Path.Combine(roamingAdobe, "Common", "LUTs"), Path.Combine(stagingRoot, "Common_LUTs"), ref copiedFiles);
                }

                if (incUserPlugins)
                {
                    if (progress != null) progress(78, "Đang gom Panel CEP & UXP Plugins cá nhân...");
                    CopyFolderSafe(Path.Combine(roamingAdobe, "CEP", "extensions"), Path.Combine(stagingRoot, "User_CEP_Extensions"), ref copiedFiles);
                    CopyFolderSafe(Path.Combine(roamingAdobe, "UXP", "Plugins", "External"), Path.Combine(stagingRoot, "User_UXP_Plugins"), ref copiedFiles);
                }

                File.WriteAllText(Path.Combine(stagingRoot, "asc_gear_manifest.txt"),
                    string.Format("AdobeSpeedCleaner_GearBundle_v2.5\nExportDate={0:yyyy-MM-dd HH:mm:ss}\nMachine={1}\nFiles={2}\n",
                        DateTime.Now, Environment.MachineName, copiedFiles),
                    Encoding.UTF8);

                if (progress != null) progress(90, "Đang nén gói Đồ Nghề thành tệp .ZIP...");
                if (File.Exists(outputZipPath)) File.Delete(outputZipPath);
                ZipFile.CreateFromDirectory(stagingRoot, outputZipPath, CompressionLevel.Fastest, false);

                FileInfo outFi = new FileInfo(outputZipPath);
                if (progress != null) progress(100, "Đã xuất gói Đồ Nghề hoàn tất!");
                return string.Format("📦 Đã đóng gói thành công {0:N0} tệp Đồ Nghề Adobe ({1}) vào:\n👉 {2}\n\nBạn có thể lưu file .ZIP này lên Drive/USB để bung sang máy mới hoặc sau khi cài lại Win chỉ với 1 cú nhấp!",
                    copiedFiles, FormatUtils.FormatBytes(outFi.Length), outputZipPath);
            }
            finally
            {
                try { JunctionAndLightroomService.ForceDeleteDirectory(stagingRoot); } catch { }
            }
        }

        public static string ImportGearBundleZip(string zipPath, string targetPhotoshopName, Action<int, string> progress)
        {
            if (!File.Exists(zipPath))
                throw new FileNotFoundException("Không tìm thấy tệp ZIP: " + zipPath);

            string roamingAdobe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Adobe");
            string extractRoot = Path.Combine(Path.GetTempPath(), "ASC_GearImport_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(extractRoot);

            int restoredFiles = 0;
            try
            {
                if (progress != null) progress(20, "Đang giải nén gói Đồ Nghề Adobe...");
                ZipFile.ExtractToDirectory(zipPath, extractRoot);

                if (!File.Exists(Path.Combine(extractRoot, "asc_gear_manifest.txt")))
                    throw new InvalidOperationException("Tệp ZIP này không phải gói Đồ Nghề được xuất bởi Adobe Speed Cleaner Pro.");

                if (progress != null) progress(45, "Đang nạp Preset màu Camera Raw, Lightroom & LUTs...");
                CopyFolderSafe(Path.Combine(extractRoot, "CameraRaw_Settings"), Path.Combine(roamingAdobe, "CameraRaw", "Settings"), ref restoredFiles);
                CopyFolderSafe(Path.Combine(extractRoot, "CameraRaw_ImportedSettings"), Path.Combine(roamingAdobe, "CameraRaw", "ImportedSettings"), ref restoredFiles);
                CopyFolderSafe(Path.Combine(extractRoot, "Lightroom_DevelopPresets"), Path.Combine(roamingAdobe, "Lightroom", "Develop Presets"), ref restoredFiles);
                CopyFolderSafe(Path.Combine(extractRoot, "Lightroom_LocalAdjustmentPresets"), Path.Combine(roamingAdobe, "Lightroom", "Local Adjustment Presets"), ref restoredFiles);
                CopyFolderSafe(Path.Combine(extractRoot, "Lightroom_ExportPresets"), Path.Combine(roamingAdobe, "Lightroom", "Export Presets"), ref restoredFiles);
                CopyFolderSafe(Path.Combine(extractRoot, "Common_LUTs"), Path.Combine(roamingAdobe, "Common", "LUTs"), ref restoredFiles);

                if (progress != null) progress(70, "Đang nạp Actions, Brushes, Phím tắt & Workspaces vào Photoshop...");
                string psBundleRoot = Path.Combine(extractRoot, "Photoshop");
                if (Directory.Exists(psBundleRoot))
                {
                    foreach (string srcPsFolder in Directory.GetDirectories(psBundleRoot))
                    {
                        string bundledPsName = Path.GetFileName(srcPsFolder);
                        // Restore to matching PS version if installed, OR redirect into user-selected targetPhotoshopName!
                        string destPsName = Directory.Exists(Path.Combine(roamingAdobe, bundledPsName))
                            ? bundledPsName
                            : targetPhotoshopName;

                        if (!string.IsNullOrEmpty(destPsName))
                        {
                            string destPsRoot = Path.Combine(roamingAdobe, destPsName);
                            string destSetDir = Path.Combine(destPsRoot, destPsName + " Settings");
                            CopyFolderSafe(Path.Combine(srcPsFolder, "Presets"), Path.Combine(destPsRoot, "Presets"), ref restoredFiles);
                            CopyFolderSafe(Path.Combine(srcPsFolder, "Settings_WorkSpaces"), Path.Combine(destSetDir, "WorkSpaces"), ref restoredFiles);
                            CopyFolderSafe(Path.Combine(srcPsFolder, "Settings_WorkSpaces_Modified"), Path.Combine(destSetDir, "WorkSpaces (Modified)"), ref restoredFiles);
                            CopyFolderSafe(Path.Combine(srcPsFolder, "Settings_LivePsp"), destSetDir, ref restoredFiles);
                        }
                    }
                }

                if (progress != null) progress(88, "Đang nạp CEP Panels & UXP Plugins cá nhân...");
                CopyFolderSafe(Path.Combine(extractRoot, "User_CEP_Extensions"), Path.Combine(roamingAdobe, "CEP", "extensions"), ref restoredFiles);
                CopyFolderSafe(Path.Combine(extractRoot, "User_UXP_Plugins"), Path.Combine(roamingAdobe, "UXP", "Plugins", "External"), ref restoredFiles);

                if (progress != null) progress(100, "Đã nạp trọn bộ Đồ Nghề thành công!");
                return string.Format("📥 Đã nạp thành công {0:N0} tệp Đồ Nghề (Preset, Action, Brush, LUT, Phím tắt & Plugin) vào máy!", restoredFiles);
            }
            finally
            {
                try { JunctionAndLightroomService.ForceDeleteDirectory(extractRoot); } catch { }
            }
        }

        public static string SyncGearBetweenPhotoshopVersions(string sourcePsName, string targetPsName)
        {
            if (string.IsNullOrEmpty(sourcePsName) || string.IsNullOrEmpty(targetPsName))
                throw new InvalidOperationException("Vui lòng chọn đủ phiên bản Photoshop nguồn và đích.");
            if (string.Equals(sourcePsName, targetPsName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Phiên bản Photoshop nguồn và đích đang trùng nhau!");

            string roamingAdobe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Adobe");
            string srcRoot = Path.Combine(roamingAdobe, sourcePsName);
            string dstRoot = Path.Combine(roamingAdobe, targetPsName);

            if (!Directory.Exists(srcRoot) || !Directory.Exists(dstRoot))
                throw new InvalidOperationException("Không tìm thấy thư mục cấu hình của phiên bản Photoshop đã chọn.");

            int synced = 0;
            CopyFolderSafe(Path.Combine(srcRoot, "Presets"), Path.Combine(dstRoot, "Presets"), ref synced);

            string srcSet = Path.Combine(srcRoot, sourcePsName + " Settings");
            string dstSet = Path.Combine(dstRoot, targetPsName + " Settings");
            Directory.CreateDirectory(dstSet);

            CopyFolderSafe(Path.Combine(srcSet, "WorkSpaces"), Path.Combine(dstSet, "WorkSpaces"), ref synced);
            CopyFolderSafe(Path.Combine(srcSet, "WorkSpaces (Modified)"), Path.Combine(dstSet, "WorkSpaces (Modified)"), ref synced);

            foreach (string psp in PhotoshopGearPspFiles)
            {
                string sFile = Path.Combine(srcSet, psp);
                if (File.Exists(sFile))
                {
                    File.Copy(sFile, Path.Combine(dstSet, psp), true);
                    synced++;
                }
            }

            return string.Format("🔄 Đã đồng bộ {0:N0} tệp Action, Brush, Preset, Workspace & Phím tắt từ [{1}] sang [{2}] thành công!",
                synced, sourcePsName, targetPsName);
        }

        private static void CopyFolderSafe(string srcDir, string dstDir, ref int count)
        {
            if (!Directory.Exists(srcDir)) return;
            Directory.CreateDirectory(dstDir);
            DirectoryInfo di = new DirectoryInfo(srcDir);

            foreach (FileInfo fi in di.GetFiles())
            {
                try
                {
                    fi.CopyTo(Path.Combine(dstDir, fi.Name), true);
                    count++;
                }
                catch { }
            }

            foreach (DirectoryInfo sub in di.GetDirectories())
            {
                if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                CopyFolderSafe(sub.FullName, Path.Combine(dstDir, sub.Name), ref count);
            }
        }
    }
}
