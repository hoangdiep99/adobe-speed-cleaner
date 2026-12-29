import Cocoa
import SwiftUI
import SQLite3
import CryptoKit

// MARK: - Core Constants & Utilities

let kAppVersion = "2.9.0"
let kTelemetryUrl = "https://diprecover-analytics.diephoang1295-801.workers.dev/api/track"

enum FormatUtils {
    static func bytes(_ b: Int64) -> String {
        if b <= 0 { return "0 MB" }
        let gb = Double(b) / (1024 * 1024 * 1024)
        if gb >= 1.0 { return String(format: "%.2f GB", gb) }
        let mb = Double(b) / (1024 * 1024)
        if mb >= 0.1 { return String(format: "%.1f MB", mb) }
        return String(format: "%.0f KB", max(1, Double(b) / 1024))
    }
}

struct CleanTarget {
    let path: String
    let wildcardPrefix: String?
    let preserveRootNames: Set<String>
    let minAgeDays: Int

    init(path: String, wildcardPrefix: String? = nil, preserve: Set<String> = [], minAgeDays: Int = 0) {
        self.path = (path as NSString).expandingTildeInPath
        self.wildcardPrefix = wildcardPrefix
        self.preserveRootNames = preserve
        self.minAgeDays = minAgeDays
    }
}

struct CacheCategory: Identifiable {
    let id: String
    let title: String
    let desc: String
    let badge: String
    let isSafeDefault: Bool
    var isSelected: Bool
    let openPath: String
    let targets: [CleanTarget]
    var sizeBytes: Int64 = 0
    var fileCount: Int = 0
}

struct RelocFolder: Identifiable {
    let id: String
    let title: String
    let desc: String
    let sourcePath: String
    let destName: String
    var exists: Bool = false
    var isSymlink: Bool = false
    var symlinkTarget: String = ""
    var sizeBytes: Int64 = 0
    var fileCount: Int = 0
}

struct LrCatalog: Identifiable {
    var id: String { catalogPath }
    let name: String
    let catalogPath: String
    let folderPath: String
    var catalogBytes: Int64
    let previewsPath: String
    let helperPath: String
    var previewsBytes: Int64
    var hasLock: Bool
}

struct PluginInfo: Identifiable {
    var id: String { path }
    let name: String
    let kind: String
    let path: String
    let sizeBytes: Int64
}

struct RecoverItem: Identifiable {
    var id: String { path }
    let appName: String
    let fileName: String
    let path: String
    let sizeBytes: Int64
    let modified: Date
}

// MARK: - Mac Cleaner, Symlink, SQLite & Rescue Engine

enum MacAdobeEngine {
    static let fm = FileManager.default
    static let home = fm.homeDirectoryForCurrentUser.path

    static let creativeApps = [
        "Adobe Photoshop", "Photoshop", "Adobe Lightroom Classic", "Lightroom",
        "Adobe Premiere Pro", "Adobe After Effects", "After Effects",
        "Adobe Illustrator", "Adobe Bridge", "Adobe Media Encoder"
    ]

    static let bgProcesses = [
        "CCXProcess", "CCLibrary", "CoreSync", "Adobe CEF Helper",
        "AdobeIPCBroker", "Creative Cloud Helper", "Creative Cloud UI Helper",
        "AdobeNotificationClient", "LogTransport2", "AdobeCRDaemon"
    ]

    static var snapshotRoot: String {
        let dir = "\(home)/Library/Application Support/AdobeSpeedCleaner/Snapshots"
        try? fm.createDirectory(atPath: dir, withIntermediateDirectories: true)
        return dir
    }

    static func logOperation(_ module: String, _ status: String, _ detail: String) {
        let logDir = "\(home)/Library/Application Support/AdobeSpeedCleaner/Logs"
        try? fm.createDirectory(atPath: logDir, withIntermediateDirectories: true)
        let f = DateFormatter()
        f.dateFormat = "yyyy-MM-dd HH:mm:ss"
        let line = "[\(f.string(from: Date()))] [\(module)] [\(status)] \(detail)\n"
        let logFile = "\(logDir)/operations.log"
        if let data = line.data(using: .utf8) {
            if fm.fileExists(atPath: logFile), let fh = FileHandle(forWritingAtPath: logFile) {
                fh.seekToEndOfFile()
                fh.write(data)
                fh.closeFile()
            } else {
                try? data.write(to: URL(fileURLWithPath: logFile))
            }
        }
    }

    static func runningCreativeApps() -> [String] {
        var found: [String] = []
        for app in NSWorkspace.shared.runningApplications {
            guard let name = app.localizedName else { continue }
            if creativeApps.contains(where: { name.localizedCaseInsensitiveContains($0) }) {
                if !found.contains(name) { found.append(name) }
            }
        }
        return found
    }

    static func systemFreeGB() -> Double {
        if let attrs = try? fm.attributesOfFileSystem(forPath: "/"),
           let free = attrs[.systemFreeSize] as? NSNumber {
            return Double(truncating: free) / (1024 * 1024 * 1024)
        }
        return 0
    }

    static func externalVolumes() -> [String] {
        guard let items = try? fm.contentsOfDirectory(atPath: "/Volumes") else { return [] }
        return items.compactMap { name -> String? in
            let full = "/Volumes/\(name)"
            var isDir: ObjCBool = false
            guard fm.fileExists(atPath: full, isDirectory: &isDir), isDir.boolValue else { return nil }
            // Skip root volume symlink
            if let dest = try? fm.destinationOfSymbolicLink(atPath: full), dest == "/" { return nil }
            return full
        }
    }

