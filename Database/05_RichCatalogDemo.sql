-- Optional rich catalog enrichment script for live demo (RetailCorePosDemo).
-- Keeps 02_SeedData.sql (235 rows) and October 2026 golden report numbers 100% untouched.
-- Idempotent: safe to run multiple times.
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF OBJECT_ID(N'dbo.BienDongKho', N'U') IS NULL
    THROW 50050, N'Run 01_Schema.sql and 02_SeedData.sql first.', 1;

IF EXISTS (SELECT 1 FROM dbo.NhomHang WHERE maNhom = 'D-N-GIAVI')
BEGIN
    PRINT N'Rich catalog demo data already loaded. Skipping.';
    RETURN;
END;

BEGIN TRY
    BEGIN TRANSACTION;

    -- 1. 7 additional product categories (total: 9 active + 1 inactive)
    INSERT INTO dbo.NhomHang (maNhom, tenNhom, trangThai)
    VALUES
        ('D-N-NUOC',      N'Nước giải khát & Nước suối', 'HoatDong'),
        ('D-N-TRACAFE',   N'Trà & Cà phê',               'HoatDong'),
        ('D-N-BANHKEO',   N'Bánh kẹo & Đồ ăn vặt',       'HoatDong'),
        ('D-N-MIKHO',     N'Mì gói & Thực phẩm khô',     'HoatDong'),
        ('D-N-GIAVI',     N'Gia vị & Dầu ăn',            'HoatDong'),
        ('D-N-HOAMYPHAM', N'Hóa mỹ phẩm & Chăm sóc',     'HoatDong'),
        ('D-N-GIADUNG',   N'Đồ dùng gia đình',           'HoatDong');

    -- 2. 7 additional realistic suppliers (total: 9 active; hoatDong defaults to 1)
    INSERT INTO dbo.NhaCungCap (maNhaCungCap, tenNhaCungCap, thongTinLienHe)
    VALUES
        ('D-NCC-VNM',         N'CTCP Sữa Việt Nam (Vinamilk)',       N'kinhdoanh@vinamilk.example · 028 5415 5555'),
        ('D-NCC-COCA',        N'Coca-Cola Beverages Việt Nam',       N'order@cocacola-vn.example · 1900 555 584'),
        ('D-NCC-TRUNGNGUYEN', N'Tập đoàn Trung Nguyên Legend',       N'b2b@trungnguyen.example · 1900 6011'),
        ('D-NCC-KINHDO',      N'Mondelez Kinh Đô Việt Nam',          N'sales@kinhdo.example · 028 3827 0838'),
        ('D-NCC-ACECOOK',     N'Acecook Việt Nam',                   N'donhang@acecook.example · 028 3815 4064'),
        ('D-NCC-MASAN',       N'Masan Consumer (Gia vị & Thực phẩm)',N'cskh@masan.example · 028 6255 5660'),
        ('D-NCC-UNILEVER',    N'Unilever Việt Nam',                  N'daily@unilever-vn.example · 028 5413 5686');

    -- 3. 24 additional active retail products across all categories
    INSERT INTO dbo.MatHang (maHang, maNhom, tenHang, donViTinh, giaBanHienHanh, trangThai)
    VALUES
        ('D-MH-01', 'S-N-SUA',       N'Sữa tươi tiệt trùng Vinamilk 1L',         N'Hộp',  36000, 'HoatDong'),
        ('D-MH-02', 'S-N-SUA',       N'Sữa chua uống Probi lốc 5 chai',          N'Lốc',  28000, 'HoatDong'),
        ('D-MH-03', 'S-N-SUA',       N'Sữa đậu nành Fami Nguyên chất lốc 6',     N'Lốc',  32000, 'HoatDong'),
        ('D-MH-04', 'D-N-NUOC',      N'Nước ngọt Coca-Cola lon 320 ml',          N'Lon',  11000, 'HoatDong'),
        ('D-MH-05', 'D-N-NUOC',      N'Trà xanh Không Độ chai 455 ml',           N'Chai', 12000, 'HoatDong'),
        ('D-MH-06', 'D-N-NUOC',      N'Nước khoáng LaVie chai 500 ml',           N'Chai',  6000, 'HoatDong'),
        ('D-MH-07', 'D-N-NUOC',      N'Nước tăng lực RedBull lon 250 ml',        N'Lon',  15000, 'HoatDong'),
        ('D-MH-08', 'D-N-TRACAFE',   N'Cà phê hòa tan G7 3in1 hộp 18 gói',       N'Hộp',  62000, 'HoatDong'),
        ('D-MH-09', 'D-N-TRACAFE',   N'Trà túi lọc Lipton Nhãn Vàng hộp 25 gói', N'Hộp',  45000, 'HoatDong'),
        ('D-MH-10', 'D-N-TRACAFE',   N'Cà phê sữa đá đóng lon Highlands 235 ml', N'Lon',  16000, 'HoatDong'),
        ('D-MH-11', 'D-N-BANHKEO',   N'Bánh quy bơ Cosy Marie gói 144g',         N'Gói',  22000, 'HoatDong'),
        ('D-MH-12', 'D-N-BANHKEO',   N'Bánh ChocoPie Orion hộp 12 cái',          N'Hộp',  58000, 'HoatDong'),
        ('D-MH-13', 'D-N-BANHKEO',   N'Snack khoai tây Lay''s vị tự nhiên 95g',  N'Gói',  24000, 'HoatDong'),
        ('D-MH-14', 'D-N-BANHKEO',   N'Kẹo socola lễ hội Giáng sinh hộp 200g',   N'Hộp',  89000, 'HoatDong'),
        ('D-MH-15', 'D-N-MIKHO',     N'Mì Hảo Hảo Tôm Chua Cay gói 75g',         N'Gói',   5000, 'HoatDong'),
        ('D-MH-16', 'D-N-MIKHO',     N'Mì Omachi Xốt Bò Hầm gói 80g',            N'Gói',   9000, 'HoatDong'),
        ('D-MH-17', 'D-N-MIKHO',     N'Phở bò Đệ Nhất gói 65g',                  N'Gói',  10000, 'HoatDong'),
        ('D-MH-18', 'D-N-GIAVI',     N'Nước mắm Nam Ngư chai 750 ml',            N'Chai', 48000, 'HoatDong'),
        ('D-MH-19', 'D-N-GIAVI',     N'Dầu ăn thực vật Simply chai 1L',          N'Chai', 65000, 'HoatDong'),
        ('D-MH-20', 'D-N-GIAVI',     N'Tương ớt Chin-Su chai 250g',              N'Chai', 18000, 'HoatDong'),
        ('D-MH-21', 'D-N-HOAMYPHAM', N'Dầu gội Clear Bạc Hà chai 630g',          N'Chai', 165000,'HoatDong'),
        ('D-MH-22', 'D-N-HOAMYPHAM', N'Kem đánh răng P/S Bảo vệ 123 tuýp 180g',  N'Tuýp', 34000, 'HoatDong'),
        ('D-MH-23', 'D-N-GIADUNG',   N'Nước rửa chén Sunlight Chanh chai 750g',  N'Chai', 35000, 'HoatDong'),
        ('D-MH-24', 'D-N-GIADUNG',   N'Khăn giấy rút Pulppy gói 250 tờ',         N'Gói',  26000, 'HoatDong');

    -- 4. Confirmed Purchase Receipts (dated 2026-11-28 UTC so Oct 2026 golden numbers remain untouched)
    INSERT INTO dbo.PhieuNhap (maPhieuNhap, maNhaCungCap, maNguoiLap, maNguoiHuy, lucLap, lucXacNhan, trangThai, lucHuy, lyDoHuy, hanThanhToan)
    VALUES
        ('D-PN-2611-01', 'D-NCC-COCA',     'S-TK-KHO', NULL, '2026-11-28T01:30:00', '2026-11-28T02:00:00', 'DaXacNhan', NULL, NULL, '2026-12-20'),
        ('D-PN-2611-02', 'D-NCC-ACECOOK',  'S-TK-KHO', NULL, '2026-11-28T02:30:00', '2026-11-28T03:00:00', 'DaXacNhan', NULL, NULL, '2026-12-20'),
        ('D-PN-2611-03', 'D-NCC-UNILEVER', 'S-TK-KHO', NULL, '2026-11-28T03:30:00', '2026-11-28T04:00:00', 'DaXacNhan', NULL, NULL, '2026-12-25');

    INSERT INTO dbo.DongNhap (maDongNhap, maPhieuNhap, maHang, soLuongNhap, donGiaNhap)
    VALUES
        ('D-DN-01', 'D-PN-2611-01', 'D-MH-01',  60, 27000),
        ('D-DN-02', 'D-PN-2611-01', 'D-MH-02',  50, 21000),
        ('D-DN-03', 'D-PN-2611-01', 'D-MH-03',  55, 24000),
        ('D-DN-04', 'D-PN-2611-01', 'D-MH-04', 120,  7500),
        ('D-DN-05', 'D-PN-2611-01', 'D-MH-05',  90,  8500),
        ('D-DN-06', 'D-PN-2611-01', 'D-MH-06', 140,  3800),
        ('D-DN-07', 'D-PN-2611-01', 'D-MH-07',  80, 10500),
        ('D-DN-08', 'D-PN-2611-01', 'D-MH-08',  45, 48000),
        ('D-DN-09', 'D-PN-2611-01', 'D-MH-09',  40, 34000),
        ('D-DN-10', 'D-PN-2611-01', 'D-MH-10',  75, 11500),
        ('D-DN-11', 'D-PN-2611-02', 'D-MH-11',  65, 16000),
        ('D-DN-12', 'D-PN-2611-02', 'D-MH-12',  45, 44000),
        ('D-DN-13', 'D-PN-2611-02', 'D-MH-13',  70, 17500),
        ('D-DN-14', 'D-PN-2611-02', 'D-MH-14',  35, 65000),
        ('D-DN-15', 'D-PN-2611-02', 'D-MH-15', 150,  3600),
        ('D-DN-16', 'D-PN-2611-02', 'D-MH-16', 100,  6800),
        ('D-DN-17', 'D-PN-2611-02', 'D-MH-17',  85,  7200),
        ('D-DN-18', 'D-PN-2611-02', 'D-MH-18',  50, 36000),
        ('D-DN-19', 'D-PN-2611-02', 'D-MH-19',  45, 51000),
        ('D-DN-20', 'D-PN-2611-02', 'D-MH-20',  70, 13000),
        ('D-DN-21', 'D-PN-2611-03', 'D-MH-21',  30, 128000),
        ('D-DN-22', 'D-PN-2611-03', 'D-MH-22',  60, 25000),
        ('D-DN-23', 'D-PN-2611-03', 'D-MH-23',  55, 26000),
        ('D-DN-24', 'D-PN-2611-03', 'D-MH-24',  80, 19000);

    -- 5. Immutable Inventory Ledger entries (BienDongKho) matching every DongNhap
    INSERT INTO dbo.BienDongKho (maBienDong, maHang, maDongBan, maDongTra, maDongNhap, maPhieuKiem, loaiSuKien, soLuongThayDoi, thoiDiemGhi, khoaSuKien)
    VALUES
        ('D-BD-01', 'D-MH-01', NULL, NULL, 'D-DN-01', NULL, 'NhapKho',  60, '2026-11-28T02:00:00', 'NhapKho:D-DN-01'),
        ('D-BD-02', 'D-MH-02', NULL, NULL, 'D-DN-02', NULL, 'NhapKho',  50, '2026-11-28T02:00:00', 'NhapKho:D-DN-02'),
        ('D-BD-03', 'D-MH-03', NULL, NULL, 'D-DN-03', NULL, 'NhapKho',  55, '2026-11-28T02:00:00', 'NhapKho:D-DN-03'),
        ('D-BD-04', 'D-MH-04', NULL, NULL, 'D-DN-04', NULL, 'NhapKho', 120, '2026-11-28T02:00:00', 'NhapKho:D-DN-04'),
        ('D-BD-05', 'D-MH-05', NULL, NULL, 'D-DN-05', NULL, 'NhapKho',  90, '2026-11-28T02:00:00', 'NhapKho:D-DN-05'),
        ('D-BD-06', 'D-MH-06', NULL, NULL, 'D-DN-06', NULL, 'NhapKho', 140, '2026-11-28T02:00:00', 'NhapKho:D-DN-06'),
        ('D-BD-07', 'D-MH-07', NULL, NULL, 'D-DN-07', NULL, 'NhapKho',  80, '2026-11-28T02:00:00', 'NhapKho:D-DN-07'),
        ('D-BD-08', 'D-MH-08', NULL, NULL, 'D-DN-08', NULL, 'NhapKho',  45, '2026-11-28T02:00:00', 'NhapKho:D-DN-08'),
        ('D-BD-09', 'D-MH-09', NULL, NULL, 'D-DN-09', NULL, 'NhapKho',  40, '2026-11-28T02:00:00', 'NhapKho:D-DN-09'),
        ('D-BD-10', 'D-MH-10', NULL, NULL, 'D-DN-10', NULL, 'NhapKho',  75, '2026-11-28T02:00:00', 'NhapKho:D-DN-10'),
        ('D-BD-11', 'D-MH-11', NULL, NULL, 'D-DN-11', NULL, 'NhapKho',  65, '2026-11-28T03:00:00', 'NhapKho:D-DN-11'),
        ('D-BD-12', 'D-MH-12', NULL, NULL, 'D-DN-12', NULL, 'NhapKho',  45, '2026-11-28T03:00:00', 'NhapKho:D-DN-12'),
        ('D-BD-13', 'D-MH-13', NULL, NULL, 'D-DN-13', NULL, 'NhapKho',  70, '2026-11-28T03:00:00', 'NhapKho:D-DN-13'),
        ('D-BD-14', 'D-MH-14', NULL, NULL, 'D-DN-14', NULL, 'NhapKho',  35, '2026-11-28T03:00:00', 'NhapKho:D-DN-14'),
        ('D-BD-15', 'D-MH-15', NULL, NULL, 'D-DN-15', NULL, 'NhapKho', 150, '2026-11-28T03:00:00', 'NhapKho:D-DN-15'),
        ('D-BD-16', 'D-MH-16', NULL, NULL, 'D-DN-16', NULL, 'NhapKho', 100, '2026-11-28T03:00:00', 'NhapKho:D-DN-16'),
        ('D-BD-17', 'D-MH-17', NULL, NULL, 'D-DN-17', NULL, 'NhapKho',  85, '2026-11-28T03:00:00', 'NhapKho:D-DN-17'),
        ('D-BD-18', 'D-MH-18', NULL, NULL, 'D-DN-18', NULL, 'NhapKho',  50, '2026-11-28T03:00:00', 'NhapKho:D-DN-18'),
        ('D-BD-19', 'D-MH-19', NULL, NULL, 'D-DN-19', NULL, 'NhapKho',  45, '2026-11-28T03:00:00', 'NhapKho:D-DN-19'),
        ('D-BD-20', 'D-MH-20', NULL, NULL, 'D-DN-20', NULL, 'NhapKho',  70, '2026-11-28T03:00:00', 'NhapKho:D-DN-20'),
        ('D-BD-21', 'D-MH-21', NULL, NULL, 'D-DN-21', NULL, 'NhapKho',  30, '2026-11-28T04:00:00', 'NhapKho:D-DN-21'),
        ('D-BD-22', 'D-MH-22', NULL, NULL, 'D-DN-22', NULL, 'NhapKho',  60, '2026-11-28T04:00:00', 'NhapKho:D-DN-22'),
        ('D-BD-23', 'D-MH-23', NULL, NULL, 'D-DN-23', NULL, 'NhapKho',  55, '2026-11-28T04:00:00', 'NhapKho:D-DN-23'),
        ('D-BD-24', 'D-MH-24', NULL, NULL, 'D-DN-24', NULL, 'NhapKho',  80, '2026-11-28T04:00:00', 'NhapKho:D-DN-24');

    COMMIT TRANSACTION;
    PRINT N'Loaded rich catalog demo data: +7 categories, +7 suppliers, +24 products, +3 confirmed purchase receipts.';
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
