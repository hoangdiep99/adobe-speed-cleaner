using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

[assembly: AssemblyTitle("Adobe Speed Cleaner Pro v2.8.0")]
[assembly: AssemblyDescription("Trung tâm Bảo trì 1 chạm, Dọn Cache, SQLite LRCAT Vacuum, Safe Patch + Snapshot & Cứu hộ Adobe")]
[assembly: AssemblyCompany("DIP Studio")]
[assembly: AssemblyProduct("Adobe Speed Cleaner Pro")]
[assembly: AssemblyCopyright("Copyright (c) 2026 DIP Studio")]
[assembly: AssemblyVersion("2.8.0.0")]
[assembly: AssemblyFileVersion("2.8.0.0")]
[assembly: ComVisible(false)]

namespace AdobeSpeedCleaner
{
    public static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        // Standard CLI Exit Codes for Technicians & Deployment Scripts:
        // 0 = OK, 1 = General CLI Usage/Error, 2 = Locked / Skipped / Partial, 3 = SHA-256 / Integrity Mismatch
        public const int ExitOk = 0;
        public const int ExitError = 1;
        public const int ExitLockedOrPartial = 2;
        public const int ExitHashMismatch = 3;

        [STAThread]
        public static int Main(string[] args)
        {
            RescueAndTweaksService.CleanupOldSelfUpdateFile();

            if (args != null && args.Length > 0)
            {
                bool dryRun = false;
                string primaryCmd = null;
                List<string> positional = new List<string>();

                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i] ?? "";
                    if (string.Equals(a, "--dry-run", StringComparison.OrdinalIgnoreCase))
                    {
                        dryRun = true;
                    }
                    else if (string.Equals(a, "--snapshot-dir", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        SnapshotEngine.CustomSnapshotRoot = args[++i];
                    }
                    else if (a.StartsWith("--snapshot-dir=", StringComparison.OrdinalIgnoreCase))
                    {
                        SnapshotEngine.CustomSnapshotRoot = a.Substring("--snapshot-dir=".Length).Trim('"');
                    }
                    else if (primaryCmd == null && a.StartsWith("--", StringComparison.Ordinal))
                    {
                        primaryCmd = a;
                    }
                    else
                    {
                        positional.Add(a);
                    }
                }

                if (string.Equals(primaryCmd, "--scan-only", StringComparison.OrdinalIgnoreCase))
                    return RunCliScanOnly();
                if (string.Equals(primaryCmd, "--auto-clean", StringComparison.OrdinalIgnoreCase))
                    return RunCliAutoClean(false, dryRun);
                if (string.Equals(primaryCmd, "--auto-clean-if-idle", StringComparison.OrdinalIgnoreCase))
                    return RunCliAutoClean(true, dryRun);
                if (dryRun && primaryCmd == null)
                    return RunCliAutoClean(false, true);
                if (string.Equals(primaryCmd, "--verify-sha256", StringComparison.OrdinalIgnoreCase))
                    return RunCliVerifySha256(positional);
                if (string.Equals(primaryCmd, "--self-test", StringComparison.OrdinalIgnoreCase))
                    return RunCliUnitSelfTests();
                if (string.Equals(primaryCmd, "--verify-ui", StringComparison.OrdinalIgnoreCase))
                {
                    Application testApp = new Application();
                    MainWindowController testCtrl = new MainWindowController();
                    testCtrl.DisposeTray();
                    Console.WriteLine("UI_V27_VERIFY_OK: " + testCtrl.Window.Title);
                    return ExitOk;
                }
                if (string.Equals(primaryCmd, "--ping-telemetry", StringComparison.OrdinalIgnoreCase))
                {
                    bool ok = TelemetryService.SendAppOpenSync();
                    Console.WriteLine("TELEMETRY_PING: " + (ok ? "OK" : "FAIL") + " | DeviceHash=" + TelemetryService.GetAnonymousDeviceId());
                    return ok ? ExitOk : ExitError;
                }
            }

            try { SetProcessDPIAware(); } catch { }