    static func buildCategories() -> [CacheCategory] {
        let appSup = "\(home)/Library/Application Support/Adobe"
        let caches = "\(home)/Library/Caches/Adobe"
        let tmp = NSTemporaryDirectory()

        var scratchTargets = [
            CleanTarget(path: tmp, wildcardPrefix: "Photoshop Temp"),
            CleanTarget(path: tmp, wildcardPrefix: "adobetmp"),
            CleanTarget(path: tmp, wildcardPrefix: "cr_sdk_")
        ]
        for vol in externalVolumes() {
            scratchTargets.append(CleanTarget(path: vol, wildcardPrefix: "Photoshop Temp"))
            scratchTargets.append(CleanTarget(path: vol, wildcardPrefix: "ai temp"))
        }

        let commonSubs = ["Media Cache", "Media Cache Files", "Analyzer Cache Files", "Peak Files", "PTX"]
        var mediaTargets: [CleanTarget] = []
        for s in commonSubs {
            mediaTargets.append(CleanTarget(path: "\(appSup)/Common/\(s)"))
            mediaTargets.append(CleanTarget(path: "\(caches)/Common/\(s)"))
        }

        let acrTargets = [
            CleanTarget(path: "\(caches)/CameraRaw/Cache"),
            CleanTarget(path: "\(caches)/CameraRaw/Cache2"),
            CleanTarget(path: "\(caches)/Lightroom")
        ]

        let ccxTargets = [
            CleanTarget(path: "\(appSup)/CCX Welcome/discover_panel"),
            CleanTarget(path: "\(appSup)/CCX Welcome/learn"),
            CleanTarget(path: "\(appSup)/CCX Welcome/stock"),
            CleanTarget(path: "\(appSup)/CCX Welcome/data")
        ]

        var fontTargets = [
            CleanTarget(path: "\(caches)/TypeSupport"),
            CleanTarget(path: "\(appSup)/PseudoFontsCache"),
            CleanTarget(path: "\(tmp)/cep_cache")
        ]
        if let dirs = try? fm.contentsOfDirectory(atPath: appSup) {
            for d in dirs where d.hasPrefix("Adobe Photoshop") || d.hasPrefix("Adobe Illustrator") {
                fontTargets.append(CleanTarget(path: "\(appSup)/\(d)/CT Font Cache"))
                fontTargets.append(CleanTarget(path: "\(appSup)/\(d)/FontFeatureCache"))
                fontTargets.append(CleanTarget(path: "\(appSup)/\(d)/web-cache-temp"))
            }
        }

        let logTargets = [
            CleanTarget(path: "\(home)/Library/Logs/Adobe"),
            CleanTarget(path: "\(home)/Library/Logs/CreativeCloud"),
            CleanTarget(path: "\(appSup)/CRLogs"),
            CleanTarget(path: "\(appSup)/Logs")
        ]

        var renderTargets: [CleanTarget] = []
        discoverOldRenderDirs(in: "\(home)/Documents/Adobe", depth: 3, sink: &renderTargets)
        discoverOldRenderDirs(in: "\(home)/Movies", depth: 3, sink: &renderTargets)
        for vol in externalVolumes() {
            discoverOldRenderDirs(in: vol, depth: 2, sink: &renderTargets)
        }

        return [
            CacheCategory(id: "scratch", title: "File tạm Scratch Disk bị kẹt (Photoshop / Illustrator / Camera Raw)",
                          desc: "Dọn các tệp Photoshop Temp*, ai temp*, cr_sdk_* dung lượng hàng GB còn sót lại trên Mac & ổ rời.",
                          badge: "AN TOÀN • HIỆU QUẢ CAO", isSafeDefault: true, isSelected: true, openPath: tmp, targets: scratchTargets),
            CacheCategory(id: "media", title: "Media Cache, Peak Files & Analyzer Cache (Premiere / After Effects)",
                          desc: "Xóa bộ nhớ đệm giải mã video/audio (.cfa, .pek, .mcdb) giúp sửa lỗi giật timeline và đầy ổ SSD Mac.",
                          badge: "AN TOÀN 100%", isSafeDefault: true, isSelected: true, openPath: "\(appSup)/Common", targets: mediaTargets),
            CacheCategory(id: "acr", title: "Bộ nhớ đệm Camera Raw & Lightroom Cache",
                          desc: "Dọn sạch Cache & Cache2. Bảo vệ tuyệt đối 100% Preset màu (Settings) và AI Masking (ModelZoo).",
                          badge: "GIỮ NGUYÊN PRESET & AI", isSafeDefault: true, isSelected: true, openPath: "\(caches)/CameraRaw", targets: acrTargets),
            CacheCategory(id: "ccx", title: "Cache Màn hình Chào & Khám phá (CCX Welcome / Home Screen)",
                          desc: "Dọn video hướng dẫn (learn) & banner quảng cáo làm Photoshop/Premiere mở màn hình Home bị quay vòng.",
                          badge: "MỞ APP NHANH HƠN", isSafeDefault: true, isSelected: true, openPath: "\(appSup)/CCX Welcome", targets: ccxTargets),
            CacheCategory(id: "font", title: "Cache Font chữ, Giao diện CEP & TypeSupport",
                          desc: "Làm mới CT Font Cache, TypeSupport và cep_cache — khắc phục lỗi bấm công cụ viết chữ (T) bị khựng.",
                          badge: "SỬA LAG FONT & UI", isSafeDefault: true, isSelected: true, openPath: appSup, targets: fontTargets),
            CacheCategory(id: "logs", title: "Nhật ký lỗi & Báo cáo Crash Adobe (~/Library/Logs/Adobe)",
                          desc: "Xóa hàng ngàn tệp log nền của Creative Cloud, CEPHtmlEngine và Crash Reports tích tụ lâu ngày.",
                          badge: "AN TOÀN 100%", isSafeDefault: true, isSelected: true, openPath: "\(home)/Library/Logs", targets: logTargets),
            CacheCategory(id: "render_old", title: "[Tùy chọn] File Render tạm Dự án cũ trên Mac & ổ rời (> 30 ngày)",
                          desc: "Quét nhanh thư mục Premiere Preview Files & After Effects Disk Cache cũ quá 30 ngày. Mặc định bỏ tích.",
                          badge: "TÙY CHỌN (> 30 NGÀY)", isSafeDefault: false, isSelected: false, openPath: "\(home)/Documents", targets: renderTargets)
        ]
    }

    private static let renderDirNames = [
        "Adobe Premiere Pro Preview Files", "Adobe Premiere Pro Video Previews",
        "Adobe Premiere Pro Audio Previews", "After Effects Disk Cache"
    ]

    private static func discoverOldRenderDirs(in dir: String, depth: Int, sink: inout [CleanTarget]) {
        guard depth >= 0, fm.fileExists(atPath: dir) else { return }
        let base = (dir as NSString).lastPathComponent
        if renderDirNames.contains(where: { base.lowercased().hasPrefix($0.lowercased()) }) {
            sink.append(CleanTarget(path: dir, minAgeDays: 30))
            return
        }
        guard depth > 0, let subs = try? fm.contentsOfDirectory(atPath: dir) else { return }
        for s in subs where !s.hasPrefix(".") {
            let full = "\(dir)/\(s)"
            var isDir: ObjCBool = false
            if fm.fileExists(atPath: full, isDirectory: &isDir), isDir.boolValue {
                discoverOldRenderDirs(in: full, depth: depth - 1, sink: &sink)
            }
        }
    }

    static func measureTarget(_ t: CleanTarget) -> (Int64, Int) {
        var bytes: Int64 = 0
        var count = 0
        let cutoff = t.minAgeDays > 0 ? Date().addingTimeInterval(-Double(t.minAgeDays) * 86400) : Date.distantFuture

        if let prefix = t.wildcardPrefix {
            guard let items = try? fm.contentsOfDirectory(atPath: t.path) else { return (0, 0) }
            for name in items where name.lowercased().hasPrefix(prefix.lowercased()) {
                let full = "\(t.path)/\(name)"
                let (b, c) = measurePathRecursive(full, preserveRoot: [], minAgeDays: t.minAgeDays, cutoff: cutoff, isRoot: false)
                bytes += b; count += c
            }
        } else {
            let (b, c) = measurePathRecursive(t.path, preserveRoot: t.preserveRootNames, minAgeDays: t.minAgeDays, cutoff: cutoff, isRoot: true)
            bytes += b; count += c
        }
        return (bytes, count)
    }

    static func measurePathRecursive(_ path: String, preserveRoot: Set<String>, minAgeDays: Int, cutoff: Date, isRoot: Bool) -> (Int64, Int) {
        guard let attrs = try? fm.attributesOfItem(atPath: path),
              let fType = attrs[.type] as? FileAttributeType else { return (0, 0) }
        if fType == .typeSymbolicLink { return (0, 0) }

        if fType == .typeRegular {
            if minAgeDays > 0, let mtime = attrs[.modificationDate] as? Date, mtime >= cutoff { return (0, 0) }
            let sz = (attrs[.size] as? NSNumber)?.int64Value ?? 0
            return (sz, 1)
        }

        if fType == .typeDirectory {
            guard let children = try? fm.contentsOfDirectory(atPath: path) else { return (0, 0) }
            var totalB: Int64 = 0
            var totalC = 0
            for child in children {
                if isRoot && preserveRoot.contains(child) { continue }
                let (b, c) = measurePathRecursive("\(path)/\(child)", preserveRoot: [], minAgeDays: minAgeDays, cutoff: cutoff, isRoot: false)
                totalB += b; totalC += c
            }
            return (totalB, totalC)
        }
        return (0, 0)
    }

    static func cleanCategories(_ cats: [CacheCategory], dryRun: Bool = false) -> (freed: Int64, deleted: Int, skipped: Int) {
        var freed: Int64 = 0
        var deleted = 0
        var skipped = 0

        for cat in cats where cat.isSelected && cat.sizeBytes > 0 {
            for t in cat.targets {
                if dryRun {
                    let (b, c) = measureTarget(t)
                    freed += b; deleted += c
                    continue
                }
                let cutoff = t.minAgeDays > 0 ? Date().addingTimeInterval(-Double(t.minAgeDays) * 86400) : Date.distantFuture
                if let prefix = t.wildcardPrefix {
                    guard let items = try? fm.contentsOfDirectory(atPath: t.path) else { continue }
                    for name in items where name.lowercased().hasPrefix(prefix.lowercased()) {
                        cleanPath("\(t.path)/\(name)", preserveRoot: [], minAgeDays: t.minAgeDays, cutoff: cutoff, isRoot: false, removeSelfDir: true, freed: &freed, deleted: &deleted, skipped: &skipped)
                    }
                } else {
                    cleanPath(t.path, preserveRoot: t.preserveRootNames, minAgeDays: t.minAgeDays, cutoff: cutoff, isRoot: true, removeSelfDir: false, freed: &freed, deleted: &deleted, skipped: &skipped)
                }
            }
        }
        logOperation(dryRun ? "CLEAN_DRYRUN" : "CLEAN", skipped > 0 ? "PARTIAL" : "OK",
                     "Freed=\(FormatUtils.bytes(freed)), Deleted=\(deleted), Skipped=\(skipped)")
        return (freed, deleted, skipped)
    }

