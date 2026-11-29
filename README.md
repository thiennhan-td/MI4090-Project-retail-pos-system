# Hệ thống Quản lý Cửa hàng Bán lẻ POS (MI4090)

Bài tập lớn học phần **Lập trình hướng đối tượng (MI4090)** — Nhóm 02 sinh viên.

## Chạy Chặng 3

Cần .NET 8 SDK, SQL Server 2017 trở lên và PowerShell 7.2+. Script reset dùng `sqlcmd` ODBC. Chạy trên một database demo riêng.

```powershell
pwsh -File Database/03_ResetDatabase.ps1 -Server 'localhost\SQLEXPRESS' -PrepareLogin
$env:ConnectionStrings__RetailCorePos = 'Server=localhost\SQLEXPRESS;Database=RetailCorePosDemo;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
dotnet run --project src/Pos.Web
```

Chọn mật khẩu ở lời nhắc ẩn cho `quanly`, `kho`, `thungan1` và `thungan2`. Seed giữ các tài khoản ở trạng thái chưa nhận mật khẩu nếu bỏ `-PrepareLogin`. Script tạo schema, nạp 235 bản ghi mẫu và áp dụng migration trước khi đưa database mới vào sử dụng. Dừng Web ở cả hai máy trước khi dùng `-Replace` để thay dữ liệu của một database POS demo sẵn có.

Khi dùng `-Replace`, script chuyển user có login SQL Server, thành viên vai trò và quyền đã cấp ở cấp database, schema, đối tượng hoặc cột sang database mới trước khi đổi tên. Chạy bằng tài khoản quản trị có thể đọc cấu hình quyền đầy đủ và chuyển quyền sở hữu database. Nếu gặp quyền hoặc tài khoản không thể chuyển, script dừng và giữ database cũ để quản trị viên kiểm tra.

### Hai máy dùng chung SQL Server