            Application app = new Application();
            MainWindowController controller = new MainWindowController();
            app.Run(controller.Window);
            return 0;
        }

        private static int RunCliScanOnly()
        {
            Console.OutputEncoding = Encoding.UTF8;
            List<CacheCategoryItem> cats = CleanerEngine.BuildDefaultCategories();
            CleanerEngine.ScanCategories(cats);
            SystemStatusSummary sys = CleanerEngine.GetSystemStatus();
            List<JunctionFolderItem> juncs = JunctionAndLightroomService.BuildManageableJunctionFolders();
            JunctionAndLightroomService.RefreshJunctionFolderStates(juncs, true);
            List<LightroomCatalogItem> lrs = JunctionAndLightroomService.DiscoverLightroomCatalogs(null);
            List<AdobePluginItem> plugins = GearAndPluginService.DiscoverThirdPartyPlugins();
            GearBackupSummary gear = GearAndPluginService.InspectUserGear();
            List<AutoRecoverFileItem> recs = RescueAndTweaksService.FindCrashAutoRecoverFiles();
            int smartScore;
            List<SmartConfigFinding> findings = SmartConfigAndProfileService.InspectAllAdobeConfigs(out smartScore);

            Console.WriteLine("=== ADOBE SPEED CLEANER PRO v2.8.0 - BAO CAO TONG THE ===");
            Console.WriteLine(string.Format(">>> DIEM CAU HINH THONG MINH (SMART CONFIG SCORE): {0}/100 ({1} hang muc) | SnapshotDir: {2}",
                smartScore, findings.Count, SnapshotEngine.GetSnapshotRootDirectory()));
            foreach (SmartConfigFinding f in findings)
            {
                Console.WriteLine(string.Format("  [{0}] {1} -> {2}", f.BadgeText, f.Title, f.CurrentValueText));
            }
            foreach (CacheCategoryItem c in cats)
            {
                Console.WriteLine(string.Format("[{0}] {1,-10} ({2,5} tep) | {3}",
                    c.IsSafeDefault ? "SAFE" : "OPT ", c.SizeFormatted, c.FileCount, c.Title));
            }
            Console.WriteLine(string.Format("--- DO NGHE ADOBE: ACR/LR={0} | PS={1} ({2} ban) | LUTs={3} | UserPlugins={4} ---",
                FormatUtils.FormatBytes(gear.CameraRawPresetsBytes),
                FormatUtils.FormatBytes(gear.PhotoshopGearBytes),
                gear.InstalledPhotoshopNames.Count,
                FormatUtils.FormatBytes(gear.LutsBytes),
                FormatUtils.FormatBytes(gear.UserPluginsBytes)));
            Console.WriteLine(string.Format("--- PLUGINS & PANELS PHAT HIEN ({0} muc) | PlayerDebugMode={1} ---",
                plugins.Count, GearAndPluginService.IsPlayerDebugModeEnabled()));
            foreach (AdobePluginItem p in plugins.Take(12))
            {
                Console.WriteLine(string.Format("  [INSTALLED] [{0}] {1} ({2})",
                    p.KindBadge, p.DisplayName, p.SizeText));
            }
            Console.WriteLine(string.Format("--- AUTORECOVER FILES: {0} tep | LR CATALOGS: {1} | WACOM FIX: {2} ---",
                recs.Count, lrs.Count, RescueAndTweaksService.IsWacomWindowsInkFixApplied()));
            Console.WriteLine(string.Format("O he thong ({0}): Trong {1:0.0} GB | {2}",
                sys.SystemDriveName, sys.SystemDriveFreeGB, sys.ScratchRecommendationText));
            return 0;
        }

        private static int RunCliAutoClean(bool skipIfAdobeOpen, bool dryRun)
        {
            Console.OutputEncoding = Encoding.UTF8;
            try
            {
                SystemStatusSummary sys = CleanerEngine.GetSystemStatus();
                string logPath = HardwareAndHealthService.GetAutoCleanLogPath();

                if (skipIfAdobeOpen && sys.RunningCreativeApps.Count > 0)
                {
                    string skipMsg = string.Format("[{0:dd/MM/yyyy HH:mm}] [SKIPPED_LOCKED] Tạm hoãn tự dọn do đang mở: {1}",
                        DateTime.Now, string.Join(", ", sys.RunningCreativeApps.ToArray()));
                    if (!dryRun)
                        File.AppendAllText(logPath, skipMsg + Environment.NewLine, Encoding.UTF8);
                    Console.WriteLine(skipMsg);
                    return ExitLockedOrPartial;
                }

                List<CacheCategoryItem> cats = CleanerEngine.BuildDefaultCategories();
                CleanerEngine.ScanCategories(cats);
                CleanResultSummary res = CleanerEngine.CleanSelectedCategories(cats, null, dryRun);

                int killed = 0;
                long ramFreed = 0;
                if (!dryRun)
                    CleanerEngine.StopAdobeBackgroundProcesses(out killed, out ramFreed);

                string entry = string.Format("[{0:dd/MM/yyyy HH:mm}] {1} Giải phóng: {2} ({3} tệp) | OK={4} nhóm, Skipped(Locked)={5} tệp, Failed={6} tệp | RAM={7}.",
                    DateTime.Now,
                    dryRun ? "[DRY-RUN SIMULATION]" : "[AUTO-CLEAN]",
                    FormatUtils.FormatBytes(res.BytesFreed),
                    res.FilesDeleted,
                    res.CategoriesOk,
                    res.FilesSkippedLocked,
                    res.FilesFailed,
                    FormatUtils.FormatBytes(ramFreed));

                if (!dryRun)
                    File.AppendAllText(logPath, entry + Environment.NewLine, Encoding.UTF8);

                if (!skipIfAdobeOpen || dryRun)
                {
                    Console.WriteLine(entry);
                    foreach (string l in res.Logs) Console.WriteLine("  " + l);
                }

                return res.HasLockedOrFailed ? ExitLockedOrPartial : ExitOk;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("AUTO_CLEAN_ERROR: " + ex.Message);
                return ExitError;
            }
        }

        private static int RunCliVerifySha256(List<string> positional)
        {
            Console.OutputEncoding = Encoding.UTF8;
            if (positional == null || positional.Count < 2)
            {
                Console.Error.WriteLine("Usage: AdobeSpeedCleaner_CLI.exe --verify-sha256 <file_path> <expected_sha256>");
                return ExitError;
            }

            string filePath = positional[0];
            string expected = positional[1].Trim().ToLowerInvariant();
            if (!File.Exists(filePath))
            {
                Console.Error.WriteLine("VERIFY_ERROR: File not found: " + filePath);
                return ExitError;
            }

            string actual = SnapshotEngine.ComputeSha256Hex(filePath);
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("SHA256_MISMATCH: expected=" + expected + " actual=" + actual);
                return ExitHashMismatch;
            }

            Console.WriteLine("SHA256_OK: " + actual);
            return ExitOk;
        }

        private static int RunCliUnitSelfTests()
        {
            Console.OutputEncoding = Encoding.UTF8;
            string tempTestRoot = Path.Combine(Path.GetTempPath(), "ASC_SelfTest_" + Guid.NewGuid().ToString("N"));
            string prevSnapRoot = SnapshotEngine.CustomSnapshotRoot;
            string testRegSubKey = @"Software\AdobeSpeedCleaner\SelfTestTemp";

            try
            {
                Directory.CreateDirectory(tempTestRoot);
                SnapshotEngine.CustomSnapshotRoot = Path.Combine(tempTestRoot, "Snapshots");

                // Test 1: Snapshot & Revert (File + SHA-256 + HKCU Registry)
                string dummyFile = Path.Combine(tempTestRoot, "DummyPrefs.agprefs");
                File.WriteAllText(dummyFile, "prefs = {\r\n\tuseGPUCompute = false,\r\n}", Encoding.UTF8);
                using (Microsoft.Win32.RegistryKey rk = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(testRegSubKey))
                {
                    rk.SetValue("MemoryUsage64", 70, Microsoft.Win32.RegistryValueKind.DWord);
                }

                ConfigSnapshotBuilder sb = new ConfigSnapshotBuilder("unit_test_item", "SelfTest");
                sb.CaptureFile(dummyFile);
                sb.CaptureHkcuValue(testRegSubKey, "MemoryUsage64");
                sb.CommitManifest("unit_test_item");

                File.WriteAllText(dummyFile, "prefs = {\r\n\tuseGPUCompute = true,\r\n}", Encoding.UTF8);
                using (Microsoft.Win32.RegistryKey rk = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(testRegSubKey))
                {
                    rk.SetValue("MemoryUsage64", 85, Microsoft.Win32.RegistryValueKind.DWord);
                }

                SnapshotEngine.RevertLatestSnapshotForFinding("unit_test_item");
                string restoredContent = File.ReadAllText(dummyFile, Encoding.UTF8);
                int restoredRegVal = 0;
                using (Microsoft.Win32.RegistryKey rk = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(testRegSubKey, false))
                {
                    restoredRegVal = Convert.ToInt32(rk.GetValue("MemoryUsage64", 0));
                }

                if (restoredContent.IndexOf("false", StringComparison.Ordinal) < 0 || restoredRegVal != 70)
                    throw new Exception("Test 1 Failed: Snapshot revert did not restore exact file/registry values.");
                Console.WriteLine("[PASS] Test 1: ConfigSnapshotBuilder + SHA-256 Manifest + Per-Item Revert");

                // Test 2: SafeBinaryPatcher Schema Validation & Drift Rejection
                byte[] validBuf = Encoding.GetEncoding(28591).GetBytes("8B64GeneralPreferences__ScrDVlLs____openglEnabledbool\x00__CLComputebool\x00__SnifferCrasheslong\x00\x00\x00\x02____");
                string msgOk;
                SafePatchStatus stOk = SafeBinaryPatcher.TryPatchMachinePrefsBuffer(validBuf, out msgOk);
                if (stOk != SafePatchStatus.Success)
                    throw new Exception("Test 2A Failed: Expected valid ActionDescriptor buffer to patch cleanly: " + msgOk);

                byte[] driftedBuf = Encoding.GetEncoding(28591).GetBytes("8B64GeneralPreferences__openglEnabledbool\x7F____"); // 0x7F is invalid bool byte!
                string msgDrift;
                SafePatchStatus stDrift = SafeBinaryPatcher.TryPatchMachinePrefsBuffer(driftedBuf, out msgDrift);
                if (stDrift != SafePatchStatus.SkippedSchemaMismatch)
                    throw new Exception("Test 2B Failed: Expected schema-drifted buffer to return SkippedSchemaMismatch.");
                Console.WriteLine("[PASS] Test 2: SafeBinaryPatcher Schema Validation & Read-Only Drift Guard");

                // Test 3: PE & Authenticode Verifier on self binary
                string selfExe = Assembly.GetExecutingAssembly().Location;
                string sigInfo;
                if (!RescueAndTweaksService.VerifyExecutablePeAndOptionalAuthenticode(selfExe, out sigInfo))
                    throw new Exception("Test 3 Failed: Self binary failed PE/Authenticode check.");
                Console.WriteLine("[PASS] Test 3: PE & Authenticode Verifier (" + sigInfo + ")");

                // Test 4: Native winsqlite3.dll Lightroom .lrcat VACUUM + Integrity Check + Snapshot
                string testLrcat = Path.Combine(tempTestRoot, "Wedding_ẢnhCưới.lrcat");
                JunctionAndLightroomService.CreateFragmentedTestSqliteCatalog(testLrcat);
                long sizeBeforeVac = new FileInfo(testLrcat).Length;
                LightroomCatalogItem lrItem = JunctionAndLightroomService.InspectCatalogFile(testLrcat);
                JunctionAndLightroomService.OptimizeLightroomCatalogSqlite(lrItem, true);
                long sizeAfterVac = new FileInfo(testLrcat).Length;
                string vacSnapTime;
                if (sizeAfterVac >= sizeBeforeVac || !SnapshotEngine.HasActiveSnapshot("lrcat_vacuum_Wedding_ẢnhCưới", out vacSnapTime))
                    throw new Exception(string.Format("Test 4 Failed: Expected SQLite VACUUM to shrink catalog ({0} -> {1}) and save snapshot.", sizeBeforeVac, sizeAfterVac));
                Console.WriteLine(string.Format("[PASS] Test 4: winsqlite3.dll LRCAT VACUUM + Integrity Check ({0} -> {1} bytes)", sizeBeforeVac, sizeAfterVac));

                Console.WriteLine("ALL_SELF_TESTS_PASSED");
                return ExitOk;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("SELF_TEST_FAILED: " + ex.Message);
                return ExitError;
            }
            finally
            {
                SnapshotEngine.CustomSnapshotRoot = prevSnapRoot;
                try { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(testRegSubKey, false); } catch { }
                try { if (Directory.Exists(tempTestRoot)) Directory.Delete(tempTestRoot, true); } catch { }
            }
        }
    }

    public class MainWindowController
    {
        public Window Window { get; private set; }

        private ObservableCollection<CacheCategoryItem> _categories;
        private ObservableCollection<JunctionFolderItem> _junctionItems;
        private ObservableCollection<AdobePluginItem> _pluginItems;
        private ObservableCollection<LightroomCatalogItem> _lrCatalogs;
        private ObservableCollection<AutoRecoverFileItem> _autoRecoverItems;
        private ObservableCollection<LiveAdobeProcessItem> _liveProcessItems;
        private ObservableCollection<SmartConfigFinding> _smartConfigItems;
        private ObservableCollection<HealthCheckItem> _healthItems;

        private List<string> _extraLrSearchFolders;
        private List<AdobePrefAppItem> _prefApps;
        private GitHubUpdateInfo _latestUpdateInfo;
        private bool _isBusy;

        // System Tray & Scratch Disk Watcher
        private WinForms.NotifyIcon _trayIcon;
        private DispatcherTimer _trayWatchTimer;
        private DateTime _lastLowDiskAlertUtc = DateTime.MinValue;

        // Header & KPI Controls
        private Button _btnHeaderUpdate;
        private Button _btnExpressOneClick;
        private Button _btnSmartScoreBadge;
        private Button _btnMinimizeTray;
        private Button _btnTurboHeader;
        private Button _btnQuickKillRam;
        private TextBlock _kpiSelectedSize;
        private TextBlock _kpiSelectedSub;
        private TextBlock _kpiDriveTitle;
        private TextBlock _kpiDriveSub;
        private TextBlock _kpiRamTitle;
        private TextBlock _kpiRamSub;
        private Border _runningAppBanner;
        private TextBlock _runningAppBannerText;

        // Storage Visual Breakdown Bar
        private ColumnDefinition _colBarCache;
        private ColumnDefinition _colBarRelocOnC;
        private ColumnDefinition _colBarRelocated;
        private TextBlock _txtLegendCache;
        private TextBlock _txtLegendRelocOnC;
        private TextBlock _txtLegendRelocated;

        // Tabs & Lists
        private TabControl _mainTabControl;
        private ItemsControl _categoryListControl;
        private ItemsControl _junctionListControl;
        private ItemsControl _pluginListControl;
        private ItemsControl _lrCatalogListControl;
        private ItemsControl _autoRecoverListControl;
        private ItemsControl _liveProcListControl;
        private ItemsControl _smartConfigListControl;
        private ItemsControl _healthListControl;

        // Tab 2 Controls (Multi-Folder Junction)
        private ComboBox _cmbTargetDrives;
        private CheckBox _chkCleanOldStubs;
        private TextBlock _txtJunctionSummary;

        // Tab 3 Controls (Gear Backup/Sync & Plugins)
        private TextBlock _txtGearSummary;
        private CheckBox _chkGearAcr;
        private CheckBox _chkGearPs;
        private CheckBox _chkGearLuts;
        private CheckBox _chkGearPlugins;
        private Button _btnExportGearZip;
        private Button _btnImportGearZip;
        private ComboBox _cmbSyncPsSource;
        private ComboBox _cmbSyncPsTarget;
        private Button _btnSyncPsNow;
        private TextBlock _txtPlayerDebugStatus;
        private Button _btnEnablePlayerDebug;
        private Button _btnRefreshPlugins;

        // Tab 4 Controls (Lightroom)
        private Button _btnLrScanFolder;
        private Button _btnLrRefresh;
        private TextBlock _txtLrSummary;

        // Tab 5 Controls (Remove Tool Fixer, Crash Rescue & Quick Tweaks)
        private CheckBox _chkRemoveToolPreserveExt;
        private CheckBox _chkRemoveToolRelaunchPs;
        private Button _btnFixRemoveToolNow;
        private TextBlock _txtLiveProcSummary;
        private Button _btnRefreshLiveProcs;
        private TextBlock _txtAutoRecoverSummary;
        private Button _btnRefreshAutoRecover;
        private TextBlock _txtWacomStatus;
        private Button _btnEnableWacomFix;
        private Button _btnDisableWacomFix;
        private Button _btnRevertWacomSnap;
        private TextBlock _txtAgsServiceStatus;
        private Button _btnStopAgsSession;
        private Button _btnLockAgsServices;
        private Button _btnRestoreAgsDefault;

        // Tab 6 Controls (Smart Config Inspector, Snapshots, Health, Turbo, Schedule, Prefs Reset, Update, Log)
        private TextBlock _txtSmartScoreTitle;
        private Button _btnOpenSnapshotsFolder;
        private Button _btnOpenOpsLog;
        private Button _btnAutoFixAllConfigs;
        private CheckBox _chkTurboStopServices;
        private Button _btnRunTurboTab;
        private TextBlock _tweakStartupStatus;
        private Button _btnDisableStartup;
        private Button _btnEnableStartup;
        private Button _btnHighPerfPower;
        private TextBlock _txtScheduleStatus;
        private Button _btnEnableSchedule;
        private Button _btnDisableSchedule;
        private ComboBox _cmbPrefApps;
        private Button _btnResetPrefs;
        private Button _btnOpenBackupFolder;
        private Button _btnCheckUpdateManual;
        private CheckBox _chkTelemetryEnabled;
        private TextBox _logBox;

        // Footer Controls
        private TextBlock _statusText;
        private ProgressBar _progressBar;
        private Button _btnScan;
        private Button _btnSelectSafe;
        private Button _btnCleanNow;

        public MainWindowController()
        {
            _categories = new ObservableCollection<CacheCategoryItem>();
            _junctionItems = new ObservableCollection<JunctionFolderItem>();
            _pluginItems = new ObservableCollection<AdobePluginItem>();
            _lrCatalogs = new ObservableCollection<LightroomCatalogItem>();
            _autoRecoverItems = new ObservableCollection<AutoRecoverFileItem>();
            _liveProcessItems = new ObservableCollection<LiveAdobeProcessItem>();
            _smartConfigItems = new ObservableCollection<SmartConfigFinding>();
            _healthItems = new ObservableCollection<HealthCheckItem>();
            _extraLrSearchFolders = new List<string>();

            BuildWindowFromXaml();
            BindControls();
            InitSystemTrayAndWatcher();

            Window.Loaded += OnWindowLoaded;
            Window.Closed += delegate { DisposeTray(); };
        }

        public void DisposeTray()
        {
            try
            {
                if (_trayWatchTimer != null) _trayWatchTimer.Stop();
                if (_trayIcon != null)
                {
                    _trayIcon.Visible = false;
                    _trayIcon.Dispose();
                    _trayIcon = null;
                }
            }
            catch { }
        }

        private void InitSystemTrayAndWatcher()
        {
            try
            {
                _trayIcon = new WinForms.NotifyIcon();
                _trayIcon.Text = "Adobe Speed Cleaner Pro v2.8.0 (Trực bảo vệ Scratch Disk)";
                try
                {
                    string exePath = Assembly.GetExecutingAssembly().Location;
                    _trayIcon.Icon = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
                }
                catch
                {
                    _trayIcon.Icon = System.Drawing.SystemIcons.Shield;
                }

                WinForms.ContextMenuStrip menu = new WinForms.ContextMenuStrip();
                menu.Items.Add("⚡ Mở Adobe Speed Cleaner Pro", null, delegate { RestoreFromTray(); });
                menu.Items.Add("✨ Bảo trì nhanh toàn diện 1 chạm", null, delegate
                {
                    RestoreFromTray();
                    ExecuteOneClickExpressAsync();
                });
                menu.Items.Add("🪄 Sửa nhanh lỗi Remove Tool & AI Photoshop", null, delegate
                {
                    RestoreFromTray();
                    _mainTabControl.SelectedIndex = 4;
                    HandleFixRemoveToolClick();
                });
                menu.Items.Add("🚀 Kích hoạt nhanh Studio Turbo Mode", null, delegate
                {
                    RestoreFromTray();
                    ExecuteStudioTurboMode(false);
                });
                menu.Items.Add("🧹 Dọn nóng rác tạm & Giải phóng RAM ngầm", null, delegate
                {
                    Task.Run(delegate
                    {
                        List<CacheCategoryItem> cats = CleanerEngine.BuildDefaultCategories();
                        CleanerEngine.ScanCategories(cats);
                        CleanResultSummary res = CleanerEngine.CleanSelectedCategories(cats, null);
                        int killed;
                        long ram;
                        CleanerEngine.StopAdobeBackgroundProcesses(out killed, out ram);
                        Window.Dispatcher.Invoke(new Action(delegate
                        {
                            if (_trayIcon != null)
                            {
                                _trayIcon.ShowBalloonTip(3500, "Adobe Speed Cleaner Pro",
                                    string.Format("Đã dọn nóng {0} rác tạm & giải phóng {1} RAM ngầm!",
                                        FormatUtils.FormatBytes(res.BytesFreed), FormatUtils.FormatBytes(ram)),
                                    WinForms.ToolTipIcon.Info);
                            }
                            StartFullScanAsync();
                        }));
                    });
                });
                menu.Items.Add(new WinForms.ToolStripSeparator());
                menu.Items.Add("❌ Thoát hoàn toàn", null, delegate
                {
                    DisposeTray();
                    Window.Close();
                });

                _trayIcon.ContextMenuStrip = menu;
                _trayIcon.DoubleClick += delegate { RestoreFromTray(); };
                _trayIcon.Visible = true;

                // Low Scratch Disk background watcher every 3 minutes (0% CPU)
                _trayWatchTimer = new DispatcherTimer();
                _trayWatchTimer.Interval = TimeSpan.FromMinutes(3);
                _trayWatchTimer.Tick += delegate
                {
                    if (_isBusy) return;
                    Task.Run(delegate
                    {
                        try
                        {
                            SystemStatusSummary sys = CleanerEngine.GetSystemStatus();
                            if (sys.SystemDriveFreeGB < 15.0 &&
                                sys.RunningCreativeApps.Count > 0 &&
                                (DateTime.UtcNow - _lastLowDiskAlertUtc).TotalMinutes >= 15)
                            {
                                _lastLowDiskAlertUtc = DateTime.UtcNow;
                                Window.Dispatcher.Invoke(new Action(delegate
                                {
                                    if (_trayIcon != null)
                                    {
                                        _trayIcon.ShowBalloonTip(5000, "⚠ Cảnh báo ổ Scratch Disk sắp đầy!",
                                            string.Format("Ổ {0} chỉ còn trống {1:0.0} GB khi đang mở {2}. Nhấp chuột phải vào khay để Dọn nóng ngay tránh treo app!",
                                                sys.SystemDriveName, sys.SystemDriveFreeGB, string.Join(", ", sys.RunningCreativeApps.ToArray())),
                                            WinForms.ToolTipIcon.Warning);
                                    }
                                }));
                            }
                        }
                        catch { }
                    });
                };
                _trayWatchTimer.Start();
            }
            catch { }
        }

        private void MinimizeToTray()
        {
            Window.Hide();
            if (_trayIcon != null)
            {
                _trayIcon.ShowBalloonTip(2500, "Adobe Speed Cleaner Pro v2.8.0",
                    "Đang trực nhẹ ở khay hệ thống (0% CPU) để canh dung lượng Scratch Disk. Nhấp đúp để mở lại.",
                    WinForms.ToolTipIcon.Info);
            }
        }

        private void RestoreFromTray()
        {
            Window.Show();
            if (Window.WindowState == WindowState.Minimized)
                Window.WindowState = WindowState.Normal;
            Window.Activate();
        }

        private void BuildWindowFromXaml()
        {
            string xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
        xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='Adobe Speed Cleaner Pro v2.8.0 — Bảo Trì 1 Chạm, Safe Patch + Snapshot, LRCAT Vacuum &amp; Cứu Hộ Adobe'
        Width='1140' Height='795' MinWidth='990' MinHeight='680'
        WindowStartupLocation='CenterScreen'
        Background='#0B1120' Foreground='#F8FAFC'
        FontFamily='Segoe UI'>
    <Window.Resources>
        <Style x:Key='CardStyle' TargetType='Border'>
            <Setter Property='Background' Value='#151F32'/>
            <Setter Property='BorderBrush' Value='#26354D'/>
            <Setter Property='BorderThickness' Value='1'/>
            <Setter Property='CornerRadius' Value='10'/>
            <Setter Property='Padding' Value='14,11'/>
        </Style>

        <Style x:Key='PrimaryButton' TargetType='Button'>
            <Setter Property='Background' Value='#2563EB'/>
            <Setter Property='Foreground' Value='#FFFFFF'/>
            <Setter Property='FontWeight' Value='SemiBold'/>
            <Setter Property='FontSize' Value='12.8'/>
            <Setter Property='Padding' Value='14,7.5'/>
            <Setter Property='BorderThickness' Value='0'/>
            <Setter Property='Cursor' Value='Hand'/>
            <Setter Property='Template'>
                <Setter.Value>
                    <ControlTemplate TargetType='Button'>
                        <Border x:Name='bd' Background='{TemplateBinding Background}' CornerRadius='8' Padding='{TemplateBinding Padding}'>
                            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property='IsMouseOver' Value='True'>
                                <Setter TargetName='bd' Property='Background' Value='#1D4ED8'/>
                            </Trigger>
                            <Trigger Property='IsEnabled' Value='False'>
                                <Setter TargetName='bd' Property='Background' Value='#273449'/>
                                <Setter Property='Foreground' Value='#64748B'/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>

        <Style x:Key='TurboButton' TargetType='Button' BasedOn='{StaticResource PrimaryButton}'>
            <Setter Property='Background' Value='#7C3AED'/>
            <Setter Property='Template'>
                <Setter.Value>
                    <ControlTemplate TargetType='Button'>
                        <Border x:Name='bd' Background='{TemplateBinding Background}' CornerRadius='8' Padding='{TemplateBinding Padding}'>
                            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property='IsMouseOver' Value='True'>
                                <Setter TargetName='bd' Property='Background' Value='#6D28D9'/>
                            </Trigger>
                            <Trigger Property='IsEnabled' Value='False'>
                                <Setter TargetName='bd' Property='Background' Value='#273449'/>
                                <Setter Property='Foreground' Value='#64748B'/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>

        <Style x:Key='DangerButton' TargetType='Button' BasedOn='{StaticResource PrimaryButton}'>
            <Setter Property='Background' Value='#DC2626'/>
            <Setter Property='Template'>
                <Setter.Value>
                    <ControlTemplate TargetType='Button'>
                        <Border x:Name='bd' Background='{TemplateBinding Background}' CornerRadius='8' Padding='{TemplateBinding Padding}'>
                            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property='IsMouseOver' Value='True'>
                                <Setter TargetName='bd' Property='Background' Value='#B91C1C'/>
                            </Trigger>
                            <Trigger Property='IsEnabled' Value='False'>
                                <Setter TargetName='bd' Property='Background' Value='#273449'/>
                                <Setter Property='Foreground' Value='#64748B'/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>

        <Style x:Key='SuccessButton' TargetType='Button' BasedOn='{StaticResource PrimaryButton}'>
            <Setter Property='Background' Value='#059669'/>
            <Setter Property='Template'>
                <Setter.Value>
                    <ControlTemplate TargetType='Button'>
                        <Border x:Name='bd' Background='{TemplateBinding Background}' CornerRadius='8' Padding='{TemplateBinding Padding}'>
                            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property='IsMouseOver' Value='True'>
                                <Setter TargetName='bd' Property='Background' Value='#047857'/>
                            </Trigger>
                            <Trigger Property='IsEnabled' Value='False'>
                                <Setter TargetName='bd' Property='Background' Value='#273449'/>
                                <Setter Property='Foreground' Value='#64748B'/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>

        <Style x:Key='SecondaryButton' TargetType='Button'>
            <Setter Property='Background' Value='#1E293B'/>
            <Setter Property='Foreground' Value='#E2E8F0'/>
            <Setter Property='BorderBrush' Value='#334155'/>
            <Setter Property='BorderThickness' Value='1'/>
            <Setter Property='FontSize' Value='12'/>
            <Setter Property='FontWeight' Value='SemiBold'/>
            <Setter Property='Padding' Value='11,6'/>
            <Setter Property='Cursor' Value='Hand'/>
            <Setter Property='Template'>
                <Setter.Value>
                    <ControlTemplate TargetType='Button'>
                        <Border x:Name='bd' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='7' Padding='{TemplateBinding Padding}'>
                            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property='IsMouseOver' Value='True'>
                                <Setter TargetName='bd' Property='Background' Value='#29374E'/>
                                <Setter TargetName='bd' Property='BorderBrush' Value='#475569'/>
                            </Trigger>
                            <Trigger Property='IsEnabled' Value='False'>
                                <Setter Property='Opacity' Value='0.45'/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>
    </Window.Resources>

    <Grid Margin='17,12,17,12'>
        <Grid.RowDefinitions>
            <RowDefinition Height='Auto'/>
            <RowDefinition Height='Auto'/>
            <RowDefinition Height='Auto'/>
            <RowDefinition Height='*'/>
            <RowDefinition Height='Auto'/>
        </Grid.RowDefinitions>

        <!-- HEADER -->
        <Grid Grid.Row='0' Margin='0,0,0,10'>
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width='*'/>
                <ColumnDefinition Width='Auto'/>
            </Grid.ColumnDefinitions>
            <StackPanel Orientation='Horizontal' VerticalAlignment='Center'>
                <Border Width='40' Height='40' CornerRadius='10' Background='#2563EB' Margin='0,0,11,0'>
                    <TextBlock Text='⚡' FontSize='21' HorizontalAlignment='Center' VerticalAlignment='Center'/>
                </Border>
                <StackPanel VerticalAlignment='Center'>
                    <StackPanel Orientation='Horizontal' VerticalAlignment='Center'>
                        <TextBlock Text='Adobe Speed Cleaner' FontSize='19.5' FontWeight='Bold' Foreground='#F8FAFC' Margin='0,0,8,0'/>
                        <Border Background='#064E3B' BorderBrush='#10B981' BorderThickness='1' CornerRadius='5' Padding='7,1' VerticalAlignment='Center'>
                            <TextBlock Text='PRO STUDIO v2.8' FontSize='10.2' FontWeight='Bold' Foreground='#6EE7B7'/>
                        </Border>
                    </StackPanel>
                    <TextBlock Text='Bảo trì 1 chạm • Quét Render cũ đa ổ đĩa • Chống phân mảnh SQLite .lrcat • Safe Config + Snapshot • Fix Remove Tool'
                               FontSize='11.5' Foreground='#94A3B8' Margin='0,2,0,0'/>
                </StackPanel>
            </StackPanel>
            <StackPanel Grid.Column='1' Orientation='Horizontal' VerticalAlignment='Center'>
                <Button x:Name='BtnHeaderUpdate' Visibility='Collapsed' Style='{StaticResource SuccessButton}' Margin='0,0,6,0'
                        Content='✨ Cập nhật bản mới'/>
                <Button x:Name='BtnExpressOneClick' Style='{StaticResource SuccessButton}' Margin='0,0,6,0' Padding='12,7'
                        Content='⚡ Bảo trì 1 chạm'/>
                <Button x:Name='BtnSmartScoreBadge' Style='{StaticResource SecondaryButton}' Margin='0,0,6,0'
                        Content='🔬 Cấu hình: --/100'/>
                <Button x:Name='BtnTurboHeader' Style='{StaticResource TurboButton}' Margin='0,0,6,0' Padding='12,7'
                        Content='🚀 Turbo'/>
                <Button x:Name='BtnQuickKillRam' Style='{StaticResource SecondaryButton}' Margin='0,0,6,0'
                        Content='🧹 Xả RAM'/>
                <Button x:Name='BtnMinimizeTray' Style='{StaticResource SecondaryButton}'
                        Content='📌 Khay'/>
            </StackPanel>
        </Grid>

        <!-- 3 KPI CARDS -->
        <Grid Grid.Row='1' Margin='0,0,0,9'>
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width='*'/>
                <ColumnDefinition Width='11'/>
                <ColumnDefinition Width='*'/>
                <ColumnDefinition Width='11'/>
                <ColumnDefinition Width='*'/>
            </Grid.ColumnDefinitions>

            <Border Grid.Column='0' Style='{StaticResource CardStyle}'>
                <StackPanel>
                    <TextBlock Text='DUNG LƯỢNG RÁC ĐÃ CHỌN' FontSize='10.5' FontWeight='Bold' Foreground='#94A3B8'/>
                    <TextBlock x:Name='KpiSelectedSize' Text='Đang quét...' FontSize='21' FontWeight='Bold' Foreground='#38BDF8' Margin='0,3,0,2'/>
                    <TextBlock x:Name='KpiSelectedSub' Text='Đang tính toán tệp cache...' FontSize='11.2' Foreground='#94A3B8'/>
                </StackPanel>
            </Border>

            <Border Grid.Column='2' Style='{StaticResource CardStyle}'>
                <StackPanel>
                    <TextBlock Text='Ổ HỆ THỐNG &amp; GỢI Ý SCRATCH DISK SSD' FontSize='10.5' FontWeight='Bold' Foreground='#94A3B8'/>
                    <TextBlock x:Name='KpiDriveTitle' Text='Ổ C: ...' FontSize='18.8' FontWeight='Bold' Foreground='#F8FAFC' Margin='0,4,0,3'/>
                    <TextBlock x:Name='KpiDriveSub' Text='Đang phân tích NVMe SSD vs HDD...' FontSize='11.2' Foreground='#34D399' TextTrimming='CharacterEllipsis'/>
                </StackPanel>
            </Border>

            <Border Grid.Column='4' Style='{StaticResource CardStyle}'>
                <StackPanel>
                    <TextBlock Text='TIẾN TRÌNH NGẦM ADOBE' FontSize='10.5' FontWeight='Bold' Foreground='#94A3B8'/>
                    <TextBlock x:Name='KpiRamTitle' Text='0 MB RAM' FontSize='18.8' FontWeight='Bold' Foreground='#FBBF24' Margin='0,4,0,3'/>
                    <TextBlock x:Name='KpiRamSub' Text='Đang kiểm tra tiến trình chạy ngầm...' FontSize='11.2' Foreground='#94A3B8'/>
                </StackPanel>
            </Border>
        </Grid>

        <!-- RUNNING CREATIVE APPS WARNING BANNER -->
        <Border x:Name='RunningAppBanner' Grid.Row='2' Visibility='Collapsed'
                Background='#3B2313' BorderBrush='#9A3412' BorderThickness='1' CornerRadius='8' Padding='12,6' Margin='0,0,0,8'>
            <TextBlock x:Name='RunningAppBannerText' Foreground='#FDBA74' FontSize='12' TextWrapping='Wrap'
                       Text='⚠ Phát hiện ứng dụng Adobe đang mở.'/>
        </Border>

        <!-- 6 MAIN TABS -->
        <TabControl x:Name='MainTabControl' Grid.Row='3' Background='#111827' BorderBrush='#26354D' BorderThickness='1' Padding='2'>
            <TabControl.Resources>
                <Style TargetType='TabItem'>
                    <Setter Property='Foreground' Value='#94A3B8'/>
                    <Setter Property='FontSize' Value='12.3'/>
                    <Setter Property='FontWeight' Value='SemiBold'/>
                    <Setter Property='Padding' Value='12,7.5'/>
                    <Setter Property='Cursor' Value='Hand'/>
                    <Setter Property='Template'>
                        <Setter.Value>
                            <ControlTemplate TargetType='TabItem'>
                                <Border x:Name='Bd' Background='#0F172A' BorderBrush='#26354D' BorderThickness='1,1,1,0' CornerRadius='8,8,0,0' Padding='{TemplateBinding Padding}' Margin='0,0,4,0'>
                                    <ContentPresenter ContentSource='Header'/>
                                </Border>
                                <ControlTemplate.Triggers>
                                    <Trigger Property='IsSelected' Value='True'>
                                        <Setter TargetName='Bd' Property='Background' Value='#1E293B'/>
                                        <Setter TargetName='Bd' Property='BorderBrush' Value='#3B82F6'/>
                                        <Setter Property='Foreground' Value='#FFFFFF'/>
                                    </Trigger>
                                </ControlTemplate.Triggers>
                            </ControlTemplate>
                        </Setter.Value>
                    </Setter>
                </Style>
            </TabControl.Resources>

            <!-- ==================== TAB 1: CACHE CLEANER ==================== -->
            <TabItem Header='🧹 1. Dọn Cache'>
                <Grid Margin='10,8,10,6'>
                    <Grid.RowDefinitions>
                        <RowDefinition Height='Auto'/>
                        <RowDefinition Height='*'/>
                    </Grid.RowDefinitions>

                    <Border Grid.Row='0' Background='#151F32' BorderBrush='#26354D' BorderThickness='1' CornerRadius='8' Padding='12,8' Margin='0,0,0,8'>
                        <StackPanel>
                            <Grid Margin='0,0,0,5'>
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width='Auto'/>
                                    <ColumnDefinition Width='*'/>
                                </Grid.ColumnDefinitions>
                                <TextBlock Text='📊 BIỂU ĐỒ DUNG LƯỢNG DỮ LIỆU ADOBE' FontSize='10.5' FontWeight='Bold' Foreground='#94A3B8' VerticalAlignment='Center'/>
                                <WrapPanel Grid.Column='1' HorizontalAlignment='Right' Orientation='Horizontal'>
                                    <TextBlock x:Name='TxtLegendCache' Text='● Cache &amp; Rác tạm: 0 MB' Foreground='#38BDF8' FontSize='11' FontWeight='SemiBold' Margin='12,0,0,0'/>
                                    <TextBlock x:Name='TxtLegendRelocOnC' Text='● Nặng ổ C (Chuyển ổ được): 0 MB' Foreground='#C084FC' FontSize='11' FontWeight='SemiBold' Margin='14,0,0,0'/>
                                    <TextBlock x:Name='TxtLegendRelocated' Text='● Đã chuyển sang ổ phụ: 0 MB' Foreground='#34D399' FontSize='11' FontWeight='SemiBold' Margin='14,0,0,0'/>
                                </WrapPanel>
                            </Grid>
                            <Border CornerRadius='4' ClipToBounds='True' Height='8' Background='#0B1120'>
                                <Grid>
                                    <Grid.ColumnDefinitions>
                                        <ColumnDefinition x:Name='ColBarCache' Width='1*'/>
                                        <ColumnDefinition x:Name='ColBarRelocOnC' Width='1*'/>
                                        <ColumnDefinition x:Name='ColBarRelocated' Width='0.05*'/>
                                    </Grid.ColumnDefinitions>
                                    <Border Grid.Column='0' Background='#38BDF8'/>
                                    <Border Grid.Column='1' Background='#A855F7'/>
                                    <Border Grid.Column='2' Background='#10B981'/>
                                </Grid>
                            </Border>
                        </StackPanel>
                    </Border>

                    <ScrollViewer Grid.Row='1' VerticalScrollBarVisibility='Auto'>
                        <ItemsControl x:Name='CategoryListControl'>
                            <ItemsControl.ItemTemplate>
                                <DataTemplate>
                                    <Border Background='#172135' BorderBrush='#26354D' BorderThickness='1' CornerRadius='8' Padding='12,8.5' Margin='0,0,0,7'>
                                        <Grid>
                                            <Grid.ColumnDefinitions>
                                                <ColumnDefinition Width='Auto'/>
                                                <ColumnDefinition Width='*'/>
                                                <ColumnDefinition Width='Auto'/>
                                                <ColumnDefinition Width='Auto'/>
                                                <ColumnDefinition Width='Auto'/>
                                            </Grid.ColumnDefinitions>

                                            <CheckBox Grid.Column='0' IsChecked='{Binding IsSelected, Mode=TwoWay}' VerticalAlignment='Center' Margin='2,0,12,0'>
                                                <CheckBox.LayoutTransform>
                                                    <ScaleTransform ScaleX='1.18' ScaleY='1.18'/>
                                                </CheckBox.LayoutTransform>
                                            </CheckBox>

                                            <StackPanel Grid.Column='1' VerticalAlignment='Center' Margin='0,0,12,0'>
                                                <WrapPanel Orientation='Horizontal' VerticalAlignment='Center'>
                                                    <TextBlock Text='{Binding Title}' FontSize='13' FontWeight='SemiBold' Foreground='#F1F5F9' Margin='0,0,8,0' VerticalAlignment='Center'/>
                                                    <Border Background='{Binding BadgeBackground}' CornerRadius='4' Padding='6,1.5' VerticalAlignment='Center'>
                                                        <TextBlock Text='{Binding BadgeText}' Foreground='{Binding BadgeForeground}' FontSize='9.6' FontWeight='Bold'/>
                                                    </Border>
                                                </WrapPanel>
                                                <TextBlock Text='{Binding Description}' FontSize='11.4' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,2,0,0'/>
                                            </StackPanel>

                                            <StackPanel Grid.Column='2' VerticalAlignment='Center' HorizontalAlignment='Right' Width='100' Margin='0,0,10,0'>
                                                <TextBlock Text='{Binding SizeFormatted}' Foreground='{Binding SizeColor}' FontSize='14' FontWeight='Bold' TextAlignment='Right'/>
                                                <TextBlock Text='{Binding FileCountFormatted}' Foreground='#64748B' FontSize='10.6' TextAlignment='Right'/>
                                            </StackPanel>

                                            <Button Grid.Column='3' Content='{Binding RelocateButtonText}' Tag='__GO_TAB_JUNCTION__'
                                                    Visibility='{Binding RelocateActionVisibility}'
                                                    Style='{StaticResource PrimaryButton}' Padding='10,5' FontSize='11.3' Margin='0,0,8,0'
                                                    VerticalAlignment='Center'/>

                                            <Button Grid.Column='4' Content='📂 Mở' Tag='{Binding PrimaryOpenPath}'
                                                    Style='{StaticResource SecondaryButton}' Padding='9,5' FontSize='11.3'
                                                    VerticalAlignment='Center'/>
                                        </Grid>
                                    </Border>
                                </DataTemplate>
                            </ItemsControl.ItemTemplate>
                        </ItemsControl>
                    </ScrollViewer>
                </Grid>
            </TabItem>

            <!-- ==================== TAB 2: MULTI-FOLDER JUNCTION ==================== -->
            <TabItem Header='📦 2. Chuyển Ổ Junction'>
                <Grid Margin='11,9,11,7'>
                    <Grid.RowDefinitions>
                        <RowDefinition Height='Auto'/>
                        <RowDefinition Height='*'/>
                    </Grid.RowDefinitions>

                    <Border Grid.Row='0' Background='#16233B' BorderBrush='#2563EB' BorderThickness='1.3' CornerRadius='10' Padding='14,10' Margin='0,0,0,9'>
                        <StackPanel>
                            <TextBlock x:Name='TxtJunctionSummary' FontSize='13.2' FontWeight='Bold' Foreground='#F8FAFC'
                                       Text='📦 Di Chuyển Thư Mục Adobe Nặng Khỏi Ổ C: (Windows Junction mklink /J — Không mất 1 file nào)'/>
                            <TextBlock FontSize='11.5' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,3,0,8'
                                       Text='Chọn ổ đĩa đích bên dưới rồi bấm [📦 Chuyển sang ổ đích]. Tool tự động gắn nhãn [SSD] vs [HDD Cơ]: các mục AI Models / Plugins nên ưu tiên chuyển sang SSD phụ (như ổ D:), còn kho Libraries có thể để ở SSD hoặc HDD dung lượng lớn.'/>
                            <Grid>
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width='Auto'/>
                                    <ColumnDefinition Width='*'/>
                                    <ColumnDefinition Width='Auto'/>
                                </Grid.ColumnDefinitions>
                                <TextBlock Grid.Column='0' Text='Ổ đĩa đích:' FontWeight='SemiBold' Foreground='#CBD5E1' VerticalAlignment='Center' Margin='0,0,10,0'/>
                                <ComboBox x:Name='CmbTargetDrives' Grid.Column='1' Height='33' VerticalContentAlignment='Center' Margin='0,0,14,0'/>
                                <CheckBox x:Name='ChkCleanOldStubs' Grid.Column='2' IsChecked='True' VerticalAlignment='Center' Foreground='#CBD5E1' FontSize='11.6'
                                          Content='Dọn thư mục AdobeID cũ bỏ trống (&lt; 2 MB)'/>
                            </Grid>
                        </StackPanel>
                    </Border>

                    <ScrollViewer Grid.Row='1' VerticalScrollBarVisibility='Auto'>
                        <ItemsControl x:Name='JunctionListControl'>
                            <ItemsControl.ItemTemplate>
                                <DataTemplate>
                                    <Border Background='#172135' BorderBrush='#26354D' BorderThickness='1' CornerRadius='9' Padding='13,10' Margin='0,0,0,8'>
                                        <Grid>
                                            <Grid.ColumnDefinitions>
                                                <ColumnDefinition Width='*'/>
                                                <ColumnDefinition Width='Auto'/>
                                                <ColumnDefinition Width='Auto'/>
                                            </Grid.ColumnDefinitions>
                                            <StackPanel Grid.Column='0' Margin='0,0,14,0'>
                                                <WrapPanel Orientation='Horizontal' VerticalAlignment='Center'>
                                                    <TextBlock Text='{Binding Title}' FontSize='13.2' FontWeight='Bold' Foreground='#F8FAFC' Margin='0,0,8,0'/>
                                                    <Border Background='{Binding StatusBadgeBg}' CornerRadius='4' Padding='6,1.5' VerticalAlignment='Center'>
                                                        <TextBlock Text='{Binding StatusBadgeText}' Foreground='{Binding StatusBadgeFg}' FontSize='9.8' FontWeight='Bold'/>
                                                    </Border>
                                                </WrapPanel>
                                                <TextBlock Text='{Binding Description}' FontSize='11.5' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,3,0,3'/>
                                                <TextBlock Text='{Binding LocationLine}' FontSize='11.2' Foreground='#38BDF8' TextTrimming='CharacterEllipsis'/>
                                            </StackPanel>
                                            <StackPanel Grid.Column='1' VerticalAlignment='Center' HorizontalAlignment='Right' Width='98' Margin='0,0,12,0'>
                                                <TextBlock Text='{Binding SizeFormatted}' FontSize='14.2' FontWeight='Bold' Foreground='#FACC15' TextAlignment='Right'/>
                                                <TextBlock Text='{Binding FileCountFormatted}' FontSize='10.8' Foreground='#64748B' TextAlignment='Right'/>
                                            </StackPanel>
                                            <StackPanel Grid.Column='2' Orientation='Horizontal' VerticalAlignment='Center'>
                                                <Button Content='📦 Chuyển sang ổ đích' Tag='JUNC_MOVE' IsEnabled='{Binding CanMove}'
                                                        Style='{StaticResource SuccessButton}' Padding='11,6' FontSize='11.6' Margin='0,0,6,0'/>
                                                <Button Content='↩ Hoàn tác về C:' Tag='JUNC_RESTORE' IsEnabled='{Binding CanRestore}'
                                                        Style='{StaticResource SecondaryButton}' Padding='10,6' FontSize='11.6' Margin='0,0,6,0'/>
                                                <Button Content='📂 Mở' Tag='JUNC_OPEN' IsEnabled='{Binding Exists}'
                                                        Style='{StaticResource SecondaryButton}' Padding='9,6' FontSize='11.6'/>
                                            </StackPanel>
                                        </Grid>
                                    </Border>
                                </DataTemplate>
                            </ItemsControl.ItemTemplate>
                        </ItemsControl>
                    </ScrollViewer>
                </Grid>
            </TabItem>

            <!-- ==================== TAB 3: ĐỒ NGHỀ & PLUGINS ==================== -->
            <TabItem Header='🎒 3. Đồ Nghề &amp; Plugin'>
                <Grid Margin='11,9,11,7'>
                    <Grid.RowDefinitions>
                        <RowDefinition Height='Auto'/>
                        <RowDefinition Height='Auto'/>
                        <RowDefinition Height='*'/>
                    </Grid.RowDefinitions>

                    <!-- Part A: Gear Backup / Restore / Cross-PS Sync -->
                    <Border Grid.Row='0' Background='#16233B' BorderBrush='#2563EB' BorderThickness='1.2' CornerRadius='10' Padding='13,10' Margin='0,0,0,8'>
                        <StackPanel>
                            <Grid>
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width='*'/>
                                    <ColumnDefinition Width='Auto'/>
                                </Grid.ColumnDefinitions>
                                <StackPanel Margin='0,0,12,0'>
                                    <TextBlock x:Name='TxtGearSummary' Text='🎒 Sao Lưu &amp; Mang Trọn Bộ &quot;Đồ Nghề&quot; Adobe Sang Máy Mới (.ZIP)' FontSize='13.3' FontWeight='Bold' Foreground='#F8FAFC'/>
                                    <WrapPanel Orientation='Horizontal' Margin='0,6,0,0'>
                                        <CheckBox x:Name='ChkGearAcr' IsChecked='True' Foreground='#CBD5E1' FontSize='11.5' Margin='0,0,14,0' Content='Preset màu Camera Raw &amp; Lightroom'/>
                                        <CheckBox x:Name='ChkGearPs' IsChecked='True' Foreground='#CBD5E1' FontSize='11.5' Margin='0,0,14,0' Content='Actions, Brushes, Phím tắt &amp; Workspace PS'/>
                                        <CheckBox x:Name='ChkGearLuts' IsChecked='True' Foreground='#CBD5E1' FontSize='11.5' Margin='0,0,14,0' Content='Kho màu 3D LUTs'/>
                                        <CheckBox x:Name='ChkGearPlugins' IsChecked='True' Foreground='#CBD5E1' FontSize='11.5' Content='UXP &amp; CEP Panels cá nhân'/>
                                    </WrapPanel>
                                </StackPanel>
                                <StackPanel Grid.Column='1' Orientation='Horizontal' VerticalAlignment='Center'>
                                    <Button x:Name='BtnExportGearZip' Style='{StaticResource SuccessButton}' Padding='12,6.5' Margin='0,0,7,0' Content='📦 Xuất Đồ Nghề (.ZIP)'/>
                                    <Button x:Name='BtnImportGearZip' Style='{StaticResource PrimaryButton}' Padding='12,6.5' Content='📥 Nạp Đồ Nghề (.ZIP)'/>
                                </StackPanel>
                            </Grid>

                            <!-- Cross-Photoshop Sync Bar -->
                            <Border Background='#0F172A' BorderBrush='#26354D' BorderThickness='1' CornerRadius='7' Padding='10,6' Margin='0,8,0,0'>
                                <Grid>
                                    <Grid.ColumnDefinitions>
                                        <ColumnDefinition Width='Auto'/>
                                        <ColumnDefinition Width='*'/>
                                        <ColumnDefinition Width='Auto'/>
                                        <ColumnDefinition Width='*'/>
                                        <ColumnDefinition Width='Auto'/>
                                    </Grid.ColumnDefinitions>
                                    <TextBlock Grid.Column='0' Text='🔄 Chép nhanh Đồ Nghề giữa 2 bản PS:' FontSize='11.6' FontWeight='SemiBold' Foreground='#93C5FD' VerticalAlignment='Center' Margin='0,0,8,0'/>
                                    <ComboBox x:Name='CmbSyncPsSource' Grid.Column='1' Height='28' VerticalContentAlignment='Center'/>
                                    <TextBlock Grid.Column='2' Text='  ➜  ' FontWeight='Bold' Foreground='#38BDF8' VerticalAlignment='Center'/>
                                    <ComboBox x:Name='CmbSyncPsTarget' Grid.Column='3' Height='28' VerticalContentAlignment='Center' Margin='0,0,10,0'/>
                                    <Button x:Name='BtnSyncPsNow' Grid.Column='4' Style='{StaticResource SecondaryButton}' Padding='11,4.5' Content='⚡ Đồng bộ sang ngay'/>
                                </Grid>
                            </Border>
                        </StackPanel>
                    </Border>

                    <!-- Part B Header: PlayerDebugMode & Installed Plugins -->
                    <Border Grid.Row='1' Style='{StaticResource CardStyle}' Padding='12,7' Margin='0,0,0,7'>
                        <Grid>
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width='*'/>
                                <ColumnDefinition Width='Auto'/>
                            </Grid.ColumnDefinitions>
                            <StackPanel VerticalAlignment='Center'>
                                <TextBlock x:Name='TxtPlayerDebugStatus' FontSize='12.3' FontWeight='Bold' Foreground='#34D399'
                                           Text='🧩 Danh Sách Plugin &amp; Panel Mở Rộng Đang Cài Trên Máy'/>
                            </StackPanel>
                            <StackPanel Grid.Column='1' Orientation='Horizontal' VerticalAlignment='Center'>
                                <Button x:Name='BtnEnablePlayerDebug' Style='{StaticResource PrimaryButton}' Padding='11,5' FontSize='11.5' Margin='0,0,7,0'
                                        Content='🔓 Fix Panel chưa ký số (PlayerDebugMode) [User]'/>
                                <Button x:Name='BtnRefreshPlugins' Style='{StaticResource SecondaryButton}' Padding='10,5' FontSize='11.5'
                                        Content='🔄 Làm mới'/>
                            </StackPanel>
                        </Grid>
                    </Border>

                    <!-- Part C List: Discovered Plugins -->
                    <ScrollViewer Grid.Row='2' VerticalScrollBarVisibility='Auto'>
                        <ItemsControl x:Name='PluginListControl'>
                            <ItemsControl.ItemTemplate>
                                <DataTemplate>
                                    <Border Background='#172135' BorderBrush='#26354D' BorderThickness='1' CornerRadius='8' Padding='12,8' Margin='0,0,0,6'>
                                        <Grid>
                                            <Grid.ColumnDefinitions>
                                                <ColumnDefinition Width='*'/>
                                                <ColumnDefinition Width='Auto'/>
                                                <ColumnDefinition Width='Auto'/>
                                            </Grid.ColumnDefinitions>
                                            <StackPanel Grid.Column='0' Margin='0,0,12,0'>
                                                <WrapPanel Orientation='Horizontal' VerticalAlignment='Center'>
                                                    <TextBlock Text='{Binding DisplayName}' FontSize='13' FontWeight='Bold' Foreground='#F8FAFC' Margin='0,0,8,0'/>
                                                    <Border Background='{Binding KindBg}' CornerRadius='4' Padding='6,1.5'>
                                                        <TextBlock Text='{Binding KindBadge}' Foreground='{Binding KindFg}' FontSize='9.5' FontWeight='Bold'/>
                                                    </Border>
                                                </WrapPanel>
                                                <TextBlock Text='{Binding SubText}' FontSize='11.1' Foreground='#94A3B8' TextTrimming='CharacterEllipsis' Margin='0,2.5,0,0'/>
                                            </StackPanel>

                                            <TextBlock Grid.Column='1' Text='{Binding SizeText}' FontSize='13' FontWeight='Bold' Foreground='#38BDF8'
                                                       VerticalAlignment='Center' Width='82' TextAlignment='Right' Margin='0,0,12,0'/>

                                            <Button Grid.Column='2' Content='📂 Mở' Tag='PLUG_OPEN'
                                                    Style='{StaticResource SecondaryButton}' Padding='9,5' FontSize='11.4' VerticalAlignment='Center'/>
                                        </Grid>
                                    </Border>
                                </DataTemplate>
                            </ItemsControl.ItemTemplate>
                        </ItemsControl>
                    </ScrollViewer>
                </Grid>
            </TabItem>

            <!-- ==================== TAB 4: LIGHTROOM CLASSIC ==================== -->
            <TabItem Header='📸 4. Lightroom'>
                <Grid Margin='11,9,11,7'>
                    <Grid.RowDefinitions>
                        <RowDefinition Height='Auto'/>
                        <RowDefinition Height='*'/>
                    </Grid.RowDefinitions>

                    <Border Grid.Row='0' Style='{StaticResource CardStyle}' Margin='0,0,0,9'>
                        <Grid>
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width='*'/>
                                <ColumnDefinition Width='Auto'/>
                            </Grid.ColumnDefinitions>
                            <StackPanel Margin='0,0,14,0'>
                                <TextBlock x:Name='TxtLrSummary' Text='📸 Quản Lý &amp; Tối Ưu Lightroom Classic Catalog (.lrcat)' FontSize='13.6' FontWeight='Bold' Foreground='#F8FAFC'/>
                                <TextBlock FontSize='11.6' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,3,0,0'
                                           Text='Gỡ lỗi kẹt file .lock sau khi cúp điện, dọn sạch thư mục Previews.lrdata phình to hàng chục GB của các job ảnh cũ (GIỮ NGUYÊN 100% thông số màu &amp; AI Mask trong .lrcat), và tỉa gọn bản Backup cũ.'/>
                            </StackPanel>
                            <StackPanel Grid.Column='1' Orientation='Horizontal' VerticalAlignment='Center'>
                                <Button x:Name='BtnLrScanFolder' Style='{StaticResource PrimaryButton}' Padding='12,6.5' Margin='0,0,7,0'
                                        Content='📂 Quét thêm thư mục Job ảnh'/>
                                <Button x:Name='BtnLrRefresh' Style='{StaticResource SecondaryButton}' Padding='10,6.5'
                                        Content='🔄 Làm mới'/>
                            </StackPanel>
                        </Grid>
                    </Border>

                    <ScrollViewer Grid.Row='1' VerticalScrollBarVisibility='Auto'>
                        <ItemsControl x:Name='LrCatalogListControl'>
                            <ItemsControl.ItemTemplate>
                                <DataTemplate>
                                    <Border Background='#172135' BorderBrush='#26354D' BorderThickness='1' CornerRadius='9' Padding='13,10' Margin='0,0,0,8'>
                                        <Grid>
                                            <Grid.ColumnDefinitions>
                                                <ColumnDefinition Width='*'/>
                                                <ColumnDefinition Width='Auto'/>
                                                <ColumnDefinition Width='Auto'/>
                                            </Grid.ColumnDefinitions>
                                            <StackPanel Grid.Column='0' Margin='0,0,12,0'>
                                                <WrapPanel Orientation='Horizontal' VerticalAlignment='Center'>
                                                    <TextBlock Text='{Binding CatalogName}' FontSize='13.6' FontWeight='Bold' Foreground='#F8FAFC' Margin='0,0,8,0'/>
                                                    <Border Background='{Binding LockBadgeBg}' CornerRadius='4' Padding='6,1.5' Margin='0,0,8,0' VerticalAlignment='Center'>
                                                        <TextBlock Text='{Binding LockBadgeText}' Foreground='{Binding LockBadgeFg}' FontSize='9.6' FontWeight='Bold'/>
                                                    </Border>
                                                    <Border Background='#1E293B' CornerRadius='4' Padding='6,1.5' VerticalAlignment='Center'>
                                                        <TextBlock Text='{Binding CatalogSizeText}' Foreground='#93C5FD' FontSize='9.8' FontWeight='SemiBold'/>
                                                    </Border>
                                                </WrapPanel>
                                                <TextBlock Text='{Binding SubInfoText}' FontSize='11.3' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,4,0,0'/>
                                            </StackPanel>
                                            <StackPanel Grid.Column='1' VerticalAlignment='Center' HorizontalAlignment='Right' Width='112' Margin='0,0,12,0'>
                                                <TextBlock Text='Previews Cache' FontSize='10.3' Foreground='#64748B' TextAlignment='Right'/>
                                                <TextBlock Text='{Binding PreviewsSizeText}' FontSize='14.2' FontWeight='Bold' Foreground='#38BDF8' TextAlignment='Right'/>
                                            </StackPanel>
                                            <StackPanel Grid.Column='2' Orientation='Horizontal' VerticalAlignment='Center'>
                                                <Button Content='🔓 Mở khóa .lock' Tag='LR_UNLOCK' IsEnabled='{Binding CanUnlock}'
                                                        Style='{StaticResource PrimaryButton}' Padding='9,6' FontSize='11.2' Margin='0,0,5,0'/>
                                                <Button Content='⚡ Tối ưu .lrcat' Tag='LR_VACUUM' IsEnabled='{Binding CanOptimizeSqlite}'
                                                        ToolTip='Chống phân mảnh SQLite VACUUM + PRAGMA integrity_check (Tự lưu Snapshot trước khi nén)'
                                                        Style='{StaticResource TurboButton}' Padding='10,6' FontSize='11.2' Margin='0,0,5,0'/>
                                                <Button Content='🧹 Dọn Previews' Tag='LR_CLEAN_PREVIEWS' IsEnabled='{Binding CanCleanPreviews}'
                                                        Style='{StaticResource SuccessButton}' Padding='10,6' FontSize='11.2' Margin='0,0,5,0'/>
                                                <Button Content='🗂 Giữ 3 Backup' Tag='LR_TRIM_BACKUPS' IsEnabled='{Binding CanTrimBackups}'
                                                        Style='{StaticResource SecondaryButton}' Padding='9,6' FontSize='11.2' Margin='0,0,5,0'/>
                                                <Button Content='📂 Mở' Tag='LR_OPEN'
                                                        Style='{StaticResource SecondaryButton}' Padding='8,6' FontSize='11.2'/>
                                            </StackPanel>
                                        </Grid>
                                    </Border>
                                </DataTemplate>
                            </ItemsControl.ItemTemplate>
                        </ItemsControl>
                    </ScrollViewer>
                </Grid>
            </TabItem>

            <!-- ==================== TAB 5: CỨU HỘ CRASH & QUICK TWEAKS ==================== -->
            <TabItem Header='🚑 5. Fix Remove Tool &amp; Cứu Hộ'>
                <ScrollViewer VerticalScrollBarVisibility='Auto' Padding='11,9,11,7'>
                    <StackPanel>
                        <!-- 0. Highlight Card: Fix Photoshop Remove Tool & CloudAI (Upgraded from Fix_RemoveTool 2026.bat) -->
                        <Border Background='#16233B' BorderBrush='#3B82F6' BorderThickness='1.3' CornerRadius='10' Padding='14,11' Margin='0,0,0,9'>
                            <Grid>
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width='*'/>
                                    <ColumnDefinition Width='Auto'/>
                                </Grid.ColumnDefinitions>
                                <StackPanel Margin='0,0,14,0'>
                                    <WrapPanel Orientation='Horizontal' VerticalAlignment='Center'>
                                        <TextBlock Text='🪄 Sửa Lỗi Remove Tool, Neural Filters &amp; CloudAI (Photoshop 2024–2026 / Beta)'
                                                   FontSize='13.5' FontWeight='Bold' Foreground='#F8FAFC' Margin='0,0,8,0'/>
                                        <Border Background='#064E3B' CornerRadius='4' Padding='6,1.5'>
                                            <TextBlock Text='[USER] • KHÔNG CẦN ADMIN • GIỮ LOGIN PLUGIN' Foreground='#6EE7B7' FontSize='9.5' FontWeight='Bold'/>
                                        </Border>
                                    </WrapPanel>
                                    <TextBlock FontSize='11.5' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,3,0,7'
                                               Text='Tự động đóng Photoshop → Xóa sạch cache kẹt của Remove Tool trong UXP\PluginsStorage\PHSP &amp; CloudAI + Dọn %TEMP%\*.tmp giải phóng Scratch Disk mà KHÔNG làm mất tài khoản đăng nhập của các Plugin UXP bên thứ 3!'/>
                                    <WrapPanel Orientation='Horizontal'>
                                        <CheckBox x:Name='ChkRemoveToolPreserveExt' IsChecked='True' Foreground='#CBD5E1' FontSize='11.5' Margin='0,0,16,0'
                                                  Content='Giữ nguyên tài khoản/key các Plugin UXP ngoài (External)'/>
                                        <CheckBox x:Name='ChkRemoveToolRelaunchPs' IsChecked='True' Foreground='#CBD5E1' FontSize='11.5'
                                                  Content='Tự động mở lại Photoshop ngay sau khi sửa xong'/>
                                    </WrapPanel>
                                </StackPanel>
                                <Button x:Name='BtnFixRemoveToolNow' Grid.Column='1' Style='{StaticResource SuccessButton}' VerticalAlignment='Center'
                                        Padding='14,8' Content='🪄 Fix Remove Tool [User]'/>
                            </Grid>
                        </Border>

                        <!-- 1. Studio Quick Tweaks: Wacom Ink Fix ([User] + Snapshot) & AGS Telemetry Service Control ([Admin] + Side-effect notice) -->
                        <Grid Margin='0,0,0,9'>
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width='*'/>
                                <ColumnDefinition Width='10'/>
                                <ColumnDefinition Width='1.18*'/>
                            </Grid.ColumnDefinitions>

                            <Border Grid.Column='0' Style='{StaticResource CardStyle}'>
                                <StackPanel>
                                    <WrapPanel Orientation='Horizontal' VerticalAlignment='Center'>
                                        <TextBlock Text='🖊️ Sửa Trễ Bút Vẽ Wacom / Huion' FontSize='13' FontWeight='Bold' Foreground='#F8FAFC' Margin='0,0,7,0'/>
                                        <Border Background='#064E3B' CornerRadius='4' Padding='5,1'>
                                            <TextBlock Text='[USER] • SNAPSHOT' Foreground='#6EE7B7' FontSize='9.2' FontWeight='Bold'/>
                                        </Border>
                                    </WrapPanel>
                                    <TextBlock x:Name='TxtWacomStatus' FontSize='11.3' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,4,0,9'
                                               Text='Cập nhật riêng dòng UseSystemStylus 0 trong PSUserConfig.txt (tự lưu Snapshot &amp; bảo toàn các cờ cấu hình riêng khác).'/>
                                    <WrapPanel Orientation='Horizontal'>
                                        <Button x:Name='BtnEnableWacomFix' Style='{StaticResource PrimaryButton}' Padding='10,5.5' FontSize='11.3' Margin='0,0,6,4'
                                                Content='🖊️ Bật mượt bút [User]'/>
                                        <Button x:Name='BtnDisableWacomFix' Style='{StaticResource SecondaryButton}' Padding='9,5.5' FontSize='11.3' Margin='0,0,6,4'
                                                Content='Gỡ cờ Stylus'/>
                                        <Button x:Name='BtnRevertWacomSnap' Style='{StaticResource SecondaryButton}' Padding='9,5.5' FontSize='11.3' Margin='0,0,0,4'
                                                Content='↩ Hoàn tác Snapshot'/>
                                    </WrapPanel>
                                </StackPanel>
                            </Border>

                            <Border Grid.Column='2' Style='{StaticResource CardStyle}'>
                                <StackPanel>
                                    <WrapPanel Orientation='Horizontal' VerticalAlignment='Center'>
                                        <TextBlock Text='🛡️ Dịch Vụ Nền Adobe Genuine &amp; Update' FontSize='13' FontWeight='Bold' Foreground='#F8FAFC' Margin='0,0,7,0'/>
                                        <Border Background='#3F2E18' CornerRadius='4' Padding='5,1'>
                                            <TextBlock Text='[ADMIN] • UAC' Foreground='#FBBF24' FontSize='9.2' FontWeight='Bold'/>
                                        </Border>
                                    </WrapPanel>
                                    <TextBlock x:Name='TxtAgsServiceStatus' FontSize='11.2' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,4,0,4'
                                               Text='Đang kiểm tra trạng thái AGSService / AGMService / AdobeUpdateService...'/>
                                    <TextBlock FontSize='10.8' Foreground='#FDBA74' TextWrapping='Wrap' Margin='0,0,0,8'
                                               Text='⚠ Lưu ý: Khóa cố định Service có thể làm Creative Cloud báo lỗi khi cập nhật app hoặc đồng bộ Cloud. Ưu tiên dùng [⏸ Tạm dừng theo phiên]!'/>
                                    <WrapPanel Orientation='Horizontal'>
                                        <Button x:Name='BtnStopAgsSession' Style='{StaticResource PrimaryButton}' Padding='10,5.5' FontSize='11.2' Margin='0,0,6,4'
                                                Content='⏸ Tạm dừng theo phiên [Admin]'/>
                                        <Button x:Name='BtnLockAgsServices' Style='{StaticResource SecondaryButton}' Padding='9,5.5' FontSize='11.2' Margin='0,0,6,4'
                                                Content='🔒 Khóa cố định [Admin]'/>
                                        <Button x:Name='BtnRestoreAgsDefault' Style='{StaticResource SecondaryButton}' Padding='9,5.5' FontSize='11.2' Margin='0,0,0,4'
                                                Content='↩ Khôi phục [Admin]'/>
                                    </WrapPanel>
                                </StackPanel>
                            </Border>
                        </Grid>

                        <!-- 2. Live Adobe Process Monitor & Not Responding Killer -->
                        <Border Style='{StaticResource CardStyle}' Margin='0,0,0,9'>
                            <StackPanel>
                                <Grid Margin='0,0,0,7'>
                                    <Grid.ColumnDefinitions>
                                        <ColumnDefinition Width='*'/>
                                        <ColumnDefinition Width='Auto'/>
                                    </Grid.ColumnDefinitions>
                                    <TextBlock x:Name='TxtLiveProcSummary' Text='🛑 Giám Sát Ứng Dụng Adobe Đang Chạy &amp; Ngắt Riêng App Bị Treo (Not Responding)'
                                               FontSize='13.2' FontWeight='Bold' Foreground='#F8FAFC' VerticalAlignment='Center'/>
                                    <Button x:Name='BtnRefreshLiveProcs' Grid.Column='1' Style='{StaticResource SecondaryButton}' Padding='10,4.5' FontSize='11.4'
                                            Content='🔄 Kiểm tra độ phản hồi'/>
                                </Grid>
                                <ItemsControl x:Name='LiveProcListControl'>
                                    <ItemsControl.ItemTemplate>
                                        <DataTemplate>
                                            <Border Background='#0F172A' BorderBrush='#1E293B' BorderThickness='1' CornerRadius='7' Padding='10,7' Margin='0,0,0,5'>
                                                <Grid>
                                                    <Grid.ColumnDefinitions>
                                                        <ColumnDefinition Width='*'/>
                                                        <ColumnDefinition Width='Auto'/>
                                                        <ColumnDefinition Width='Auto'/>
                                                    </Grid.ColumnDefinitions>
                                                    <StackPanel Grid.Column='0'>
                                                        <WrapPanel Orientation='Horizontal' VerticalAlignment='Center'>
                                                            <TextBlock Text='{Binding ProcessName}' FontSize='12.8' FontWeight='Bold' Foreground='#F8FAFC' Margin='0,0,8,0'/>
                                                            <Border Background='{Binding BadgeBg}' CornerRadius='4' Padding='6,1.5'>
                                                                <TextBlock Text='{Binding StatusBadge}' Foreground='{Binding BadgeFg}' FontSize='9.5' FontWeight='Bold'/>
                                                            </Border>
                                                        </WrapPanel>
                                                        <TextBlock Text='{Binding SubTitle}' FontSize='11.1' Foreground='#94A3B8' TextTrimming='CharacterEllipsis' Margin='0,2,0,0'/>
                                                    </StackPanel>
                                                    <TextBlock Grid.Column='1' Text='{Binding RamText}' FontSize='12.8' FontWeight='Bold' Foreground='#FBBF24'
                                                               VerticalAlignment='Center' Margin='12,0,12,0'/>
                                                    <Button Grid.Column='2' Content='🛑 Buộc đóng riêng app này' Tag='KILL_SINGLE_PROC'
                                                            Style='{StaticResource DangerButton}' Padding='10,5' FontSize='11.3' VerticalAlignment='Center'/>
                                                </Grid>
                                            </Border>
                                        </DataTemplate>
                                    </ItemsControl.ItemTemplate>
                                </ItemsControl>
                            </StackPanel>
                        </Border>

                        <!-- 3. AutoRecover Crash File Finder -->
                        <Border Style='{StaticResource CardStyle}'>
                            <StackPanel>
                                <Grid Margin='0,0,0,7'>
                                    <Grid.ColumnDefinitions>
                                        <ColumnDefinition Width='*'/>
                                        <ColumnDefinition Width='Auto'/>
                                    </Grid.ColumnDefinitions>
                                    <StackPanel>
                                        <TextBlock x:Name='TxtAutoRecoverSummary' Text='🚑 Tệp Cứu Hộ Khẩn Cấp Khi Văng App (AutoRecover — Photoshop / Illustrator / Premiere / AE)'
                                                   FontSize='13.2' FontWeight='Bold' Foreground='#F8FAFC'/>
                                        <TextBlock FontSize='11.3' Foreground='#94A3B8' Margin='0,2,0,0'
                                                   Text='Khi phần mềm vừa bị văng ngang (Crash) mà chưa kịp Ctrl+S, bấm [💾 Cứu file ra Desktop] để lấy lại bản lưu tự động gần nhất!'/>
                                    </StackPanel>
                                    <Button x:Name='BtnRefreshAutoRecover' Grid.Column='1' Style='{StaticResource SecondaryButton}' Padding='10,5' FontSize='11.4' VerticalAlignment='Center'
                                            Content='🔄 Quét lại AutoRecover'/>
                                </Grid>
                                <ItemsControl x:Name='AutoRecoverListControl'>
                                    <ItemsControl.ItemTemplate>
                                        <DataTemplate>
                                            <Border Background='#0F172A' BorderBrush='#1E293B' BorderThickness='1' CornerRadius='7' Padding='10,7' Margin='0,0,0,5'>
                                                <Grid>
                                                    <Grid.ColumnDefinitions>
                                                        <ColumnDefinition Width='*'/>
                                                        <ColumnDefinition Width='Auto'/>
                                                        <ColumnDefinition Width='Auto'/>
                                                    </Grid.ColumnDefinitions>
                                                    <StackPanel Grid.Column='0' Margin='0,0,10,0'>
                                                        <TextBlock Text='{Binding FileName}' FontSize='12.6' FontWeight='Bold' Foreground='#6EE7B7'/>
                                                        <TextBlock Text='{Binding SubInfo}' FontSize='11' Foreground='#94A3B8' TextTrimming='CharacterEllipsis' Margin='0,2,0,0'/>
                                                    </StackPanel>
                                                    <TextBlock Grid.Column='1' Text='{Binding SizeText}' FontSize='12.6' FontWeight='Bold' Foreground='#38BDF8'
                                                               VerticalAlignment='Center' Margin='0,0,12,0'/>
                                                    <StackPanel Grid.Column='2' Orientation='Horizontal' VerticalAlignment='Center'>
                                                        <Button Content='💾 Cứu file ra Desktop' Tag='REC_SAVE_DESKTOP'
                                                                Style='{StaticResource SuccessButton}' Padding='10,5' FontSize='11.3' Margin='0,0,6,0'/>
                                                        <Button Content='📂 Mở vị trí' Tag='REC_OPEN_DIR'
                                                                Style='{StaticResource SecondaryButton}' Padding='9,5' FontSize='11.3'/>
                                                    </StackPanel>
                                                </Grid>
                                            </Border>
                                        </DataTemplate>
                                    </ItemsControl.ItemTemplate>
                                </ItemsControl>
                            </StackPanel>
                        </Border>
                    </StackPanel>
                </ScrollViewer>
            </TabItem>

            <!-- ==================== TAB 6: SMART CONFIG INSPECTOR, HEALTH, TURBO & AUTO-UPDATE ==================== -->
            <TabItem Header='🔬 6. Soi Cấu Hình &amp; Hệ Thống'>
                <ScrollViewer VerticalScrollBarVisibility='Auto' Padding='11,9,11,7'>
                    <StackPanel>
                        <!-- 0. SMART CONFIG INSPECTOR (SAFE PATCH + PER-ITEM SNAPSHOT REVERT) -->
                        <Border Background='#16233B' BorderBrush='#3B82F6' BorderThickness='1.3' CornerRadius='10' Padding='14,11' Margin='0,0,0,9'>
                            <StackPanel>
                                <Grid Margin='0,0,0,8'>
                                    <Grid.ColumnDefinitions>
                                        <ColumnDefinition Width='*'/>
                                        <ColumnDefinition Width='Auto'/>
                                    </Grid.ColumnDefinitions>
                                    <StackPanel Margin='0,0,12,0'>
                                        <TextBlock x:Name='TxtSmartScoreTitle'
                                                   Text='🔬 Smart Config Inspector — Safe Patch + Snapshot Khôi Phục Riêng Từng Mục'
                                                   FontSize='13.6' FontWeight='Bold' Foreground='#F8FAFC'/>
                                        <TextBlock FontSize='11.4' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,2,0,0'
                                                   Text='Kiểm chứng Schema trước khi sửa MachinePrefs.psp / .agprefs / Registry (nếu lệch cấu trúc sẽ tự báo Read-Only). Mọi thay đổi đều tự chụp Snapshot kèm manifest.json để hoàn tác riêng từng dòng!'/>
                                    </StackPanel>
                                    <StackPanel Grid.Column='1' Orientation='Horizontal' VerticalAlignment='Center'>
                                        <Button x:Name='BtnOpenSnapshotsFolder' Style='{StaticResource SecondaryButton}' Padding='10,6.5' FontSize='11.3' Margin='0,0,6,0'
                                                Content='📂 Snapshots'/>
                                        <Button x:Name='BtnOpenOpsLog' Style='{StaticResource SecondaryButton}' Padding='10,6.5' FontSize='11.3' Margin='0,0,7,0'
                                                Content='📜 File Log'/>
                                        <Button x:Name='BtnAutoFixAllConfigs' Style='{StaticResource SuccessButton}'
                                                Padding='12,6.5' FontSize='11.6' Content='✨ Tối ưu tất cả [User]'/>
                                    </StackPanel>
                                </Grid>

                                <ItemsControl x:Name='SmartConfigListControl'>
                                    <ItemsControl.ItemTemplate>
                                        <DataTemplate>
                                            <Border Background='#0F172A' BorderBrush='#26354D' BorderThickness='1' CornerRadius='7' Padding='11,8' Margin='0,0,0,6'>
                                                <Grid>
                                                    <Grid.ColumnDefinitions>
                                                        <ColumnDefinition Width='*'/>
                                                        <ColumnDefinition Width='Auto'/>
                                                    </Grid.ColumnDefinitions>
                                                    <StackPanel Grid.Column='0' Margin='0,0,12,0'>
                                                        <WrapPanel Orientation='Horizontal' VerticalAlignment='Center'>
                                                            <TextBlock Text='{Binding Title}' FontSize='12.6' FontWeight='Bold' Foreground='#F8FAFC' Margin='0,0,8,0'/>
                                                            <Border Background='{Binding BadgeBg}' CornerRadius='4' Padding='6,1.5'>
                                                                <TextBlock Text='{Binding BadgeText}' Foreground='{Binding BadgeFg}' FontSize='9.5' FontWeight='Bold'/>
                                                            </Border>
                                                        </WrapPanel>
                                                        <TextBlock Text='{Binding CurrentValueText}' FontSize='11.4' FontWeight='SemiBold' Foreground='#38BDF8' TextWrapping='Wrap' Margin='0,3,0,2'/>
                                                        <TextBlock Text='{Binding RecommendationText}' FontSize='11.2' Foreground='#94A3B8' TextWrapping='Wrap'/>
                                                    </StackPanel>
                                                    <StackPanel Grid.Column='1' Orientation='Horizontal' VerticalAlignment='Center'>
                                                        <Button Content='{Binding AutoFixButtonText}' Tag='CFG_AUTO_FIX'
                                                                Visibility='{Binding FixButtonVisibility}'
                                                                Style='{StaticResource PrimaryButton}' Padding='11,6' FontSize='11.3' Margin='0,0,6,0'/>
                                                        <Button Content='↩ Hoàn tác mục này' Tag='CFG_REVERT'
                                                                Visibility='{Binding RevertButtonVisibility}'
                                                                ToolTip='{Binding RevertTooltip}'
                                                                Style='{StaticResource SecondaryButton}' Padding='10,6' FontSize='11.2'/>
                                                    </StackPanel>
                                                </Grid>
                                            </Border>
                                        </DataTemplate>
                                    </ItemsControl.ItemTemplate>
                                </ItemsControl>
                            </StackPanel>
                        </Border>

                        <!-- 1. Hardware Health Check -->
                        <Border Style='{StaticResource CardStyle}' Margin='0,0,0,9'>
                            <StackPanel>
                                <TextBlock Text='🩺 1. Chẩn Đoán Điểm Nghẽn Phần Cứng Cho Adobe (GPU, NVMe SSD vs HDD, RAM &amp; Pagefile)'
                                           FontSize='13.4' FontWeight='Bold' Foreground='#F8FAFC' Margin='0,0,0,7'/>
                                <ItemsControl x:Name='HealthListControl'>
                                    <ItemsControl.ItemTemplate>
                                        <DataTemplate>
                                            <Border Background='#0F172A' BorderBrush='#1E293B' BorderThickness='1' CornerRadius='7' Padding='10,6.5' Margin='0,0,0,5'>
                                                <StackPanel>
                                                    <WrapPanel Orientation='Horizontal' VerticalAlignment='Center'>
                                                        <TextBlock Text='{Binding Title}' FontSize='12.3' FontWeight='Bold' Foreground='#E2E8F0' Margin='0,0,8,0'/>
                                                        <Border Background='{Binding BadgeBg}' CornerRadius='4' Padding='6,1.5'>
                                                            <TextBlock Text='{Binding StatusBadge}' Foreground='{Binding BadgeFg}' FontSize='9.6' FontWeight='Bold'/>
                                                        </Border>
                                                    </WrapPanel>
                                                    <TextBlock Text='{Binding Detail}' FontSize='11.3' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,2.5,0,0'/>
                                                </StackPanel>
                                            </Border>
                                        </DataTemplate>
                                    </ItemsControl.ItemTemplate>
                                </ItemsControl>
                            </StackPanel>
                        </Border>

                        <!-- 2. Studio Turbo Mode & Startup / Power -->
                        <Border Style='{StaticResource CardStyle}' Margin='0,0,0,9'>
                            <Grid>
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width='*'/>
                                    <ColumnDefinition Width='Auto'/>
                                </Grid.ColumnDefinitions>
                                <StackPanel Margin='0,0,14,0'>
                                    <TextBlock Text='🚀 2. Studio Turbo Mode &amp; Tối Ưu Khởi Động / Nguồn Điện' FontSize='13.4' FontWeight='Bold' Foreground='#F8FAFC'/>
                                    <TextBlock x:Name='TweakStartupStatus' FontSize='11.5' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,3,0,5'
                                               Text='Dồn tối đa RAM &amp; xung nhịp CPU trước khi vào ca chỉnh ảnh RAW hàng loạt hoặc xuất video 4K.'/>
                                    <CheckBox x:Name='ChkTurboStopServices' Foreground='#CBD5E1' FontSize='11.5'
                                              Content='[Admin] Tạm dừng thêm Windows Services cập nhật/telemetry ngầm của Adobe (sẽ bật hộp thoại UAC)'/>
                                </StackPanel>
                                <StackPanel Grid.Column='1' Orientation='Horizontal' VerticalAlignment='Center'>
                                    <Button x:Name='BtnRunTurboTab' Style='{StaticResource TurboButton}' Margin='0,0,6,0' Content='🚀 Bật Turbo [User]'/>
                                    <Button x:Name='BtnDisableStartup' Style='{StaticResource SecondaryButton}' Margin='0,0,6,0' Content='🚫 Tắt CC tự mở [User]'/>
                                    <Button x:Name='BtnEnableStartup' Style='{StaticResource SecondaryButton}' Margin='0,0,6,0' Content='Khôi phục'/>
                                    <Button x:Name='BtnHighPerfPower' Style='{StaticResource SecondaryButton}' Content='🔥 Nguồn High Perf'/>
                                </StackPanel>
                            </Grid>
                        </Border>

                        <!-- 3. Weekly Auto-Clean -->
                        <Border Style='{StaticResource CardStyle}' Margin='0,0,0,9'>
                            <Grid>
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width='*'/>
                                    <ColumnDefinition Width='Auto'/>
                                </Grid.ColumnDefinitions>
                                <StackPanel Margin='0,0,14,0'>
                                    <TextBlock Text='⏰ 3. Lập Lịch Tự Động Dọn Cache An Toàn Hàng Tuần (Chạy Ẩn 100%)' FontSize='13.4' FontWeight='Bold' Foreground='#F8FAFC'/>
                                    <TextBlock x:Name='TxtScheduleStatus' FontSize='11.5' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,3,0,0'
                                               Text='Tự động dọn 7 mục Cache an toàn vào Chủ Nhật hàng tuần (tự nhận diện và bỏ qua nếu đang mở ứng dụng Adobe).'/>
                                </StackPanel>
                                <StackPanel Grid.Column='1' Orientation='Horizontal' VerticalAlignment='Center'>
                                    <Button x:Name='BtnEnableSchedule' Style='{StaticResource PrimaryButton}' Padding='12,6.5' Margin='0,0,6,0'
                                            Content='⏰ Bật tự dọn hàng tuần'/>
                                    <Button x:Name='BtnDisableSchedule' Style='{StaticResource SecondaryButton}' Padding='11,6.5'
                                            Content='Tắt lịch'/>
                                </StackPanel>
                            </Grid>
                        </Border>

                        <!-- 4. Safe Preferences Reset -->
                        <Border Style='{StaticResource CardStyle}' Margin='0,0,0,9'>
                            <StackPanel>
                                <TextBlock Text='🔄 4. Reset Preferences An Toàn (Sửa lỗi lag UI lâu ngày — Tự động Backup .ZIP)' FontSize='13.4' FontWeight='Bold' Foreground='#F8FAFC'/>
                                <TextBlock FontSize='11.5' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,3,0,7'
                                           Text='Nén sao lưu thư mục cấu hình ra file .ZIP trước, sau đó chỉ xóa file Preferences lõi — GIỮ NGUYÊN 100% Action, Brush, Preset, Workspace và Phím tắt!'/>
                                <Grid>
                                    <Grid.ColumnDefinitions>
                                        <ColumnDefinition Width='*'/>
                                        <ColumnDefinition Width='Auto'/>
                                        <ColumnDefinition Width='Auto'/>
                                    </Grid.ColumnDefinitions>
                                    <ComboBox x:Name='CmbPrefApps' Grid.Column='0' Height='32' VerticalContentAlignment='Center' Margin='0,0,10,0'/>
                                    <Button x:Name='BtnResetPrefs' Grid.Column='1' Style='{StaticResource PrimaryButton}' Padding='13,6' Margin='0,0,8,0'
                                            Content='🔄 Sao lưu ZIP &amp; Reset mượt'/>
                                    <Button x:Name='BtnOpenBackupFolder' Grid.Column='2' Style='{StaticResource SecondaryButton}' Padding='11,6'
                                            Content='📂 Thư mục Backup'/>
                                </Grid>
                            </StackPanel>
                        </Border>

                        <!-- 5. Session Log, Auto-Update Check & Privacy Telemetry -->
                        <Border Style='{StaticResource CardStyle}'>
                            <StackPanel>
                                <Grid Margin='0,0,0,6'>
                                    <Grid.ColumnDefinitions>
                                        <ColumnDefinition Width='Auto'/>
                                        <ColumnDefinition Width='Auto'/>
                                        <ColumnDefinition Width='*'/>
                                    </Grid.ColumnDefinitions>
                                    <TextBlock Text='NHẬT KÝ THAO TÁC (v2.8.0)' FontSize='10.8' FontWeight='Bold' Foreground='#94A3B8' VerticalAlignment='Center' Margin='0,0,12,0'/>
                                    <Button x:Name='BtnCheckUpdateManual' Grid.Column='1' Style='{StaticResource SecondaryButton}' Padding='9,3.5' FontSize='11'
                                            Content='🔄 Kiểm tra cập nhật (Xác thực SHA256SUMS)'/>
                                    <CheckBox x:Name='ChkTelemetryEnabled' Grid.Column='2' HorizontalAlignment='Right' VerticalAlignment='Center' Foreground='#94A3B8' FontSize='11'
                                              Content='Gửi thống kê lượt mở ứng dụng ẩn danh (SHA-256) về DIP Studio'/>
                                </Grid>
                                <TextBox x:Name='LogBox' Height='85' IsReadOnly='True' TextWrapping='Wrap' VerticalScrollBarVisibility='Auto'
                                         Background='#0B1120' Foreground='#A7F3D0' BorderBrush='#1E293B' FontFamily='Consolas' FontSize='11.6' Padding='8'/>
                            </StackPanel>
                        </Border>
                    </StackPanel>
                </ScrollViewer>
            </TabItem>
        </TabControl>

        <!-- FOOTER ACTION BAR -->
        <Grid Grid.Row='4' Margin='0,10,0,0'>
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width='*'/>
                <ColumnDefinition Width='Auto'/>
            </Grid.ColumnDefinitions>

            <StackPanel Grid.Column='0' VerticalAlignment='Center' Margin='0,0,14,0'>
                <TextBlock x:Name='StatusText' Text='Đang khởi tạo Adobe Speed Cleaner Pro v2.8.0...' FontSize='12.2' Foreground='#CBD5E1' Margin='0,0,0,5'/>
                <ProgressBar x:Name='ProgressBar' Height='5' Background='#1E293B' Foreground='#3B82F6' BorderThickness='0' Minimum='0' Maximum='100' Value='0'/>
            </StackPanel>

            <StackPanel Grid.Column='1' Orientation='Horizontal' VerticalAlignment='Center'>
                <Button x:Name='BtnSelectSafe' Style='{StaticResource SecondaryButton}' Content='✔ Chọn mặc định an toàn' Margin='0,0,8,0'/>
                <Button x:Name='BtnScan' Style='{StaticResource SecondaryButton}' Content='🔄 Quét toàn diện' Margin='0,0,10,0'/>
                <Button x:Name='BtnCleanNow' Style='{StaticResource SuccessButton}' Content='🚀 DỌN SẠCH NGAY'/>
            </StackPanel>
        </Grid>
    </Grid>
</Window>";

            Window = (Window)XamlReader.Parse(xaml);
        }

        private void BindControls()
        {
            _btnHeaderUpdate = (Button)Window.FindName("BtnHeaderUpdate");
            _btnExpressOneClick = (Button)Window.FindName("BtnExpressOneClick");
            _btnSmartScoreBadge = (Button)Window.FindName("BtnSmartScoreBadge");
            _btnMinimizeTray = (Button)Window.FindName("BtnMinimizeTray");
            _btnTurboHeader = (Button)Window.FindName("BtnTurboHeader");
            _btnQuickKillRam = (Button)Window.FindName("BtnQuickKillRam");
            _kpiSelectedSize = (TextBlock)Window.FindName("KpiSelectedSize");
            _kpiSelectedSub = (TextBlock)Window.FindName("KpiSelectedSub");
            _kpiDriveTitle = (TextBlock)Window.FindName("KpiDriveTitle");
            _kpiDriveSub = (TextBlock)Window.FindName("KpiDriveSub");
            _kpiRamTitle = (TextBlock)Window.FindName("KpiRamTitle");
            _kpiRamSub = (TextBlock)Window.FindName("KpiRamSub");
            _runningAppBanner = (Border)Window.FindName("RunningAppBanner");
            _runningAppBannerText = (TextBlock)Window.FindName("RunningAppBannerText");

            _colBarCache = (ColumnDefinition)Window.FindName("ColBarCache");
            _colBarRelocOnC = (ColumnDefinition)Window.FindName("ColBarRelocOnC");
            _colBarRelocated = (ColumnDefinition)Window.FindName("ColBarRelocated");
            _txtLegendCache = (TextBlock)Window.FindName("TxtLegendCache");
            _txtLegendRelocOnC = (TextBlock)Window.FindName("TxtLegendRelocOnC");
            _txtLegendRelocated = (TextBlock)Window.FindName("TxtLegendRelocated");

            _mainTabControl = (TabControl)Window.FindName("MainTabControl");
            _categoryListControl = (ItemsControl)Window.FindName("CategoryListControl");
            _junctionListControl = (ItemsControl)Window.FindName("JunctionListControl");
            _pluginListControl = (ItemsControl)Window.FindName("PluginListControl");
            _lrCatalogListControl = (ItemsControl)Window.FindName("LrCatalogListControl");
            _autoRecoverListControl = (ItemsControl)Window.FindName("AutoRecoverListControl");
            _liveProcListControl = (ItemsControl)Window.FindName("LiveProcListControl");
            _smartConfigListControl = (ItemsControl)Window.FindName("SmartConfigListControl");
            _healthListControl = (ItemsControl)Window.FindName("HealthListControl");

            _cmbTargetDrives = (ComboBox)Window.FindName("CmbTargetDrives");
            _chkCleanOldStubs = (CheckBox)Window.FindName("ChkCleanOldStubs");
            _txtJunctionSummary = (TextBlock)Window.FindName("TxtJunctionSummary");

            _txtGearSummary = (TextBlock)Window.FindName("TxtGearSummary");
            _chkGearAcr = (CheckBox)Window.FindName("ChkGearAcr");
            _chkGearPs = (CheckBox)Window.FindName("ChkGearPs");
            _chkGearLuts = (CheckBox)Window.FindName("ChkGearLuts");
            _chkGearPlugins = (CheckBox)Window.FindName("ChkGearPlugins");
            _btnExportGearZip = (Button)Window.FindName("BtnExportGearZip");
            _btnImportGearZip = (Button)Window.FindName("BtnImportGearZip");
            _cmbSyncPsSource = (ComboBox)Window.FindName("CmbSyncPsSource");
            _cmbSyncPsTarget = (ComboBox)Window.FindName("CmbSyncPsTarget");
            _btnSyncPsNow = (Button)Window.FindName("BtnSyncPsNow");
            _txtPlayerDebugStatus = (TextBlock)Window.FindName("TxtPlayerDebugStatus");
            _btnEnablePlayerDebug = (Button)Window.FindName("BtnEnablePlayerDebug");
            _btnRefreshPlugins = (Button)Window.FindName("BtnRefreshPlugins");

            _btnLrScanFolder = (Button)Window.FindName("BtnLrScanFolder");
            _btnLrRefresh = (Button)Window.FindName("BtnLrRefresh");
            _txtLrSummary = (TextBlock)Window.FindName("TxtLrSummary");

            _chkRemoveToolPreserveExt = (CheckBox)Window.FindName("ChkRemoveToolPreserveExt");
            _chkRemoveToolRelaunchPs = (CheckBox)Window.FindName("ChkRemoveToolRelaunchPs");
            _btnFixRemoveToolNow = (Button)Window.FindName("BtnFixRemoveToolNow");
            _txtLiveProcSummary = (TextBlock)Window.FindName("TxtLiveProcSummary");
            _btnRefreshLiveProcs = (Button)Window.FindName("BtnRefreshLiveProcs");
            _txtAutoRecoverSummary = (TextBlock)Window.FindName("TxtAutoRecoverSummary");
            _btnRefreshAutoRecover = (Button)Window.FindName("BtnRefreshAutoRecover");
            _txtWacomStatus = (TextBlock)Window.FindName("TxtWacomStatus");
            _btnEnableWacomFix = (Button)Window.FindName("BtnEnableWacomFix");
            _btnDisableWacomFix = (Button)Window.FindName("BtnDisableWacomFix");
            _btnRevertWacomSnap = (Button)Window.FindName("BtnRevertWacomSnap");
            _txtAgsServiceStatus = (TextBlock)Window.FindName("TxtAgsServiceStatus");
            _btnStopAgsSession = (Button)Window.FindName("BtnStopAgsSession");
            _btnLockAgsServices = (Button)Window.FindName("BtnLockAgsServices");
            _btnRestoreAgsDefault = (Button)Window.FindName("BtnRestoreAgsDefault");

            _txtSmartScoreTitle = (TextBlock)Window.FindName("TxtSmartScoreTitle");
            _btnOpenSnapshotsFolder = (Button)Window.FindName("BtnOpenSnapshotsFolder");
            _btnOpenOpsLog = (Button)Window.FindName("BtnOpenOpsLog");
            _btnAutoFixAllConfigs = (Button)Window.FindName("BtnAutoFixAllConfigs");
            _chkTurboStopServices = (CheckBox)Window.FindName("ChkTurboStopServices");
            _btnRunTurboTab = (Button)Window.FindName("BtnRunTurboTab");
            _tweakStartupStatus = (TextBlock)Window.FindName("TweakStartupStatus");
            _btnDisableStartup = (Button)Window.FindName("BtnDisableStartup");
            _btnEnableStartup = (Button)Window.FindName("BtnEnableStartup");
            _btnHighPerfPower = (Button)Window.FindName("BtnHighPerfPower");
            _txtScheduleStatus = (TextBlock)Window.FindName("TxtScheduleStatus");
            _btnEnableSchedule = (Button)Window.FindName("BtnEnableSchedule");
            _btnDisableSchedule = (Button)Window.FindName("BtnDisableSchedule");
            _cmbPrefApps = (ComboBox)Window.FindName("CmbPrefApps");
            _btnResetPrefs = (Button)Window.FindName("BtnResetPrefs");
            _btnOpenBackupFolder = (Button)Window.FindName("BtnOpenBackupFolder");
            _btnCheckUpdateManual = (Button)Window.FindName("BtnCheckUpdateManual");
            _chkTelemetryEnabled = (CheckBox)Window.FindName("ChkTelemetryEnabled");
            _logBox = (TextBox)Window.FindName("LogBox");

            _statusText = (TextBlock)Window.FindName("StatusText");
            _progressBar = (ProgressBar)Window.FindName("ProgressBar");
            _btnScan = (Button)Window.FindName("BtnScan");
            _btnSelectSafe = (Button)Window.FindName("BtnSelectSafe");
            _btnCleanNow = (Button)Window.FindName("BtnCleanNow");

            _categoryListControl.ItemsSource = _categories;
            _junctionListControl.ItemsSource = _junctionItems;
            _pluginListControl.ItemsSource = _pluginItems;
            _lrCatalogListControl.ItemsSource = _lrCatalogs;
            _autoRecoverListControl.ItemsSource = _autoRecoverItems;
            _liveProcListControl.ItemsSource = _liveProcessItems;
            _smartConfigListControl.ItemsSource = _smartConfigItems;
            _healthListControl.ItemsSource = _healthItems;

            // Delegated list item button events
            _categoryListControl.AddHandler(Button.ClickEvent, new RoutedEventHandler(OnCategoryItemButtonClick));
            _junctionListControl.AddHandler(Button.ClickEvent, new RoutedEventHandler(OnJunctionItemButtonClick));
            _pluginListControl.AddHandler(Button.ClickEvent, new RoutedEventHandler(OnPluginItemButtonClick));
            _lrCatalogListControl.AddHandler(Button.ClickEvent, new RoutedEventHandler(OnLrCatalogItemButtonClick));
            _autoRecoverListControl.AddHandler(Button.ClickEvent, new RoutedEventHandler(OnAutoRecoverItemButtonClick));
            _liveProcListControl.AddHandler(Button.ClickEvent, new RoutedEventHandler(OnLiveProcItemButtonClick));
            _smartConfigListControl.AddHandler(Button.ClickEvent, new RoutedEventHandler(OnSmartConfigItemButtonClick));

            // Header & Footer actions
            _btnExpressOneClick.Click += delegate { ExecuteOneClickExpressAsync(); };
            _btnSmartScoreBadge.Click += delegate { _mainTabControl.SelectedIndex = 5; };
            _btnMinimizeTray.Click += delegate { MinimizeToTray(); };
            _btnHeaderUpdate.Click += delegate { PromptAndApplyUpdate(); };
            _btnCheckUpdateManual.Click += delegate { CheckUpdateInBackgroundAsync(true); };
            _btnScan.Click += delegate { StartFullScanAsync(); };
            _btnSelectSafe.Click += delegate { SelectSafeDefaults(); };
            _btnCleanNow.Click += delegate { StartCleaningAsync(); };
            _btnQuickKillRam.Click += delegate { KillBackgroundRamAction(); };
            _btnTurboHeader.Click += delegate { ExecuteStudioTurboMode(false); };
            _btnRunTurboTab.Click += delegate { ExecuteStudioTurboMode(_chkTurboStopServices.IsChecked == true); };

            // Tab 3: Gear & Plugins
            _btnExportGearZip.Click += delegate { HandleExportGearZip(); };
            _btnImportGearZip.Click += delegate { HandleImportGearZip(); };
            _btnSyncPsNow.Click += delegate { HandleSyncBetweenPhotoshops(); };
            _btnAutoFixAllConfigs.Click += delegate { HandleAutoFixAllConfigs(); };
            _btnOpenSnapshotsFolder.Click += delegate { OpenExplorerPath(SnapshotEngine.GetSnapshotRootDirectory()); };
            _btnOpenOpsLog.Click += delegate { OpenExplorerPath(OperationLogger.GetLogFilePath()); };
            _btnEnablePlayerDebug.Click += delegate
            {
                string msg = GearAndPluginService.EnablePlayerDebugModeAllVersions();
                AppendLog(msg);
                UpdatePlayerDebugHeaderUI();
                MessageBox.Show(Window, msg, "Mở khóa chữ ký CEP Panel", MessageBoxButton.OK, MessageBoxImage.Information);
            };
            _btnRefreshPlugins.Click += delegate { RefreshPluginsAndGearAsync(); };

            // Tab 4: Lightroom
            _btnLrScanFolder.Click += delegate { BrowseAndScanLrFolder(); };
            _btnLrRefresh.Click += delegate { RefreshLightroomCatalogsAsync(); };

            // Tab 5: Remove Tool Fixer, Rescue & Quick Tweaks
            _btnFixRemoveToolNow.Click += delegate { HandleFixRemoveToolClick(); };
            _btnRefreshLiveProcs.Click += delegate { RefreshRescueTabUI(); };
            _btnRefreshAutoRecover.Click += delegate { RefreshRescueTabUI(); };
            _btnEnableWacomFix.Click += delegate
            {
                string msg = RescueAndTweaksService.SetWacomWindowsInkFix(true);
                AppendLog(msg);
                RefreshRescueTabUI();
                MessageBox.Show(Window, msg, "Tối ưu bút vẽ Wacom / Huion", MessageBoxButton.OK, MessageBoxImage.Information);
            };
            _btnDisableWacomFix.Click += delegate
            {
                string msg = RescueAndTweaksService.SetWacomWindowsInkFix(false);
                AppendLog(msg);
                RefreshRescueTabUI();
                MessageBox.Show(Window, msg, "Khôi phục mặc định Windows Ink", MessageBoxButton.OK, MessageBoxImage.Information);
            };
            _btnRevertWacomSnap.Click += delegate
            {
                try
                {
                    string msg = SnapshotEngine.RevertLatestSnapshotForFinding("wacom_stylus_config");
                    AppendLog(msg);
                    RefreshRescueTabUI();
                    MessageBox.Show(Window, msg, "Hoàn tác Snapshot Wacom PSUserConfig.txt", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(Window, ex.Message, "Chưa có Snapshot Wacom", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            };
            _btnStopAgsSession.Click += delegate
            {
                try
                {
                    string msg = RescueAndTweaksService.StopAdobeServicesSessionOnlyAdmin();
                    AppendLog(msg);
                    RefreshRescueTabUI();
                    MessageBox.Show(Window, msg, "Tạm dừng Services theo phiên [Admin]", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(Window, "Đã hủy hoặc chưa cấp quyền Admin UAC: " + ex.Message, "Thông báo", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };
            _btnLockAgsServices.Click += delegate
            {
                if (MessageBox.Show(Window,
                    "⚠ CẢNH BÁO TÁC DỤNG PHỤ:\nKhóa cố định AGSService / AGMService có thể làm Creative Cloud Desktop báo lỗi khi cập nhật phần mềm hoặc đồng bộ Cloud.\n\n• Khuyên dùng nút [⏸ Tạm dừng theo phiên] nếu bạn dùng Creative Cloud thường xuyên.\n• Nếu vẫn muốn khóa cố định (có thể mở lại bất cứ lúc nào bằng nút [↩ Khôi phục]), bấm Yes để tiếp tục.",
                    "Xác nhận khóa cố định Services [Admin]", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                    return;

                try
                {
                    string msg = RescueAndTweaksService.DisableAdobeTelemetryServicesAdmin();
                    AppendLog(msg);
                    RefreshRescueTabUI();
                    MessageBox.Show(Window, msg, "Khóa Services quét ngầm Adobe [Admin]", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(Window, "Không thể khóa Services (cần bấm Yes ở hộp thoại quyền Admin): " + ex.Message, "Thông báo", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };
            _btnRestoreAgsDefault.Click += delegate
            {
                try
                {
                    string msg = RescueAndTweaksService.RestoreAdobeServicesDefaultAdmin();
                    AppendLog(msg);
                    RefreshRescueTabUI();
                    MessageBox.Show(Window, msg, "Khôi phục Services mặc định [Admin]", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(Window, "Không thể khôi phục Services (cần bấm Yes ở hộp thoại quyền Admin): " + ex.Message, "Thông báo", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };

            // Tab 6: Startup, Power, Schedule, Reset & Telemetry
            _btnDisableStartup.Click += delegate
            {
                string msg = CleanerEngine.ToggleAdobeStartup(false);
                AppendLog(msg);
                RefreshSystemStatusAndHealthAsync();
                MessageBox.Show(Window, msg, "Tối ưu khởi động Windows", MessageBoxButton.OK, MessageBoxImage.Information);
            };
            _btnEnableStartup.Click += delegate
            {
                string msg = CleanerEngine.ToggleAdobeStartup(true);
                AppendLog(msg);
                RefreshSystemStatusAndHealthAsync();
                MessageBox.Show(Window, msg, "Khôi phục khởi động", MessageBoxButton.OK, MessageBoxImage.Information);
            };
            _btnHighPerfPower.Click += delegate
            {
                string msg = CleanerEngine.ActivateHighPerformancePowerPlan();
                AppendLog(msg);
                RefreshSystemStatusAndHealthAsync();
                MessageBox.Show(Window, msg, "Chế độ nguồn CPU", MessageBoxButton.OK, MessageBoxImage.Information);
            };
            _btnEnableSchedule.Click += delegate
            {
                string exePath = Assembly.GetExecutingAssembly().Location;
                string msg = HardwareAndHealthService.SetWeeklyAutoCleanSchedule(true, exePath);
                AppendLog(msg);
                RefreshSystemStatusAndHealthAsync();
                MessageBox.Show(Window, msg, "Lập lịch tự động hàng tuần", MessageBoxButton.OK, MessageBoxImage.Information);
            };
            _btnDisableSchedule.Click += delegate
            {
                string exePath = Assembly.GetExecutingAssembly().Location;
                string msg = HardwareAndHealthService.SetWeeklyAutoCleanSchedule(false, exePath);
                AppendLog(msg);
                RefreshSystemStatusAndHealthAsync();
                MessageBox.Show(Window, msg, "Lập lịch tự động hàng tuần", MessageBoxButton.OK, MessageBoxImage.Information);
            };

            _btnResetPrefs.Click += delegate { HandleSafeResetPreferences(); };
            _btnOpenBackupFolder.Click += delegate
            {
                string backupDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AdobeSpeedCleaner_Backups");
                Directory.CreateDirectory(backupDir);
                OpenExplorerPath(backupDir);
            };

            if (_chkTelemetryEnabled != null)
            {
                _chkTelemetryEnabled.IsChecked = TelemetryService.IsTelemetryEnabled();
                _chkTelemetryEnabled.Click += delegate
                {
                    bool en = _chkTelemetryEnabled.IsChecked == true;
                    TelemetryService.SetTelemetryEnabled(en);
                    AppendLog(en ? "Đã bật gửi thống kê lượt mở ẩn danh (DIP Studio Analytics)." : "Đã tắt gửi thống kê lượt mở ẩn danh.");
                };
            }
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            AppendLog("Khởi động Adobe Speed Cleaner Pro v2.8.0 thành công.");
            TelemetryService.TrackAppOpenAsync();
            LoadPrefAppsDropdown();
            StartFullScanAsync();
            CheckUpdateInBackgroundAsync(false);
        }

        // =========================================================================
        // AUTO-UPDATE CHECK & 1-CLICK APPLY
        // =========================================================================

        private void CheckUpdateInBackgroundAsync(bool manualNotify)
        {
            Task.Run(delegate
            {
                try
                {
                    GitHubUpdateInfo info = RescueAndTweaksService.CheckForGitHubUpdate();
                    Window.Dispatcher.Invoke(new Action(delegate
                    {
                        _latestUpdateInfo = info;
                        if (info.HasNewerVersion)
                        {
                            _btnHeaderUpdate.Content = "✨ Có bản mới " + info.LatestTag + " — Cập nhật 1 chạm";
                            _btnHeaderUpdate.Visibility = Visibility.Visible;
                            AppendLog("✨ Phát hiện phiên bản mới trên GitHub: " + info.LatestTag);
                            if (manualNotify) PromptAndApplyUpdate();
                        }
                        else if (manualNotify)
                        {
                            MessageBox.Show(Window,
                                "Bạn đang sử dụng phiên bản mới nhất (v" + RescueAndTweaksService.CurrentAppVersion + ")!",
                                "Kiểm tra cập nhật", MessageBoxButton.OK, MessageBoxImage.Information);
                        }
                    }));
                }
                catch (Exception ex)
                {
                    if (manualNotify)
                    {
                        Window.Dispatcher.Invoke(new Action(delegate
                        {
                            MessageBox.Show(Window, "Không thể kết nối GitHub Releases: " + ex.Message, "Kiểm tra cập nhật", MessageBoxButton.OK, MessageBoxImage.Warning);
                        }));
                    }
                }
            });
        }

        private void PromptAndApplyUpdate()
        {
            if (_latestUpdateInfo == null || !_latestUpdateInfo.HasNewerVersion) return;

            string q = string.Format("Đã có phiên bản mới [{0}] trên GitHub Releases (Bản hiện tại: v{1}).\n\nBạn có muốn tự động tải về, xác thực chữ ký SHA-256 và khởi động lại sang bản mới ngay không?",
                _latestUpdateInfo.LatestTag, RescueAndTweaksService.CurrentAppVersion);
            if (MessageBox.Show(Window, q, "Cập nhật tự động 1 chạm", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            SetBusy(true, "Đang tải bản cập nhật " + _latestUpdateInfo.LatestTag + "...");
            _progressBar.IsIndeterminate = false;
            _progressBar.Value = 5;

            GitHubUpdateInfo targetInfo = _latestUpdateInfo;
            Task.Run(delegate
            {
                try
                {
                    RescueAndTweaksService.DownloadAndApplySelfUpdate(targetInfo, delegate(int pct, string msg)
                    {
                        Window.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _progressBar.Value = Math.Max(5, Math.Min(99, pct));
                            _statusText.Text = msg;
                        }));
                    });

                    Window.Dispatcher.Invoke(new Action(delegate
                    {
                        DisposeTray();
                        Application.Current.Shutdown();
                    }));
                }
                catch (Exception ex)
                {
                    Window.Dispatcher.Invoke(new Action(delegate
                    {
                        SetBusy(false, "Lỗi cập nhật: " + ex.Message);
                        MessageBox.Show(Window, "Cập nhật thất bại: " + ex.Message, "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
                    }));
                }
            });
        }

        // =========================================================================
        // TAB 3 HANDLERS: GEAR BACKUP/RESTORE/SYNC & PLUGIN MANAGER
        // =========================================================================

        private void UpdatePlayerDebugHeaderUI()
        {
            bool debugOn = GearAndPluginService.IsPlayerDebugModeEnabled();

            _txtPlayerDebugStatus.Text = string.Format("🧩 Phát hiện {0} Plugin & Panel đang cài trên máy  •  Chữ ký CEP PlayerDebugMode: {1}",
                _pluginItems.Count,
                debugOn ? "✔ ĐÃ MỞ KHÓA (CSXS 7–27)" : "⚠ CHƯA MỞ (Nên bấm nút bên phải)");
            _txtPlayerDebugStatus.Foreground = (Brush)new BrushConverter().ConvertFromString(debugOn ? "#34D399" : "#FBBF24");
        }

        private void ApplyGearSummaryToUI(GearBackupSummary gear)
        {
            long totalGear = gear.CameraRawPresetsBytes + gear.PhotoshopGearBytes + gear.LutsBytes + gear.UserPluginsBytes;
            _txtGearSummary.Text = string.Format("🎒 Sao Lưu Đồ Nghề Adobe (Tổng phát hiện ~{0}: Preset ACR/LR {1} • PS {2} • LUTs {3} • Plugins {4})",
                FormatUtils.FormatBytes(totalGear),
                FormatUtils.FormatBytes(gear.CameraRawPresetsBytes),
                FormatUtils.FormatBytes(gear.PhotoshopGearBytes),
                FormatUtils.FormatBytes(gear.LutsBytes),
                FormatUtils.FormatBytes(gear.UserPluginsBytes));

            _cmbSyncPsSource.ItemsSource = gear.InstalledPhotoshopNames;
            _cmbSyncPsTarget.ItemsSource = gear.InstalledPhotoshopNames;
            if (gear.InstalledPhotoshopNames.Count >= 2)
            {
                _cmbSyncPsSource.SelectedIndex = 0;
                _cmbSyncPsTarget.SelectedIndex = gear.InstalledPhotoshopNames.Count - 1;
                _btnSyncPsNow.IsEnabled = true;
            }
            else if (gear.InstalledPhotoshopNames.Count == 1)
            {
                _cmbSyncPsSource.SelectedIndex = 0;
                _cmbSyncPsTarget.SelectedIndex = 0;
                _btnSyncPsNow.IsEnabled = false;
            }
            else
            {
                _btnSyncPsNow.IsEnabled = false;
            }
        }

        private void RefreshPluginsAndGearAsync()
        {
            Task.Run(delegate
            {
                List<AdobePluginItem> plugs = GearAndPluginService.DiscoverThirdPartyPlugins();
                GearBackupSummary gear = GearAndPluginService.InspectUserGear();
                Window.Dispatcher.Invoke(new Action(delegate
                {
                    _pluginItems.Clear();
                    foreach (AdobePluginItem p in plugs) _pluginItems.Add(p);
                    ApplyGearSummaryToUI(gear);
                    UpdatePlayerDebugHeaderUI();
                }));
            });
        }

        // =========================================================================
        // TAB 6: SMART CONFIG INSPECTOR HANDLERS
        // =========================================================================

        private void ApplySmartConfigFindingsToUI(List<SmartConfigFinding> findings, int score)
        {
            _smartConfigItems.Clear();
            foreach (SmartConfigFinding f in findings) _smartConfigItems.Add(f);

            int fixableCnt = findings.Count(x => x.CanAutoFix);
            _txtSmartScoreTitle.Text = string.Format("🔬 Smart Config Inspector — Điểm Chuẩn Cấu Hình Adobe: {0}/100 ({1})",
                score,
                fixableCnt > 0 ? string.Format("Phát hiện {0} cấu hình có thể tối ưu mượt hơn", fixableCnt) : "Toàn bộ cấu hình đã đạt chuẩn vàng!");
            _txtSmartScoreTitle.Foreground = (Brush)new BrushConverter().ConvertFromString(score >= 90 ? "#34D399" : (score >= 75 ? "#FBBF24" : "#F87171"));

            _btnSmartScoreBadge.Content = string.Format("🔬 Cấu hình: {0}/100", score);
            _btnSmartScoreBadge.Foreground = (Brush)new BrushConverter().ConvertFromString(score >= 90 ? "#6EE7B7" : "#FBBF24");

            _btnAutoFixAllConfigs.IsEnabled = !_isBusy && fixableCnt > 0;
            _btnAutoFixAllConfigs.Content = fixableCnt > 0
                ? string.Format("✨ Tối ưu tất cả ({0} mục)", fixableCnt)
                : "✔ Đã đạt chuẩn 100/100";
        }

        private void RefreshSmartConfigInspectorAsync()
        {
            Task.Run(delegate
            {
                int score;
                List<SmartConfigFinding> findings = SmartConfigAndProfileService.InspectAllAdobeConfigs(out score);
                Window.Dispatcher.Invoke(new Action(delegate
                {
                    ApplySmartConfigFindingsToUI(findings, score);
                }));
            });
        }

        private void OnSmartConfigItemButtonClick(object sender, RoutedEventArgs e)
        {
            Button btn = e.OriginalSource as Button;
            if (btn == null || !(btn.Tag is string)) return;
            string action = (string)btn.Tag;

            SmartConfigFinding item = btn.DataContext as SmartConfigFinding;
            if (item == null) return;

            if (action == "CFG_AUTO_FIX" && item.CanAutoFix)
            {
                try
                {
                    string msg = SmartConfigAndProfileService.ApplySmartConfigFix(item);
                    AppendLog(msg);
                    RefreshSmartConfigInspectorAsync();
                    MessageBox.Show(Window, msg, "Safe Patch + Snapshot thành công", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(Window, ex.Message, "Không thể áp dụng cấu hình", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            else if (action == "CFG_REVERT" && item.CanRevert)
            {
                string q = string.Format("Bạn có muốn hoàn tác riêng mục:\n\n👉 {0}\n\nvề đúng trạng thái Snapshot gốc (lúc {1}) mà không ảnh hưởng các thiết lập hay Preset khác không?",
                    item.Title, item.SnapshotTimestamp);
                if (MessageBox.Show(Window, q, "Xác nhận hoàn tác riêng từng mục", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;

                try
                {
                    string msg = SmartConfigAndProfileService.RevertSmartConfigFinding(item);
                    AppendLog(msg);
                    RefreshSmartConfigInspectorAsync();
                    MessageBox.Show(Window, msg, "Đã hoàn tác từ Snapshot", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(Window, ex.Message, "Không thể hoàn tác Snapshot", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void HandleAutoFixAllConfigs()
        {
            List<SmartConfigFinding> fixables = _smartConfigItems.Where(x => x.CanAutoFix).ToList();
            if (fixables.Count == 0) return;

            List<string> results = new List<string>();
            List<string> errors = new List<string>();

            foreach (SmartConfigFinding f in fixables)
            {
                try
                {
                    string r = SmartConfigAndProfileService.ApplySmartConfigFix(f);
                    results.Add("• " + r);
                    AppendLog(r);
                }
                catch (Exception ex)
                {
                    errors.Add("• " + f.Title + ": " + ex.Message);
                }
            }

            RefreshSmartConfigInspectorAsync();

            string summary = string.Join("\n", results.ToArray());
            if (errors.Count > 0)
                summary += "\n\n⚠ Một số mục cần đóng ứng dụng trước:\n" + string.Join("\n", errors.ToArray());

            MessageBox.Show(Window, summary, "Tối ưu thông minh cấu hình Adobe", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void OnPluginItemButtonClick(object sender, RoutedEventArgs e)
        {
            Button btn = e.OriginalSource as Button;
            if (btn == null || !(btn.Tag is string)) return;
            AdobePluginItem item = btn.DataContext as AdobePluginItem;
            if (item == null) return;

            string action = (string)btn.Tag;
            if (action == "PLUG_OPEN")
            {
                OpenExplorerPath(item.IsDirectory ? item.CurrentPath : Path.GetDirectoryName(item.CurrentPath));
            }
        }

        private void HandleExportGearZip()
        {
            if (_isBusy) return;
            bool incAcr = _chkGearAcr.IsChecked == true;
            bool incPs = _chkGearPs.IsChecked == true;
            bool incLuts = _chkGearLuts.IsChecked == true;
            bool incPlugs = _chkGearPlugins.IsChecked == true;

            if (!incAcr && !incPs && !incLuts && !incPlugs)
            {
                MessageBox.Show(Window, "Vui lòng tích chọn ít nhất 1 nhóm Đồ Nghề để đóng gói!", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            Microsoft.Win32.SaveFileDialog dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Chọn nơi lưu gói Đồ Nghề Adobe (.ZIP)",
                Filter = "Gói Đồ Nghề Adobe (*.zip)|*.zip",
                FileName = string.Format("DoNghe_Adobe_{0}_{1:yyyyMMdd}.zip", Environment.MachineName, DateTime.Now)
            };
            if (dlg.ShowDialog(Window) != true) return;

            string outZip = dlg.FileName;
            SetBusy(true, "Đang đóng gói trọn bộ Đồ Nghề Adobe ra tệp .ZIP...");
            _progressBar.IsIndeterminate = false;
            _progressBar.Value = 5;

            Task.Run(delegate
            {
                try
                {
                    string msg = GearAndPluginService.ExportGearBundleZip(outZip, incAcr, incPs, incLuts, incPlugs, delegate(int pct, string pText)
                    {
                        Window.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _progressBar.Value = pct;
                            _statusText.Text = pText;
                        }));
                    });

                    Window.Dispatcher.Invoke(new Action(delegate
                    {
                        AppendLog("📦 Đã xuất gói Đồ Nghề: " + outZip);
                        SetBusy(false, "Đã đóng gói Đồ Nghề Adobe thành công!");
                        UpdateSelectedTotalsUI();
                        MessageBox.Show(Window, msg, "Xuất gói Đồ Nghề hoàn tất", MessageBoxButton.OK, MessageBoxImage.Information);
                    }));
                }
                catch (Exception ex)
                {
                    Window.Dispatcher.Invoke(new Action(delegate
                    {
                        SetBusy(false, "Lỗi xuất Đồ Nghề: " + ex.Message);
                        UpdateSelectedTotalsUI();
                        MessageBox.Show(Window, "Lỗi khi đóng gói: " + ex.Message, "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
                    }));
                }
            });
        }

        private void HandleImportGearZip()
        {
            if (_isBusy) return;

            SystemStatusSummary sys = CleanerEngine.GetSystemStatus();
            if (sys.RunningCreativeApps.Count > 0)
            {
                MessageBox.Show(Window,
                    "Vui lòng đóng các phần mềm Adobe đang mở (" + string.Join(", ", sys.RunningCreativeApps.ToArray()) + ") trước khi nạp Đồ Nghề để tránh bị ghi đè!",
                    "Cần đóng ứng dụng Adobe trước", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Chọn tệp .ZIP gói Đồ Nghề Adobe cần nạp",
                Filter = "Gói Đồ Nghề Adobe (*.zip)|*.zip"
            };
            if (dlg.ShowDialog(Window) != true) return;

            string zipPath = dlg.FileName;
            string targetPs = _cmbSyncPsTarget.SelectedItem as string;

            SetBusy(true, "Đang giải nén & nạp Đồ Nghề Adobe...");
            _progressBar.IsIndeterminate = false;
            _progressBar.Value = 10;

            Task.Run(delegate
            {
                try
                {
                    string msg = GearAndPluginService.ImportGearBundleZip(zipPath, targetPs, delegate(int pct, string pText)
                    {
                        Window.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _progressBar.Value = pct;
                            _statusText.Text = pText;
                        }));
                    });

                    Window.Dispatcher.Invoke(new Action(delegate
                    {
                        AppendLog("📥 " + msg);
                        SetBusy(false, msg);
                        UpdateSelectedTotalsUI();
                        RefreshPluginsAndGearAsync();
                        MessageBox.Show(Window, msg, "Nạp Đồ Nghề hoàn tất", MessageBoxButton.OK, MessageBoxImage.Information);
                    }));
                }
                catch (Exception ex)
                {
                    Window.Dispatcher.Invoke(new Action(delegate
                    {
                        SetBusy(false, "Lỗi nạp Đồ Nghề: " + ex.Message);
                        UpdateSelectedTotalsUI();
                        MessageBox.Show(Window, ex.Message, "Không thể nạp gói Đồ Nghề", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }));
                }
            });
        }

        private void HandleSyncBetweenPhotoshops()
        {
            string srcPs = _cmbSyncPsSource.SelectedItem as string;
            string dstPs = _cmbSyncPsTarget.SelectedItem as string;
            if (string.IsNullOrEmpty(srcPs) || string.IsNullOrEmpty(dstPs)) return;

            if (string.Equals(srcPs, dstPs, StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(Window, "Vui lòng chọn 2 phiên bản Photoshop khác nhau (ví dụ từ Photoshop 2021 sang Photoshop 2026)!", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (MessageBox.Show(Window,
                string.Format("Đồng bộ toàn bộ Action, Brush, Preset, Workspace và Phím tắt từ:\n\n[{0}]  ➜  [{1}]\n\n(Hãy đảm bảo bạn đã đóng {1} trước khi đồng bộ). Tiếp tục?", srcPs, dstPs),
                "Xác nhận đồng bộ Đồ Nghề Photoshop", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            try
            {
                string msg = GearAndPluginService.SyncGearBetweenPhotoshopVersions(srcPs, dstPs);
                AppendLog(msg);
                MessageBox.Show(Window, msg, "Đồng bộ thành công", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(Window, ex.Message, "Lỗi đồng bộ", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // =========================================================================
        // TAB 5 HANDLERS: REMOVE TOOL FIXER, CRASH RESCUE & WACOM TWEAKS
        // =========================================================================

        private void HandleFixRemoveToolClick()
        {
            if (_isBusy) return;

            bool preserveExt = _chkRemoveToolPreserveExt.IsChecked == true;
            bool relaunchPs = _chkRemoveToolRelaunchPs.IsChecked == true;

            string q = string.Format(
                "Bạn sắp chạy quy trình sửa lỗi Remove Tool, Neural Filters & CloudAI cho Photoshop:\n\n" +
                "1. Tự động đóng Photoshop.exe đang mở (hãy lưu file PSD đang làm dở trước!).\n" +
                "2. Dọn sạch bộ đệm UXP\\PluginsStorage\\PHSP{0} & thư mục Settings\\CloudAI.\n" +
                "3. Dọn sạch tệp tạm %TEMP%\\*.tmp giải phóng Scratch Disk.{1}\n\n" +
                "Tiếp tục sửa ngay?",
                preserveExt ? " (Giữ nguyên đăng nhập Plugin ngoài)" : " (Xóa trắng toàn bộ giống file .bat gốc)",
                relaunchPs ? "\n4. Tự động mở lại Photoshop ngay sau khi hoàn tất." : "");

            if (MessageBox.Show(Window, q, "Xác nhận sửa lỗi Remove Tool & AI Photoshop", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            SetBusy(true, "Đang sửa lỗi Remove Tool, CloudAI & dọn Scratch Disk...");
            Task.Run(delegate
            {
                try
                {
                    long freed;
                    string report = RescueAndTweaksService.FixPhotoshopRemoveToolAndAiCache(preserveExt, relaunchPs, out freed);
                    SystemStatusSummary sys = CleanerEngine.GetSystemStatus();

                    Window.Dispatcher.Invoke(new Action(delegate
                    {
                        AppendLog("🪄 Đã sửa lỗi Remove Tool & CloudAI (giải phóng " + FormatUtils.FormatBytes(freed) + ").");
                        ApplySystemStatusToUI(sys);
                        RefreshRescueTabUI();
                        SetBusy(false, "🪄 Đã sửa xong lỗi Remove Tool & CloudAI Photoshop!");
                        UpdateSelectedTotalsUI();
                        MessageBox.Show(Window, report, "Sửa lỗi Remove Tool hoàn tất", MessageBoxButton.OK, MessageBoxImage.Information);
                    }));
                }
                catch (Exception ex)
                {
                    Window.Dispatcher.Invoke(new Action(delegate
                    {
                        SetBusy(false, "Lỗi khi sửa Remove Tool: " + ex.Message);
                        UpdateSelectedTotalsUI();
                        MessageBox.Show(Window, "Có lỗi xảy ra: " + ex.Message, "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
                    }));
                }
            });
        }

        private void RefreshRescueTabUI()
        {
            Task.Run(delegate
            {
                List<LiveAdobeProcessItem> procs = RescueAndTweaksService.GetLiveRunningAdobeApps();
                List<AutoRecoverFileItem> recs = RescueAndTweaksService.FindCrashAutoRecoverFiles();
                bool wacomOn = RescueAndTweaksService.IsWacomWindowsInkFixApplied();
                bool agsRunning;
                string agsText = RescueAndTweaksService.GetAdobeBackgroundServicesStatusText(out agsRunning);

                Window.Dispatcher.Invoke(new Action(delegate
                {
                    _liveProcessItems.Clear();
                    foreach (LiveAdobeProcessItem p in procs) _liveProcessItems.Add(p);

                    int hungCnt = procs.Count(x => !x.IsResponding);
                    _txtLiveProcSummary.Text = procs.Count == 0
                        ? "🛑 Giám Sát Ứng Dụng Adobe: Hiện không có phần mềm đồ họa Adobe nào đang mở."
                        : string.Format("🛑 Đang mở {0} ứng dụng Adobe{1}",
                            procs.Count,
                            hungCnt > 0 ? string.Format(" — 🚨 PHÁT HIỆN {0} APP ĐANG BỊ TREO (NOT RESPONDING)!", hungCnt) : " (Tất cả đều phản hồi mượt).");

                    _autoRecoverItems.Clear();
                    foreach (AutoRecoverFileItem r in recs) _autoRecoverItems.Add(r);
                    _txtAutoRecoverSummary.Text = recs.Count > 0
                        ? string.Format("🚑 Phát hiện {0} tệp cứu hộ AutoRecover / Auto-Save gần nhất:", recs.Count)
                        : "🚑 Tệp Cứu Hộ Khẩn Cấp (AutoRecover): Hiện không có tệp crash nào bị kẹt.";

                    _txtWacomStatus.Text = wacomOn
                        ? "✔ ĐANG BẬT cấu hình mượt bút Wacom/Huion (UseSystemStylus 0) trên toàn bộ phiên bản Photoshop."
                        : "Trạng thái: Đang dùng Windows Ink mặc định (Bấm bật nếu dùng bảng vẽ Wacom/Huion bị vòng tròn trễ nét cọ).";
                    _txtWacomStatus.Foreground = (Brush)new BrushConverter().ConvertFromString(wacomOn ? "#34D399" : "#94A3B8");

                    _txtAgsServiceStatus.Text = agsText;
                    _txtAgsServiceStatus.Foreground = (Brush)new BrushConverter().ConvertFromString(agsRunning ? "#FBBF24" : "#34D399");
                }));
            });
        }

        private void OnLiveProcItemButtonClick(object sender, RoutedEventArgs e)
        {
            Button btn = e.OriginalSource as Button;
            if (btn == null || !(btn.Tag is string)) return;
            LiveAdobeProcessItem item = btn.DataContext as LiveAdobeProcessItem;
            if (item == null) return;

            if ((string)btn.Tag == "KILL_SINGLE_PROC")
            {
                string q = string.Format("Bạn có chắc muốn buộc đóng ngay tiến trình [{0} — PID {1}]?\n\n(Chỉ đóng riêng phần mềm này, các phần mềm Adobe khác vẫn giữ nguyên).",
                    item.ProcessName, item.Pid);
                if (MessageBox.Show(Window, q, "Xác nhận buộc đóng tiến trình", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                    return;

                try
                {
                    string msg = RescueAndTweaksService.ForceKillSingleProcess(item.Pid, item.ProcessName);
                    AppendLog(msg);
                    RefreshRescueTabUI();
                    RefreshSystemStatusAndHealthAsync();
                    MessageBox.Show(Window, msg, "Đã đóng tiến trình", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(Window, "Không thể đóng tiến trình: " + ex.Message, "Lỗi", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void OnAutoRecoverItemButtonClick(object sender, RoutedEventArgs e)
        {
            Button btn = e.OriginalSource as Button;
            if (btn == null || !(btn.Tag is string)) return;
            AutoRecoverFileItem item = btn.DataContext as AutoRecoverFileItem;
            if (item == null) return;

            string action = (string)btn.Tag;
            if (action == "REC_OPEN_DIR")
            {
                OpenExplorerPath(Path.GetDirectoryName(item.FullPath));
            }
            else if (action == "REC_SAVE_DESKTOP")
            {
                try
                {
                    string msg = RescueAndTweaksService.CopyRecoveredFileToDesktop(item);
                    AppendLog(msg);
                    MessageBox.Show(Window, msg, "Cứu tệp thành công", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(Window, ex.Message, "Lỗi cứu tệp", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        // =========================================================================
        // EXISTING TAB 1, 2, 4, 6 HANDLERS
        // =========================================================================

        private void OnCategoryItemButtonClick(object sender, RoutedEventArgs e)
        {
            Button btn = e.OriginalSource as Button;
            if (btn == null || !(btn.Tag is string)) return;
            string tag = (string)btn.Tag;
            if (tag == "__GO_TAB_JUNCTION__")
            {
                _mainTabControl.SelectedIndex = 1;
                return;
            }
            OpenExplorerPath(tag);
        }

        private void OnJunctionItemButtonClick(object sender, RoutedEventArgs e)
        {
            Button btn = e.OriginalSource as Button;
            if (btn == null || !(btn.Tag is string)) return;
            JunctionFolderItem item = btn.DataContext as JunctionFolderItem;
            if (item == null) return;

            string action = (string)btn.Tag;
            if (action == "JUNC_OPEN")
                OpenExplorerPath(item.OpenPath);
            else if (action == "JUNC_MOVE")
                StartMoveJunctionFolderAsync(item);
            else if (action == "JUNC_RESTORE")
                StartRestoreJunctionFolderAsync(item);
        }

        private void OnLrCatalogItemButtonClick(object sender, RoutedEventArgs e)
        {
            Button btn = e.OriginalSource as Button;
            if (btn == null || !(btn.Tag is string)) return;
            LightroomCatalogItem item = btn.DataContext as LightroomCatalogItem;
            if (item == null) return;

            string action = (string)btn.Tag;
            try
            {
                if (action == "LR_OPEN")
                {
                    OpenExplorerPath(item.CatalogFolder);
                }
                else if (action == "LR_UNLOCK")
                {
                    string msg = JunctionAndLightroomService.UnlockStuckCatalog(item);
                    AppendLog(msg);
                    UpdateLrSummaryText();
                    MessageBox.Show(Window, msg, "Mở khóa Lightroom Catalog", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else if (action == "LR_VACUUM")
                {
                    string q = string.Format(
                        "Chống phân mảnh & nén gọn cơ sở dữ liệu SQLite (VACUUM + ANALYZE) cho Catalog [{0}] ({1})?\n\n" +
                        "• Thực hiện trên bản sao tạm kèm kiểm tra PRAGMA integrity_check trước & sau khi nén.\n" +
                        "• Tự động chụp Snapshot tệp .lrcat gốc trước khi tráo đổi an toàn.",
                        item.CatalogName, FormatUtils.FormatBytes(item.CatalogFileBytes));
                    if (MessageBox.Show(Window, q, "Tối ưu SQLite Lightroom Catalog (.lrcat)", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                        return;

                    SetBusy(true, "Đang kiểm tra toàn vẹn & chống phân mảnh SQLite cho " + item.CatalogName + "...");
                    Task.Run(delegate
                    {
                        try
                        {
                            string msg = JunctionAndLightroomService.OptimizeLightroomCatalogSqlite(item, true);
                            Window.Dispatcher.Invoke(new Action(delegate
                            {
                                AppendLog("⚡ Đã tối ưu SQLite Catalog: " + item.CatalogName);
                                UpdateLrSummaryText();
                                SetBusy(false, "Đã chống phân mảnh SQLite Catalog thành công!");
                                UpdateSelectedTotalsUI();
                                MessageBox.Show(Window, msg, "Tối ưu Lightroom Catalog hoàn tất", MessageBoxButton.OK, MessageBoxImage.Information);
                            }));
                        }
                        catch (Exception ex)
                        {
                            Window.Dispatcher.Invoke(new Action(delegate
                            {
                                SetBusy(false, "Tạm dừng tối ưu Catalog: " + ex.Message);
                                UpdateSelectedTotalsUI();
                                MessageBox.Show(Window, ex.Message, "Thông báo Lightroom SQLite", MessageBoxButton.OK, MessageBoxImage.Warning);
                            }));
                        }
                    });
                }
                else if (action == "LR_CLEAN_PREVIEWS")
                {
                    string q = string.Format("Bạn có muốn dọn sạch bộ đệm xem trước Previews.lrdata ({0}) của Catalog [{1}]?\n\n• Cam kết giữ nguyên 100% file chỉnh màu (.lrcat) và AI Mask (.lrcat-data).\n• Khi mở lại các ảnh cũ, Lightroom sẽ tự động dựng lại ảnh xem trước.",
                        item.PreviewsSizeText, item.CatalogName);
                    if (MessageBox.Show(Window, q, "Xác nhận dọn Lightroom Previews", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                        return;
                    string msg = JunctionAndLightroomService.CleanCatalogPreviews(item);
                    AppendLog(msg);
                    UpdateLrSummaryText();
                    RefreshSystemStatusAndHealthAsync();
                    MessageBox.Show(Window, msg, "Dọn Previews hoàn tất", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else if (action == "LR_TRIM_BACKUPS")
                {
                    string msg = JunctionAndLightroomService.TrimOldCatalogBackups(item, 3);
                    AppendLog(msg);
                    UpdateLrSummaryText();
                    RefreshSystemStatusAndHealthAsync();
                    MessageBox.Show(Window, msg, "Dọn bản sao lưu Catalog cũ", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(Window, ex.Message, "Thông báo Lightroom", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void BrowseAndScanLrFolder()
        {
            using (WinForms.FolderBrowserDialog dlg = new WinForms.FolderBrowserDialog())
            {
                dlg.Description = "Chọn thư mục hoặc ổ đĩa chứa các bộ ảnh / Lightroom Catalog (.lrcat):";
                if (dlg.ShowDialog() == WinForms.DialogResult.OK && !string.IsNullOrEmpty(dlg.SelectedPath))
                {
                    if (!_extraLrSearchFolders.Contains(dlg.SelectedPath, StringComparer.OrdinalIgnoreCase))
                        _extraLrSearchFolders.Add(dlg.SelectedPath);
                    RefreshLightroomCatalogsAsync();
                }
            }
        }

        private void RefreshLightroomCatalogsAsync()
        {
            List<string> extras = _extraLrSearchFolders.ToList();
            Task.Run(delegate
            {
                List<LightroomCatalogItem> found = JunctionAndLightroomService.DiscoverLightroomCatalogs(extras);
                Window.Dispatcher.Invoke(new Action(delegate
                {
                    _lrCatalogs.Clear();
                    foreach (LightroomCatalogItem lr in found) _lrCatalogs.Add(lr);
                    UpdateLrSummaryText();
                }));
            });
        }

        private void UpdateLrSummaryText()
        {
            long totalPrev = _lrCatalogs.Sum(x => x.PreviewsBytes);
            int lockedCnt = _lrCatalogs.Count(x => x.HasLockFile);
            _txtLrSummary.Text = string.Format("📸 Phát hiện {0} Lightroom Catalog  •  Tổng Previews.lrdata: {1}{2}",
                _lrCatalogs.Count,
                FormatUtils.FormatBytes(totalPrev),
                lockedCnt > 0 ? string.Format("  •  ⚠ Có {0} Catalog đang có file .lock!", lockedCnt) : "");
        }

        private void OpenExplorerPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            string target = path;
            while (!string.IsNullOrEmpty(target) && !Directory.Exists(target) && !File.Exists(target))
            {
                target = Path.GetDirectoryName(target);
            }
            if (!string.IsNullOrEmpty(target))
            {
                try { Process.Start("explorer.exe", "\"" + target + "\""); } catch { }
            }
        }

        private void LoadPrefAppsDropdown()
        {
            _prefApps = CleanerEngine.DetectInstalledAdobePrefApps();
            _cmbPrefApps.ItemsSource = _prefApps;
            if (_prefApps.Count > 0)
            {
                _cmbPrefApps.SelectedIndex = 0;
                _btnResetPrefs.IsEnabled = true;
            }
            else
            {
                _btnResetPrefs.IsEnabled = false;
            }
        }

        private void SelectSafeDefaults()
        {
            foreach (CacheCategoryItem item in _categories)
                item.IsSelected = item.IsSafeDefault;
            UpdateSelectedTotalsUI();
        }

        private void SetBusy(bool busy, string statusMsg)
        {
            _isBusy = busy;
            _btnScan.IsEnabled = !busy;
            _btnSelectSafe.IsEnabled = !busy;
            _btnCleanNow.IsEnabled = !busy;
            if (_btnExpressOneClick != null) _btnExpressOneClick.IsEnabled = !busy;
            _btnTurboHeader.IsEnabled = !busy;
            _btnRunTurboTab.IsEnabled = !busy;
            _btnExportGearZip.IsEnabled = !busy;
            _btnImportGearZip.IsEnabled = !busy;
            if (_cmbTargetDrives != null) _cmbTargetDrives.IsEnabled = !busy;
            _progressBar.IsIndeterminate = busy;
            if (!busy) _progressBar.Value = 100;
            if (!string.IsNullOrEmpty(statusMsg))
                _statusText.Text = statusMsg;
        }

        private void StartFullScanAsync()
        {
            if (_isBusy) return;
            SetBusy(true, "Đang quét đa luồng Cache, Junction, Đồ nghề/Plugin, Lightroom & Phần cứng...");
            List<string> lrExtras = _extraLrSearchFolders.ToList();

            Task.Run(delegate
            {
                Stopwatch sw = Stopwatch.StartNew();
                try
                {
                    HardwareAndHealthService.GetDriveHardwareMap(false);
                    List<CacheCategoryItem> builtCats = CleanerEngine.BuildDefaultCategories();
                    CleanerEngine.ScanCategories(builtCats);

                    List<JunctionFolderItem> builtJuncs = JunctionAndLightroomService.BuildManageableJunctionFolders();
                    JunctionAndLightroomService.RefreshJunctionFolderStates(builtJuncs, true);

                    List<AdobePluginItem> builtPlugins = GearAndPluginService.DiscoverThirdPartyPlugins();
                    GearBackupSummary gearSum = GearAndPluginService.InspectUserGear();

                    List<LightroomCatalogItem> builtLrs = JunctionAndLightroomService.DiscoverLightroomCatalogs(lrExtras);
                    List<LiveAdobeProcessItem> liveProcs = RescueAndTweaksService.GetLiveRunningAdobeApps();
                    List<AutoRecoverFileItem> autoRecs = RescueAndTweaksService.FindCrashAutoRecoverFiles();
                    bool wacomOn = RescueAndTweaksService.IsWacomWindowsInkFixApplied();
                    bool agsRunning;
                    string agsText = RescueAndTweaksService.GetAdobeBackgroundServicesStatusText(out agsRunning);

                    SystemStatusSummary sys = CleanerEngine.GetSystemStatus();
                    int smartScore;
                    List<SmartConfigFinding> smartFindings = SmartConfigAndProfileService.InspectAllAdobeConfigs(out smartScore);
                    List<HealthCheckItem> healths = HardwareAndHealthService.RunAdobeHealthDiagnostics(sys);
                    List<TargetDriveOption> targetDrives = JunctionAndLightroomService.GetAvailableTargetDrives();
                    sw.Stop();

                    Window.Dispatcher.Invoke(new Action(delegate
                    {
                        _categories.Clear();
                        foreach (CacheCategoryItem c in builtCats)
                        {
                            c.PropertyChanged += OnCategoryPropertyChanged;
                            _categories.Add(c);
                        }

                        _junctionItems.Clear();
                        foreach (JunctionFolderItem j in builtJuncs) _junctionItems.Add(j);

                        _pluginItems.Clear();
                        foreach (AdobePluginItem p in builtPlugins) _pluginItems.Add(p);
                        ApplyGearSummaryToUI(gearSum);
                        UpdatePlayerDebugHeaderUI();

                        _lrCatalogs.Clear();
                        foreach (LightroomCatalogItem lr in builtLrs) _lrCatalogs.Add(lr);

                        _liveProcessItems.Clear();
                        foreach (LiveAdobeProcessItem lp in liveProcs) _liveProcessItems.Add(lp);
                        int hungCnt = liveProcs.Count(x => !x.IsResponding);
                        _txtLiveProcSummary.Text = liveProcs.Count == 0
                            ? "🛑 Giám Sát Ứng Dụng Adobe: Hiện không có phần mềm đồ họa Adobe nào đang mở."
                            : string.Format("🛑 Đang mở {0} ứng dụng Adobe{1}",
                                liveProcs.Count,
                                hungCnt > 0 ? string.Format(" — 🚨 PHÁT HIỆN {0} APP ĐANG BỊ TREO!", hungCnt) : " (Tất cả đều phản hồi mượt).");

                        _autoRecoverItems.Clear();
                        foreach (AutoRecoverFileItem r in autoRecs) _autoRecoverItems.Add(r);
                        _txtAutoRecoverSummary.Text = autoRecs.Count > 0
                            ? string.Format("🚑 Phát hiện {0} tệp cứu hộ AutoRecover / Auto-Save gần nhất:", autoRecs.Count)
                            : "🚑 Tệp Cứu Hộ Khẩn Cấp (AutoRecover): Hiện không có tệp crash nào bị kẹt.";

                        _txtWacomStatus.Text = wacomOn
                            ? "✔ ĐANG BẬT cấu hình mượt bút Wacom/Huion (UseSystemStylus 0) trên toàn bộ phiên bản Photoshop."
                            : "Trạng thái: Đang dùng Windows Ink mặc định (Bấm bật nếu dùng bảng vẽ Wacom/Huion bị vòng tròn trễ nét cọ).";
                        _txtWacomStatus.Foreground = (Brush)new BrushConverter().ConvertFromString(wacomOn ? "#34D399" : "#94A3B8");

                        _txtAgsServiceStatus.Text = agsText;
                        _txtAgsServiceStatus.Foreground = (Brush)new BrushConverter().ConvertFromString(agsRunning ? "#FBBF24" : "#34D399");

                        _healthItems.Clear();
                        foreach (HealthCheckItem h in healths) _healthItems.Add(h);
                        ApplySmartConfigFindingsToUI(smartFindings, smartScore);

                        PopulateTargetDrivesCombo(targetDrives);
                        ApplySystemStatusToUI(sys);
                        UpdateLrSummaryText();
                        UpdateJunctionAndVisualBarUI();

                        long safeBytes = _categories.Where(x => x.IsSafeDefault).Sum(x => x.SizeBytes);
                        long onCRelocBytes = _junctionItems.Where(x => x.Exists && !x.IsJunction).Sum(x => x.SizeBytes);

                        SetBusy(false, string.Format("Quét hoàn tất ({0:0.00}s)! Rác an toàn: {1}  •  Chuyển ổ được: {2}  •  Plugins: {3} mục.",
                            sw.Elapsed.TotalSeconds, FormatUtils.FormatBytes(safeBytes), FormatUtils.FormatBytes(onCRelocBytes), _pluginItems.Count));
                        UpdateSelectedTotalsUI();
                    }));
                }
                catch (Exception ex)
                {
                    Window.Dispatcher.Invoke(new Action(delegate
                    {
                        SetBusy(false, "Lỗi khi quét: " + ex.Message);
                    }));
                }
            });
        }

        private void PopulateTargetDrivesCombo(List<TargetDriveOption> drives)
        {
            string prevRoot = null;
            TargetDriveOption prev = _cmbTargetDrives.SelectedItem as TargetDriveOption;
            if (prev != null) prevRoot = prev.DriveRoot;

            _cmbTargetDrives.ItemsSource = drives;
            if (drives.Count > 0)
            {
                TargetDriveOption match = prevRoot != null
                    ? drives.FirstOrDefault(d => string.Equals(d.DriveRoot, prevRoot, StringComparison.OrdinalIgnoreCase))
                    : null;
                _cmbTargetDrives.SelectedItem = match ?? drives[0];
            }
        }

        private void UpdateJunctionAndVisualBarUI()
        {
            long cacheBytes = _categories.Where(x => x.Id != "cc_libraries_offline").Sum(x => x.SizeBytes);
            long relocOnCBytes = _junctionItems.Where(x => x.Exists && !x.IsJunction).Sum(x => x.SizeBytes);
            long relocatedBytes = _junctionItems.Where(x => x.Exists && x.IsJunction).Sum(x => x.SizeBytes);
            int onCCount = _junctionItems.Count(x => x.Exists && !x.IsJunction && x.SizeBytes > 0);
            int movedCount = _junctionItems.Count(x => x.Exists && x.IsJunction);

            _txtJunctionSummary.Text = string.Format("📦 Bảng Chuyển Ổ Đa Thư Mục: {0} mục đang nằm trên ổ C: ({1})  •  {2} mục đã chuyển sang ổ phụ ({3})",
                onCCount, FormatUtils.FormatBytes(relocOnCBytes), movedCount, FormatUtils.FormatBytes(relocatedBytes));

            _txtLegendCache.Text = "● Cache & Rác tạm: " + FormatUtils.FormatBytes(cacheBytes);
            _txtLegendRelocOnC.Text = "● Đang ở ổ C (Chuyển ổ được): " + FormatUtils.FormatBytes(relocOnCBytes);
            _txtLegendRelocated.Text = "● Đã dời sang ổ phụ: " + FormatUtils.FormatBytes(relocatedBytes);

            double wCache = Math.Max(0.04, cacheBytes / (1024.0 * 1024.0));
            double wOnC = Math.Max(0.04, relocOnCBytes / (1024.0 * 1024.0));
            double wMoved = Math.Max(0.04, relocatedBytes / (1024.0 * 1024.0));

            _colBarCache.Width = new GridLength(wCache, GridUnitType.Star);
            _colBarRelocOnC.Width = new GridLength(wOnC, GridUnitType.Star);
            _colBarRelocated.Width = new GridLength(wMoved, GridUnitType.Star);
        }

        private void OnCategoryPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "IsSelected" || e.PropertyName == "SizeBytes")
                UpdateSelectedTotalsUI();
        }

        private void UpdateSelectedTotalsUI()
        {
            long selBytes = 0;
            int selFiles = 0;
            int selCats = 0;

            foreach (CacheCategoryItem c in _categories)
            {
                if (c.IsSelected)
                {
                    selBytes += c.SizeBytes;
                    selFiles += c.FileCount;
                    if (c.SizeBytes > 0) selCats++;
                }
            }

            _kpiSelectedSize.Text = FormatUtils.FormatBytes(selBytes);
            _kpiSelectedSub.Text = string.Format("{0:N0} tệp tạm trong {1} nhóm được tích chọn", selFiles, selCats);

            if (selBytes > 0)
            {
                _btnCleanNow.Content = string.Format("🚀 DỌN SẠCH NGAY ({0})", FormatUtils.FormatBytes(selBytes));
                if (!_isBusy) _btnCleanNow.IsEnabled = true;
            }
            else
            {
                _btnCleanNow.Content = "✔ Máy đã sạch cache đã chọn";
                if (!_isBusy) _btnCleanNow.IsEnabled = false;
            }
        }

        private void RefreshSystemStatusAndHealthAsync()
        {
            Task.Run(delegate
            {
                SystemStatusSummary sys = CleanerEngine.GetSystemStatus();
                List<HealthCheckItem> healths = HardwareAndHealthService.RunAdobeHealthDiagnostics(sys);
                Window.Dispatcher.Invoke(new Action(delegate
                {
                    ApplySystemStatusToUI(sys);
                    _healthItems.Clear();
                    foreach (HealthCheckItem h in healths) _healthItems.Add(h);
                }));
            });
        }

        private void ApplySystemStatusToUI(SystemStatusSummary sys)
        {
            string sysTierLabel = (sys.SystemDriveTier == DiskTier.NVMeSSD) ? " [NVMe SSD]"
                : (sys.SystemDriveTier == DiskTier.SSD ? " [SSD]" : "");

            _kpiDriveTitle.Text = string.Format("Ổ {0}{1} trống {2:0.0} GB", sys.SystemDriveName, sysTierLabel, sys.SystemDriveFreeGB);
            _kpiDriveTitle.Foreground = sys.SystemDriveFreeGB < 40.0
                ? (Brush)new BrushConverter().ConvertFromString("#F97316")
                : (Brush)new BrushConverter().ConvertFromString("#F8FAFC");

            _kpiDriveSub.Text = sys.ScratchRecommendationText;

            _kpiRamTitle.Text = string.Format("{0} RAM", FormatUtils.FormatBytes(sys.RunningBgRamBytes));
            _kpiRamSub.Text = sys.RunningBgProcessCount > 0
                ? string.Format("{0} tiến trình ngầm Adobe có thể đóng gọn", sys.RunningBgProcessCount)
                : "✔ Không có tiến trình ngầm Adobe gây tốn RAM";

            if (sys.RunningCreativeApps.Count > 0)
            {
                _runningAppBanner.Visibility = Visibility.Visible;
                _runningAppBannerText.Text = string.Format("⚠ Đang mở: {0}. Bạn nên lưu việc và đóng ứng dụng trước khi bấm Dọn sạch hoặc Chuyển ổ để tránh khóa tệp.",
                    string.Join(", ", sys.RunningCreativeApps.ToArray()));
            }
            else
            {
                _runningAppBanner.Visibility = Visibility.Collapsed;
            }

            _tweakStartupStatus.Text = string.Format("Khởi động ngầm Creative Cloud: {0}  •  Nguồn CPU: {1}",
                sys.IsAdobeStartupEnabled ? "ĐANG BẬT (Nên tắt)" : "✔ ĐÃ TẮT (Tối ưu)",
                sys.CurrentPowerPlanName);

            _txtScheduleStatus.Text = string.Format("Trạng thái lịch Chủ Nhật hàng tuần: {0}  •  Lịch sử: {1}",
                sys.IsWeeklyScheduleEnabled ? "✔ ĐANG BẬT (12:00 CN)" : "Đang tắt",
                sys.LastAutoCleanText);

            _btnEnableSchedule.IsEnabled = !sys.IsWeeklyScheduleEnabled;
            _btnDisableSchedule.IsEnabled = sys.IsWeeklyScheduleEnabled;
        }

        private void KillBackgroundRamAction()
        {
            int killed;
            long freed;
            string msg = CleanerEngine.StopAdobeBackgroundProcesses(out killed, out freed);
            AppendLog(msg);
            RefreshSystemStatusAndHealthAsync();
            _statusText.Text = msg;
            MessageBox.Show(Window, msg, "Giải phóng RAM tiến trình ngầm Adobe", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void ExecuteOneClickExpressAsync()
        {
            if (_isBusy) return;

            string confirm =
                "Chạy quy trình [⚡ Bảo Trì Toàn Diện 1 Chạm] (100% quyền [User], an toàn tuyệt đối)?\n\n" +
                "1. Dọn sạch 7 nhóm Cache & Scratch Disk chuẩn an toàn (bỏ qua các mục tùy chọn nhạy cảm).\n" +
                "2. Đóng gọn các tiến trình ngầm Adobe gây tốn RAM.\n" +
                "3. Tự động Safe Patch + lưu Snapshot các cấu hình Adobe đang lệch chuẩn.\n" +
                "4. Mở khóa chữ ký CEP Panel (PlayerDebugMode CSXS 7–27).\n\n" +
                "Bắt đầu ngay?";
            if (MessageBox.Show(Window, confirm, "Bảo Trì Toàn Diện 1 Chạm", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            SetBusy(true, "⚡ Đang chạy Bảo Trì Toàn Diện 1 Chạm...");
            Task.Run(delegate
            {
                Stopwatch sw = Stopwatch.StartNew();
                try
                {
                    // 1. Clean 7 safe default cache categories
                    List<CacheCategoryItem> safeCats = CleanerEngine.BuildDefaultCategories();
                    foreach (CacheCategoryItem c in safeCats) c.IsSelected = c.IsSafeDefault;
                    CleanerEngine.ScanCategories(safeCats);
                    CleanResultSummary cleanRes = CleanerEngine.CleanSelectedCategories(safeCats, null, false);

                    // 2. Free Adobe background bloatware RAM
                    int killedBg;
                    long freedRam;
                    CleanerEngine.StopAdobeBackgroundProcesses(out killedBg, out freedRam);

                    // 3. Apply safe config optimizations (with automatic Snapshots; skip if target app is open)
                    int scoreBefore;
                    List<SmartConfigFinding> findings = SmartConfigAndProfileService.InspectAllAdobeConfigs(out scoreBefore);
                    int fixedConfigs = 0;
                    int skippedOpenConfigs = 0;
                    foreach (SmartConfigFinding f in findings.Where(x => x.CanAutoFix))
                    {
                        try
                        {
                            SmartConfigAndProfileService.ApplySmartConfigFix(f);
                            fixedConfigs++;
                        }
                        catch
                        {
                            skippedOpenConfigs++;
                        }
                    }

                    // 4. Ensure PlayerDebugMode is unlocked
                    GearAndPluginService.EnablePlayerDebugModeAllVersions();
                    sw.Stop();

                    int scoreAfter;
                    SmartConfigAndProfileService.InspectAllAdobeConfigs(out scoreAfter);

                    string summary = string.Format(
                        "⚡ ĐÃ HOÀN TẤT BẢO TRÌ TOÀN DIỆN 1 CHẠM ({0:0.00}s)!\n\n" +
                        "• 🧹 Cache & Scratch Disk: Đã thu hồi {1} ({2:N0} tệp xóa{3})\n" +
                        "• 🧠 Tiến trình ngầm Adobe: Đã đóng {4} tiến trình (~{5} RAM)\n" +
                        "• 🔬 Smart Config + Snapshot: Điểm cấu hình {6}/100 ➜ {7}/100 (Đã tối ưu {8} mục{9})\n" +
                        "• 🔓 Chữ ký Plugin CEP: Đã mở khóa PlayerDebugMode (CSXS 7–27)",
                        sw.Elapsed.TotalSeconds,
                        FormatUtils.FormatBytes(cleanRes.BytesFreed),
                        cleanRes.FilesDeleted,
                        cleanRes.FilesSkippedLocked > 0 ? string.Format(", giữ an toàn {0} tệp đang mở", cleanRes.FilesSkippedLocked) : "",
                        killedBg,
                        FormatUtils.FormatBytes(freedRam),
                        scoreBefore,
                        scoreAfter,
                        fixedConfigs,
                        skippedOpenConfigs > 0 ? string.Format(", bỏ qua {0} mục do đang mở app", skippedOpenConfigs) : "");

                    OperationLogger.Log("EXPRESS_1CLICK", "OK", string.Format("Freed={0}, RAM={1}, FixedCfg={2}, Score={3}->{4}",
                        FormatUtils.FormatBytes(cleanRes.BytesFreed), FormatUtils.FormatBytes(freedRam), fixedConfigs, scoreBefore, scoreAfter));

                    Window.Dispatcher.Invoke(new Action(delegate
                    {
                        AppendLog(string.Format("⚡ Bảo trì 1 chạm hoàn tất ({0:0.00}s): Cache {1}, RAM {2}, Điểm cấu hình {3}/100.",
                            sw.Elapsed.TotalSeconds, FormatUtils.FormatBytes(cleanRes.BytesFreed), FormatUtils.FormatBytes(freedRam), scoreAfter));
                        SetBusy(false, "⚡ Đã hoàn tất Bảo Trì 1 Chạm!");
                        StartFullScanAsync();
                        MessageBox.Show(Window, summary, "Bảo Trì 1 Chạm Hoàn Tất", MessageBoxButton.OK, MessageBoxImage.Information);
                    }));
                }
                catch (Exception ex)
                {
                    Window.Dispatcher.Invoke(new Action(delegate
                    {
                        SetBusy(false, "Lỗi Bảo trì 1 chạm: " + ex.Message);
                        UpdateSelectedTotalsUI();
                        MessageBox.Show(Window, "Có lỗi xảy ra: " + ex.Message, "Bảo Trì 1 Chạm", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }));
                }
            });
        }

        private void ExecuteStudioTurboMode(bool stopServicesAdmin)
        {
            if (_isBusy) return;
            SetBusy(true, "Đang kích hoạt chế độ Studio Turbo Mode...");
            Task.Run(delegate
            {
                string report = HardwareAndHealthService.RunStudioTurboMode(stopServicesAdmin);
                SystemStatusSummary sys = CleanerEngine.GetSystemStatus();
                List<HealthCheckItem> healths = HardwareAndHealthService.RunAdobeHealthDiagnostics(sys);

                Window.Dispatcher.Invoke(new Action(delegate
                {
                    ApplySystemStatusToUI(sys);
                    _healthItems.Clear();
                    foreach (HealthCheckItem h in healths) _healthItems.Add(h);
                    AppendLog("🚀 Đã kích hoạt Studio Turbo Mode.");
                    SetBusy(false, "🚀 Đã bật Studio Turbo Mode — Máy đã sẵn sàng cho tác vụ nặng!");
                    UpdateSelectedTotalsUI();
                    MessageBox.Show(Window, report, "Studio Turbo Mode", MessageBoxButton.OK, MessageBoxImage.Information);
                }));
            });
        }

        private void StartCleaningAsync()
        {
            if (_isBusy) return;

            long selectedBytes = _categories.Where(x => x.IsSelected).Sum(x => x.SizeBytes);
            if (selectedBytes <= 0)
            {
                MessageBox.Show(Window, "Các hạng mục bạn chọn hiện đã sạch (0 MB)!", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            bool hasOptionalSelected = _categories.Any(x => x.IsSelected && !x.IsSafeDefault && x.SizeBytes > 0);
            string confirmMsg = string.Format("Bạn sắp dọn sạch khoảng {0} bộ nhớ đệm và file rác tạm Adobe.\n\n• Cam kết giữ nguyên 100% Preset, Action, Brush, AI Models và Bản quyền.{1}\n\nTiếp tục dọn ngay?",
                FormatUtils.FormatBytes(selectedBytes),
                hasOptionalSelected ? "\n• Lưu ý: Bạn có tích thêm mục [Tùy chọn]." : "");

            if (MessageBox.Show(Window, confirmMsg, "Xác nhận dọn mượt Adobe", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            SetBusy(true, "Đang tiến hành dọn siêu tốc đa luồng...");
            _progressBar.IsIndeterminate = false;
            _progressBar.Value = 5;

            List<CacheCategoryItem> cleanedTargets = _categories.Where(x => x.IsSelected && x.SizeBytes > 0).ToList();

            Task.Run(delegate
            {
                Stopwatch sw = Stopwatch.StartNew();
                try
                {
                    CleanResultSummary result = CleanerEngine.CleanSelectedCategories(cleanedTargets, delegate(int pct, string progressMsg)
                    {
                        Window.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _progressBar.Value = Math.Max(10, Math.Min(95, pct));
                            _statusText.Text = progressMsg;
                        }));
                    });

                    Dictionary<string, ScanMetric> refreshedMetrics = CleanerEngine.ComputeCategoryMetrics(cleanedTargets);
                    SystemStatusSummary sys = CleanerEngine.GetSystemStatus();
                    List<HealthCheckItem> healths = HardwareAndHealthService.RunAdobeHealthDiagnostics(sys);
                    sw.Stop();

                    Window.Dispatcher.Invoke(new Action(delegate
                    {
                        foreach (CacheCategoryItem cat in cleanedTargets)
                        {
                            ScanMetric m;
                            if (refreshedMetrics.TryGetValue(cat.Id, out m))
                            {
                                cat.SizeBytes = m.Bytes;
                                cat.FileCount = m.Files;
                            }
                        }

                        foreach (string line in result.Logs) AppendLog(line);
                        ApplySystemStatusToUI(sys);
                        _healthItems.Clear();
                        foreach (HealthCheckItem h in healths) _healthItems.Add(h);
                        UpdateJunctionAndVisualBarUI();

                        string statusPrefix = result.CategoriesFailed > 0
                            ? "⚠ Hoàn tất một phần (có mục lỗi)"
                            : (result.FilesSkippedLocked > 0 ? "✔ Hoàn tất (có tệp đang mở được giữ lại an toàn)" : "✔ [OK] Hoàn tất sạch 100%");

                        string doneMsg = string.Format("{0} trong {1:0.00}s! Thu hồi {2} ({3:N0} tệp đã xóa  •  OK: {4} nhóm  •  Skipped/Đang khóa: {5} tệp  •  Failed: {6} tệp).",
                            statusPrefix,
                            sw.Elapsed.TotalSeconds,
                            FormatUtils.FormatBytes(result.BytesFreed),
                            result.FilesDeleted,
                            result.CategoriesOk,
                            result.FilesSkippedLocked,
                            result.FilesFailed);

                        SetBusy(false, doneMsg);
                        UpdateSelectedTotalsUI();
                        MessageBox.Show(Window, doneMsg + "\n\n📜 Nhật ký chi tiết: " + OperationLogger.GetLogFilePath(), "Báo cáo dọn dẹp đa luồng", MessageBoxButton.OK, MessageBoxImage.Information);
                    }));
                }
                catch (Exception ex)
                {
                    Window.Dispatcher.Invoke(new Action(delegate
                    {
                        SetBusy(false, "Lỗi khi dọn: " + ex.Message);
                        UpdateSelectedTotalsUI();
                        MessageBox.Show(Window, "Có lỗi xảy ra: " + ex.Message, "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
                    }));
                }
            });
        }

        private void StartMoveJunctionFolderAsync(JunctionFolderItem item)
        {
            if (_isBusy) return;

            TargetDriveOption selectedDrive = _cmbTargetDrives.SelectedItem as TargetDriveOption;
            if (selectedDrive == null)
            {
                MessageBox.Show(Window, "Không tìm thấy ổ đĩa phụ nào khác ngoài ổ C:.", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            SystemStatusSummary sys = CleanerEngine.GetSystemStatus();
            if (sys.RunningCreativeApps.Count > 0)
            {
                MessageBox.Show(Window,
                    "Vui lòng đóng các phần mềm Adobe đang mở (" + string.Join(", ", sys.RunningCreativeApps.ToArray()) + ") trước khi chuyển ổ để tránh khóa tệp!",
                    "Cần đóng ứng dụng Adobe trước", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string ssdAdvice = (item.PreferSsd && selectedDrive.Tier == DiskTier.HDD)
                ? "\n\n⚠ GỢI Ý PHẦN CỨNG: Bạn đang chọn ổ [" + selectedDrive.DriveLetter + " - HDD Cơ] cho mục AI/Plugin. Nếu ổ SSD phụ (như ổ D:) còn đủ chỗ, chuyển sang SSD sẽ giúp AI chạy mượt hơn!"
                : "";

            string destPreview = Path.Combine(selectedDrive.DriveRoot, "Adobe_Relocated", item.DefaultDestFolderName);
            string confirm = string.Format(
                "Bạn sắp di chuyển nguyên vẹn [{0}] ({1}) từ ổ C: sang:\n\n👉 {2}\n({3})\n\n• Sao chép 1:1, đối chiếu khớp 100% số tệp & dung lượng rồi mới gắn liên kết Windows Junction (mklink /J) và giải phóng ổ C:.{4}\n\n💡 Hãy đóng cửa sổ File Explorer nếu bạn đang mở bên trong thư mục này.\nBắt đầu chuyển ngay?",
                item.Title, item.SizeFormatted, destPreview, selectedDrive.DisplayLabel, ssdAdvice);

            if (MessageBox.Show(Window, confirm, "Xác nhận chuyển ổ & gắn Junction", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            bool cleanStubs = _chkCleanOldStubs.IsChecked == true;
            string driveRoot = selectedDrive.DriveRoot;

            SetBusy(true, "Đang di chuyển " + item.Title + "...");
            _progressBar.IsIndeterminate = false;
            _progressBar.Value = 2;

            Task.Run(delegate
            {
                Stopwatch sw = Stopwatch.StartNew();
                try
                {
                    string msg = JunctionAndLightroomService.RelocateFolderWithJunction(item, driveRoot, cleanStubs, delegate(int pct, string pText)
                    {
                        Window.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _progressBar.Value = Math.Max(2, Math.Min(99, pct));
                            _statusText.Text = pText;
                        }));
                    });

                    List<JunctionFolderItem> refreshedJuncs = JunctionAndLightroomService.BuildManageableJunctionFolders();
                    JunctionAndLightroomService.RefreshJunctionFolderStates(refreshedJuncs, true);
                    List<CacheCategoryItem> rebuiltCats = CleanerEngine.BuildDefaultCategories();
                    CleanerEngine.ScanCategories(rebuiltCats);
                    SystemStatusSummary newSys = CleanerEngine.GetSystemStatus();
                    List<TargetDriveOption> newDrives = JunctionAndLightroomService.GetAvailableTargetDrives();
                    sw.Stop();

                    Window.Dispatcher.Invoke(new Action(delegate
                    {
                        _junctionItems.Clear();
                        foreach (JunctionFolderItem j in refreshedJuncs) _junctionItems.Add(j);

                        _categories.Clear();
                        foreach (CacheCategoryItem c in rebuiltCats)
                        {
                            c.PropertyChanged += OnCategoryPropertyChanged;
                            _categories.Add(c);
                        }

                        PopulateTargetDrivesCombo(newDrives);
                        ApplySystemStatusToUI(newSys);
                        UpdateJunctionAndVisualBarUI();
                        AppendLog(string.Format("✔ Chuyển ổ hoàn tất trong {0:0.0}s: {1} -> {2}", sw.Elapsed.TotalSeconds, item.Title, destPreview));

                        SetBusy(false, string.Format("Chuyển ổ thành công trong {0:0.0}s! Ổ {1} hiện trống {2:0.0} GB.",
                            sw.Elapsed.TotalSeconds, newSys.SystemDriveName, newSys.SystemDriveFreeGB));
                        UpdateSelectedTotalsUI();
                        MessageBox.Show(Window, msg, "Chuyển ổ Junction thành công!", MessageBoxButton.OK, MessageBoxImage.Information);
                    }));
                }
                catch (Exception ex)
                {
                    Window.Dispatcher.Invoke(new Action(delegate
                    {
                        AppendLog("❌ Lỗi chuyển ổ: " + ex.Message);
                        SetBusy(false, "Chuyển ổ tạm dừng: " + ex.Message);
                        UpdateSelectedTotalsUI();
                        MessageBox.Show(Window, ex.Message, "Không thể chuyển thư mục", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }));
                }
            });
        }

        private void StartRestoreJunctionFolderAsync(JunctionFolderItem item)
        {
            if (_isBusy) return;

            SystemStatusSummary sys = CleanerEngine.GetSystemStatus();
            if (sys.RunningCreativeApps.Count > 0)
            {
                MessageBox.Show(Window,
                    "Vui lòng đóng các phần mềm Adobe đang mở (" + string.Join(", ", sys.RunningCreativeApps.ToArray()) + ") trước khi hoàn tác về ổ C:!",
                    "Cần đóng ứng dụng Adobe trước", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (MessageBox.Show(Window,
                string.Format("Bạn có muốn gỡ liên kết Junction và chuyển toàn bộ [{0}] ({1}) quay về lại ổ C: không?", item.Title, item.SizeFormatted),
                "Xác nhận hoàn tác về ổ C:", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            SetBusy(true, "Đang hoàn tác " + item.Title + " về ổ C:...");
            _progressBar.IsIndeterminate = false;
            _progressBar.Value = 2;

            Task.Run(delegate
            {
                Stopwatch sw = Stopwatch.StartNew();
                try
                {
                    string msg = JunctionAndLightroomService.RestoreFolderFromJunction(item, delegate(int pct, string pText)
                    {
                        Window.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _progressBar.Value = Math.Max(2, Math.Min(99, pct));
                            _statusText.Text = pText;
                        }));
                    });

                    List<JunctionFolderItem> refreshedJuncs = JunctionAndLightroomService.BuildManageableJunctionFolders();
                    JunctionAndLightroomService.RefreshJunctionFolderStates(refreshedJuncs, true);
                    List<CacheCategoryItem> rebuiltCats = CleanerEngine.BuildDefaultCategories();
                    CleanerEngine.ScanCategories(rebuiltCats);
                    SystemStatusSummary newSys = CleanerEngine.GetSystemStatus();
                    List<TargetDriveOption> newDrives = JunctionAndLightroomService.GetAvailableTargetDrives();
                    sw.Stop();

                    Window.Dispatcher.Invoke(new Action(delegate
                    {
                        _junctionItems.Clear();
                        foreach (JunctionFolderItem j in refreshedJuncs) _junctionItems.Add(j);

                        _categories.Clear();
                        foreach (CacheCategoryItem c in rebuiltCats)
                        {
                            c.PropertyChanged += OnCategoryPropertyChanged;
                            _categories.Add(c);
                        }

                        PopulateTargetDrivesCombo(newDrives);
                        ApplySystemStatusToUI(newSys);
                        UpdateJunctionAndVisualBarUI();
                        AppendLog("↩ " + msg);

                        SetBusy(false, string.Format("Đã hoàn tác về ổ C: trong {0:0.0}s!", sw.Elapsed.TotalSeconds));
                        UpdateSelectedTotalsUI();
                        MessageBox.Show(Window, msg, "Hoàn tác thành công", MessageBoxButton.OK, MessageBoxImage.Information);
                    }));
                }
                catch (Exception ex)
                {
                    Window.Dispatcher.Invoke(new Action(delegate
                    {
                        AppendLog("❌ Lỗi hoàn tác: " + ex.Message);
                        SetBusy(false, "Lỗi hoàn tác: " + ex.Message);
                        UpdateSelectedTotalsUI();
                        MessageBox.Show(Window, ex.Message, "Không thể hoàn tác", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }));
                }
            });
        }

        private void HandleSafeResetPreferences()
        {
            AdobePrefAppItem selected = _cmbPrefApps.SelectedItem as AdobePrefAppItem;
            if (selected == null) return;

            SystemStatusSummary sys = CleanerEngine.GetSystemStatus();
            if (sys.RunningCreativeApps.Count > 0)
            {
                MessageBox.Show(Window,
                    "Vui lòng đóng các phần mềm Adobe đang mở (" + string.Join(", ", sys.RunningCreativeApps.ToArray()) + ") trước khi Reset Preferences!",
                    "Cần đóng ứng dụng Adobe trước", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string q = string.Format("Bạn có muốn sao lưu ZIP toàn bộ cấu hình hiện tại và làm mới Preferences lõi của:\n\n👉 {0}\n\n(Action, Brush, Preset, Workspace và Phím tắt vẫn được giữ nguyên 100%)",
                selected.DisplayName);
            if (MessageBox.Show(Window, q, "Sao lưu & Reset Preferences mượt mà", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            try
            {
                string zipPath;
                string msg = CleanerEngine.BackupAndResetAppPreferences(selected, out zipPath);
                AppendLog(msg + (zipPath != null ? " -> Backup: " + zipPath : ""));
                LoadPrefAppsDropdown();
                MessageBox.Show(Window, msg + "\n\nBản sao lưu ZIP: " + zipPath, "Reset Preferences thành công", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(Window, "Lỗi khi sao lưu/reset: " + ex.Message, "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void AppendLog(string message)
        {
            if (_logBox == null) return;
            string line = string.Format("[{0:HH:mm:ss}] {1}", DateTime.Now, message);
            if (string.IsNullOrEmpty(_logBox.Text))
                _logBox.Text = line;
            else
                _logBox.AppendText(Environment.NewLine + line);
            _logBox.ScrollToEnd();
        }
    }
}