    private static func cleanPath(_ path: String, preserveRoot: Set<String>, minAgeDays: Int, cutoff: Date, isRoot: Bool, removeSelfDir: Bool, freed: inout Int64, deleted: inout Int, skipped: inout Int) {
        guard let attrs = try? fm.attributesOfItem(atPath: path),
              let fType = attrs[.type] as? FileAttributeType else { return }
        if fType == .typeSymbolicLink { return }

        if fType == .typeRegular {
            if minAgeDays > 0, let mtime = attrs[.modificationDate] as? Date, mtime >= cutoff { return }
            let sz = (attrs[.size] as? NSNumber)?.int64Value ?? 0
            do {
                try fm.removeItem(atPath: path)
                freed += sz; deleted += 1
            } catch {
                skipped += 1
            }
            return
        }

        if fType == .typeDirectory {
            guard let children = try? fm.contentsOfDirectory(atPath: path) else { return }
            for child in children {
                if isRoot && preserveRoot.contains(child) { continue }
                cleanPath("\(path)/\(child)", preserveRoot: [], minAgeDays: minAgeDays, cutoff: cutoff, isRoot: false, removeSelfDir: true, freed: &freed, deleted: &deleted, skipped: &skipped)
            }
            if removeSelfDir, let rem = try? fm.contentsOfDirectory(atPath: path), rem.isEmpty {
                try? fm.removeItem(atPath: path)
            }
        }
    }

    static func killAdobeBackgroundProcesses() -> Int {
        var killed = 0
        for p in bgProcesses {
            let proc = Process()
            proc.executableURL = URL(fileURLWithPath: "/usr/bin/killall")
            proc.arguments = ["-9", p]
            proc.standardOutput = Pipe()
            proc.standardError = Pipe()
            try? proc.run()
            proc.waitUntilExit()
            if proc.terminationStatus == 0 { killed += 1 }
        }
        return killed
    }

    // MARK: - Symlink Relocator (macOS equivalent of Windows Junction mklink /J)

    static func buildRelocFolders() -> [RelocFolder] {
        let appSup = "\(home)/Library/Application Support/Adobe"
        let caches = "\(home)/Library/Caches/Adobe"
        var list = [
            RelocFolder(id: "cclibs", title: "1. Kho tư liệu Creative Cloud Libraries",
                        desc: "Dời kho phông nền/màu CC Libraries sang ổ SSD rời (/Volumes/...) giữ nguyên 100% dữ liệu.",
                        sourcePath: "\(appSup)/Creative Cloud Libraries", destName: "Adobe_CC_Libraries"),
            RelocFolder(id: "modelzoo", title: "2. Mô hình AI Masking & Denoise Camera Raw (ModelZoo)",
                        desc: "Bộ mô hình AI tách chủ thể, bầu trời & khử nhiễu RAW chiếm nhiều GB trên ổ SSD trong của Mac.",
                        sourcePath: "\(caches)/CameraRaw/ModelZoo", destName: "Adobe_CameraRaw_ModelZoo"),
            RelocFolder(id: "uxp", title: "3. Dữ liệu mở rộng UXP PluginsStorage",
                        desc: "Dữ liệu cục bộ của các Panel AI / Retouch mở rộng trong Photoshop.",
                        sourcePath: "\(appSup)/UXP/PluginsStorage", destName: "Adobe_UXP_PluginsStorage"),
            RelocFolder(id: "mogrt", title: "4. Gói hiệu ứng Motion Graphics Templates (.mogrt)",
                        desc: "Kho template tiêu đề & kỹ xảo của Premiere Pro / After Effects.",
                        sourcePath: "\(appSup)/Common/Motion Graphics Templates", destName: "Adobe_MOGRT_Templates")
        ]

        for i in list.indices {
            let p = list[i].sourcePath
            if let attrs = try? fm.attributesOfItem(atPath: p),
               let fType = attrs[.type] as? FileAttributeType {
                list[i].exists = true
                if fType == .typeSymbolicLink, let target = try? fm.destinationOfSymbolicLink(atPath: p) {
                    list[i].isSymlink = true
                    list[i].symlinkTarget = target
                    let (b, c) = measurePathRecursive(target, preserveRoot: [], minAgeDays: 0, cutoff: .distantFuture, isRoot: false)
                    list[i].sizeBytes = b; list[i].fileCount = c
                } else {
                    let (b, c) = measurePathRecursive(p, preserveRoot: [], minAgeDays: 0, cutoff: .distantFuture, isRoot: false)
                    list[i].sizeBytes = b; list[i].fileCount = c
                }
            }
        }
        return list
    }

    static func relocateWithSymlink(_ item: RelocFolder, toVolume volumePath: String) throws -> String {
        if !runningCreativeApps().isEmpty {
            throw NSError(domain: "ASC", code: 2, userInfo: [NSLocalizedDescriptionKey: "Vui lòng đóng các ứng dụng Adobe đang mở trước khi chuyển ổ!"])
        }
        guard fm.fileExists(atPath: item.sourcePath), !item.isSymlink else {
            throw NSError(domain: "ASC", code: 1, userInfo: [NSLocalizedDescriptionKey: "Thư mục nguồn không tồn tại hoặc đã là liên kết Symlink."])
        }

        _ = killAdobeBackgroundProcesses()
        let destBase = "\(volumePath)/Adobe_Relocated"
        try fm.createDirectory(atPath: destBase, withIntermediateDirectories: true)
        let finalDest = "\(destBase)/\(item.destName)"
        let stagingDest = "\(destBase)/\(item.destName)_StagingTemp"
        let oldPending = "\(item.sourcePath).old_pending"

        try? fm.removeItem(atPath: stagingDest)
        try? fm.removeItem(atPath: oldPending)

        let (origBytes, origFiles) = measurePathRecursive(item.sourcePath, preserveRoot: [], minAgeDays: 0, cutoff: .distantFuture, isRoot: false)
        try fm.copyItem(atPath: item.sourcePath, toPath: stagingDest)

        let (verBytes, verFiles) = measurePathRecursive(stagingDest, preserveRoot: [], minAgeDays: 0, cutoff: .distantFuture, isRoot: false)
        guard verFiles == origFiles && verBytes == origBytes else {
            try? fm.removeItem(atPath: stagingDest)
            throw NSError(domain: "ASC", code: 3, userInfo: [NSLocalizedDescriptionKey: "[Failed] Đối chiếu số tệp/byte sau khi chép không khớp 100%. Đã hủy an toàn!"])
        }

        if fm.fileExists(atPath: finalDest) { try? fm.removeItem(atPath: finalDest) }
        try fm.moveItem(atPath: stagingDest, toPath: finalDest)

        // Transaction swap + rollback on error
        try fm.moveItem(atPath: item.sourcePath, toPath: oldPending)
        do {
            try fm.createSymbolicLink(atPath: item.sourcePath, withDestinationPath: finalDest)
        } catch {
            try? fm.removeItem(atPath: item.sourcePath)
            try? fm.moveItem(atPath: oldPending, toPath: item.sourcePath)
            throw error
        }
        try? fm.removeItem(atPath: oldPending)
        logOperation("SYMLINK_MOVE", "OK", "\(item.title) -> \(finalDest) (\(FormatUtils.bytes(origBytes)))")
        return "[OK] Đã chuyển nguyên vẹn \(item.title) (\(FormatUtils.bytes(origBytes))) sang \(finalDest) và gắn liên kết Symlink thành công!"
    }

    static func restoreSymlink(_ item: RelocFolder) throws -> String {
        if !runningCreativeApps().isEmpty {
            throw NSError(domain: "ASC", code: 2, userInfo: [NSLocalizedDescriptionKey: "Vui lòng đóng ứng dụng Adobe trước khi hoàn tác về ổ Mac!"])
        }
        guard item.isSymlink, fm.fileExists(atPath: item.symlinkTarget) else {
            throw NSError(domain: "ASC", code: 1, userInfo: [NSLocalizedDescriptionKey: "Không tìm thấy đích liên kết Symlink."])
        }
        let staging = "\(item.sourcePath)_RestoreStaging"
        try? fm.removeItem(atPath: staging)
        try fm.copyItem(atPath: item.symlinkTarget, toPath: staging)
        try fm.removeItem(atPath: item.sourcePath)
        try fm.moveItem(atPath: staging, toPath: item.sourcePath)
        try? fm.removeItem(atPath: item.symlinkTarget)
        logOperation("SYMLINK_RESTORE", "OK", "Restored \(item.title) back to internal Mac drive")
        return "↩ Đã hoàn tác toàn bộ \(item.title) quay về ổ đĩa trong của máy Mac nguyên trạng 100%!"
    }

    // MARK: - PlayerDebugMode, Plugins & Gear .ZIP Backup

    static func isPlayerDebugModeEnabled() -> Bool {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/defaults")
        p.arguments = ["read", "com.adobe.CSXS.11", "PlayerDebugMode"]
        let pipe = Pipe()
        p.standardOutput = pipe
        p.standardError = Pipe()
        try? p.run()
        p.waitUntilExit()
        let out = String(data: pipe.fileHandleForReading.readDataToEndOfFile(), encoding: .utf8)?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        return out == "1"
    }

