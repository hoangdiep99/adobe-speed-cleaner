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

[assembly: AssemblyTitle("Adobe Speed Cleaner Pro v2.0")]
[assembly: AssemblyDescription("Bộ công cụ Dọn Cache, Chuyển ổ Junction, Tối ưu Lightroom & Chẩn đoán Adobe cho Windows")]
[assembly: AssemblyCompany("Adobe Speed Cleaner")]
[assembly: AssemblyProduct("Adobe Speed Cleaner Pro")]
[assembly: AssemblyCopyright("Copyright (c) 2026")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]
[assembly: ComVisible(false)]

namespace AdobeSpeedCleaner
{
    public static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        public static int Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                if (string.Equals(args[0], "--scan-only", StringComparison.OrdinalIgnoreCase))
                    return RunCliScanOnly();
                if (string.Equals(args[0], "--auto-clean", StringComparison.OrdinalIgnoreCase))
                    return RunCliAutoClean(false);
                if (string.Equals(args[0], "--auto-clean-if-idle", StringComparison.OrdinalIgnoreCase))
                    return RunCliAutoClean(true);
                if (string.Equals(args[0], "--verify-ui", StringComparison.OrdinalIgnoreCase))
                {
                    Application testApp = new Application();
                    MainWindowController testCtrl = new MainWindowController();
                    Console.WriteLine("UI_V2_VERIFY_OK: " + testCtrl.Window.Title);
                    return 0;
                }
                if (string.Equals(args[0], "--ping-telemetry", StringComparison.OrdinalIgnoreCase))
                {
                    bool ok = TelemetryService.SendAppOpenSync();
                    Console.WriteLine("TELEMETRY_PING: " + (ok ? "OK" : "FAIL") + " | DeviceHash=" + TelemetryService.GetAnonymousDeviceId());
                    return ok ? 0 : 1;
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
            List<HealthCheckItem> healths = HardwareAndHealthService.RunAdobeHealthDiagnostics(sys);

            Console.WriteLine("=== ADOBE SPEED CLEANER PRO v2.0 - BAO CAO TONG THE ===");
            foreach (CacheCategoryItem c in cats)
            {
                Console.WriteLine(string.Format("[{0}] {1,-10} ({2,5} tep) | {3}",
                    c.IsSafeDefault ? "SAFE" : "OPT ", c.SizeFormatted, c.FileCount, c.Title));
            }
            Console.WriteLine("--- BANG QUAN LY CHUYEN O JUNCTION ---");
            foreach (JunctionFolderItem j in juncs)
            {
                Console.WriteLine(string.Format("[{0}] {1,-10} | {2}",
                    j.IsJunction ? "JUNCTION" : (j.Exists ? "ON C:   " : "NONE    "), j.SizeFormatted, j.Title));
            }
            Console.WriteLine("--- LIGHTROOM CLASSIC CATALOGS ---");
            foreach (LightroomCatalogItem lr in lrs)
            {
                Console.WriteLine(string.Format("[LR] {0} | Previews: {1} | Lock: {2} | Backups: {3}",
                    lr.CatalogName, lr.PreviewsSizeText, lr.HasLockFile, lr.BackupCount));
            }
            Console.WriteLine("--- HEALTH DIAGNOSTICS ---");
            foreach (HealthCheckItem h in healths)
            {
                Console.WriteLine(string.Format("[{0}] {1} -> {2}", h.StatusBadge, h.Title, h.Detail));
            }
            return 0;
        }

