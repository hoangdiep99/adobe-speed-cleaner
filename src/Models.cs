using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;

namespace AdobeSpeedCleaner
{
    public enum TargetCleanMode
    {
        DirectoryContents,
        SingleFile,
        WildcardFilesInDir
    }

    public enum DiskTier
    {
        NVMeSSD,
        SSD,
        HDD,
        Unknown
    }

    public class DiskHardwareInfo
    {
        public string DriveLetter { get; set; }
        public string ModelName { get; set; }
        public DiskTier Tier { get; set; }

        public string TierTag
        {
            get
            {
                if (Tier == DiskTier.NVMeSSD) return "NVMe SSD";
                if (Tier == DiskTier.SSD) return "SSD";
                if (Tier == DiskTier.HDD) return "HDD Cơ";
                return "Ổ đĩa";
            }
        }

        public bool IsSolidState
        {
            get { return Tier == DiskTier.NVMeSSD || Tier == DiskTier.SSD; }
        }
    }

    public class CleanTarget
    {
        public string Path { get; set; }
        public string Pattern { get; set; }
        public TargetCleanMode Mode { get; set; }
        public HashSet<string> PreserveNames { get; set; }
        public int MinAgeDays { get; set; }

        public CleanTarget()
        {
            PreserveNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            MinAgeDays = 0;
        }
    }

    public class ScanMetric
    {
        public long Bytes { get; set; }
        public int Files { get; set; }
    }

    public class CacheCategoryItem : INotifyPropertyChanged
    {
        private bool _isSelected;
        private long _sizeBytes;
        private int _fileCount;

        public string Id { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public string BadgeText { get; set; }
        public string BadgeBackground { get; set; }
        public string BadgeForeground { get; set; }
        public bool IsSafeDefault { get; set; }
        public string PrimaryOpenPath { get; set; }
        public bool ShowRelocateAction { get; set; }
        public string RelocateButtonText { get; set; }
        public List<CleanTarget> Targets { get; set; }

        public CacheCategoryItem()
        {
            Targets = new List<CleanTarget>();
            RelocateButtonText = "📦 Chuyển ổ";
        }

        public Visibility RelocateActionVisibility
        {
            get { return ShowRelocateAction ? Visibility.Visible : Visibility.Collapsed; }
        }

        public bool IsSelected
        {
            get { return _isSelected; }
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnPropertyChanged("IsSelected");
                }
            }
        }

        public long SizeBytes
        {
            get { return _sizeBytes; }
            set
            {
                if (_sizeBytes != value)
                {
                    _sizeBytes = value;
                    OnPropertyChanged("SizeBytes");
                    OnPropertyChanged("SizeFormatted");
                    OnPropertyChanged("SizeColor");
                }
            }
        }

        public int FileCount
        {
            get { return _fileCount; }
            set
            {
                if (_fileCount != value)
                {
                    _fileCount = value;
                    OnPropertyChanged("FileCount");
                    OnPropertyChanged("FileCountFormatted");
                }
            }
        }

        public string SizeFormatted
        {
            get { return FormatUtils.FormatBytes(_sizeBytes); }
        }

        public string FileCountFormatted
        {
            get { return string.Format("{0:N0} tệp", _fileCount); }
        }