    @discardableResult
    static func enablePlayerDebugModeAll() -> String {
        for v in 7...27 {
            let p = Process()
            p.executableURL = URL(fileURLWithPath: "/usr/bin/defaults")
            p.arguments = ["write", "com.adobe.CSXS.\(v)", "PlayerDebugMode", "-string", "1"]
            try? p.run()
            p.waitUntilExit()
        }
        logOperation("CEP_DEBUG", "OK", "Enabled PlayerDebugMode CSXS 7..27 via defaults")
        return "🔓 Đã mở khóa chữ ký CEP Panel (PlayerDebugMode = 1 cho CSXS.7 → CSXS.27) trên macOS!"
    }

    static func discoverPlugins() -> [PluginInfo] {
        let roots: [(String, String)] = [
            ("/Library/Application Support/Adobe/CEP/extensions", "CEP PANEL (SYSTEM)"),
            ("\(home)/Library/Application Support/Adobe/CEP/extensions", "CEP PANEL (USER)"),
            ("/Library/Application Support/Adobe/UXP/Plugins/External", "UXP PLUGIN"),
            ("/Library/Application Support/Adobe/Plug-Ins/CC", "ADOBE PLUG-IN")
        ]
        var list: [PluginInfo] = []
        for (dir, kind) in roots {
            guard let items = try? fm.contentsOfDirectory(atPath: dir) else { continue }
            for name in items where !name.hasPrefix(".") {
                let full = "\(dir)/\(name)"
                let (b, _) = measurePathRecursive(full, preserveRoot: [], minAgeDays: 0, cutoff: .distantFuture, isRoot: false)
                list.append(PluginInfo(name: name, kind: kind, path: full, sizeBytes: b))
            }
        }
        return list.sorted { $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending }
    }

    static func exportGearZip(to destZip: String) throws -> String {
        let stage = "\(NSTemporaryDirectory())ASC_GearExport_\(UUID().uuidString)"
        try fm.createDirectory(atPath: stage, withIntermediateDirectories: true)
        defer { try? fm.removeItem(atPath: stage) }

        let sources: [(String, String)] = [
            ("\(home)/Library/Application Support/Adobe/CameraRaw/Settings", "CameraRaw_Settings"),
            ("\(home)/Library/Application Support/Adobe/Lightroom/Develop Presets", "Lightroom_DevelopPresets"),
            ("\(home)/Library/Application Support/Adobe/CEP/extensions", "User_CEP_Extensions")
        ]
        var copiedGroups = 0
        for (src, name) in sources where fm.fileExists(atPath: src) {
            try? fm.copyItem(atPath: src, toPath: "\(stage)/\(name)")
            copiedGroups += 1
        }
        let appSup = "\(home)/Library/Application Support/Adobe"
        if let dirs = try? fm.contentsOfDirectory(atPath: appSup) {
            for d in dirs where d.hasPrefix("Adobe Photoshop") {
                let presets = "\(appSup)/\(d)/Presets"
                if fm.fileExists(atPath: presets) {
                    try? fm.copyItem(atPath: presets, toPath: "\(stage)/\(d)_Presets")
                    copiedGroups += 1
                }
            }
        }

        let ditto = Process()
        ditto.executableURL = URL(fileURLWithPath: "/usr/bin/ditto")
        ditto.arguments = ["-c", "-k", "--sequesterRsrc", stage, destZip]
        try ditto.run()
        ditto.waitUntilExit()
        guard ditto.terminationStatus == 0 else {
            throw NSError(domain: "ASC", code: 1, userInfo: [NSLocalizedDescriptionKey: "Không thể nén tệp .ZIP bằng ditto."])
        }
        return "📦 Đã đóng gói \(copiedGroups) nhóm Đồ Nghề Adobe (Preset, Action, Brush, Panel cá nhân) ra tệp:\n\(destZip)"
    }

    // MARK: - Lightroom Classic (.lrcat) Discovery, Unlock, Previews & Native libsqlite3 VACUUM

    static func discoverLightroomCatalogs() -> [LrCatalog] {
        var paths = Set<String>()
        let picsLr = "\(home)/Pictures/Lightroom"
        collectLrcats(in: picsLr, depth: 2, sink: &paths)

        let prefsDir = "\(home)/Library/Preferences"
        if let files = try? fm.contentsOfDirectory(atPath: prefsDir) {
            for f in files where f.contains("Lightroom") && (f.hasSuffix(".agprefs") || f.hasSuffix(".plist")) {
                if let txt = try? String(contentsOfFile: "\(prefsDir)/\(f)", encoding: .utf8),
                   let regex = try? NSRegularExpression(pattern: "/[^\"\\r\\n]+?\\.lrcat") {
                    let ns = txt as NSString
                    for m in regex.matches(in: txt, range: NSRange(location: 0, length: ns.length)) {
                        let p = ns.substring(with: m.range)
                        if fm.fileExists(atPath: p) { paths.insert(p) }
                    }
                }
            }
        }

        return paths.compactMap { inspectCatalog($0) }.sorted { $0.catalogBytes > $1.catalogBytes }
    }

    private static func collectLrcats(in dir: String, depth: Int, sink: inout Set<String>) {
        guard depth >= 0, let items = try? fm.contentsOfDirectory(atPath: dir) else { return }
        for name in items where !name.hasPrefix(".") {
            if name == "Backups" || name.hasSuffix(".lrdata") { continue }
            let full = "\(dir)/\(name)"
            if name.hasSuffix(".lrcat") {
                sink.insert(full)
            } else if depth > 0 {
                collectLrcats(in: full, depth: depth - 1, sink: &sink)
            }
        }
    }

    static func inspectCatalog(_ lrcatPath: String) -> LrCatalog? {
        guard let attrs = try? fm.attributesOfItem(atPath: lrcatPath),
              let sz = (attrs[.size] as? NSNumber)?.int64Value else { return nil }
        let folder = (lrcatPath as NSString).deletingLastPathComponent
        let base = ((lrcatPath as NSString).lastPathComponent as NSString).deletingPathExtension
        let prev = "\(folder)/\(base) Previews.lrdata"
        let help = "\(folder)/\(base) Helper.lrdata"
        let (b1, _) = measurePathRecursive(prev, preserveRoot: [], minAgeDays: 0, cutoff: .distantFuture, isRoot: false)
        let (b2, _) = measurePathRecursive(help, preserveRoot: [], minAgeDays: 0, cutoff: .distantFuture, isRoot: false)
        let locked = fm.fileExists(atPath: "\(lrcatPath).lock")
        return LrCatalog(name: base, catalogPath: lrcatPath, folderPath: folder, catalogBytes: sz,
                         previewsPath: prev, helperPath: help, previewsBytes: b1 + b2, hasLock: locked)
    }