        private static int RunCliAutoClean(bool skipIfAdobeOpen)
        {
            try
            {
                SystemStatusSummary sys = CleanerEngine.GetSystemStatus();
                string logPath = HardwareAndHealthService.GetAutoCleanLogPath();

                if (skipIfAdobeOpen && sys.RunningCreativeApps.Count > 0)
                {
                    File.AppendAllText(logPath, string.Format("[{0:dd/MM/yyyy HH:mm}] Tạm hoãn tự dọn do đang mở: {1}{2}",
                        DateTime.Now, string.Join(", ", sys.RunningCreativeApps.ToArray()), Environment.NewLine), Encoding.UTF8);
                    return 0;
                }

                List<CacheCategoryItem> cats = CleanerEngine.BuildDefaultCategories();
                CleanerEngine.ScanCategories(cats);
                CleanResultSummary res = CleanerEngine.CleanSelectedCategories(cats, null);
                int killed;
                long ramFreed;
                CleanerEngine.StopAdobeBackgroundProcesses(out killed, out ramFreed);

                string entry = string.Format("[{0:dd/MM/yyyy HH:mm}] Đã tự động dọn {1} ({2} tệp) & giải phóng {3} RAM.",
                    DateTime.Now, FormatUtils.FormatBytes(res.BytesFreed), res.FilesDeleted, FormatUtils.FormatBytes(ramFreed));
                File.AppendAllText(logPath, entry + Environment.NewLine, Encoding.UTF8);

                if (!skipIfAdobeOpen)
                    Console.WriteLine(entry);
            }
            catch { }
            return 0;
        }
    }

    public class MainWindowController
    {
        public Window Window { get; private set; }

        private ObservableCollection<CacheCategoryItem> _categories;
        private ObservableCollection<JunctionFolderItem> _junctionItems;
        private ObservableCollection<LightroomCatalogItem> _lrCatalogs;
        private ObservableCollection<HealthCheckItem> _healthItems;
        private List<string> _extraLrSearchFolders;
        private List<AdobePrefAppItem> _prefApps;
        private bool _isBusy;

        // Header & KPI Controls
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
        private ItemsControl _lrCatalogListControl;
        private ItemsControl _healthListControl;

        // Tab 2 Controls (Multi-Folder Junction)
        private ComboBox _cmbTargetDrives;
        private CheckBox _chkCleanOldStubs;
        private TextBlock _txtJunctionSummary;

        // Tab 3 Controls (Lightroom)
        private Button _btnLrScanFolder;
        private Button _btnLrRefresh;
        private TextBlock _txtLrSummary;

        // Tab 4 Controls (Health, Turbo, Schedule, Prefs Reset, Log)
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
            _lrCatalogs = new ObservableCollection<LightroomCatalogItem>();
            _healthItems = new ObservableCollection<HealthCheckItem>();
            _extraLrSearchFolders = new List<string>();

            BuildWindowFromXaml();
            BindControls();
            Window.Loaded += OnWindowLoaded;
        }

        private void BuildWindowFromXaml()
        {
            string xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
        xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='Adobe Speed Cleaner Pro v2.0 — Dọn Cache, Chuyển Ổ Junction, Lightroom &amp; Chẩn Đoán Máy'
        Width='1060' Height='770' MinWidth='940' MinHeight='660'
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
            <Setter Property='FontSize' Value='13'/>
            <Setter Property='Padding' Value='15,8'/>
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
            <Setter Property='FontSize' Value='12.2'/>
            <Setter Property='FontWeight' Value='SemiBold'/>
            <Setter Property='Padding' Value='12,6'/>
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

    <Grid Margin='18,13,18,13'>
        <Grid.RowDefinitions>
            <RowDefinition Height='Auto'/>
            <RowDefinition Height='Auto'/>
            <RowDefinition Height='Auto'/>
            <RowDefinition Height='*'/>
            <RowDefinition Height='Auto'/>
        </Grid.RowDefinitions>

        <!-- HEADER -->
        <Grid Grid.Row='0' Margin='0,0,0,11'>
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width='*'/>
                <ColumnDefinition Width='Auto'/>
            </Grid.ColumnDefinitions>
            <StackPanel Orientation='Horizontal' VerticalAlignment='Center'>
                <Border Width='42' Height='42' CornerRadius='11' Background='#2563EB' Margin='0,0,12,0'>
                    <TextBlock Text='⚡' FontSize='22' HorizontalAlignment='Center' VerticalAlignment='Center'/>
                </Border>
                <StackPanel VerticalAlignment='Center'>
                    <StackPanel Orientation='Horizontal' VerticalAlignment='Center'>
                        <TextBlock Text='Adobe Speed Cleaner' FontSize='20' FontWeight='Bold' Foreground='#F8FAFC' Margin='0,0,8,0'/>
                        <Border Background='#1E3A8A' BorderBrush='#3B82F6' BorderThickness='1' CornerRadius='5' Padding='7,1' VerticalAlignment='Center'>
                            <TextBlock Text='PRO STUDIO v2.0' FontSize='10.5' FontWeight='Bold' Foreground='#93C5FD'/>
                        </Border>
                    </StackPanel>
                    <TextBlock Text='Dọn Cache siêu tốc • Chuyển ổ đa thư mục (Junction) • Tối ưu Lightroom Catalog • Chẩn đoán phần cứng SSD/GPU'
                               FontSize='11.8' Foreground='#94A3B8' Margin='0,2,0,0'/>
                </StackPanel>
            </StackPanel>
            <StackPanel Grid.Column='1' Orientation='Horizontal' VerticalAlignment='Center'>
                <Button x:Name='BtnTurboHeader' Style='{StaticResource TurboButton}' Margin='0,0,8,0'
                        Content='🚀 Studio Turbo Mode'/>
                <Button x:Name='BtnQuickKillRam' Style='{StaticResource SecondaryButton}'
                        Content='⚡ Giải phóng RAM ngầm'/>
            </StackPanel>
        </Grid>

        <!-- 3 KPI CARDS -->
        <Grid Grid.Row='1' Margin='0,0,0,10'>
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width='*'/>
                <ColumnDefinition Width='12'/>
                <ColumnDefinition Width='*'/>
                <ColumnDefinition Width='12'/>
                <ColumnDefinition Width='*'/>
            </Grid.ColumnDefinitions>

            <Border Grid.Column='0' Style='{StaticResource CardStyle}'>
                <StackPanel>
                    <TextBlock Text='DUNG LƯỢNG RÁC ĐÃ CHỌN' FontSize='10.8' FontWeight='Bold' Foreground='#94A3B8'/>
                    <TextBlock x:Name='KpiSelectedSize' Text='Đang quét...' FontSize='22' FontWeight='Bold' Foreground='#38BDF8' Margin='0,3,0,2'/>
                    <TextBlock x:Name='KpiSelectedSub' Text='Đang tính toán tệp cache...' FontSize='11.3' Foreground='#94A3B8'/>
                </StackPanel>
            </Border>

            <Border Grid.Column='2' Style='{StaticResource CardStyle}'>
                <StackPanel>
                    <TextBlock Text='Ổ HỆ THỐNG &amp; GỢI Ý SCRATCH DISK SSD' FontSize='10.8' FontWeight='Bold' Foreground='#94A3B8'/>
                    <TextBlock x:Name='KpiDriveTitle' Text='Ổ C: ...' FontSize='19.5' FontWeight='Bold' Foreground='#F8FAFC' Margin='0,4,0,3'/>
                    <TextBlock x:Name='KpiDriveSub' Text='Đang phân tích NVMe SSD vs HDD...' FontSize='11.3' Foreground='#34D399' TextTrimming='CharacterEllipsis'/>
                </StackPanel>
            </Border>

            <Border Grid.Column='4' Style='{StaticResource CardStyle}'>
                <StackPanel>
                    <TextBlock Text='TIẾN TRÌNH NGẦM ADOBE' FontSize='10.8' FontWeight='Bold' Foreground='#94A3B8'/>
                    <TextBlock x:Name='KpiRamTitle' Text='0 MB RAM' FontSize='19.5' FontWeight='Bold' Foreground='#FBBF24' Margin='0,4,0,3'/>
                    <TextBlock x:Name='KpiRamSub' Text='Đang kiểm tra tiến trình chạy ngầm...' FontSize='11.3' Foreground='#94A3B8'/>
                </StackPanel>
            </Border>
        </Grid>

        <!-- RUNNING CREATIVE APPS WARNING BANNER -->
        <Border x:Name='RunningAppBanner' Grid.Row='2' Visibility='Collapsed'
                Background='#3B2313' BorderBrush='#9A3412' BorderThickness='1' CornerRadius='8' Padding='12,7' Margin='0,0,0,9'>
            <TextBlock x:Name='RunningAppBannerText' Foreground='#FDBA74' FontSize='12.2' TextWrapping='Wrap'
                       Text='⚠ Phát hiện ứng dụng Adobe đang mở.'/>
        </Border>

        <!-- 4 MAIN TABS -->
        <TabControl x:Name='MainTabControl' Grid.Row='3' Background='#111827' BorderBrush='#26354D' BorderThickness='1' Padding='2'>
            <TabControl.Resources>
                <Style TargetType='TabItem'>
                    <Setter Property='Foreground' Value='#94A3B8'/>
                    <Setter Property='FontSize' Value='12.8'/>
                    <Setter Property='FontWeight' Value='SemiBold'/>
                    <Setter Property='Padding' Value='14,8'/>
                    <Setter Property='Cursor' Value='Hand'/>
                    <Setter Property='Template'>
                        <Setter.Value>
                            <ControlTemplate TargetType='TabItem'>
                                <Border x:Name='Bd' Background='#0F172A' BorderBrush='#26354D' BorderThickness='1,1,1,0' CornerRadius='8,8,0,0' Padding='{TemplateBinding Padding}' Margin='0,0,5,0'>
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

            <!-- ==================== TAB 1: CACHE CLEANER + VISUAL BAR ==================== -->
            <TabItem Header='🧹 1. Dọn Cache &amp; Rác Tạm'>
                <Grid Margin='10,8,10,6'>
                    <Grid.RowDefinitions>
                        <RowDefinition Height='Auto'/>
                        <RowDefinition Height='*'/>
                    </Grid.RowDefinitions>

                    <!-- Visual Storage Breakdown Bar -->
                    <Border Grid.Row='0' Background='#151F32' BorderBrush='#26354D' BorderThickness='1' CornerRadius='8' Padding='12,8' Margin='0,0,0,8'>
                        <StackPanel>
                            <Grid Margin='0,0,0,6'>
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width='Auto'/>
                                    <ColumnDefinition Width='*'/>
                                </Grid.ColumnDefinitions>
                                <TextBlock Text='📊 BIỂU ĐỒ DUNG LƯỢNG DỮ LIỆU ADOBE' FontSize='10.8' FontWeight='Bold' Foreground='#94A3B8' VerticalAlignment='Center'/>
                                <WrapPanel Grid.Column='1' HorizontalAlignment='Right' Orientation='Horizontal'>
                                    <TextBlock x:Name='TxtLegendCache' Text='● Cache &amp; Rác tạm: 0 MB' Foreground='#38BDF8' FontSize='11.2' FontWeight='SemiBold' Margin='12,0,0,0'/>
                                    <TextBlock x:Name='TxtLegendRelocOnC' Text='● Nặng ổ C (Chuyển ổ được): 0 MB' Foreground='#C084FC' FontSize='11.2' FontWeight='SemiBold' Margin='14,0,0,0'/>
                                    <TextBlock x:Name='TxtLegendRelocated' Text='● Đã chuyển sang ổ phụ: 0 MB' Foreground='#34D399' FontSize='11.2' FontWeight='SemiBold' Margin='14,0,0,0'/>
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

                    <!-- Category List -->
                    <ScrollViewer Grid.Row='1' VerticalScrollBarVisibility='Auto'>
                        <ItemsControl x:Name='CategoryListControl'>
                            <ItemsControl.ItemTemplate>
                                <DataTemplate>
                                    <Border Background='#172135' BorderBrush='#26354D' BorderThickness='1' CornerRadius='8' Padding='12,9' Margin='0,0,0,7'>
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
                                                    <TextBlock Text='{Binding Title}' FontSize='13.2' FontWeight='SemiBold' Foreground='#F1F5F9' Margin='0,0,8,0' VerticalAlignment='Center'/>
                                                    <Border Background='{Binding BadgeBackground}' CornerRadius='4' Padding='6,2' VerticalAlignment='Center'>
                                                        <TextBlock Text='{Binding BadgeText}' Foreground='{Binding BadgeForeground}' FontSize='9.8' FontWeight='Bold'/>
                                                    </Border>
                                                </WrapPanel>
                                                <TextBlock Text='{Binding Description}' FontSize='11.6' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,2.5,0,0'/>
                                            </StackPanel>

                                            <StackPanel Grid.Column='2' VerticalAlignment='Center' HorizontalAlignment='Right' Width='102' Margin='0,0,10,0'>
                                                <TextBlock Text='{Binding SizeFormatted}' Foreground='{Binding SizeColor}' FontSize='14.2' FontWeight='Bold' TextAlignment='Right'/>
                                                <TextBlock Text='{Binding FileCountFormatted}' Foreground='#64748B' FontSize='10.8' TextAlignment='Right'/>
                                            </StackPanel>

                                            <Button Grid.Column='3' Content='{Binding RelocateButtonText}' Tag='__GO_TAB_JUNCTION__'
                                                    Visibility='{Binding RelocateActionVisibility}'
                                                    Style='{StaticResource PrimaryButton}' Padding='10,5' FontSize='11.5' Margin='0,0,8,0'
                                                    VerticalAlignment='Center'/>

                                            <Button Grid.Column='4' Content='📂 Mở' Tag='{Binding PrimaryOpenPath}'
                                                    Style='{StaticResource SecondaryButton}' Padding='9,5' FontSize='11.5'
                                                    VerticalAlignment='Center'/>
                                        </Grid>
                                    </Border>
                                </DataTemplate>
                            </ItemsControl.ItemTemplate>
                        </ItemsControl>
                    </ScrollViewer>
                </Grid>
            </TabItem>

            <!-- ==================== TAB 2: MULTI-FOLDER JUNCTION MOVER ==================== -->
            <TabItem Header='📦 2. Chuyển Ổ Đa Thư Mục (Junction)'>
                <Grid Margin='12,10,12,8'>
                    <Grid.RowDefinitions>
                        <RowDefinition Height='Auto'/>
                        <RowDefinition Height='*'/>
                    </Grid.RowDefinitions>

                    <Border Grid.Row='0' Background='#16233B' BorderBrush='#2563EB' BorderThickness='1.3' CornerRadius='10' Padding='14,11' Margin='0,0,0,10'>
                        <StackPanel>
                            <TextBlock x:Name='TxtJunctionSummary' FontSize='13.5' FontWeight='Bold' Foreground='#F8FAFC'
                                       Text='📦 Bảng Quản Lý Di Chuyển Thư Mục Adobe Nặng Khỏi Ổ C: (Windows Junction mklink /J — Không mất 1 file nào)'/>
                            <TextBlock FontSize='11.8' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,3,0,9'
                                       Text='Chọn ổ đĩa đích bên dưới rồi bấm [📦 Chuyển sang ổ đích] ở từng mục. Tool tự động phân biệt ổ [SSD] và [HDD Cơ]: các mục AI Models / UXP Plugins nên ưu tiên chuyển sang ổ SSD phụ (như ổ D:), còn kho tư liệu Libraries có thể để ở SSD hoặc HDD dung lượng lớn!'/>

                            <Grid>
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width='Auto'/>
                                    <ColumnDefinition Width='*'/>
                                    <ColumnDefinition Width='Auto'/>
                                </Grid.ColumnDefinitions>
                                <TextBlock Grid.Column='0' Text='Ổ đĩa đích:' FontWeight='SemiBold' Foreground='#CBD5E1' VerticalAlignment='Center' Margin='0,0,10,0'/>
                                <ComboBox x:Name='CmbTargetDrives' Grid.Column='1' Height='34' VerticalContentAlignment='Center' Margin='0,0,14,0'/>
                                <CheckBox x:Name='ChkCleanOldStubs' Grid.Column='2' IsChecked='True' VerticalAlignment='Center' Foreground='#CBD5E1' FontSize='11.8'
                                          Content='Dọn thư mục AdobeID cũ bỏ trống (&lt; 2 MB)'/>
                            </Grid>
                        </StackPanel>
                    </Border>

                    <ScrollViewer Grid.Row='1' VerticalScrollBarVisibility='Auto'>
                        <ItemsControl x:Name='JunctionListControl'>
                            <ItemsControl.ItemTemplate>
                                <DataTemplate>
                                    <Border Background='#172135' BorderBrush='#26354D' BorderThickness='1' CornerRadius='9' Padding='13,11' Margin='0,0,0,8'>
                                        <Grid>
                                            <Grid.ColumnDefinitions>
                                                <ColumnDefinition Width='*'/>
                                                <ColumnDefinition Width='Auto'/>
                                                <ColumnDefinition Width='Auto'/>
                                            </Grid.ColumnDefinitions>

                                            <StackPanel Grid.Column='0' Margin='0,0,14,0'>
                                                <WrapPanel Orientation='Horizontal' VerticalAlignment='Center'>
                                                    <TextBlock Text='{Binding Title}' FontSize='13.5' FontWeight='Bold' Foreground='#F8FAFC' Margin='0,0,8,0'/>
                                                    <Border Background='{Binding StatusBadgeBg}' CornerRadius='4' Padding='6,2' VerticalAlignment='Center'>
                                                        <TextBlock Text='{Binding StatusBadgeText}' Foreground='{Binding StatusBadgeFg}' FontSize='10' FontWeight='Bold'/>
                                                    </Border>
                                                </WrapPanel>
                                                <TextBlock Text='{Binding Description}' FontSize='11.7' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,3,0,3'/>
                                                <TextBlock Text='{Binding LocationLine}' FontSize='11.3' Foreground='#38BDF8' TextTrimming='CharacterEllipsis'/>
                                            </StackPanel>

                                            <StackPanel Grid.Column='1' VerticalAlignment='Center' HorizontalAlignment='Right' Width='100' Margin='0,0,12,0'>
                                                <TextBlock Text='{Binding SizeFormatted}' FontSize='14.5' FontWeight='Bold' Foreground='#FACC15' TextAlignment='Right'/>
                                                <TextBlock Text='{Binding FileCountFormatted}' FontSize='11' Foreground='#64748B' TextAlignment='Right'/>
                                            </StackPanel>

                                            <StackPanel Grid.Column='2' Orientation='Horizontal' VerticalAlignment='Center'>
                                                <Button Content='📦 Chuyển sang ổ đích' Tag='JUNC_MOVE' IsEnabled='{Binding CanMove}'
                                                        Style='{StaticResource SuccessButton}' Padding='11,6' FontSize='11.8' Margin='0,0,6,0'/>
                                                <Button Content='↩ Hoàn tác về C:' Tag='JUNC_RESTORE' IsEnabled='{Binding CanRestore}'
                                                        Style='{StaticResource SecondaryButton}' Padding='10,6' FontSize='11.8' Margin='0,0,6,0'/>
                                                <Button Content='📂 Mở' Tag='JUNC_OPEN' IsEnabled='{Binding Exists}'
                                                        Style='{StaticResource SecondaryButton}' Padding='9,6' FontSize='11.8'/>
                                            </StackPanel>
                                        </Grid>
                                    </Border>
                                </DataTemplate>
                            </ItemsControl.ItemTemplate>
                        </ItemsControl>
                    </ScrollViewer>
                </Grid>
            </TabItem>

            <!-- ==================== TAB 3: LIGHTROOM CLASSIC OPTIMIZER ==================== -->
            <TabItem Header='📸 3. Tối Ưu Lightroom Classic'>
                <Grid Margin='12,10,12,8'>
                    <Grid.RowDefinitions>
                        <RowDefinition Height='Auto'/>
                        <RowDefinition Height='*'/>
                    </Grid.RowDefinitions>

                    <Border Grid.Row='0' Style='{StaticResource CardStyle}' Margin='0,0,0,10'>
                        <Grid>
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width='*'/>
                                <ColumnDefinition Width='Auto'/>
                            </Grid.ColumnDefinitions>
                            <StackPanel Margin='0,0,14,0'>
                                <TextBlock x:Name='TxtLrSummary' Text='📸 Quản Lý &amp; Tối Ưu Lightroom Classic Catalog (.lrcat)' FontSize='14' FontWeight='Bold' Foreground='#F8FAFC'/>
                                <TextBlock FontSize='11.8' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,3,0,0'
                                           Text='Tự động tìm các Catalog bạn dùng gần đây. Hỗ trợ gỡ lỗi kẹt file .lock sau khi cúp điện, dọn sạch thư mục Previews.lrdata phình to hàng chục GB của các job ảnh cũ (GIỮ NGUYÊN 100% thông số màu &amp; AI Mask trong .lrcat), và tỉa gọn bản Backup cũ.'/>
                            </StackPanel>
                            <StackPanel Grid.Column='1' Orientation='Horizontal' VerticalAlignment='Center'>
                                <Button x:Name='BtnLrScanFolder' Style='{StaticResource PrimaryButton}' Padding='12,7' Margin='0,0,8,0'
                                        Content='📂 Quét thêm thư mục Job ảnh'/>
                                <Button x:Name='BtnLrRefresh' Style='{StaticResource SecondaryButton}' Padding='11,7'
                                        Content='🔄 Làm mới'/>
                            </StackPanel>
                        </Grid>
                    </Border>

                    <ScrollViewer Grid.Row='1' VerticalScrollBarVisibility='Auto'>
                        <ItemsControl x:Name='LrCatalogListControl'>
                            <ItemsControl.ItemTemplate>
                                <DataTemplate>
                                    <Border Background='#172135' BorderBrush='#26354D' BorderThickness='1' CornerRadius='9' Padding='13,11' Margin='0,0,0,8'>
                                        <Grid>
                                            <Grid.ColumnDefinitions>
                                                <ColumnDefinition Width='*'/>
                                                <ColumnDefinition Width='Auto'/>
                                                <ColumnDefinition Width='Auto'/>
                                            </Grid.ColumnDefinitions>

                                            <StackPanel Grid.Column='0' Margin='0,0,12,0'>
                                                <WrapPanel Orientation='Horizontal' VerticalAlignment='Center'>
                                                    <TextBlock Text='{Binding CatalogName}' FontSize='14' FontWeight='Bold' Foreground='#F8FAFC' Margin='0,0,8,0'/>
                                                    <Border Background='{Binding LockBadgeBg}' CornerRadius='4' Padding='6,2' Margin='0,0,8,0' VerticalAlignment='Center'>
                                                        <TextBlock Text='{Binding LockBadgeText}' Foreground='{Binding LockBadgeFg}' FontSize='9.8' FontWeight='Bold'/>
                                                    </Border>
                                                    <Border Background='#1E293B' CornerRadius='4' Padding='6,2' VerticalAlignment='Center'>
                                                        <TextBlock Text='{Binding CatalogSizeText}' Foreground='#93C5FD' FontSize='10' FontWeight='SemiBold'/>
                                                    </Border>
                                                </WrapPanel>
                                                <TextBlock Text='{Binding SubInfoText}' FontSize='11.5' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,4,0,0'/>
                                            </StackPanel>

                                            <StackPanel Grid.Column='1' VerticalAlignment='Center' HorizontalAlignment='Right' Width='115' Margin='0,0,12,0'>
                                                <TextBlock Text='Previews Cache' FontSize='10.5' Foreground='#64748B' TextAlignment='Right'/>
                                                <TextBlock Text='{Binding PreviewsSizeText}' FontSize='14.5' FontWeight='Bold' Foreground='#38BDF8' TextAlignment='Right'/>
                                            </StackPanel>

                                            <StackPanel Grid.Column='2' Orientation='Horizontal' VerticalAlignment='Center'>
                                                <Button Content='🔓 Mở khóa .lock' Tag='LR_UNLOCK' IsEnabled='{Binding CanUnlock}'
                                                        Style='{StaticResource PrimaryButton}' Padding='10,6' FontSize='11.5' Margin='0,0,6,0'/>
                                                <Button Content='🧹 Dọn Previews' Tag='LR_CLEAN_PREVIEWS' IsEnabled='{Binding CanCleanPreviews}'
                                                        Style='{StaticResource SuccessButton}' Padding='10,6' FontSize='11.5' Margin='0,0,6,0'/>
                                                <Button Content='🗂 Giữ 3 Backup mới' Tag='LR_TRIM_BACKUPS' IsEnabled='{Binding CanTrimBackups}'
                                                        Style='{StaticResource SecondaryButton}' Padding='10,6' FontSize='11.5' Margin='0,0,6,0'/>
                                                <Button Content='📂 Mở' Tag='LR_OPEN'
                                                        Style='{StaticResource SecondaryButton}' Padding='9,6' FontSize='11.5'/>
                                            </StackPanel>
                                        </Grid>
                                    </Border>
                                </DataTemplate>
                            </ItemsControl.ItemTemplate>
                        </ItemsControl>
                    </ScrollViewer>
                </Grid>
            </TabItem>

            <!-- ==================== TAB 4: HEALTH CHECK, TURBO, SCHEDULE & RESET ==================== -->
            <TabItem Header='🩺 4. Chẩn Đoán Máy, Turbo &amp; Tự Động Dọn'>
                <ScrollViewer VerticalScrollBarVisibility='Auto' Padding='12,10,12,8'>
                    <StackPanel>
                        <!-- 1. Hardware Health Check -->
                        <Border Style='{StaticResource CardStyle}' Margin='0,0,0,10'>
                            <StackPanel>
                                <TextBlock Text='🩺 1. Chẩn Đoán Điểm Nghẽn Phần Cứng Cho Adobe (GPU, NVMe SSD vs HDD, RAM &amp; Pagefile)'
                                           FontSize='13.8' FontWeight='Bold' Foreground='#F8FAFC' Margin='0,0,0,8'/>
                                <ItemsControl x:Name='HealthListControl'>
                                    <ItemsControl.ItemTemplate>
                                        <DataTemplate>
                                            <Border Background='#0F172A' BorderBrush='#1E293B' BorderThickness='1' CornerRadius='7' Padding='10,7' Margin='0,0,0,6'>
                                                <StackPanel>
                                                    <WrapPanel Orientation='Horizontal' VerticalAlignment='Center'>
                                                        <TextBlock Text='{Binding Title}' FontSize='12.5' FontWeight='Bold' Foreground='#E2E8F0' Margin='0,0,8,0'/>
                                                        <Border Background='{Binding BadgeBg}' CornerRadius='4' Padding='6,1.5'>
                                                            <TextBlock Text='{Binding StatusBadge}' Foreground='{Binding BadgeFg}' FontSize='9.8' FontWeight='Bold'/>
                                                        </Border>
                                                    </WrapPanel>
                                                    <TextBlock Text='{Binding Detail}' FontSize='11.5' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,3,0,0'/>
                                                </StackPanel>
                                            </Border>
                                        </DataTemplate>
                                    </ItemsControl.ItemTemplate>
                                </ItemsControl>
                            </StackPanel>
                        </Border>

                        <!-- 2. Studio Turbo Mode & Startup / Power -->
                        <Border Style='{StaticResource CardStyle}' Margin='0,0,0,10'>
                            <StackPanel>
                                <Grid>
                                    <Grid.ColumnDefinitions>
                                        <ColumnDefinition Width='*'/>
                                        <ColumnDefinition Width='Auto'/>
                                    </Grid.ColumnDefinitions>
                                    <StackPanel Margin='0,0,14,0'>
                                        <TextBlock Text='🚀 2. Studio Turbo Mode &amp; Tối Ưu Khởi Động / Nguồn Điện' FontSize='13.8' FontWeight='Bold' Foreground='#F8FAFC'/>
                                        <TextBlock x:Name='TweakStartupStatus' FontSize='11.7' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,3,0,6'
                                                   Text='Dồn tối đa RAM &amp; xung nhịp CPU trước khi vào ca chỉnh ảnh RAW hàng loạt hoặc xuất video 4K.'/>
                                        <CheckBox x:Name='ChkTurboStopServices' Foreground='#CBD5E1' FontSize='11.7'
                                                  Content='Tạm dừng luôn Windows Services cập nhật/telemetry ngầm của Adobe (Hỏi quyền Admin UAC)'/>
                                    </StackPanel>
                                    <StackPanel Grid.Column='1' Orientation='Horizontal' VerticalAlignment='Center'>
                                        <Button x:Name='BtnRunTurboTab' Style='{StaticResource TurboButton}' Margin='0,0,7,0' Content='🚀 Bật Turbo Mode'/>
                                        <Button x:Name='BtnDisableStartup' Style='{StaticResource SecondaryButton}' Margin='0,0,6,0' Content='🚫 Tắt CC tự mở'/>
                                        <Button x:Name='BtnEnableStartup' Style='{StaticResource SecondaryButton}' Margin='0,0,6,0' Content='Khôi phục'/>
                                        <Button x:Name='BtnHighPerfPower' Style='{StaticResource SecondaryButton}' Content='🔥 Nguồn High Perf'/>
                                    </StackPanel>
                                </Grid>
                            </StackPanel>
                        </Border>

                        <!-- 3. Weekly Task Scheduler Auto-Clean -->
                        <Border Style='{StaticResource CardStyle}' Margin='0,0,0,10'>
                            <Grid>
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width='*'/>
                                    <ColumnDefinition Width='Auto'/>
                                </Grid.ColumnDefinitions>
                                <StackPanel Margin='0,0,14,0'>
                                    <TextBlock Text='⏰ 3. Lập Lịch Tự Động Dọn Cache An Toàn Hàng Tuần (Chạy Ẩn 100%)' FontSize='13.8' FontWeight='Bold' Foreground='#F8FAFC'/>
                                    <TextBlock x:Name='TxtScheduleStatus' FontSize='11.7' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,3,0,0'
                                               Text='Tự động dọn 7 mục Cache an toàn vào Chủ Nhật hàng tuần (tự nhận diện và bỏ qua nếu bạn đang mở ứng dụng Adobe).'/>
                                </StackPanel>
                                <StackPanel Grid.Column='1' Orientation='Horizontal' VerticalAlignment='Center'>
                                    <Button x:Name='BtnEnableSchedule' Style='{StaticResource PrimaryButton}' Padding='12,7' Margin='0,0,7,0'
                                            Content='⏰ Bật tự dọn hàng tuần'/>
                                    <Button x:Name='BtnDisableSchedule' Style='{StaticResource SecondaryButton}' Padding='11,7'
                                            Content='Tắt lịch'/>
                                </StackPanel>
                            </Grid>
                        </Border>

                        <!-- 4. Safe Preferences Reset -->
                        <Border Style='{StaticResource CardStyle}' Margin='0,0,0,10'>
                            <StackPanel>
                                <TextBlock Text='🔄 4. Reset Preferences An Toàn (Sửa lỗi lag UI lâu ngày — Tự động Backup .ZIP)' FontSize='13.8' FontWeight='Bold' Foreground='#F8FAFC'/>
                                <TextBlock FontSize='11.7' Foreground='#94A3B8' TextWrapping='Wrap' Margin='0,3,0,8'
                                           Text='Nén sao lưu thư mục cấu hình ra file .ZIP trước, sau đó chỉ xóa file Preferences lõi — GIỮ NGUYÊN 100% Action, Brush, Preset, Workspace và Phím tắt!'/>
                                <Grid>
                                    <Grid.ColumnDefinitions>
                                        <ColumnDefinition Width='*'/>
                                        <ColumnDefinition Width='Auto'/>
                                        <ColumnDefinition Width='Auto'/>
                                    </Grid.ColumnDefinitions>
                                    <ComboBox x:Name='CmbPrefApps' Grid.Column='0' Height='33' VerticalContentAlignment='Center' Margin='0,0,10,0'/>
                                    <Button x:Name='BtnResetPrefs' Grid.Column='1' Style='{StaticResource PrimaryButton}' Padding='13,6' Margin='0,0,8,0'
                                            Content='🔄 Sao lưu ZIP &amp; Reset mượt'/>
                                    <Button x:Name='BtnOpenBackupFolder' Grid.Column='2' Style='{StaticResource SecondaryButton}' Padding='11,6'
                                            Content='📂 Thư mục Backup'/>
                                </Grid>
                            </StackPanel>
                        </Border>

                        <!-- 5. Session Log & Privacy Telemetry Toggle -->
                        <Border Style='{StaticResource CardStyle}'>
                            <StackPanel>
                                <Grid Margin='0,0,0,6'>
                                    <Grid.ColumnDefinitions>
                                        <ColumnDefinition Width='Auto'/>
                                        <ColumnDefinition Width='*'/>
                                    </Grid.ColumnDefinitions>
                                    <TextBlock Text='NHẬT KÝ THAO TÁC TRONG PHIÊN' FontSize='10.8' FontWeight='Bold' Foreground='#94A3B8' VerticalAlignment='Center'/>
                                    <CheckBox x:Name='ChkTelemetryEnabled' Grid.Column='1' HorizontalAlignment='Right' Foreground='#94A3B8' FontSize='11.2'
                                              Content='Gửi thống kê lượt mở ứng dụng ẩn danh (SHA-256) về DIP Studio'/>
                                </Grid>
                                <TextBox x:Name='LogBox' Height='95' IsReadOnly='True' TextWrapping='Wrap' VerticalScrollBarVisibility='Auto'
                                         Background='#0B1120' Foreground='#A7F3D0' BorderBrush='#1E293B' FontFamily='Consolas' FontSize='11.8' Padding='8'/>
                            </StackPanel>
                        </Border>
                    </StackPanel>
                </ScrollViewer>
            </TabItem>
        </TabControl>

        <!-- FOOTER ACTION BAR -->
        <Grid Grid.Row='4' Margin='0,11,0,0'>
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width='*'/>
                <ColumnDefinition Width='Auto'/>
            </Grid.ColumnDefinitions>

            <StackPanel Grid.Column='0' VerticalAlignment='Center' Margin='0,0,14,0'>
                <TextBlock x:Name='StatusText' Text='Đang khởi tạo Adobe Speed Cleaner Pro v2.0...' FontSize='12.3' Foreground='#CBD5E1' Margin='0,0,0,5'/>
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
            _lrCatalogListControl = (ItemsControl)Window.FindName("LrCatalogListControl");
            _healthListControl = (ItemsControl)Window.FindName("HealthListControl");

            _cmbTargetDrives = (ComboBox)Window.FindName("CmbTargetDrives");
            _chkCleanOldStubs = (CheckBox)Window.FindName("ChkCleanOldStubs");
            _txtJunctionSummary = (TextBlock)Window.FindName("TxtJunctionSummary");

            _btnLrScanFolder = (Button)Window.FindName("BtnLrScanFolder");
            _btnLrRefresh = (Button)Window.FindName("BtnLrRefresh");
            _txtLrSummary = (TextBlock)Window.FindName("TxtLrSummary");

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
            _chkTelemetryEnabled = (CheckBox)Window.FindName("ChkTelemetryEnabled");
            _logBox = (TextBox)Window.FindName("LogBox");

            _statusText = (TextBlock)Window.FindName("StatusText");
            _progressBar = (ProgressBar)Window.FindName("ProgressBar");
            _btnScan = (Button)Window.FindName("BtnScan");
            _btnSelectSafe = (Button)Window.FindName("BtnSelectSafe");
            _btnCleanNow = (Button)Window.FindName("BtnCleanNow");

            _categoryListControl.ItemsSource = _categories;
            _junctionListControl.ItemsSource = _junctionItems;
            _lrCatalogListControl.ItemsSource = _lrCatalogs;
            _healthListControl.ItemsSource = _healthItems;

            // Delegated button click handlers for DataTemplates
            _categoryListControl.AddHandler(Button.ClickEvent, new RoutedEventHandler(OnCategoryItemButtonClick));
            _junctionListControl.AddHandler(Button.ClickEvent, new RoutedEventHandler(OnJunctionItemButtonClick));
            _lrCatalogListControl.AddHandler(Button.ClickEvent, new RoutedEventHandler(OnLrCatalogItemButtonClick));

            // Footer & Header buttons
            _btnScan.Click += delegate { StartFullScanAsync(); };
            _btnSelectSafe.Click += delegate { SelectSafeDefaults(); };
            _btnCleanNow.Click += delegate { StartCleaningAsync(); };
            _btnQuickKillRam.Click += delegate { KillBackgroundRamAction(); };
            _btnTurboHeader.Click += delegate { ExecuteStudioTurboMode(false); };
            _btnRunTurboTab.Click += delegate { ExecuteStudioTurboMode(_chkTurboStopServices.IsChecked == true); };

            // Lightroom buttons
            _btnLrScanFolder.Click += delegate { BrowseAndScanLrFolder(); };
            _btnLrRefresh.Click += delegate { RefreshLightroomCatalogsAsync(); };

            // Startup, Power & Schedule buttons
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
            AppendLog("Khởi động Adobe Speed Cleaner Pro v2.0 thành công.");
            TelemetryService.TrackAppOpenAsync();
            LoadPrefAppsDropdown();
            StartFullScanAsync();
        }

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
            using (System.Windows.Forms.FolderBrowserDialog dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.Description = "Chọn thư mục hoặc ổ đĩa chứa các bộ ảnh / Lightroom Catalog (.lrcat):";
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrEmpty(dlg.SelectedPath))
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
            _btnTurboHeader.IsEnabled = !busy;
            _btnRunTurboTab.IsEnabled = !busy;
            if (_cmbTargetDrives != null) _cmbTargetDrives.IsEnabled = !busy;
            _progressBar.IsIndeterminate = busy;
            if (!busy) _progressBar.Value = 100;
            if (!string.IsNullOrEmpty(statusMsg))
                _statusText.Text = statusMsg;
        }

        private void StartFullScanAsync()
        {
            if (_isBusy) return;
            SetBusy(true, "Đang quét đa luồng Cache Adobe, Phần cứng SSD/HDD, Junction & Lightroom Catalog...");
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

                    List<LightroomCatalogItem> builtLrs = JunctionAndLightroomService.DiscoverLightroomCatalogs(lrExtras);
                    SystemStatusSummary sys = CleanerEngine.GetSystemStatus();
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

                        _lrCatalogs.Clear();
                        foreach (LightroomCatalogItem lr in builtLrs) _lrCatalogs.Add(lr);

                        _healthItems.Clear();
                        foreach (HealthCheckItem h in healths) _healthItems.Add(h);

                        PopulateTargetDrivesCombo(targetDrives);
                        ApplySystemStatusToUI(sys);
                        UpdateLrSummaryText();
                        UpdateJunctionAndVisualBarUI();

                        long safeBytes = _categories.Where(x => x.IsSafeDefault).Sum(x => x.SizeBytes);
                        long onCRelocBytes = _junctionItems.Where(x => x.Exists && !x.IsJunction).Sum(x => x.SizeBytes);

                        SetBusy(false, string.Format("Quét toàn diện hoàn tất trong {0:0.00}s! Rác an toàn: {1}  |  Thư mục nặng ổ C có thể chuyển ổ: {2}.",
                            sw.Elapsed.TotalSeconds, FormatUtils.FormatBytes(safeBytes), FormatUtils.FormatBytes(onCRelocBytes)));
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

                        string doneMsg = string.Format("Hoàn tất trong {0:0.00}s! Đã thu hồi {1} ổ cứng ({2:N0} tệp đã xóa{3}).",
                            sw.Elapsed.TotalSeconds,
                            FormatUtils.FormatBytes(result.BytesFreed),
                            result.FilesDeleted,
                            result.FilesSkippedLocked > 0 ? string.Format(", {0} tệp đang mở giữ lại an toàn", result.FilesSkippedLocked) : "");

                        SetBusy(false, doneMsg);
                        UpdateSelectedTotalsUI();
                        MessageBox.Show(Window, doneMsg, "Dọn dẹp hoàn tất", MessageBoxButton.OK, MessageBoxImage.Information);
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

                    // Refresh states on detached objects before marshaling back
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
