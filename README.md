# ⚡ Adobe Speed Cleaner Pro v2.9.0 (Windows & macOS) — Bảo Trì 1 Chạm, SQLite LRCAT Vacuum, Safe Patch & Cứu Hộ Adobe

> 🌐 **Trang web giới thiệu & tải nhanh (Dễ chia sẻ):** **[https://hoangdiep99.github.io/adobe-speed-cleaner/](https://hoangdiep99.github.io/adobe-speed-cleaner/)**

[![Phiên bản mới nhất](https://img.shields.io/github/v/release/hoangdiep99/adobe-speed-cleaner?label=Phi%C3%AAn%20b%E1%BA%A3n&color=2563eb&style=for-the-badge&logo=github)](https://github.com/hoangdiep99/adobe-speed-cleaner/releases/latest)
[![Tổng lượt tải](https://img.shields.io/github/downloads/hoangdiep99/adobe-speed-cleaner/total?label=T%E1%BB%95ng%20l%C6%B0%E1%BB%A3t%20t%E1%BA%A3i&color=16a34a&style=for-the-badge&logo=windows)](https://github.com/hoangdiep99/adobe-speed-cleaner/releases)
[![Native C# .NET](https://img.shields.io/badge/Build-100%25%20Native%20C%23%20WPF%20(csc.exe)-059669?style=for-the-badge)](https://github.com/hoangdiep99/adobe-speed-cleaner)

**Adobe Speed Cleaner Pro v2.9.0** là trung tâm tiện ích mã nguồn mở Tiếng Việt siêu nhẹ hỗ trợ cả **Windows 10/11** (`406 KB` thuần **Native C# WPF**) và **macOS 12+ Apple Silicon M1–M4 & Intel** (thuần **Native SwiftUI `.dmg`**) dành cho anh em nhiếp ảnh, thiết kế và dựng phim dùng bộ Adobe.

---

## 📥 Tải Xuống Nhanh (Windows & macOS — GitHub Releases)

| Nền tảng | Tệp cài đặt | Đặc điểm kỹ thuật | Link tải trực tiếp |
| :--- | :--- | :--- | :---: |
| 🪟 **Windows 10/11** | **`AdobeSpeedCleaner.exe`** (`406 KB`) | Giao diện **WPF Dark Studio 6 Tab** Tiếng Việt + Bảo trì 1 chạm, SQLite `.lrcat` Vacuum, Safe Config Patcher + Snapshot, Junction & Auto-Update. | [**⬇️ Tải bản Windows (`.exe`)**](https://github.com/hoangdiep99/adobe-speed-cleaner/releases/latest/download/AdobeSpeedCleaner.exe) |
| 🍎 **macOS (M1–M4 & Intel)** | **`AdobeSpeedCleaner_Mac.dmg`** *(Universal)* | Giao diện **Native SwiftUI Dark Studio** thuần macOS + Bảo trì 1 chạm, chuyển ổ Symlink (`/Volumes`), SQLite `.lrcat` Vacuum, Fix Remove Tool & Xuất Đồ nghề `.ZIP`. | [**⬇️ Tải bản macOS (`.dmg`)**](https://github.com/hoangdiep99/adobe-speed-cleaner/releases/latest/download/AdobeSpeedCleaner_Mac.dmg) |
| 💻 **Windows CLI / KTV** | **`AdobeSpeedCleaner_CLI.exe`** (`406 KB`) | Bản dòng lệnh hỗ trợ `--scan-only`, `--auto-clean`, `--dry-run`, `--snapshot-dir`, `--self-test` với Exit Code chuẩn (`0 / 2 / 3`). | [**⬇️ Tải bản CLI**](https://github.com/hoangdiep99/adobe-speed-cleaner/releases/latest/download/AdobeSpeedCleaner_CLI.exe) |
| 🔐 **Chữ ký băm** | **`SHA256SUMS.txt`** | Danh sách mã băm `SHA-256` tự động sinh cho cả Windows `.exe` và macOS `.dmg`. | [**⬇️ Xem `SHA256SUMS.txt`**](https://github.com/hoangdiep99/adobe-speed-cleaner/releases/latest/download/SHA256SUMS.txt) |

> 🍎 **Hướng dẫn mở lần đầu trên macOS:** Sau khi kéo `Adobe Speed Cleaner.app` vào thư mục `Applications`, nếu macOS Gatekeeper hỏi xác nhận, bạn chỉ cần chuột phải vào file `Mo_Khoa_Lan_Dau_(Neu_Mac_Bao_Chan).command` có sẵn trong `.dmg` chọn **Open** (hoặc chạy Terminal: `xattr -cr "/Applications/Adobe Speed Cleaner.app"`).

---

## 🌟 Điểm Mới Đột Phá Trên Bản `v2.8.0`

0. **⚡ Nút "Bảo Trì 1 Chạm" (One-Click Express) + Chống Phân Mảnh `.lrcat` & Quét Render Đa Ổ Đĩa**:
   - **⚡ Bảo trì 1 chạm** ngay trên thanh Header & Khay hệ thống: Chạy trọn gói dọn 7 nhóm Cache chuẩn + xả RAM tiến trình ngầm Adobe + Safe Patch cấu hình lệch (kèm Snapshot) + mở khóa `PlayerDebugMode` trong 1 giây.
   - **📸 Chống phân mảnh SQLite `.lrcat` (`VACUUM + ANALYZE`) ở Tab 4**: Gọi trực tiếp thư viện gốc `winsqlite3.dll` của Windows 10/11 trên bản sao nháp, kiểm tra `PRAGMA integrity_check` trước & sau khi nén và tự lưu Snapshot tệp `.lrcat` gốc trước khi tráo đổi.
   - **🎬 Quét Rác Render Dự Án Cũ (`> 30 ngày`) Trên Mọi Ổ Đĩa (`C:`, `D:`, `E:...`)**: Phát hiện các thư mục `Adobe Premiere Pro Preview Files` và `After Effects Disk Cache` nằm quên trên các ổ lưu Job cũ (mặc định bỏ tích an toàn).

1. **Snapshot `manifest.json` & Hoàn Tác Độc Lập Từng Cờ Cấu Hình (`%LocalAppData%\AdobeSpeedCleaner\Snapshots\<timestamp>\`)**:
   - Mọi thao tác sửa `MachinePrefs.psp`, `.agprefs`, `PSUserConfig.txt`, `MemoryUsage64`, `Media Cache` hay `UsageCC` đều tự động lưu bản chụp kèm `manifest.json` (mã băm `SHA-256` gốc + giá trị Registry cũ).
   - Hỗ trợ nút **`↩ Hoàn tác mục này`** ngay trên từng dòng cấu hình mà không kéo theo reset toàn bộ Workspace hay Preset.
2. **Safe Config Patcher (Kiểm Chứng Schema — Không Ghi Mù)**:
   - Tự động kiểm chứng chữ ký Adobe ActionDescriptor, tính duy nhất của token và miền giá trị byte (`0x00`/`0x01`) trước khi sửa nhị phân. Nếu phiên bản Adobe mới đổi cấu trúc lệch Schema, công cụ tự động chuyển sang **`🔒 READ-ONLY • KHÁC SCHEMA`** thay vì ghi đè sai offset.
3. **Pre-flight Lock Check (`rstrtmgr.dll`) & Transaction Junction Có Rollback**:
   - Quét trực tiếp Windows Restart Manager (`rstrtmgr.dll`) để chỉ đích danh tiến trình đang giữ khóa (`Photoshop.exe`, `Bridge.exe`, `Adobe Desktop Service`, `CCXProcess`...) trước khi chạy `mklink /J`.
   - Quy trình Transaction: *Copy sang `_StagingTemp` -> Đối chiếu khớp 100% số tệp, byte & mã băm `SHA-256` -> Đổi tên gốc thành `*.old_pending` -> Tạo Junction -> Lỗi ở bất kỳ bước nào tự động Rollback nguyên trạng ổ `C:`*.
   - Tách bạch rõ trạng thái báo cáo **`OK`**, **`Skipped (Đang khóa)`**, **`Failed`** kèm tệp nhật ký `%LocalAppData%\AdobeSpeedCleaner\Logs\operations.log`.
4. **Tách Bạch Quyền `[User]` / `[Admin]`, Chế Độ Service Theo Phiên & Auto-Update Fail-Closed**:
   - Gắn nhãn rõ `[User]` (không cần Admin) và `[Admin]` (hỏi UAC) ngay trên từng nút bấm.
   - Bổ sung chế độ **`⏸ Tạm dừng theo phiên [Admin]`** (khuyên dùng để không ảnh hưởng cập nhật/đồng bộ Creative Cloud) và nút **`↩ Khôi phục [Admin]`** 1 chạm bên cạnh chế độ khóa cố định `AGSService`/`AGMService`.
   - Auto-Update tải trực tiếp `SHA256SUMS.txt` từ GitHub Release để đối chiếu `SHA-256` + kiểm tra cấu trúc PE/Authenticode và tráo đổi **Atomic sau khi ứng dụng thoát** (nếu thiếu hoặc lệch hash tự động hủy ngay).

---

## 💻 Tham Số Dòng Lệnh (CLI Dành Cho Kỹ Thuật Viên)

```powershell
# 1. Quét báo cáo tổng thể (Điểm Smart Config, Cache, Junction, 30+ Plugins, Lightroom, Phần cứng)
.\dist\AdobeSpeedCleaner_CLI.exe --scan-only

# 2. Chạy thử mô phỏng dọn dẹp (Dry-Run: Báo cáo chi tiết nhưng KHÔNG xóa bất kỳ tệp nào)
.\dist\AdobeSpeedCleaner_CLI.exe --auto-clean --dry-run

# 3. Tự động dọn & chỉ định thư mục lưu Snapshot tùy chỉnh
.\dist\AdobeSpeedCleaner_CLI.exe --auto-clean-if-idle --snapshot-dir "D:\Studio_Backups\ASC_Snapshots"

# 4. Đối chiếu mã băm SHA-256 trong script triển khai (Exit 0 = Khớp, Exit 3 = Lệch Hash)
.\dist\AdobeSpeedCleaner_CLI.exe --verify-sha256 .\dist\AdobeSpeedCleaner.exe 202ec2070a8dcc4fc445ea9f3fa34f44ddbcac3d901a94ba9b030030d44919aa

# 5. Chạy bộ Unit Self-Test kiểm chứng Snapshot/Revert, SafeBinaryPatcher & PE Verifier
.\dist\AdobeSpeedCleaner_CLI.exe --self-test
```

- **Mã thoát chuẩn (Standard Exit Codes):** `0` = Thành công hoàn toàn (`OK`), `1` = Lỗi cú pháp/lỗi chung, `2` = Có tệp đang bị khóa hoặc tạm hoãn (`Locked / Partial`), `3` = Lệch mã băm xác thực (`SHA-256 Mismatch`).

---

## 🛠️ Tự Biên Dịch Từ Mã Nguồn (Tự Động Sinh `SHA256SUMS.txt`)

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1
```
