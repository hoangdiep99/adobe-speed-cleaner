# ⚡ Adobe Speed Cleaner Pro v2.6.1 — Tự Đọc File Cấu Hình Bắt Lỗi, Sao Lưu Đồ Nghề & Cứu Hộ Adobe

> 🌐 **Trang web giới thiệu & tải nhanh (Dễ chia sẻ):** **[https://hoangdiep99.github.io/adobe-speed-cleaner/](https://hoangdiep99.github.io/adobe-speed-cleaner/)**

[![Phiên bản mới nhất](https://img.shields.io/github/v/release/hoangdiep99/adobe-speed-cleaner?label=Phi%C3%AAn%20b%E1%BA%A3n&color=2563eb&style=for-the-badge&logo=github)](https://github.com/hoangdiep99/adobe-speed-cleaner/releases/latest)
[![Tổng lượt tải](https://img.shields.io/github/downloads/hoangdiep99/adobe-speed-cleaner/total?label=T%E1%BB%95ng%20l%C6%B0%E1%BB%A3t%20t%E1%BA%A3i&color=16a34a&style=for-the-badge&logo=windows)](https://github.com/hoangdiep99/adobe-speed-cleaner/releases)
[![Native C# .NET](https://img.shields.io/badge/Build-100%25%20Native%20C%23%20WPF%20(csc.exe)-059669?style=for-the-badge)](https://github.com/hoangdiep99/adobe-speed-cleaner)

**Adobe Speed Cleaner Pro v2.6.1** là trung tâm tiện ích thông minh mã nguồn mở Tiếng Việt siêu nhẹ (`345 KB`, biên dịch thuần **Native C# WPF `.NET Framework`**, khởi động `< 0.2s`, không cần cài thêm thư viện, Entropy thấp sạch cảnh báo Antivirus) dành cho anh em nhiếp ảnh, thiết kế và dựng phim dùng bộ Adobe trên Windows 10/11.

---

## 📥 Tải Xuống Nhanh (GitHub Releases)

| Phiên bản | Đặc điểm kỹ thuật | Kích thước | Link tải trực tiếp |
| :--- | :--- | :---: | :---: |
| ⚡ **`AdobeSpeedCleaner.exe`** *(Khuyên dùng)* | Giao diện **WPF Dark Studio 6 Tab** Tiếng Việt + Smart Config Inspector, Sao lưu Đồ nghề, Fix Remove Tool, Trực Khay hệ thống & Tự động cập nhật GitHub. | `345 KB` | [**⬇️ Tải `AdobeSpeedCleaner.exe`**](https://github.com/hoangdiep99/adobe-speed-cleaner/releases/latest/download/AdobeSpeedCleaner.exe) |
| 💻 **`AdobeSpeedCleaner_CLI.exe`** *(Bản KTV / CLI)* | Bản dòng lệnh hỗ trợ `--scan-only`, `--auto-clean` và `--auto-clean-if-idle` dành cho kỹ thuật viên & tự động hóa. | `345 KB` | [**⬇️ Tải `AdobeSpeedCleaner_CLI.exe`**](https://github.com/hoangdiep99/adobe-speed-cleaner/releases/latest/download/AdobeSpeedCleaner_CLI.exe) |

> 🔐 **SHA-256 (`AdobeSpeedCleaner.exe` v2.6.1):** `bcda4c380fac72667dd69c96fb981525080df356abab9dff157e53b307e1bac5`

---

## 🌟 6 Tab Tính Năng Toàn Diện Trên Bản Pro Studio v2.6.1

### 🧹 Tab 1: Dọn 7 Nhóm Cache Đa Luồng + Biểu Đồ Trực Quan & Trực Khay Hệ Thống
- Dọn siêu tốc **7 nhóm Cache an toàn 100%**: Scratch Disk (`Photoshop Temp*`, `ai temp*`, `cr_sdk_*.tmp`), `Media Cache` Premiere/AE, `Camera Raw Cache2`, `CCX Welcome` Home Screen, Font Cache & CEP/WebView2, Bridge Cache và Crash/Logs.
- **📌 Chế độ Ẩn xuống Khay hệ thống (`0% CPU`)**: Tự động canh ổ Scratch Disk và bật cảnh báo nóng nếu ổ `C:` tụt dưới `15 GB` ngay giữa ca làm việc, kèm menu chuột phải **Dọn nóng / Bật Turbo / Fix Remove Tool**.

### 📦 Tab 2: Bảng Quản Lý Chuyển Ổ Đa Thư Mục (`Windows Junction mklink /J`)
- Di chuyển **4 thư mục "ngốn ổ C:" nặng nhất của Adobe** sang ổ đĩa phụ mà không mất một tệp nào: *Creative Cloud Libraries*, *Camera Raw AI ModelZoo*, *UXP PluginsStorage* và *Motion Graphics Templates (`.mogrt`)*.
- Tự nhận diện phần cứng `[NVMe SSD]` / `[SSD]` / `[HDD Cơ]` và hỗ trợ **`↩ Hoàn tác về C:`** 1 chạm.

### 🎒 Tab 3: Sao Lưu "Đồ Nghề" Adobe, Đồng Bộ Giữa 2 Bản PS & Quản Lý Plugin
- **📦 Xuất & Nạp trọn bộ Đồ Nghề (`.ZIP`)**: Đóng gói toàn bộ Preset màu Camera Raw & Lightroom, Actions, Brushes, Phím tắt, Workspace Photoshop, kho 3D LUTs và UXP/CEP Panels cá nhân để mang sang máy mới chỉ trong 1 nốt nhạc.
- **🔄 Đồng bộ 1 chạm giữa 2 phiên bản Photoshop** (VD: từ `Adobe Photoshop 2021` sang `Adobe Photoshop 2026`).
- **🔓 Mở khóa chữ ký CEP Panel (`PlayerDebugMode` từ `CSXS.7` đến `CSXS.27`)** 1 chạm + Liệt kê toàn bộ Plugin, CEP Panel, UXP & Filter `.8bf` đang cài trên máy kèm dung lượng và nút mở nhanh thư mục cài đặt.

### 📸 Tab 4: Bộ Công Cụ Chuyên Biệt Cho Lightroom Classic
- Tự động đọc cấu hình `.agprefs` liệt kê các Catalog `.lrcat` đang dùng, hỗ trợ **🔓 Mở khóa `.lrcat.lock`**, **🧹 Dọn `Previews.lrdata`** (giữ nguyên 100% màu `.lrcat` và AI Mask `.lrcat-data`), và **🗂 Giữ 3 bản Backup mới nhất**.

### 🚑 Tab 5: Đặc Trị Lỗi Remove Tool 2026, Cứu Hộ File Crash & Tinh Chỉnh Wacom
- **🪄 Sửa lỗi Remove Tool, Neural Filters & CloudAI (Photoshop 2024–2026 / Beta)**: Tự đóng PS → Làm mới `UXP\PluginsStorage\PHSP` & `Settings\CloudAI` + dọn `%TEMP%\*.tmp` mà **giữ nguyên tài khoản đăng nhập của các Plugin UXP ngoài (`External`)**, không cần chạy quyền Admin và tự mở lại Photoshop.
- **🖊️ Sửa lỗi trễ bút vẽ Wacom / Huion (`UseSystemStylus 0`)** & **🛡️ Khóa Services quét ngầm `AGSService` / `AGMService`**.
- **🛑 Buộc đóng riêng đúng ứng dụng Adobe đang bị treo (`Not Responding`)** mà không ảnh hưởng các app khác đang làm dở.
- **🚑 Cứu tệp `AutoRecover` khẩn cấp ra thẳng Desktop** khi Photoshop / Illustrator / Premiere / After Effects vừa bị văng ngang chưa kịp lưu.

### 🔬 Tab 6: Smart Config Inspector (Tự Đọc Cấu Hình Bắt Lỗi), Turbo Mode & Auto-Update
- **🔬 Smart Config Inspector (Chấm điểm cấu hình `0–100` & Tự động sửa 1 chạm)**:
  - Đọc trực tiếp file nhị phân `MachinePrefs.psp` của mọi bản Photoshop để phát hiện Scratch Disk trỏ nhầm vào ổ `HDD Cơ` hoặc GPU OpenGL/OpenCL bị tắt do lỗi `SnifferCrashes`.
  - Đọc & cân chỉnh tỷ lệ phân bổ RAM `MemoryUsage64` chuẩn vàng (`75%` với máy `32 GB RAM`).
  - Đọc trực tiếp `Lightroom Classic Preferences.agprefs`: kiểm tra ổ đĩa chứa `.lrcat` và tối ưu 1 chạm `useSmartPreviewsForDevelop = true` + Full GPU Compute/Export.
  - Kiểm tra đường dẫn `Media Cache` của Premiere/AE (dời 1 chạm sang SSD phụ) & tắt cờ theo dõi thao tác ngầm `Adobe UsageCC / Dunamis (optin = 0)`.
- Chẩn đoán GPU NVIDIA Driver, bản đồ `NVMe SSD` vs `HDD Cơ`, lập lịch tự động dọn ẩn Chủ Nhật hàng tuần + **✨ Tự động cập nhật bản mới 1 chạm từ GitHub Releases**.

---

## 🛠️ Tự Biên Dịch Từ Mã Nguồn (Build from Source)

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1
```
