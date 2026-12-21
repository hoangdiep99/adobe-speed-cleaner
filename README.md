# ⚡ Adobe Speed Cleaner Pro v2.0.0 — Dọn Cache, Chuyển Ổ Junction, Tối Ưu Lightroom & Chẩn Đoán Máy

> 🌐 **Trang web giới thiệu & tải nhanh (Dễ chia sẻ):** **[https://hoangdiep99.github.io/adobe-speed-cleaner/](https://hoangdiep99.github.io/adobe-speed-cleaner/)**

[![Phiên bản mới nhất](https://img.shields.io/github/v/release/hoangdiep99/adobe-speed-cleaner?label=Phi%C3%AAn%20b%E1%BA%A3n&color=2563eb&style=for-the-badge&logo=github)](https://github.com/hoangdiep99/adobe-speed-cleaner/releases/latest)
[![Tổng lượt tải](https://img.shields.io/github/downloads/hoangdiep99/adobe-speed-cleaner/total?label=T%E1%BB%95ng%20l%C6%B0%E1%BB%A3t%20t%E1%BA%A3i&color=16a34a&style=for-the-badge&logo=windows)](https://github.com/hoangdiep99/adobe-speed-cleaner/releases)
[![Native C# .NET](https://img.shields.io/badge/Build-100%25%20Native%20C%23%20WPF%20(csc.exe)-059669?style=for-the-badge)](https://github.com/hoangdiep99/adobe-speed-cleaner)

**Adobe Speed Cleaner Pro** là tiện ích mã nguồn mở Tiếng Việt siêu nhẹ (`208 KB`, biên dịch thuần **Native C# WPF `.NET Framework`**, khởi động `< 0.2s`, không cần cài thêm thư viện, Entropy thấp sạch cảnh báo Antivirus) dành cho anh em nhiếp ảnh, thiết kế và dựng phim dùng bộ Adobe trên Windows 10/11.

---

## 📥 Tải Xuống Nhanh (GitHub Releases)

| Phiên bản | Đặc điểm kỹ thuật | Kích thước | Link tải trực tiếp |
| :--- | :--- | :---: | :---: |
| ⚡ **`AdobeSpeedCleaner.exe`** *(Khuyên dùng)* | Giao diện **WPF Dark Studio 4 Tab** Tiếng Việt. Biên dịch thuần bằng `csc.exe`, mở ngay không cần cài đặt (Portable). | `208 KB` | [**⬇️ Tải `AdobeSpeedCleaner.exe`**](https://github.com/hoangdiep99/adobe-speed-cleaner/releases/latest/download/AdobeSpeedCleaner.exe) |
| 💻 **`AdobeSpeedCleaner_CLI.exe`** *(Bản KTV / CLI)* | Bản dòng lệnh hỗ trợ `--scan-only`, `--auto-clean` và `--auto-clean-if-idle` dành cho kỹ thuật viên & tự động hóa. | `207 KB` | [**⬇️ Tải `AdobeSpeedCleaner_CLI.exe`**](https://github.com/hoangdiep99/adobe-speed-cleaner/releases/latest/download/AdobeSpeedCleaner_CLI.exe) |

> 🔐 **SHA-256 (`AdobeSpeedCleaner.exe` v2.0.0):** `3d99d87c9102e3d7745b0ae515355ef9b35a70c5940893eb4b10b3102a603ee5`

---

## 🌟 4 Tab Tính Năng Chuyên Sâu Trên Bản Pro Studio v2.0

### 🧹 Tab 1: Dọn 7 Nhóm Cache Đa Luồng + Biểu Đồ Phân Bổ Trực Quan
- **Thanh biểu đồ màu trực quan** hiển thị tỷ lệ giữa *Cache & Rác tạm*, *Thư mục nặng ổ C: có thể chuyển ổ*, và *Dữ liệu đã chuyển sang ổ phụ*.
- Dọn siêu tốc **7 nhóm Cache an toàn 100%**:
  - File tạm Scratch Disk bị kẹt (`Photoshop Temp*`, `ai temp*`, `adobetmp*`, `cr_sdk_*.tmp`) trên `%TEMP%` và gốc mọi ổ đĩa.
  - `Media Cache`, `Peak Files`, `Analyzer Cache` (Premiere Pro, After Effects, Media Encoder).
  - `Camera Raw Cache / Cache2` & `Lightroom Caches`.
  - Cache Màn hình Chào & Khám phá (`CCX Welcome`: `discover_panel`, `learn`, `stock`, `data` — sửa lỗi mở màn hình Home Photoshop bị đơ quay vòng).
  - Cache Font chữ (`CT Font Cache`, `FontFeatureCache`), `cep_cache` & `WebView2 Cache` — khắc phục lỗi bấm công cụ viết chữ (`T`) bị khựng.
  - Cache ảnh thu nhỏ Adobe Bridge & Nhật ký lỗi / Crash Dumps (`%TEMP%\Adobe`, `PhotoshopCrashes`, `CRLogs`).
- **Cam kết giữ nguyên 100%** Preset màu (`Settings`), Action, Brush, Phím tắt, bộ AI Masking (`ModelZoo`) và thông tin đăng nhập Bản quyền.

### 📦 Tab 2: Bảng Quản Lý Chuyển Ổ Đa Thư Mục (`Windows Junction mklink /J`)
- Di chuyển **4 thư mục "ngốn ổ C:" nặng nhất của Adobe** sang ổ đĩa phụ mà không mất một tệp nào:
  1. **Kho tư liệu Creative Cloud Libraries** (`5–20+ GB`)
  2. **Bộ AI Masking & Denoise Camera Raw (`ModelZoo`)**
  3. **Dữ liệu mở rộng của UXP Plugins (`PluginsStorage`)**
  4. **Kho hiệu ứng Motion Graphics Templates (`.mogrt` Premiere / AE)**
- **Tự động nhận diện phần cứng ổ đĩa (`[NVMe SSD]` / `[SSD]` / `[HDD Cơ]`)**: Ưu tiên xếp ổ SSD phụ lên đầu và cảnh báo nếu người dùng chọn ổ HDD cơ cho thư mục AI Models / Plugins.
- **Cơ chế an toàn 4 lớp**: Kiểm tra khóa thư mục `1ms` trước khi chép → Sao chép `1:1` kèm thanh tiến độ thực → Đối chiếu khớp `100%` số tệp & byte → Gắn Junction `mklink /J` (có nút **`↩ Hoàn tác về C:`** 1 chạm).

### 📸 Tab 3: Bộ Công Cụ Chuyên Biệt Cho Lightroom Classic
- Tự động đọc cấu hình `.agprefs` của Lightroom để liệt kê các Catalog `.lrcat` đang dùng và gần đây (kèm nút **Quét thêm thư mục Job ảnh**).
- **🔓 Mở khóa `.lrcat.lock` 1 chạm**: Xử lý lỗi *"Catalog cannot be opened"* sau khi máy treo hoặc mất điện.
- **🧹 Dọn `Previews.lrdata` & `Helper.lrdata`**: Giải phóng hàng chục GB từ các bộ ảnh cũ mà vẫn giữ nguyên 100% chỉnh màu `.lrcat` và AI Mask `.lrcat-data`.
- **🗂 Tỉa gọn bản Backup cũ**: Tự động giữ lại `3` bản sao lưu Catalog mới nhất và xóa các bản cũ.

### 🩺 Tab 4: Chẩn Đoán Điểm Nghẽn Phần Cứng, Studio Turbo Mode & Tự Động Dọn
- **🩺 Chẩn đoán 4 hạng mục phần cứng**: GPU & phiên bản NVIDIA Driver, bản đồ phân vùng `NVMe SSD` vs `HDD Cơ` (cảnh báo tránh đặt Scratch Disk vào ổ cơ), tổng RAM & cấu hình `Windows Pagefile` (RAM ảo).
- **🚀 Nút Studio Turbo Mode**: 1 chạm đóng tiến trình Adobe ngầm, dọn nhanh `Temp\Adobe`, bật nguồn `High Performance`, và tùy chọn tạm dừng các Windows Services cập nhật ngầm của Adobe.
- **⏰ Tự động dọn Cache an toàn Chủ Nhật hàng tuần**: Tạo tác vụ chạy ẩn `100%` không hiện cửa sổ đen (`--auto-clean-if-idle`), tự động hoãn nếu phát hiện đang mở ứng dụng Adobe.
- **🔄 Reset Preferences An Toàn (Tự động nén Backup `.ZIP`)**: Sửa lỗi lag UI lâu ngày mà vẫn giữ nguyên Action, Brush, Preset, Workspace và Phím tắt.

---

## 🛠️ Tự Biên Dịch Từ Mã Nguồn (Build from Source)

Không cần cài Visual Studio — sử dụng trực tiếp trình biên dịch `csc.exe` có sẵn trên mọi máy Windows 10/11:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1
```

---

## 🤝 Bộ Công Cụ Cùng Hệ Sinh Thái DIP Studio
- 🛠️ **[Adobe Toolkit](https://hoangdiep99.github.io/adobe-toolkit/)** — Chẩn đoán hệ thống, sửa lỗi bản quyền/đăng nhập Adobe cứng đầu & gỡ cài đặt tận gốc.
