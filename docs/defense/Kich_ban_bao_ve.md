# Kịch bản demo và bảo vệ Retail Core POS (Nhóm 23 – MI4090)

- **Video demo thực tế (`1280×720`, H.264, `03:19`, phụ đề tiếng Việt):** `docs/defense/RetailCorePOS-Chang3.mp4`
- **Phân công thực hiện:**
  - **TV1 — Nguyễn Thiện Nhân (202418956):** Phân hệ Quầy (`Pos.Counter` — `F3, F4, F7, F8.2, F8.4`, Strategy thanh toán).
  - **TV2 — Trương Tùng Dương (202418885):** Phân hệ Kho & Hệ thống (`Pos.Inventory` — `F1, F2, F5, F6, F8.3, F8.5`, Factory Method, Decorator, SQL Server 23 bảng 3NF).
- **Chuẩn bị trước khi chạy live:** Tái lập CSDL mẫu bằng `Database/03_ResetDatabase.ps1 -Server 'localhost\SQLEXPRESS' -PrepareLogin` (tùy chọn nạp thêm `Database/05_RichCatalogDemo.sql`), đặt biến môi trường `ConnectionStrings__RetailCorePos`, chạy `dotnet run --project src/Pos.Web`.

## 1. Kịch bản video demo thao tác thực tế (`03:19`, đúng Checklist 1.4)

| Thời gian | Vai trò / Phụ trách | Phân đoạn và thao tác thực tế trên giao diện Web | Tiêu chí Checklist đối chiếu |
| --- | --- | --- | --- |
| `0:00–0:07` | Mở đầu | Giới thiệu phạm vi một cửa hàng, kiến trúc 4 tầng, 2 phân hệ độc lập (`Pos.Counter` ↔ `Pos.Inventory`), 3 vai trò và 23 bảng 3NF. | `1.1`, `1.4`, `4.3` |
| `0:07–0:42` | Quản lý (`quanly`) | Thử đăng nhập tài khoản bị khóa `nghiviec` (`BiKhoa`) bị từ chối ngay; đăng nhập `quanly` (PBKDF2-SHA256); tương tác Trang chủ Giáng sinh (thắp sáng cây thông, mở hộp quà), chuyển sang Giao diện chuẩn nền sáng và mở ma trận phân quyền RBAC (`F1.3`: 3 vai trò × 40 mã quyền). | `1.1`, `2.1`, `2.2`, `3.3` |
| `0:42–1:24` | Thu ngân (`thungan1` · TV1) | Mở `F3.1–F3.3` Bán hàng (ca mở `S-CA-T126`): chọn 2 hộp `S-SUA` và 1 gói `S-BANH`, chọn thanh toán **Hỗn hợp** (`20.000 đ` tiền mặt khách đưa `50.000 đ`, thối `30.000 đ` + `44.000 đ` chuyển khoản — mẫu Strategy), bấm **Xác nhận bán** tạo `HD-1`; mở `F3.4` tra cứu và mẫu in hóa đơn `@media print`. | `1.2`, `2.1`, `2.2`, `4.6` |
| `1:24–2:00` | Thu ngân (`thungan1` · TV1) | Mở `F4.1–F4.2` Trả hàng theo `HD-1`: chọn trả `1` hộp `S-SUA`, bấm đồng bộ **Nhập lại kho = SL trả** (`QT04`), xác nhận hoàn tiền `26.000 đ`; mở `F7.1` Ca bán xem 6 thành phần dòng tiền két cập nhật tức thì + bộ đếm mệnh giá; thử truy cập `/HeThong/TaiKhoan` bị chặn `403 Forbidden` (RBAC server-side). | `1.2`, `2.2`, `3.3` |
| `2:00–2:38` | Nhân viên kho (`kho` · TV2) | Mở `F2.2` Danh mục mặt hàng (cột tồn kho gộp chống N+1) và mở **Thẻ kho `S-SUA`** chứng minh 2 dòng bất biến `XuatBan (-2)` và `NhapTraHang (+1)` từ Thu ngân (`Quầy → Kho`); lập và xác nhận phiếu nhập `PN-1` (`F5.1–F5.2`: hạn `+15 ngày`, gợi ý giá nhập gần nhất `15.000 đ`, `+10` hộp `S-SUA`); xem phiếu kiểm kho chờ duyệt (`F6.1–F6.3`). | `1.2`, `2.3`, `3.1`, `4.6` |
| `2:38–3:11` | Quản lý (`quanly` · TV2 + TV1) | Duyệt phiếu kiểm kho `S-PK-03` (`F6.4` → `HoanTat`); mở `PN-1` ghi khoản chi trả NCC `50.000 đ` trích từ két ca `S-CA-T126` (`F5.3` — luồng ngược `Kho → Quầy` qua `IShiftCashService`, dư nợ giảm từ `150.000 đ` còn `100.000 đ`); mở trọn bộ 5 báo cáo `F8.1–F8.5` (Template Method, biểu đồ doanh thu, xuất CSV, `F8.3` phản ánh ngay `+11` nhập / `-3` xuất). | `1.2`, `2.2`, `3.1`, `4.6` |
| `3:11–3:19` | Tổng kết | Tổng hợp kết quả kiểm chứng: `185/185` kiểm thử tự động PASS (`177` .NET/SQL + `8` JS), `24/24` ca E2E PASS, 4 mẫu GoF đủ 3 nhóm, 23 bảng 3NF. | `1.3`, `5.1`, `5.2`, `5.3` |