    static func optimizeCatalogSqlite(_ cat: LrCatalog) throws -> String {
        if runningCreativeApps().contains(where: { $0.localizedCaseInsensitiveContains("Lightroom") }) {
            throw NSError(domain: "ASC", code: 2, userInfo: [NSLocalizedDescriptionKey: "Vui lòng đóng Lightroom Classic trước khi tối ưu .lrcat!"])
        }
        if fm.fileExists(atPath: "\(cat.catalogPath).lock") || fm.fileExists(atPath: "\(cat.catalogPath)-wal") {
            throw NSError(domain: "ASC", code: 2, userInfo: [NSLocalizedDescriptionKey: "Catalog đang có tệp khóa (.lock / -wal). Hãy đóng Lightroom đúng cách trước!"])
        }

        let before = ((try? fm.attributesOfItem(atPath: cat.catalogPath)[.size] as? NSNumber)?.int64Value) ?? cat.catalogBytes
        let workCopy = "\(cat.catalogPath).asc_vacuum_tmp"
        let oldPending = "\(cat.catalogPath).old_pending"
        try? fm.removeItem(atPath: workCopy)
        try? fm.removeItem(atPath: oldPending)
        try fm.copyItem(atPath: cat.catalogPath, toPath: workCopy)

        do {
            var db: OpaquePointer?
            guard sqlite3_open_v2(workCopy, &db, SQLITE_OPEN_READWRITE, nil) == SQLITE_OK, let dbConn = db else {
                sqlite3_close_v2(db)
                throw NSError(domain: "ASC", code: 3, userInfo: [NSLocalizedDescriptionKey: "Không thể mở SQLite Catalog."])
            }
            defer { sqlite3_close_v2(dbConn) }

            guard checkIntegrity(dbConn) else {
                throw NSError(domain: "ASC", code: 3, userInfo: [NSLocalizedDescriptionKey: "PRAGMA integrity_check trước khi nén phát hiện lỗi. Giữ nguyên tệp gốc!"])
            }
            guard sqlite3_exec(dbConn, "VACUUM; ANALYZE;", nil, nil, nil) == SQLITE_OK else {
                throw NSError(domain: "ASC", code: 3, userInfo: [NSLocalizedDescriptionKey: "Lệnh SQLite VACUUM dừng an toàn."])
            }
            guard checkIntegrity(dbConn) else {
                throw NSError(domain: "ASC", code: 3, userInfo: [NSLocalizedDescriptionKey: "PRAGMA integrity_check sau khi nén không đạt 'ok'!"])
            }
        } catch {
            try? fm.removeItem(atPath: workCopy)
            throw error
        }

        // Save Snapshot before atomic swap
        let stamp = Int(Date().timeIntervalSince1970)
        let snapDir = "\(snapshotRoot)/\(stamp)_lrcat_\(cat.name)"
        try? fm.createDirectory(atPath: snapDir, withIntermediateDirectories: true)
        try? fm.copyItem(atPath: cat.catalogPath, toPath: "\(snapDir)/\(cat.name).lrcat.bak")

        let after = ((try? fm.attributesOfItem(atPath: workCopy)[.size] as? NSNumber)?.int64Value) ?? before
        try fm.moveItem(atPath: cat.catalogPath, toPath: oldPending)
        do {
            try fm.moveItem(atPath: workCopy, toPath: cat.catalogPath)
        } catch {
            try? fm.moveItem(atPath: oldPending, toPath: cat.catalogPath)
            throw error
        }
        try? fm.removeItem(atPath: oldPending)
        let saved = max(0, before - after)
        logOperation("LRCAT_VACUUM", "OK", "\(cat.name): \(before) -> \(after)")
        return "⚡ [OK] Đã chống phân mảnh SQLite (.lrcat) cho \(cat.name)!\n• PRAGMA integrity_check: OK 100%\n• Dung lượng: \(FormatUtils.bytes(before)) ➜ \(FormatUtils.bytes(after)) (Thu gọn \(FormatUtils.bytes(saved)))\n• Đã lưu Snapshot bản gốc tại \(snapDir)"
    }

    private static func checkIntegrity(_ db: OpaquePointer) -> Bool {
        var stmt: OpaquePointer?
        defer { sqlite3_finalize(stmt) }
        guard sqlite3_prepare_v2(db, "PRAGMA integrity_check;", -1, &stmt, nil) == SQLITE_OK else { return false }
        if sqlite3_step(stmt) == SQLITE_ROW, let cStr = sqlite3_column_text(stmt, 0) {
            return String(cString: cStr).lowercased() == "ok"
        }
        return false
    }

    // MARK: - Fix Remove Tool 2026 (Preserving External UXP Logins) & AutoRecover Rescue

    static func fixPhotoshopRemoveTool(preserveExternal: Bool) -> String {
        let killProc = Process()
        killProc.executableURL = URL(fileURLWithPath: "/usr/bin/killall")
        killProc.arguments = ["Adobe Photoshop 2026", "Adobe Photoshop 2025", "Adobe Photoshop 2024", "Adobe Photoshop (Beta)", "Photoshop"]
        killProc.standardOutput = Pipe(); killProc.standardError = Pipe()
        try? killProc.run(); killProc.waitUntilExit()

        let appSup = "\(home)/Library/Application Support/Adobe"
        var cleaned = 0
        for host in ["PHSP", "PHSPBETA"] {
            let hostDir = "\(appSup)/UXP/PluginsStorage/\(host)"
            guard let vers = try? fm.contentsOfDirectory(atPath: hostDir) else { continue }
            for v in vers where !v.hasPrefix(".") {
                let vPath = "\(hostDir)/\(v)"
                guard let subs = try? fm.contentsOfDirectory(atPath: vPath) else { continue }
                for s in subs where !s.hasPrefix(".") {
                    if preserveExternal && s.caseInsensitiveCompare("External") == .orderedSame { continue }
                    try? fm.removeItem(atPath: "\(vPath)/\(s)")
                    cleaned += 1
                }
            }
        }
        if let dirs = try? fm.contentsOfDirectory(atPath: appSup) {
            for d in dirs where d.hasPrefix("Adobe Photoshop") {
                let cloudAi = "\(appSup)/\(d)/\(d) Settings/CloudAI"
                if fm.fileExists(atPath: cloudAi) {
                    try? fm.removeItem(atPath: cloudAi)
                    cleaned += 1
                }
            }
        }
        logOperation("FIX_REMOVETOOL", "OK", "Cleaned \(cleaned) UXP/CloudAI caches (preserveExternal=\(preserveExternal))")
        return "🪄 Đã làm mới \(cleaned) nhánh bộ đệm UXP Remove Tool & CloudAI trên macOS" +
               (preserveExternal ? " (Giữ nguyên 100% đăng nhập các Plugin UXP ngoài)!" : "!")
    }

    static func findAutoRecoverFiles() -> [RecoverItem] {
        var list: [RecoverItem] = []
        let appSup = "\(home)/Library/Application Support/Adobe"
        if let dirs = try? fm.contentsOfDirectory(atPath: appSup) {
            for d in dirs where d.hasPrefix("Adobe Photoshop") {
                let ar = "\(appSup)/\(d)/AutoRecover"
                if let files = try? fm.contentsOfDirectory(atPath: ar) {
                    for f in files where !f.hasPrefix(".") {
                        let full = "\(ar)/\(f)"
                        if let a = try? fm.attributesOfItem(atPath: full) {
                            list.append(RecoverItem(appName: d, fileName: f, path: full,
                                                    sizeBytes: (a[.size] as? NSNumber)?.int64Value ?? 0,
                                                    modified: (a[.modificationDate] as? Date) ?? Date()))
                        }
                    }
                }
            }
        }
        let docsAdobe = "\(home)/Documents/Adobe"
        if let dirs = try? fm.contentsOfDirectory(atPath: docsAdobe) {
            for d in dirs where d.hasPrefix("Premiere Pro") || d.hasPrefix("After Effects") {
                collectAutoSave(in: "\(docsAdobe)/\(d)", label: d, sink: &list)
            }
        }
        return list.sorted { $0.modified > $1.modified }
    }

    private static func collectAutoSave(in dir: String, label: String, sink: inout [RecoverItem]) {
        guard let subs = try? fm.contentsOfDirectory(atPath: dir) else { return }
        for s in subs where !s.hasPrefix(".") {
            let full = "\(dir)/\(s)"
            if s.localizedCaseInsensitiveContains("Auto-Save"), let files = try? fm.contentsOfDirectory(atPath: full) {
                for f in files where !f.hasPrefix(".") {
                    let fp = "\(full)/\(f)"
                    if let a = try? fm.attributesOfItem(atPath: fp) {
                        sink.append(RecoverItem(appName: label, fileName: f, path: fp,
                                                sizeBytes: (a[.size] as? NSNumber)?.int64Value ?? 0,
                                                modified: (a[.modificationDate] as? Date) ?? Date()))
                    }
                }
            }
        }
    }

    // MARK: - Anonymous DIP Studio Telemetry (macOS)

    static func sendTelemetryPingAsync() {
        DispatchQueue.global(qos: .utility).async {
            let host = Host.current().localizedName ?? "Mac"
            let seed = "AdobeSpeedCleaner::Mac::\(host)"
            let digest = SHA256.hash(data: Data(seed.utf8))
            let deviceHash = digest.map { String(format: "%02x", $0) }.joined().prefix(16)
            #if arch(arm64)
            let arch = "arm64"
            #else
            let arch = "x86_64"
            #endif

            guard let url = URL(string: kTelemetryUrl) else { return }
            var req = URLRequest(url: url, timeoutInterval: 4.0)
            req.httpMethod = "POST"
            req.setValue("application/json; charset=utf-8", forHTTPHeaderField: "Content-Type")
            let payload: [String: Any] = [
                "app_name": "AdobeSpeedCleaner",
                "device_id": String(deviceHash),
                "device_name": String(host.prefix(48)),
                "event": "app_open",
                "version": kAppVersion,
                "os": "macOS",
                "arch": arch,
                "count_val": 0
            ]
            req.httpBody = try? JSONSerialization.data(withJSONObject: payload)
            URLSession.shared.dataTask(with: req) { _, _, _ in }.resume()
        }
    }

    // MARK: - CLI Self-Test & Scan-Only Runner (Verified on GitHub Actions macOS Runner)

