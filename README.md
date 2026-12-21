# ⚡ Adobe Speed Cleaner Pro v2.5.0 — Trung Tâm Tối Ưu, Đồ Nghề, Plugin & Cứu Hộ Adobe

> 🌐 **Trang web giới thiệu & tải nhanh (Dễ chia sẻ):** **[https://hoangdiep99.github.io/adobe-speed-cleaner/](https://hoangdiep99.github.io/adobe-speed-cleaner/)**

[![Phiên bản mới nhất](https://img.shields.io/github/v/release/hoangdiep99/adobe-speed-cleaner?label=Phi%C3%AAn%20b%E1%BA%A3n&color=2563eb&style=for-the-badge&logo=github)](https://github.com/hoangdiep99/adobe-speed-cleaner/releases/latest)
[![Tổng lượt tải](https://img.shields.io/github/downloads/hoangdiep99/adobe-speed-cleaner/total?label=T%E1%BB%95ng%20l%C6%B0%E1%BB%A3t%20t%E1%BA%A3i&color=16a34a&style=for-the-badge&logo=windows)](https://github.com/hoangdiep99/adobe-speed-cleaner/releases)
[![Native C# .NET](https://img.shields.io/badge/Build-100%25%20Native%20C%23%20WPF%20(csc.exe)-059669?style=for-the-badge)](https://github.com/hoangdiep99/adobe-speed-cleaner)

**Adobe Speed Cleaner Pro v2.5** là trung tâm tiện ích mã nguồn mở Tiếng Việt siêu nhẹ (`316 KB`, biên dịch thuần **Native C# WPF `.NET Framework`**, khởi động `< 0.2s`, không cần cài thêm thư viện, Entropy thấp sạch cảnh báo Antivirus) dành cho anh em nhiếp ảnh, thiết kế và dựng phim dùng bộ Adobe trên Windows 10/11.

---

## 📥 Tải Xuống Nhanh (GitHub Releases)

| Phiên bản | Đặc điểm kỹ thuật | Kích thước | Link tải trực tiếp |
| :--- | :--- | :---: | :---: |
| ⚡ **`AdobeSpeedCleaner.exe`** *(Khuyên dùng)* | Giao diện **WPF Dark Studio 6 Tab** Tiếng Việt + Trực Khay hệ thống & Tự động cập nhật 1 chạm từ GitHub. | `316 KB` | [**⬇️ Tải `AdobeSpeedCleaner.exe`**](https://github.com/hoangdiep99/adobe-speed-cleaner/releases/latest/download/AdobeSpeedCleaner.exe) |
| 💻 **`AdobeSpeedCleaner_CLI.exe`** *(Bản KTV / CLI)* | Bản dòng lệnh hỗ trợ `--scan-only`, `--auto-clean` và `--auto-clean-if-idle` dành cho kỹ thuật viên & tự động hóa. | `316 KB` | [**⬇️ Tải `AdobeSpeedCleaner_CLI.exe`**](https://github.com/hoangdiep99/adobe-speed-cleaner/releases/latest/download/AdobeSpeedCleaner_CLI.exe) |

> 🔐 **SHA-256 (`AdobeSpeedCleaner.exe` v2.5.0):** `0524744efc1a37cf16c8a4eb0589453f31ba865a9b1ca906e20f6e3e20bfc417`

---

## 🌟 6 Tab Tính Năng Toàn Diện Trên Bản Pro Studio v2.5

### 🧹 Tab 1: Dọn 7 Nhóm Cache Đa Luồng + Biểu Đồ Trực Quan & Trực Khay Hệ Thống
- Dọn siêu tốc **7 nhóm Cache an toàn 100%**: Scratch Disk (`Photoshop Temp*`, `ai temp*`, `cr_sdk_*.tmp`), `Media Cache` Premiere/AE, `Camera Raw Cache2`, `CCX Welcome` Home Screen, Font Cache & CEP/WebView2, Bridge Cache và Crash/Logs.
- **📌 Chế độ Ẩn xuống Khay hệ thống (`0% CPU`)**: Tự động canh ổ Scratch Disk và bật cảnh báo nóng nếu ổ `C:` tụt dưới `15 GB` ngay giữa ca làm việc, kèm menu chuột phải **Dọn nóng / Bật Turbo / Fix Remove Tool**.

### 📦 Tab 2: Bảng Quản Lý Chuyển Ổ Đa Thư Mục (`Windows Junction mklink /J`)
- Di chuyển **4 thư mục "ngốn ổ C:" nặng nhất của Adobe** sang ổ đĩa phụ mà không mất một tệp nào: *Creative Cloud Libraries*, *Camera Raw AI ModelZoo*, *UXP PluginsStorage* và *Motion Graphics Templates (`.mogrt`)*.
- Tự nhận diện phần cứng `[NVMe SSD]` / `[SSD]` / `[HDD Cơ]` và hỗ trợ **`↩ Hoàn tác về C:`** 1 chạm.

### 🎒 Tab 3: Sao Lưu / Đồng Bộ "Đồ Nghề" Adobe & Quản Lý Bật/Tắt Plugin
- **📦 Xuất & Nạp trọn bộ Đồ Nghề (`.ZIP`)**: Gom toàn bộ *Preset màu Camera Raw & Lightroom*, *Actions, Brushes, Phím tắt, Workspaces Photoshop*, *Kho màu 3D LUTs* và *UXP/CEP Panels cá nhân* ra 1 file `.ZIP` duy nhất để mang sang máy mới hoặc sau khi cài lại Win.
- **🔄 Đồng bộ 1 chạm giữa 2 phiên bản Photoshop**: Chép thẳng toàn bộ Action, Brush, Phím tắt từ bản cũ (VD: `Photoshop 2021`) sang bản mới (`Photoshop 2026` / `Beta`) trong 2 giây.
- **🧩 Bật / Tắt từng Plugin & Mở khóa `PlayerDebugMode` (`CSXS.7` → `CSXS.27`)**: Sửa triệt để lỗi *"Extension could not be loaded because it was not properly signed"* và tạm tắt bớt các Plugin ít dùng giúp Photoshop khởi động cực nhanh.

### 📸 Tab 4: Bộ Công Cụ Chuyên Biệt Cho Lightroom Classic
- Tự động đọc cấu hình `.agprefs` liệt kê các Catalog `.lrcat` đang dùng, hỗ trợ **🔓 Mở khóa `.lrcat.lock`**, **🧹 Dọn `Previews.lrdata`** (giữ nguyên 100% màu `.lrcat` và AI Mask `.lrcat-data`), và **🗂 Giữ 3 bản Backup mới nhất**.

### 🚑 Tab 5: Đặc Trị Lỗi Remove Tool 2026, Cứu Hộ File Crash & Tinh Chỉnh Wacom
- **🪄 Sửa lỗi Remove Tool, Neural Filters & CloudAI (Photoshop 2024–2026 / Beta)**: Tự đóng PS → Làm mới `UXP\PluginsStorage\PHSP` & `Settings\CloudAI` + dọn `%TEMP%\*.tmp` mà **giữ nguyên tài khoản đăng nhập của các Plugin UXP ngoài (`External`)**, không cần chạy quyền Admin và tự mở lại Photoshop.
- **🖊️ Sửa lỗi trễ bút vẽ Wacom / Huion (`UseSystemStylus 0`)** & **🛡️ Khóa Services quét ngầm `AGSService` / `AGMService`**.
- **🛑 Buộc đóng riêng đúng ứng dụng Adobe đang bị treo (`Not Responding`)** mà không ảnh hưởng các app khác đang làm dở.
- **🚑 Cứu tệp `AutoRecover` khẩn cấp ra thẳng Desktop** khi Photoshop / Illustrator / Premiere / After Effects vừa bị văng ngang chưa kịp lưu.

### 🩺 Tab 6: Chẩn Đoán Máy, Studio Turbo Mode, Tự Dọn Hàng Tuần & Auto-Update GitHub
- Chẩn đoán GPU NVIDIA Driver, bản đồ `NVMe SSD` vs `HDD Cơ`, RAM & `Pagefile`.
- Lập lịch tự động dọn ẩn Chủ Nhật hàng tuần (`--auto-clean-if-idle`) + Reset Preferences có nén Backup `.ZIP`.
- **✨ Tự động kiểm tra & cập nhật bản mới 1 chạm từ GitHub Releases** (có đối chiếu mã băm `SHA-256`).

---

## 🛠️ Tự Biên Dịch Từ Mã Nguồn (Build from Source)

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1
```