## 2. Kịch bản đặt Breakpoint & Debug trực tiếp (Checklist 4.2 & 5.3)

1. Mở điểm lắp ghép DI tại `src/Pos.Web/Program.cs` và `src/Pos.Web/Sql/PosSqlRegistration.cs`, chỉ rõ vòng đời `Scoped` của `SqlUnitOfWork` (dùng chung 1 `SqlConnection` + 1 `SqlTransaction` giữa Quầy và Kho) và chuỗi bọc `AuditingInventoryServiceDecorator` → `AuthorizedInventoryServiceDecorator` → `InventoryLedgerService`.
2. Đặt breakpoint tại:
   - `SaleService.XacNhanBanAsync` (`src/Pos.Counter/Services/SaleService.cs`, phía TV1)
   - `AuditingInventoryServiceDecorator.GhiNhanXuatBanAsync` và `InventoryLedgerService.GhiNhanXuatBanAsync` (`src/Pos.Inventory/`, phía TV2)
   - `SqlUnitOfWork.RollbackAsync` (`src/Pos.Infrastructure/Persistence/SqlUnitOfWork.cs`)
3. Chạy ca tích hợp hoàn tác nguyên tử trên SQL Server thật:
   ```powershell
   dotnet test tests/Pos.Tests/Pos.Tests.csproj --filter FullyQualifiedName~TC_IT_04
   ```
   Quan sát ngăn xếp lời gọi (call stack) xuyên biên `Pos.Counter` → `IInventoryService` → `Pos.Inventory`, thấy `InsufficientStockException` được ném ra, `RollbackAsync` hoàn tác toàn bộ thay đổi trên `HoaDon`, `ThanhToanBan` và `BienDongKho`, rồi ném lại đúng ngoại lệ gốc.
4. Thử một chuyển trạng thái bị cấm (ví dụ hủy lại hóa đơn `DaHuy` hoặc duyệt phiếu kiểm còn ở `DangKiem`) để chứng minh `InvalidStateTransitionException` phát sinh ngay tại tầng Domain Entity.

## 3. Kịch bản mở rộng trực tiếp theo nguyên lý OCP không sửa mã cũ (Checklist 4.6)

- **Strategy (TV1):** Bổ sung lớp `TheNganHangStrategy : IPhuongThucThanhToanStrategy` (`KiemTraHopLe`, `TinhTienThua = 0`, `TinhBienDongKetCa = 0`) và đăng ký một dòng `services.AddSingleton<IPhuongThucThanhToanStrategy, TheNganHangStrategy>()` tại `PosSqlRegistration.cs` mà không sửa `SaleService` hay `PaymentProcessorContext`.
- **Factory Method (TV2):** Tạo lớp `XuatHuyLedgerCreator : BienDongKhoCreator<NguonXuatHuy>` kế thừa lớp cha mà không sửa các creator hiện có.
- **Template Method (TV1 & TV2):** Tạo lớp báo cáo mới kế thừa `BaoCaoTemplateBase<TFilter, TResult>` để tái sử dụng trọn vẹn kiểm quyền RBAC và chuẩn hóa khoảng ngày UTC.
- **Decorator (TV2):** Thêm lớp bọc kế thừa `InventoryServiceDecoratorBase` tại điểm lắp ghép DI mà giữ nguyên hợp đồng `IInventoryService` và lõi `InventoryLedgerService`.