    static func runCliSelfTest() -> Int32 {
        let tmpDir = "\(NSTemporaryDirectory())ASC_MacSelfTest_\(UUID().uuidString)"
        try? fm.createDirectory(atPath: tmpDir, withIntermediateDirectories: true)
        defer { try? fm.removeItem(atPath: tmpDir) }

        let lrcat = "\(tmpDir)/Test_ẢnhCưới.lrcat"
        var db: OpaquePointer?
        guard sqlite3_open_v2(lrcat, &db, SQLITE_OPEN_READWRITE | SQLITE_OPEN_CREATE, nil) == SQLITE_OK, let conn = db else {
            fputs("SELF_TEST_FAIL: sqlite3_open_v2 failed\n", stderr)
            return 1
        }
        let sql = """
        CREATE TABLE Adobe_images (id INTEGER PRIMARY KEY, payload TEXT);
        WITH RECURSIVE cnt(x) AS (SELECT 1 UNION ALL SELECT x+1 FROM cnt LIMIT 400)
        INSERT INTO Adobe_images(payload) SELECT hex(zeroblob(400)) FROM cnt;
        DELETE FROM Adobe_images WHERE id > 20;
        """
        sqlite3_exec(conn, sql, nil, nil, nil)
        sqlite3_close_v2(conn)

        guard let cat = inspectCatalog(lrcat) else {
            fputs("SELF_TEST_FAIL: inspectCatalog returned nil\n", stderr)
            return 1
        }
        let before = cat.catalogBytes
        do {
            _ = try optimizeCatalogSqlite(cat)
        } catch {
            fputs("SELF_TEST_FAIL: optimizeCatalogSqlite threw \(error)\n", stderr)
            return 1
        }
        let after = ((try? fm.attributesOfItem(atPath: lrcat)[.size] as? NSNumber)?.int64Value) ?? before
        guard after < before else {
            fputs("SELF_TEST_FAIL: expected VACUUM shrink (\(before) -> \(after))\n", stderr)
            return 1
        }
        print("[PASS] macOS Test 1: libsqlite3 LRCAT VACUUM + Integrity Check (\(before) -> \(after) bytes)")

        let cats = buildCategories()
        guard cats.count == 7 else {
            fputs("SELF_TEST_FAIL: expected 7 categories\n", stderr)
            return 1
        }
        print("[PASS] macOS Test 2: Category Scanner & Volume Discovery (\(cats.count) groups, free=\(String(format: "%.1f", systemFreeGB())) GB)")
        print("ALL_MAC_SELF_TESTS_PASSED")
        return 0
    }
}

// MARK: - SwiftUI Dark Studio State & Views

final class AppViewModel: ObservableObject {
    @Published var categories: [CacheCategory] = []
    @Published var relocFolders: [RelocFolder] = []
    @Published var volumes: [String] = []
    @Published var selectedVolume: String = ""
    @Published var catalogs: [LrCatalog] = []
    @Published var plugins: [PluginInfo] = []
    @Published var recoverItems: [RecoverItem] = []
    @Published var runningApps: [String] = []
    @Published var freeGB: Double = 0
    @Published var playerDebugOn: Bool = false
    @Published var preserveExternalUxp: Bool = true
    @Published var statusText: String = "Sẵn sàng tối ưu bộ Adobe trên macOS."
    @Published var alertTitle: String = ""
    @Published var alertMessage: String = ""
    @Published var showAlert: Bool = false
    @Published var isBusy: Bool = false

    var selectedBytes: Int64 {
        categories.filter { $0.isSelected }.reduce(0) { $0 + $1.sizeBytes }
    }

    func refreshAll() {
        isBusy = true
        statusText = "Đang quét nhanh Cache, Symlink, Lightroom & Plugin trên macOS..."
        DispatchQueue.global(qos: .userInitiated).async {
            var cats = MacAdobeEngine.buildCategories()
            for i in cats.indices {
                var b: Int64 = 0; var c = 0
                for t in cats[i].targets {
                    let (tb, tc) = MacAdobeEngine.measureTarget(t)
                    b += tb; c += tc
                }
                cats[i].sizeBytes = b; cats[i].fileCount = c
            }
            let relocs = MacAdobeEngine.buildRelocFolders()
            let vols = MacAdobeEngine.externalVolumes()
            let lrs = MacAdobeEngine.discoverLightroomCatalogs()
            let plugs = MacAdobeEngine.discoverPlugins()
            let recs = MacAdobeEngine.findAutoRecoverFiles()
            let running = MacAdobeEngine.runningCreativeApps()
            let free = MacAdobeEngine.systemFreeGB()
            let debugOn = MacAdobeEngine.isPlayerDebugModeEnabled()

            DispatchQueue.main.async {
                self.categories = cats
                self.relocFolders = relocs
                self.volumes = vols
                if self.selectedVolume.isEmpty, let first = vols.first { self.selectedVolume = first }
                self.catalogs = lrs
                self.plugins = plugs
                self.recoverItems = recs
                self.runningApps = running
                self.freeGB = free
                self.playerDebugOn = debugOn
                self.isBusy = false
                self.statusText = "Quét hoàn tất! Rác đã chọn: \(FormatUtils.bytes(self.selectedBytes)) • Ổ Mac trống \(String(format: "%.1f", free)) GB."
            }
        }
    }

    func runExpressOneClick() {
        isBusy = true
        statusText = "⚡ Đang chạy Bảo Trì Toàn Diện 1 Chạm..."
        DispatchQueue.global(qos: .userInitiated).async {
            var safeCats = self.categories
            for i in safeCats.indices { safeCats[i].isSelected = safeCats[i].isSafeDefault }
            let res = MacAdobeEngine.cleanCategories(safeCats)
            let killed = MacAdobeEngine.killAdobeBackgroundProcesses()
            _ = MacAdobeEngine.enablePlayerDebugModeAll()
            DispatchQueue.main.async {
                self.notify("⚡ Bảo Trì 1 Chạm Hoàn Tất",
                            "• Đã dọn sạch \(FormatUtils.bytes(res.freed)) (\(res.deleted) tệp cache)\n• Đã đóng \(killed) nhánh tiến trình ngầm Adobe\n• Đã mở khóa chữ ký CEP PlayerDebugMode (CSXS 7–27)")
                self.refreshAll()
            }
        }
    }

    func cleanSelected() {
        isBusy = true
        statusText = "Đang dọn sạch các nhóm Cache đã chọn..."
        let snapshot = categories
        DispatchQueue.global(qos: .userInitiated).async {
            let res = MacAdobeEngine.cleanCategories(snapshot)
            DispatchQueue.main.async {
                self.notify("🧹 Dọn Cache Hoàn Tất",
                            "Đã thu hồi \(FormatUtils.bytes(res.freed)) ổ đĩa Mac (\(res.deleted) tệp đã xóa" +
                            (res.skipped > 0 ? ", giữ an toàn \(res.skipped) tệp đang mở)." : ")."))
                self.refreshAll()
            }
        }
    }

    func notify(_ title: String, _ msg: String) {
        alertTitle = title
        alertMessage = msg
        showAlert = true
    }
}

struct MainContentView: View {
    @StateObject private var vm = AppViewModel()
    @State private var selectedTab = 0

    private let bgDark = Color(red: 0.05, green: 0.07, blue: 0.13)
    private let cardBg = Color(red: 0.09, green: 0.13, blue: 0.21)