        public string SizeColor
        {
            get
            {
                if (_sizeBytes >= 1024L * 1024L * 1024L) return "#F97316";
                if (_sizeBytes >= 100L * 1024L * 1024L) return "#FACC15";
                if (_sizeBytes > 0) return "#38BDF8";
                return "#64748B";
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string name)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null) handler(this, new PropertyChangedEventArgs(name));
        }
    }

    public class TargetDriveOption
    {
        public string DriveRoot { get; set; }
        public string DriveLetter { get; set; }
        public double FreeGB { get; set; }
        public double TotalGB { get; set; }
        public DiskTier Tier { get; set; }
        public string ModelName { get; set; }

        public string TierTag
        {
            get
            {
                if (Tier == DiskTier.NVMeSSD) return "NVMe SSD";
                if (Tier == DiskTier.SSD) return "SSD";
                if (Tier == DiskTier.HDD) return "HDD Cơ";
                return "Ổ cứng";
            }
        }

        public string DisplayLabel
        {
            get
            {
                string icon = (Tier == DiskTier.NVMeSSD || Tier == DiskTier.SSD) ? "⚡" : "💾";
                string modelPart = string.IsNullOrEmpty(ModelName) ? "" : (" - " + ModelName);
                return string.Format("{0} Ổ {1} [{2}{3}] — Trống {4:0.0} GB / {5:0.0} GB",
                    icon, DriveLetter, TierTag, modelPart, FreeGB, TotalGB);
            }
        }

        public override string ToString()
        {
            return DisplayLabel;
        }
    }

    public class JunctionFolderItem : INotifyPropertyChanged
    {
        private long _sizeBytes;
        private int _fileCount;
        private bool _isJunction;
        private string _junctionTargetPath;
        private bool _exists;

        public string Id { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public string SourcePath { get; set; }
        public string DefaultDestFolderName { get; set; }
        public bool PreferSsd { get; set; }
        public bool SupportsCleanOldAdobeIdStubs { get; set; }

        public bool Exists
        {
            get { return _exists; }
            set { _exists = value; OnPropertyChanged("Exists"); RefreshComputed(); }
        }

        public bool IsJunction
        {
            get { return _isJunction; }
            set { _isJunction = value; OnPropertyChanged("IsJunction"); RefreshComputed(); }
        }

        public string JunctionTargetPath
        {
            get { return _junctionTargetPath; }
            set { _junctionTargetPath = value; OnPropertyChanged("JunctionTargetPath"); RefreshComputed(); }
        }

        public long SizeBytes
        {
            get { return _sizeBytes; }
            set { _sizeBytes = value; OnPropertyChanged("SizeBytes"); RefreshComputed(); }
        }

        public int FileCount
        {
            get { return _fileCount; }
            set { _fileCount = value; OnPropertyChanged("FileCount"); RefreshComputed(); }
        }

        public string SizeFormatted
        {
            get { return _exists ? FormatUtils.FormatBytes(_sizeBytes) : "Chưa có"; }
        }

        public string FileCountFormatted
        {
            get { return _exists ? string.Format("{0:N0} tệp", _fileCount) : "—"; }
        }

        public string StatusBadgeText
        {
            get
            {
                if (!_exists) return "CHƯA PHÁT HIỆN";
                if (_isJunction) return "✔ ĐÃ CHUYỂN KHỎI Ổ C:";
                return PreferSsd ? "ĐANG Ở Ổ C: • NÊN CHUYỂN SANG SSD" : "ĐANG Ở Ổ C: • CÓ THỂ CHUYỂN Ổ";
            }
        }

        public string StatusBadgeBg
        {
            get
            {
                if (!_exists) return "#1E293B";
                return _isJunction ? "#064E3B" : "#3F2E18";
            }
        }

        public string StatusBadgeFg
        {
            get
            {
                if (!_exists) return "#64748B";
                return _isJunction ? "#34D399" : "#FBBF24";
            }
        }

        public string LocationLine
        {
            get
            {
                if (!_exists) return "Thư mục này chưa được tạo trên máy của bạn.";
                if (_isJunction) return "🔗 Liên kết Junction đang trỏ tới: " + _junctionTargetPath;
                return "📍 Vị trí gốc trên ổ C: " + SourcePath;
            }
        }

        public bool CanMove
        {
            get { return _exists && !_isJunction && _sizeBytes > 0; }
        }

        public bool CanRestore
        {
            get { return _exists && _isJunction; }
        }

        public string OpenPath
        {
            get
            {
                if (_isJunction && !string.IsNullOrEmpty(_junctionTargetPath)) return _junctionTargetPath;
                return SourcePath;
            }
        }

        private void RefreshComputed()
        {
            OnPropertyChanged("SizeFormatted");
            OnPropertyChanged("FileCountFormatted");
            OnPropertyChanged("StatusBadgeText");
            OnPropertyChanged("StatusBadgeBg");
            OnPropertyChanged("StatusBadgeFg");
            OnPropertyChanged("LocationLine");
            OnPropertyChanged("CanMove");
            OnPropertyChanged("CanRestore");
            OnPropertyChanged("OpenPath");
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string name)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null) handler(this, new PropertyChangedEventArgs(name));
        }
    }

    public class LightroomCatalogItem : INotifyPropertyChanged
    {
        public string CatalogName { get; set; }
        public string CatalogFilePath { get; set; }
        public string CatalogFolder { get; set; }
        public long CatalogFileBytes { get; set; }
        public long PreviewsBytes { get; set; }
        public string PreviewsPath { get; set; }
        public string HelperPath { get; set; }
        public bool HasLockFile { get; set; }
        public int BackupCount { get; set; }
        public long OldBackupsBytes { get; set; }
        public string BackupsFolderPath { get; set; }
        public DateTime LastModified { get; set; }

        public string CatalogSizeText
        {
            get { return "Catalog: " + FormatUtils.FormatBytes(CatalogFileBytes); }
        }

        public string PreviewsSizeText
        {
            get { return FormatUtils.FormatBytes(PreviewsBytes); }
        }

        public string LockBadgeText
        {
            get { return HasLockFile ? "🔒 ĐANG CÓ FILE .LOCK" : "✔ KHÔNG KẸT KHÓA"; }
        }

        public string LockBadgeBg
        {
            get { return HasLockFile ? "#451A1A" : "#064E3B"; }
        }

        public string LockBadgeFg
        {
            get { return HasLockFile ? "#F87171" : "#34D399"; }
        }

        public string SubInfoText
        {
            get
            {
                return string.Format("{0}  •  Cập nhật: {1:dd/MM/yyyy HH:mm}  •  Bản sao lưu (Backups): {2} bản ({3} bản cũ có thể dọn)",
                    CatalogFilePath, LastModified, BackupCount, FormatUtils.FormatBytes(OldBackupsBytes));
            }
        }

        public bool CanUnlock { get { return HasLockFile; } }
        public bool CanOptimizeSqlite { get { return !HasLockFile && CatalogFileBytes >= 64 * 1024; } }
        public bool CanCleanPreviews { get { return PreviewsBytes > 0; } }
        public bool CanTrimBackups { get { return BackupCount > 3 && OldBackupsBytes > 0; } }

        public event PropertyChangedEventHandler PropertyChanged;
        public void NotifyAll()
        {
            PropertyChangedEventHandler h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(string.Empty));
        }
    }

    public class HealthCheckItem
    {
        public string Title { get; set; }
        public string StatusBadge { get; set; }
        public string BadgeBg { get; set; }
        public string BadgeFg { get; set; }
        public string Detail { get; set; }
    }

    public class AdobePrefAppItem
    {
        public string DisplayName { get; set; }
        public string SettingsFolder { get; set; }
        public List<string> ResettableFiles { get; set; }

        public AdobePrefAppItem()
        {
            ResettableFiles = new List<string>();
        }

        public override string ToString()
        {
            return DisplayName;
        }
    }

    public class CleanResultSummary
    {
        public bool IsDryRun { get; set; }
        public long BytesFreed { get; set; }
        public int FilesDeleted { get; set; }
        public int FilesSkippedLocked { get; set; }
        public int FilesFailed { get; set; }
        public int CategoriesOk { get; set; }
        public int CategoriesPartialLocked { get; set; }
        public int CategoriesFailed { get; set; }
        public List<string> Logs { get; set; }

        public bool HasLockedOrFailed
        {
            get { return FilesSkippedLocked > 0 || FilesFailed > 0 || CategoriesFailed > 0; }
        }

        public CleanResultSummary()
        {
            Logs = new List<string>();
        }
    }

    public class SystemStatusSummary
    {
        public string SystemDriveName { get; set; }
        public double SystemDriveFreeGB { get; set; }
        public DiskTier SystemDriveTier { get; set; }
        public string BestScratchDriveName { get; set; }
        public double BestScratchDriveFreeGB { get; set; }
        public DiskTier BestScratchDriveTier { get; set; }
        public string ScratchRecommendationText { get; set; }
        public List<string> RunningCreativeApps { get; set; }
        public int RunningBgProcessCount { get; set; }
        public long RunningBgRamBytes { get; set; }
        public bool IsAdobeStartupEnabled { get; set; }
        public string CurrentPowerPlanName { get; set; }
        public bool IsHighPerformancePlan { get; set; }
        public bool IsWeeklyScheduleEnabled { get; set; }
        public string LastAutoCleanText { get; set; }

        public SystemStatusSummary()
        {
            RunningCreativeApps = new List<string>();
        }
    }

    public static class FormatUtils
    {
        public static string FormatBytes(long bytes)
        {
            if (bytes <= 0) return "0 MB";
            double gb = bytes / (1024.0 * 1024.0 * 1024.0);
            if (gb >= 1.0) return string.Format("{0:0.00} GB", gb);
            double mb = bytes / (1024.0 * 1024.0);
            if (mb >= 0.1) return string.Format("{0:0.0} MB", mb);
            double kb = bytes / 1024.0;
            return string.Format("{0:0} KB", kb);
        }
    }
}
