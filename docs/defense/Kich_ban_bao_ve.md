# Kịch bản bảo vệ Retail Core POS

Thời lượng trình bày khoảng 4 phút. Chuẩn bị trước database mẫu, hai cửa sổ trình duyệt hoặc hai profile để dùng tài khoản riêng, và terminal mở tại solution.

| Thời gian | Nội dung và thao tác |
| --- | --- |
| 0:00–0:25 | Giới thiệu phạm vi một cửa hàng, hai phân hệ và ba vai trò. Tài khoản quản lý, nhân viên kho và thu ngân có các phạm vi riêng. |
| 0:25–1:00 | Mở composition root tại `Program.cs` và `PosSqlRegistration.cs`. Chỉ ra vòng đời scoped của `SqlUnitOfWork` và ranh giới giao tiếp `IInventoryService`. |
| 1:00–1:45 | Đăng nhập Thu ngân, dùng ca đang mở hoặc mở ca, lập nháp, ghi thanh toán và xác nhận. So mã hóa đơn với biến động xuất kho. Mở phiếu trả và chỉ nhập kho phần hàng đạt yêu cầu. |
| 1:45–2:20 | Dùng tài khoản Kho xác nhận một phiếu nhập. Dùng Quản lý đối chiếu phiếu và khoản trả NCC. Kiểm tra báo cáo xuất nhập tồn cùng công nợ. |
| 2:20–3:00 | Chạy `TC_IT_04_ThieuTonGiuNguyenHoaDonThanhToanVaTheKho` trên DB kiểm thử riêng. Theo dõi ngoại lệ thiếu tồn và kiểm hóa đơn, thanh toán, thẻ kho sau rollback. |
| 3:00–4:00 | Giải thích Strategy, Template Method, Factory Method và Decorator. Chỉ ra nơi cắm Strategy mới trong DI và test lớp mới, đồng thời nêu lúc cần bổ sung quy tắc miền và schema. |

## Luyện debug

1. Đặt breakpoint ở `SaleService.XacNhanBanAsync`, `InventoryLedgerService` và `SqlUnitOfWork.RollbackAsync`.
2. Chạy `dotnet test tests/Pos.Tests/Pos.Tests.csproj --filter FullyQualifiedName~TC_IT_04` sau khi cấu hình `POS_TEST_SQL`. Quan sát hóa đơn được cập nhật trong giao dịch trước khi Kho từ chối xuất.
3. Tại breakpoint, xem mã chứng từ, SKU, số tồn và kiểu ngoại lệ. Tránh in thông tin đăng nhập, chuỗi kết nối hoặc mật khẩu.
4. Sau rollback, đọc lại hóa đơn và số dòng thẻ kho bằng kết nối mới. Đối chiếu với dữ liệu trước thao tác.

## Luyện mở rộng GoF

- **Strategy:** Thay chính sách kiểm tra trong một Strategy hiện có bằng một lớp triển khai độc lập và test nó. DI chọn đúng một Strategy cho mỗi phương thức. Một phương thức thanh toán mới còn đòi hỏi thống nhất danh mục, miền nghiệp vụ, schema và UI.
- **Template Method:** Viết báo cáo dẫn xuất với bộ lọc, truy vấn và bảng riêng. Tái sử dụng kiểm quyền và chuẩn hóa khoảng ngày đã có.
- **Factory Method:** Theo dõi lớp tạo thẻ kho cho bán, trả, nhập và điều chỉnh. Kiểm tra tích hợp bảo vệ dấu, nguồn và khóa duy nhất của sự kiện.
- **Decorator:** Thêm lớp bọc đếm số lần gọi thẻ kho. Giữ chữ ký hợp đồng, thứ tự gọi và ranh giới transaction của service điều phối.