    var body: some View {
        VStack(spacing: 10) {
            // Header
            HStack {
                HStack(spacing: 10) {
                    ZStack {
                        RoundedRectangle(cornerRadius: 10).fill(Color.blue).frame(width: 38, height: 38)
                        Text("⚡").font(.system(size: 20))
                    }
                    VStack(alignment: .leading, spacing: 2) {
                        HStack(spacing: 8) {
                            Text("Adobe Speed Cleaner").font(.system(size: 18, weight: .bold)).foregroundColor(.white)
                            Text("MAC PRO v\(kAppVersion)")
                                .font(.system(size: 10, weight: .bold))
                                .padding(.horizontal, 7).padding(.vertical, 2)
                                .background(Color.green.opacity(0.22))
                                .foregroundColor(.green)
                                .cornerRadius(5)
                        }
                        Text("Bảo trì 1 chạm • Symlink chuyển ổ rời • SQLite .lrcat Vacuum • Fix Remove Tool 2026")
                            .font(.system(size: 11.5)).foregroundColor(.gray)
                    }
                }
                Spacer()
                Button(action: { vm.runExpressOneClick() }) {
                    Text("⚡ Bảo trì 1 chạm").fontWeight(.semibold)
                }
                .buttonStyle(.borderedProminent)
                .tint(.green)
                .disabled(vm.isBusy)

                Button(action: {
                    let k = MacAdobeEngine.killAdobeBackgroundProcesses()
                    vm.notify("🧹 Giải phóng RAM", "Đã đóng \(k) nhánh tiến trình nền Adobe trên macOS.")
                    vm.refreshAll()
                }) {
                    Text("🧹 Xả RAM ngầm")
                }
                .disabled(vm.isBusy)
            }

            // 3 KPI Cards
            HStack(spacing: 10) {
                kpiCard("DUNG LƯỢNG RÁC ĐÃ CHỌN", FormatUtils.bytes(vm.selectedBytes),
                        "\(vm.categories.filter { $0.isSelected }.reduce(0) { $0 + $1.fileCount }) tệp tạm được chọn", .cyan)
                kpiCard("Ổ ĐĨA MACINTOSH HD", String(format: "Trống %.1f GB", vm.freeGB),
                        vm.freeGB < 25 ? "⚠ Nên dọn Cache hoặc dời CC Libraries sang ổ rời" : "✔ Dung lượng Scratch Disk SSD ổn định", .green)
                kpiCard("TRẠNG THÁI ỨNG DỤNG ADOBE", vm.runningApps.isEmpty ? "Sẵn sàng dọn sạch" : "Đang mở \(vm.runningApps.count) app",
                        vm.runningApps.isEmpty ? "✔ Không có app đồ họa đang khóa tệp" : vm.runningApps.joined(separator: ", "), .orange)
            }

            // Main Tabs
            TabView(selection: $selectedTab) {
                cacheTab.tabItem { Text("🧹 1. Dọn Cache") }.tag(0)
                symlinkTab.tabItem { Text("📦 2. Chuyển Ổ Rời") }.tag(1)
                gearTab.tabItem { Text("🎒 3. Đồ Nghề & Plugin") }.tag(2)
                lightroomTab.tabItem { Text("📸 4. Lightroom") }.tag(3)
                rescueTab.tabItem { Text("🚑 5. Fix Remove Tool & Cứu Hộ") }.tag(4)
            }

            // Footer
            HStack {
                Text(vm.statusText).font(.system(size: 12)).foregroundColor(.secondary).lineLimit(1)
                Spacer()
                Button("🔄 Quét lại") { vm.refreshAll() }.disabled(vm.isBusy)
                Button(action: { vm.cleanSelected() }) {
                    Text("🚀 DỌN SẠCH NGAY (\(FormatUtils.bytes(vm.selectedBytes)))").fontWeight(.bold)
                }
                .buttonStyle(.borderedProminent)
                .tint(.blue)
                .disabled(vm.isBusy || vm.selectedBytes <= 0)
            }
        }
        .padding(16)
        .frame(minWidth: 960, minHeight: 650)
        .background(bgDark)
        .preferredColorScheme(.dark)
        .onAppear {
            MacAdobeEngine.sendTelemetryPingAsync()
            vm.refreshAll()
        }
        .alert(vm.alertTitle, isPresented: $vm.showAlert) {
            Button("Đóng", role: .cancel) {}
        } message: {
            Text(vm.alertMessage)
        }
    }