1. Trên máy của bạn trong nhóm giữ database, cài **SQL Server Express Database Engine** và dùng SSMS hoặc `sqlcmd` để quản lý. Máy chạy Web chỉ cần .NET. [Tải SQL Server Express](https://www.microsoft.com/en-us/sql-server/sql-server-downloads) · [Cài SSMS](https://learn.microsoft.com/en-us/ssms/install/install)
2. Trong SQL Server Configuration Manager, bật TCP/IP, chọn một cổng TCP cố định cho instance và khởi động lại dịch vụ. Ví dụ cấu hình cổng `14330`. Giới hạn rule firewall cho mạng Private hoặc VPN và địa chỉ máy trong nhóm. Tránh chuyển tiếp cổng SQL ra Internet. [Hướng dẫn kết nối từ máy khác](https://learn.microsoft.com/en-us/sql/relational-databases/lesson-2-connecting-from-another-computer)
3. Chạy script tạo `RetailCorePosDemo` một lần trên máy chủ. Cấu hình ứng dụng trên cả hai máy trỏ đến cùng đích `Server=tcp:IP_MAY_CHU,14330;Database=RetailCorePosDemo`. Trên máy khách, kiểm tra đường truyền với `Test-NetConnection IP_MAY_CHU -Port 14330` trước khi chạy app.
4. Dùng Windows Authentication nếu tài khoản máy khách được máy chủ SQL xác thực. Với hai máy không cùng miền, quản trị viên có thể bật SQL Server Authentication (Mixed Mode) và cấp login riêng giới hạn vào database POS. Đặt chuỗi kết nối trong biến môi trường `ConnectionStrings__RetailCorePos` của tiến trình chạy Web. Dùng tên máy khớp chứng chỉ và cấu hình `Encrypt=True;TrustServerCertificate=False` khi có chứng chỉ được tin cậy. Cấu hình tự ký trong ví dụ localhost dành cho môi trường phát triển.

### Kiểm thử

```powershell
dotnet build RetailCorePos.sln
dotnet test RetailCorePos.sln --no-build
node --test tests/Frontend/return-recovery.test.mjs
# Trong phiên có POS_TEST_SQL trỏ tới SQL Server kiểm thử
dotnet test tests/Pos.Tests/Pos.Tests.csproj --no-build --filter Category=SqlServer
```

`POS_TEST_SQL` cần login có quyền tạo và xóa database do chính bộ test tạo. Mỗi ca dùng database tên ngẫu nhiên, nạp seed từ script gốc và dọn database sau khi chạy. Khi thiếu biến môi trường, các ca SQL hiện là skipped. Giữ `POS_TEST_SQL` trên instance thử nghiệm hoặc đăng nhập riêng có quyền tạo database thử nghiệm.

### Tài liệu bảo vệ

- [Slide bảo vệ](docs/defense/RetailCorePOS-Chang3.pptx)
- [Video trình chiếu 4 phút](docs/defense/RetailCorePOS-Chang3.mp4)
- [Kịch bản trình bày, luyện debug và mở rộng GoF](docs/defense/Kich_ban_bao_ve.md)

## 1. Phạm vi hệ thống
- Hệ thống POS cho **01 cửa hàng bán lẻ** gồm quầy thu ngân và kho hàng.
- **03 vai trò RBAC:** `Thu ngân`, `Nhân viên kho`, `Quản lý` (truy quyền qua `TaiKhoan → VaiTro → QuyenVaiTro → Quyen`).
- **Phạm vi loại trừ:** Không quản lý khách hàng thành viên, không bán đa kênh ngoài cửa hàng.
- **Giảng viên xác nhận miễn:** DFD và đặc tả Use Case.

## 2. Phân công dọc 02 phân hệ (TV1 ↔ TV2)
| Thành viên | Phân hệ phụ trách | Nhánh BFD chính | Thực thể ERD chính |
|---|---|---|---|
| **TV1** | **Quầy** *(Bán hàng, Trả hàng, Ca & Sổ quỹ)* | `F3`, `F4`, `F7`, `F8.2`, `F8.4`, phối hợp `F8.1` | `HoaDon`, `DongBan`, `ThanhToanBan`, `PhieuTra`, `DongTra`, `KhoanHoan`, `CaBan`, `PhieuThuChi` |
| **TV2** | **Kho & Hệ thống** *(Quản trị, Danh mục, Nhập, Kiểm kho, Thẻ kho)* | `F1`, `F2`, `F5`, `F6`, `F8.3`, `F8.5`, chủ trì `F8.1` | `TaiKhoan`, `VaiTro`, `QuyenVaiTro`, `Quyen`, `NhomHang`, `MatHang`, `NhaCungCap`, `PhieuNhap`, `DongNhap`, `TraNhaCungCap`, `PhieuKiem`, `DongKiem`, `BienDongKho` |

## 3. Cấu trúc thư mục tài liệu (`docs/`)

```text
docs/
├── references/                          # Tài liệu tham khảo & Checklist môn học
│   ├── Checklist_BTL_HTTTQL_v2026.xlsx  # Phiếu đánh giá gốc của giảng viên (MI4090)
│   └── Checklist_BTL_HTTTQL_2026.md     # Bản tóm tắt tiêu chí checklist
├── survey/                              # Hồ sơ khảo sát hiện trạng (KiotViet)
│   ├── Khao_sat_he_thong_ban_le_KiotViet.md
│   ├── BFD-POS-KiotViet.html
│   ├── KiotViet_Bieu_mau_Giao_dien_POS.zip
│   └── KiotViet_Bao_cao_thong_ke.zip
├── analysis/                            # Hồ sơ phân tích hệ thống (Đã chốt 100%)
│   ├── BFD_POS_TinhChinh.png            # Sơ đồ BFD bản chốt (8 nhóm / 31 chức năng)
│   ├── BFD_POS_TinhChinh.html
│   ├── BFD-POS-31.png
│   ├── Dac-ta-chuc-nang-POS-31.docx     # Đặc tả 31 chức năng đồng bộ QĐ01–QĐ06
│   ├── Bao-cao-ERD-POS.docx             # Báo cáo ERD 21 thực thể, thẻ kho & vòng đời
│   └── Quy-tac-nghiep-vu-va-RBAC-POS-da-chot.docx  # 12 QT, Ma trận RBAC 41 hàng, 5 kịch bản test dự kiến
├── design/                              # Hồ sơ thiết kế hệ thống & OOP (Đã chốt)
│   ├── So_do_ERD_POS.html               # Sơ đồ ERD 21 thực thể (6 sơ đồ cụm SVG)
│   ├── Mo_hinh_du_lieu_quan_he_POS.svg  # Mô hình dữ liệu quan hệ tổng 21 bảng
│   ├── Mo_hinh_quan_he_POS_vuong_goc.svg
│   ├── Tu_dien_du_lieu_POS.md           # Từ điển dữ liệu vật lý SQL Server (21 bảng, 124 cột)
│   ├── Bieu_mau_chung_tu_POS.html       # Biểu mẫu chứng từ bán, trả, nhập, kiểm kho, bàn giao
│   ├── Thiet_ke_kien_truc_va_OOP_POS.md # Kiến trúc 4 tầng, Package Diagram, Hợp đồng TV1–TV2, LSP & 4 mẫu GoF
│   ├── So_do_lop_UML_POS.html           # Sơ đồ lớp UML tổng (44 lớp/interface, đủ 6 quan hệ)
│   └── So_do_tuan_tu_va_trang_thai_POS.html # 46 sơ đồ Sequence (38) & State (8)
└── Bao_cao_tong_ket_phien_lam_viec.md   # Tổng kết tiến độ & danh mục đầu việc tiếp theo
```

## 4. Lộ trình tiếp theo
1. **Thiết kế kiến trúc tổng thể (C#):** Chốt Tech Stack, cấu trúc Solution (`src/`, `tests/`, `Database/`, `Resource/`), Package Diagram ≥3 tầng, Hợp đồng Interface Quầy ↔ Kho và ≥3 mẫu GoF (có điểm mở rộng Live OCP).
2. **Thiết kế chi tiết:** UML Class Diagram tổng (≥20 lớp), ≥4 Sequence/State, Script SQL 21 bảng + Seed ≥120 bản ghi + Bảng tính tay đối chiếu 5 báo cáo, Wireframe & Biểu mẫu.
3. **Cài đặt & Kiểm thử:** Triển khai C#, đạt ≥26 tests (≥18 Unit Test Mock chéo + ≥8 Integration Test) và đóng gói Clean-Room.