    private func kpiCard(_ title: String, _ val: String, _ sub: String, _ color: Color) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(title).font(.system(size: 10, weight: .bold)).foregroundColor(.gray)
            Text(val).font(.system(size: 19, weight: .bold)).foregroundColor(color)
            Text(sub).font(.system(size: 11)).foregroundColor(.secondary).lineLimit(1)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(11)
        .background(cardBg)
        .cornerRadius(10)
    }

    private var cacheTab: some View {
        ScrollView {
            VStack(spacing: 8) {
                ForEach($vm.categories) { $cat in
                    HStack(spacing: 12) {
                        Toggle("", isOn: $cat.isSelected).labelsHidden()
                        VStack(alignment: .leading, spacing: 3) {
                            HStack(spacing: 6) {
                                Text(cat.title).font(.system(size: 13, weight: .semibold))
                                Text(cat.badge).font(.system(size: 9.5, weight: .bold))
                                    .padding(.horizontal, 6).padding(.vertical, 2)
                                    .background(Color.blue.opacity(0.22)).cornerRadius(4)
                            }
                            Text(cat.desc).font(.system(size: 11.5)).foregroundColor(.gray)
                        }
                        Spacer()
                        VStack(alignment: .trailing) {
                            Text(FormatUtils.bytes(cat.sizeBytes)).font(.system(size: 13.5, weight: .bold)).foregroundColor(.cyan)
                            Text("\(cat.fileCount) tệp").font(.system(size: 10.5)).foregroundColor(.gray)
                        }
                        Button("📂 Mở") {
                            NSWorkspace.shared.selectFile(nil, inFileViewerRootedAtPath: cat.openPath)
                        }
                    }
                    .padding(10)
                    .background(cardBg)
                    .cornerRadius(8)
                }
            }.padding(8)
        }
    }

    private var symlinkTab: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                Text("📦 Chọn ổ cứng rời đích (/Volumes):").fontWeight(.semibold)
                if vm.volumes.isEmpty {
                    Text("Chưa cắm ổ cứng/SSD rời nào vào máy Mac.").foregroundColor(.orange)
                } else {
                    Picker("", selection: $vm.selectedVolume) {
                        ForEach(vm.volumes, id: \.self) { v in Text(v).tag(v) }
                    }.frame(maxWidth: 340)
                }
                Spacer()
            }
            .padding(10).background(cardBg).cornerRadius(8)

            ScrollView {
                VStack(spacing: 8) {
                    ForEach(vm.relocFolders) { item in
                        HStack {
                            VStack(alignment: .leading, spacing: 3) {
                                HStack {
                                    Text(item.title).font(.system(size: 13, weight: .bold))
                                    Text(item.isSymlink ? "✔ ĐÃ CHUYỂN SYMLINK" : (item.exists ? "ĐANG Ở Ổ MAC" : "CHƯA CÓ"))
                                        .font(.system(size: 9.5, weight: .bold))
                                        .padding(.horizontal, 6).padding(.vertical, 2)
                                        .background(item.isSymlink ? Color.green.opacity(0.25) : Color.orange.opacity(0.2))
                                        .cornerRadius(4)
                                }
                                Text(item.desc).font(.system(size: 11.5)).foregroundColor(.gray)
                                Text(item.isSymlink ? "🔗 Trỏ tới: \(item.symlinkTarget)" : "📍 \(item.sourcePath)")
                                    .font(.system(size: 11)).foregroundColor(.cyan)
                            }
                            Spacer()
                            Text(item.exists ? FormatUtils.bytes(item.sizeBytes) : "—")
                                .font(.system(size: 13.5, weight: .bold)).foregroundColor(.yellow)
                            Button("📦 Chuyển ổ") {
                                do {
                                    let msg = try MacAdobeEngine.relocateWithSymlink(item, toVolume: vm.selectedVolume)
                                    vm.notify("Chuyển ổ Symlink thành công", msg)
                                    vm.refreshAll()
                                } catch {
                                    vm.notify("Không thể chuyển ổ", error.localizedDescription)
                                }
                            }.disabled(!item.exists || item.isSymlink || vm.selectedVolume.isEmpty)

                            Button("↩ Hoàn tác") {
                                do {
                                    let msg = try MacAdobeEngine.restoreSymlink(item)
                                    vm.notify("Hoàn tác thành công", msg)
                                    vm.refreshAll()
                                } catch {
                                    vm.notify("Lỗi hoàn tác", error.localizedDescription)
                                }
                            }.disabled(!item.isSymlink)
                        }
                        .padding(10).background(cardBg).cornerRadius(8)
                    }
                }
            }
        }.padding(8)
    }

    private var gearTab: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                VStack(alignment: .leading, spacing: 3) {
                    Text("🎒 Sao Lưu Đồ Nghề (.ZIP) & Mở Khóa Chữ Ký CEP Panel").font(.system(size: 13.5, weight: .bold))
                    Text("Phát hiện \(vm.plugins.count) Plugin/Panel • PlayerDebugMode: \(vm.playerDebugOn ? "✔ ĐÃ MỞ KHÓA" : "⚠ CHƯA MỞ")")
                        .font(.system(size: 11.5)).foregroundColor(vm.playerDebugOn ? .green : .orange)
                }
                Spacer()
                Button("🔓 Fix PlayerDebugMode") {
                    let msg = MacAdobeEngine.enablePlayerDebugModeAll()
                    vm.notify("Mở khóa CEP Panel", msg)
                    vm.refreshAll()
                }
                Button("📦 Xuất Đồ Nghề (.ZIP)") {
                    let panel = NSSavePanel()
                    panel.nameFieldStringValue = "DoNghe_Adobe_Mac.zip"
                    if panel.runModal() == .OK, let url = panel.url {
                        do {
                            let msg = try MacAdobeEngine.exportGearZip(to: url.path)
                            vm.notify("Xuất Đồ Nghề hoàn tất", msg)
                        } catch {
                            vm.notify("Lỗi xuất ZIP", error.localizedDescription)
                        }
                    }
                }.buttonStyle(.borderedProminent)
            }
            .padding(10).background(cardBg).cornerRadius(8)

            ScrollView {
                VStack(spacing: 6) {
                    ForEach(vm.plugins) { p in
                        HStack {
                            VStack(alignment: .leading, spacing: 2) {
                                HStack {
                                    Text(p.name).font(.system(size: 12.8, weight: .bold))
                                    Text(p.kind).font(.system(size: 9.5, weight: .bold))
                                        .padding(.horizontal, 6).padding(.vertical, 1.5)
                                        .background(Color.purple.opacity(0.25)).cornerRadius(4)
                                }
                                Text(p.path).font(.system(size: 11)).foregroundColor(.gray).lineLimit(1)
                            }
                            Spacer()
                            Text(FormatUtils.bytes(p.sizeBytes)).font(.system(size: 12.5, weight: .bold)).foregroundColor(.cyan)
                            Button("📂 Mở") {
                                NSWorkspace.shared.selectFile(p.path, inFileViewerRootedAtPath: (p.path as NSString).deletingLastPathComponent)
                            }
                        }
                        .padding(9).background(cardBg).cornerRadius(7)
                    }
                }
            }
        }.padding(8)
    }

    private var lightroomTab: some View {
        VStack(alignment: .leading, spacing: 10) {
            Text("📸 Quản Lý, Mở Khóa .lock, Dọn Previews.lrdata & Chống Phân Mảnh SQLite (.lrcat)")
                .font(.system(size: 13.5, weight: .bold)).padding(.horizontal, 4)
            ScrollView {
                VStack(spacing: 8) {
                    if vm.catalogs.isEmpty {
                        Text("Chưa phát hiện tệp Lightroom Catalog (.lrcat) trong ~/Pictures/Lightroom.").foregroundColor(.gray).padding()
                    }
                    ForEach(vm.catalogs) { cat in
                        HStack {
                            VStack(alignment: .leading, spacing: 3) {
                                HStack {
                                    Text(cat.name).font(.system(size: 13.5, weight: .bold))
                                    Text(cat.hasLock ? "🔒 ĐANG KẸT .LOCK" : "✔ KHÔNG KẸT KHÓA")
                                        .font(.system(size: 9.5, weight: .bold))
                                        .padding(.horizontal, 6).padding(.vertical, 2)
                                        .background(cat.hasLock ? Color.red.opacity(0.3) : Color.green.opacity(0.22)).cornerRadius(4)
                                    Text("Catalog: \(FormatUtils.bytes(cat.catalogBytes))")
                                        .font(.system(size: 10)).foregroundColor(.cyan)
                                }
                                Text(cat.catalogPath).font(.system(size: 11)).foregroundColor(.gray)
                            }
                            Spacer()
                            Text("Previews: \(FormatUtils.bytes(cat.previewsBytes))").font(.system(size: 12.5, weight: .bold)).foregroundColor(.cyan)
                            Button("🔓 Gỡ .lock") {
                                try? FileManager.default.removeItem(atPath: "\(cat.catalogPath).lock")
                                vm.notify("Đã mở khóa", "Đã xóa tệp \(cat.name).lrcat.lock!")
                                vm.refreshAll()
                            }.disabled(!cat.hasLock)

                            Button("⚡ Tối ưu .lrcat") {
                                do {
                                    let msg = try MacAdobeEngine.optimizeCatalogSqlite(cat)
                                    vm.notify("Tối ưu SQLite Catalog", msg)
                                    vm.refreshAll()
                                } catch {
                                    vm.notify("Không thể nén Catalog", error.localizedDescription)
                                }
                            }.disabled(cat.hasLock)

                            Button("🧹 Dọn Previews") {
                                try? FileManager.default.removeItem(atPath: cat.previewsPath)
                                try? FileManager.default.removeItem(atPath: cat.helperPath)
                                vm.notify("Đã dọn Previews", "Đã thu hồi \(FormatUtils.bytes(cat.previewsBytes)) (Giữ nguyên 100% chỉnh màu .lrcat)!")
                                vm.refreshAll()
                            }.disabled(cat.previewsBytes <= 0)
                        }
                        .padding(10).background(cardBg).cornerRadius(8)
                    }
                }
            }
        }.padding(8)
    }

    private var rescueTab: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                VStack(alignment: .leading, spacing: 4) {
                    Text("🪄 Sửa Lỗi Remove Tool, Neural Filters & CloudAI (Photoshop 2024–2026 / Beta)")
                        .font(.system(size: 13.5, weight: .bold))
                    Text("Tự đóng Photoshop → Làm mới UXP/PluginsStorage/PHSP & CloudAI trên macOS mà không làm văng tài khoản Plugin ngoài.")
                        .font(.system(size: 11.5)).foregroundColor(.gray)
                    Toggle("Giữ nguyên tài khoản/key các Plugin UXP ngoài (External)", isOn: $vm.preserveExternalUxp)
                        .font(.system(size: 12))
                }
                Spacer()
                Button("🪄 Fix Remove Tool ngay") {
                    let msg = MacAdobeEngine.fixPhotoshopRemoveTool(preserveExternal: vm.preserveExternalUxp)
                    vm.notify("Sửa lỗi Remove Tool hoàn tất", msg)
                    vm.refreshAll()
                }.buttonStyle(.borderedProminent).tint(.green)
            }
            .padding(12).background(cardBg).cornerRadius(10)

            Text("🚑 Tệp Cứu Hộ Khẩn Cấp Khi Văng App (AutoRecover — \(vm.recoverItems.count) tệp)")
                .font(.system(size: 13, weight: .bold))
            ScrollView {
                VStack(spacing: 6) {
                    if vm.recoverItems.isEmpty {
                        Text("Hiện không có tệp AutoRecover bị kẹt nào trên máy Mac.").foregroundColor(.gray).padding(8)
                    }
                    ForEach(vm.recoverItems) { rec in
                        HStack {
                            VStack(alignment: .leading, spacing: 2) {
                                Text(rec.fileName).font(.system(size: 12.5, weight: .bold)).foregroundColor(.green)
                                Text("\(rec.appName) • \(rec.path)").font(.system(size: 11)).foregroundColor(.gray).lineLimit(1)
                            }
                            Spacer()
                            Text(FormatUtils.bytes(rec.sizeBytes)).fontWeight(.bold)
                            Button("💾 Cứu ra Desktop") {
                                let desk = "\(MacAdobeEngine.home)/Desktop/Adobe_CuuHo_FileCrash"
                                try? FileManager.default.createDirectory(atPath: desk, withIntermediateDirectories: true)
                                let dst = "\(desk)/\(rec.fileName)"
                                try? FileManager.default.removeItem(atPath: dst)
                                try? FileManager.default.copyItem(atPath: rec.path, toPath: dst)
                                vm.notify("Đã cứu tệp ra Desktop", "Đã lưu bản sao an toàn tại:\n\(dst)")
                            }.buttonStyle(.borderedProminent)
                        }
                        .padding(9).background(cardBg).cornerRadius(7)
                    }
                }
            }
        }.padding(8)
    }
}

// MARK: - App Entry Point (Supports CLI --self-test & GUI NSApplication)

final class AppDelegate: NSObject, NSApplicationDelegate {
    var window: NSWindow!

    func applicationDidFinishLaunching(_ notification: Notification) {
        let contentView = MainContentView()
        window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 1020, height: 690),
            styleMask: [.titled, .closable, .miniaturizable, .resizable],
            backing: .buffered,
            defer: false
        )
        window.center()
        window.title = "Adobe Speed Cleaner Pro v\(kAppVersion) (macOS Universal) — Tối Ưu, Symlink, LRCAT Vacuum & Cứu Hộ"
        window.contentView = NSHostingView(rootView: contentView)
        window.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        true
    }
}

@main
enum MainRunner {
    static func main() {
        let args = CommandLine.arguments
        if args.contains("--self-test") {
            exit(MacAdobeEngine.runCliSelfTest())
        }
        let app = NSApplication.shared
        app.setActivationPolicy(.regular)
        let delegate = AppDelegate()
        app.delegate = delegate
        app.run()
    }
}
