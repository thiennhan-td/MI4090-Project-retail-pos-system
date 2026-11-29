using Pos.Counter.Reports;
using Pos.Counter.Services;
using Pos.Domain.Constants;
using Pos.Domain.Entities;
using Pos.Domain.Exceptions;
using Pos.Infrastructure.Persistence;
using Pos.Infrastructure.Repositories.Counter;
using Pos.Inventory.Reports;
using Pos.Inventory.Services;

namespace Pos.Tests.SqlIntegration;

[Trait("Category", "SqlServer")]
public sealed class SqlServerWorkflowTests : IAsyncLifetime
{
    private const string ThuNgan = "S-TK-TN1";
    private const string NhanVienKho = "S-TK-KHO";
    private const string QuanLy = "S-TK-QL";
    private const string CaMo = "S-CA-1126";
    private const string Sua = "S-SUA";
    private const string Banh = "S-BANH";
    private const string NhaCungCapSua = "S-NCC-SUA";

    private static readonly DateTime LucGhi = new(2026, 11, 27, 2, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime DauDuLieu = new(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly DauThangMuoi = new(2026, 10, 1);
    private static readonly DateOnly CuoiThangMuoi = new(2026, 10, 31);

    private readonly SqlServerDatabase _database = new();

    public Task InitializeAsync() => _database.InitializeAsync();

    public Task DisposeAsync() => _database.DisposeAsync().AsTask();

    [SqlServerFact]
    public async Task DuLieuMau_CoDu235BanGhiVaBangKyThuatRong()
    {
        Assert.Equal(235L, await _database.ReadScalarAsync<long>("""
            SELECT SUM(p.[rows]) FROM sys.partitions p JOIN sys.tables t ON t.object_id = p.object_id
            WHERE t.is_ms_shipped = 0 AND p.index_id IN (0, 1);
            """));
        Assert.Equal(0, await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.YeuCauGhiQuay;"));

        await using var work = new SqlUnitOfWork(_database.Factory);
        await work.BeginTransactionAsync();
        var lookup = new SqlCounterLookupRepository(work);
        var den = LucGhi.AddDays(1);
        Assert.Contains("S-HD-01", await lookup.TimHoaDonAsync(null, "s-hd-01", null, null, DauDuLieu, den, default));
        Assert.Contains("S-PT-01", await lookup.TimPhieuTraAsync(null, "s-pt-01", "s-hd-01", null, null,
            DauDuLieu, den, default));
        var journal = await lookup.LayChiNccAsync(DauDuLieu, den, xemQuyCuaHang: true, default);
        Assert.Contains(journal, payment => payment.Ma == "S-TNCC-01" && payment.Nguon == "QuyCuaHang");
        await work.CommitAsync();
    }

    [SqlServerFact]
    public async Task XacNhanBan_GhiHoaDonThanhToanVaXuatKho()
    {
        await using var pos = CreateServices();
        var tonDau = await pos.Ledger.LayTonHienHanhAsync(Sua, default);
        var ghi = await GhiVaXacNhanBanAsync(pos, 2, "ban-va-xac-nhan");

        await using var reader = CreateServices();
        var hoaDon = Assert.IsType<HoaDon>(await reader.ReadInvoiceAsync(ghi.MaHoaDon));
        Assert.Equal(TrangThaiChungTu.DaXacNhan, hoaDon.TrangThai);
        Assert.Equal(LucGhi, hoaDon.LucXacNhan);
        var khoan = Assert.Single(hoaDon.ThanhToanBans);
        Assert.Equal((PhuongThucThanhToan.TienMat, 52_000m, (decimal?)60_000),
            (khoan.PhuongThuc, khoan.SoTienThanhToan, khoan.TienKhachDua));
        var dong = Assert.Single(hoaDon.DongBans);
        var theKho = await ReadLedgerAsync(reader, Sua);
        var suKien = Assert.Single(theKho.BienDongs, entry => entry.MaDongBan == dong.MaDongBan);
        Assert.Equal((LoaiBienDongKho.XuatBan, -2, LucGhi),
            (suKien.LoaiSuKien, suKien.SoLuongThayDoi, suKien.ThoiDiemGhi));
        Assert.Equal(tonDau - 2, theKho.TonHienHanh);
    }

    [SqlServerFact]
    public async Task GhiVaXacNhanBan_ThieuTonKhongTaoHoaDonThanhToanHoacKhoaYeuCau()
    {
        await using var pos = CreateServices();
        var truoc = await ReadLedgerAsync(pos, Sua);
        var soHoaDon = await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.HoaDon;");
        var soThanhToan = await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.ThanhToanBan;");

        await Assert.ThrowsAsync<InsufficientStockException>(() =>
            GhiVaXacNhanBanAsync(pos, checked(truoc.TonHienHanh + 1), "ban-thieu-ton"));

        await using var reader = CreateServices();
        Assert.Equal(soHoaDon, await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.HoaDon;"));
        Assert.Equal(soThanhToan, await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.ThanhToanBan;"));
        Assert.Equal(0, await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.YeuCauGhiQuay;"));
        AssertTheKhoUnchanged(truoc, await ReadLedgerAsync(reader, Sua));
    }

    [SqlServerFact]
    public async Task GhiVaXacNhanTra_GuiLaiChiHoanTienVaNhapLaiMotLan()
    {
        await using var pos = CreateServices();
        var tonDau = await pos.Ledger.LayTonHienHanhAsync(Sua, default);
        DongTraNhapDto[] dongTra = [new("S-DB-01-1", 2, 1)];
        KhoanHoanNhapDto[] khoanHoan = [new(PhuongThucThanhToan.TienMat, 50_000)];
        var lanDau = await pos.Return.GhiPhieuAsync("S-HD-01", CaMo, ThuNgan, null, null,
            dongTra, khoanHoan, LucGhi, "xac-nhan-tra", xacNhan: true);

        await using var reader = CreateServices();
        var guiLai = await reader.Return.GhiPhieuAsync("S-HD-01", CaMo, ThuNgan, null, null,
            dongTra, khoanHoan, LucGhi.AddMinutes(1), "xac-nhan-tra", xacNhan: true);
        Assert.Equal((lanDau.MaPhieuTra, lanDau.LucXacNhan), (guiLai.MaPhieuTra, guiLai.LucXacNhan));

        var phieu = Assert.IsType<PhieuTra>(await reader.ReadReturnAsync(lanDau.MaPhieuTra));
        Assert.Equal(("S-HD-01", TrangThaiChungTu.DaXacNhan), (phieu.MaHoaDon, phieu.TrangThai));
        Assert.Equal(50_000m, Assert.Single(phieu.KhoanHoans).SoTienHoan);
        var dong = Assert.Single(phieu.DongTras);
        Assert.Equal((2, 1), (dong.SoLuongTra, dong.SoLuongNhapLai));
        var theKho = await ReadLedgerAsync(reader, Sua);
        var suKien = Assert.Single(theKho.BienDongs, entry => entry.MaDongTra == dong.MaDongTra);
        Assert.Equal((LoaiBienDongKho.NhapTraHang, 1), (suKien.LoaiSuKien, suKien.SoLuongThayDoi));
        Assert.Equal(tonDau + 1, theKho.TonHienHanh);
        Assert.Equal(1, await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.YeuCauGhiQuay;"));
    }

    [SqlServerFact]
    public async Task XacNhanNhap_GhiPhieuNhapVaTangTonKho()
    {
        await using var pos = CreateServices();
        var tonDau = await pos.Ledger.LayTonHienHanhAsync(Sua, default);
        var nhap = await pos.Purchase.LapNhapAsync(NhanVienKho, NhaCungCapSua, null, [new(Sua, 4, 15_000)], "lap-nhap-4");

        await pos.Purchase.XacNhanNhapAsync(nhap.MaPhieuNhap, NhanVienKho, nhap.PhienBan);

        await using var reader = CreateServices();
        var phieu = Assert.IsType<PhieuNhapDto>(await reader.Purchase.LayPhieuNhapAsync(nhap.MaPhieuNhap, NhanVienKho));
        Assert.Equal((TrangThaiChungTu.DaXacNhan, 60_000m), (phieu.TrangThai, phieu.TongTien));
        var dong = Assert.Single(phieu.DongNhaps);
        var theKho = await ReadLedgerAsync(reader, Sua);
        var suKien = Assert.Single(theKho.BienDongs, entry => entry.MaDongNhap == dong.MaDongNhap);
        Assert.Equal((LoaiBienDongKho.NhapKho, 4), (suKien.LoaiSuKien, suKien.SoLuongThayDoi));
        Assert.Equal(tonDau + 4, theKho.TonHienHanh);
    }

    [SqlServerFact]
    public async Task ChiNhaCungCapTuKet_DuocTruKhiDongCa()
    {
        await using var pos = CreateServices();
        var khoanTra = await pos.Purchase.GhiTraNhaCungCapAsync("S-PN-OCT-SUA", QuanLy, 15_000,
            PhuongThucThanhToan.TienMat, NguonQuy.KetCa, CaMo, Guid.NewGuid());

        await using var reader = CreateServices();
        var ca = await reader.ShiftCash.DongCaAsync(CaMo, ThuNgan, 284_000, LucGhi.AddMinutes(1));

        Assert.Equal(CaMo, khoanTra.MaCaChi);
        Assert.Equal(TrangThaiChungTu.DaDong, ca.TrangThai);
        Assert.Equal(285_000m, ca.TienDuKienKhiChot);
        Assert.Equal(-1_000m, ca.ChenhLech);
    }

    [SqlServerFact]
    public async Task TC_IT_04_ThieuTonGiuNguyenHoaDonThanhToanVaTheKho()
    {
        await using var pos = CreateServices();
        var tonSua = await pos.Ledger.LayTonHienHanhAsync(Sua, default);
        var tonBanh = await pos.Ledger.LayTonHienHanhAsync(Banh, default);
        Assert.True(tonBanh > 0);
        var soLuongSua = tonSua + 1;
        var tongTien = 12_000m + 26_000m * soLuongSua;
        var nhap = await pos.Sale.LuuNhapAsync(ThuNgan, CaMo, null, [new(Banh, 1), new(Sua, soLuongSua)],
            [new(PhuongThucThanhToan.ChuyenKhoan, tongTien, null)], LucGhi.AddMinutes(-1), "luu-nhap");
        var theSuaTruoc = await ReadLedgerAsync(pos, Sua);
        var theBanhTruoc = await ReadLedgerAsync(pos, Banh);
        const string demYeuCau = "SELECT COUNT(*) FROM dbo.YeuCauGhiQuay;";
        var soYeuCauTruoc = await _database.ReadScalarAsync<int>(demYeuCau);

        var loi = await Assert.ThrowsAsync<InsufficientStockException>(() => XacNhanBanAsync(pos, nhap));

        Assert.Equal((Sua, tonSua, soLuongSua), (loi.MaHang, loi.TonKhaDung, loi.SoLuongYeuCau));
        await using var reader = CreateServices();
        var hoaDon = Assert.IsType<HoaDon>(await reader.ReadInvoiceAsync(nhap.MaHoaDon));
        Assert.Equal(TrangThaiChungTu.Nhap, hoaDon.TrangThai);
        Assert.Null(hoaDon.LucXacNhan);
        Assert.Equal(PhienBanNhap.CuaHoaDon(nhap), PhienBanNhap.CuaHoaDon(hoaDon));
        AssertTheKhoUnchanged(theSuaTruoc, await ReadLedgerAsync(reader, Sua));
        AssertTheKhoUnchanged(theBanhTruoc, await ReadLedgerAsync(reader, Banh));
        Assert.Equal(soYeuCauTruoc, await _database.ReadScalarAsync<int>(demYeuCau));
    }

    [SqlServerFact]
    public async Task F8_2_BanTraThangMuoi_KhopTinhTay()
    {
        await using var pos = CreateServices();
        var baoCao = await pos.SalesReport.ThucThiAsync(new BoLocBanTraDto(DauThangMuoi, CuoiThangMuoi, null), QuanLy, default);
        var tong = Assert.Single(baoCao.Dong, dong => Equals(dong[0], "Tổng cộng"));
        Assert.Equal(new object?[] { 161_000m, 36_000m, 125_000m, 50_000m, 75_000m }, tong.Skip(5).ToArray());
    }

    [SqlServerFact]
    public async Task F8_3_XuatNhapTonThangMuoi_KhopTinhTay()
    {
        await using var pos = CreateServices();
        var baoCao = await pos.StockReport.ThucThiAsync(new BoLocXuatNhapTonDto(DauThangMuoi, CuoiThangMuoi), NhanVienKho, default);
        var sua = Assert.Single(baoCao.Dong, dong => Equals(dong[0], Sua));
        var banh = Assert.Single(baoCao.Dong, dong => Equals(dong[0], Banh));
        Assert.Equal(new object?[] { 100L, 40L, 5L, 1L, -2L, 41L, 7L, 134L }, sua.Skip(4).ToArray());
        Assert.Equal(new object?[] { 50L, 0L, 0L, 0L, 0L, 3L, 3L, 50L }, banh.Skip(4).ToArray());
    }

    [SqlServerFact]
    public async Task F8_5_NhapCongNoThangMuoi_KhopTinhTayVaTruyVetChungTu()
    {
        await using var pos = CreateServices();
        var boLoc = new BoLocNhapCongNoDto(DauThangMuoi, CuoiThangMuoi, NhaCungCapSua);
        var baoCao = await pos.DebtReport.ThucThiAsync(boLoc, QuanLy, default);
        var dong = Assert.Single(baoCao.Dong);
        Assert.Equal(NhaCungCapSua, dong[0]);
        Assert.Equal(new object?[] { 1_200_000m, 600_000m, 0m, 115_000m, 1_685_000m }, dong.Skip(2).ToArray());

        var chiTiet = await pos.DebtReport.LayChiTietAsync(boLoc, QuanLy);
        Assert.Equal(2, chiTiet.Count(row => row.TruocKy && row.MaPhieuNhap == "S-PN-SEP-SUA"));
        Assert.Equal(3, chiTiet.Count(row => !row.TruocKy && row.MaPhieuNhap == "S-PN-OCT-SUA"));
        Assert.Equal(5, chiTiet.Count);
    }

    [SqlServerFact]
    public async Task PhanQuyen_ThuNganNhanVienKhoVaQuanLy_DungPhamVi()
    {
        await using var pos = CreateServices();
        Assert.Equal(TrangThaiChungTu.Nhap, (await LapHoaDonAsync(pos)).TrangThai);
        Assert.Equal(TrangThaiChungTu.Nhap,
            (await pos.Purchase.LapNhapAsync(NhanVienKho, NhaCungCapSua, null, [new(Sua, 1, 15_000)], "lap-nhap-1")).TrangThai);

        var boLoc = new BoLocNhapCongNoDto(DauThangMuoi, CuoiThangMuoi, NhaCungCapSua);
        Assert.Single((await pos.DebtReport.ThucThiAsync(boLoc, QuanLy, default)).Dong);
        var loiThuNgan = await Assert.ThrowsAsync<UnauthorizedActionException>(() =>
            pos.Purchase.LapNhapAsync(ThuNgan, NhaCungCapSua, null, [new(Sua, 1, 15_000)], "lap-nhap-1"));
        Assert.Equal(MaQuyenPos.NHAP_LAP_NHAP, loiThuNgan.MaQuyen);
        var loiNhanVienKho = await Assert.ThrowsAsync<UnauthorizedActionException>(() =>
            pos.DebtReport.ThucThiAsync(boLoc, NhanVienKho, default));
        Assert.Equal(MaQuyenPos.BC_NHAP_CONG_NO, loiNhanVienKho.MaQuyen);
        var loiQuanLy = await Assert.ThrowsAsync<UnauthorizedActionException>(() =>
            pos.Sale.LuuNhapAsync(QuanLy, CaMo, null, [new(Sua, 1)], [], LucGhi, "quan-ly-luu-ban"));
        Assert.Equal(MaQuyenPos.BAN_LAP_HD, loiQuanLy.MaQuyen);
    }

    [SqlServerFact]
    public async Task XacNhanBan_GuiLaiQuaPhamViMoi_ChiGhiMotLan()
    {
        await using var pos = CreateServices();
        var tonDau = await pos.Ledger.LayTonHienHanhAsync(Sua, default);
        var lanDau = await GhiVaXacNhanBanAsync(pos, 2, "ban-gui-lai");

        await using var retry = CreateServices();
        var guiLai = await GhiVaXacNhanBanAsync(retry, 2, "ban-gui-lai");
        await Assert.ThrowsAsync<DuplicateRequestException>(() =>
            GhiVaXacNhanBanAsync(retry, 3, "ban-gui-lai"));

        Assert.Equal(lanDau.MaHoaDon, guiLai.MaHoaDon);
        Assert.Equal(lanDau.LucXacNhan, guiLai.LucXacNhan);
        var dong = Assert.Single(lanDau.DongBans);
        var theKho = await ReadLedgerAsync(retry, Sua);
        Assert.Single(theKho.BienDongs, entry => entry.MaDongBan == dong.MaDongBan);
        Assert.Equal(tonDau - 2, theKho.TonHienHanh);
        Assert.Equal(1, await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.YeuCauGhiQuay;"));
    }

    private SqlPosServices CreateServices() => new(_database.Factory, LucGhi);

    private static Task<HoaDon> GhiVaXacNhanBanAsync(SqlPosServices pos, int soLuong, string maYeuCau)
    {
        var tien = checked(26_000m * soLuong);
        return pos.Sale.GhiHoaDonAsync(ThuNgan, CaMo, null, [new(Sua, soLuong)],
            [new(PhuongThucThanhToan.TienMat, tien, tien + 8_000m)], LucGhi,
            maYeuCau, null, xacNhan: true);
    }

    private static Task<HoaDon> LapHoaDonAsync(SqlPosServices pos) => pos.Sale.LuuNhapAsync(ThuNgan, CaMo, null,
        [new(Sua, 2)], [new(PhuongThucThanhToan.TienMat, 52_000, 60_000)], LucGhi.AddMinutes(-1), "luu-nhap");

    private static Task<HoaDon> XacNhanBanAsync(SqlPosServices pos, HoaDon nhap) => pos.Sale.XacNhanBanAsync(nhap.MaHoaDon,
        CaMo, ThuNgan, LucGhi, PhienBanNhap.CuaHoaDon(nhap), "xac-nhan-ban");

    private static Task<TheKhoDto> ReadLedgerAsync(SqlPosServices pos, string maHang)
        => pos.Ledger.TraTheKhoAsync(NhanVienKho, maHang, DauDuLieu, LucGhi.AddDays(1));

    private static void AssertTheKhoUnchanged(TheKhoDto before, TheKhoDto after)
    {
        Assert.Equal(before.TonHienHanh, after.TonHienHanh);
        Assert.Equal(before.BienDongs.Select(LedgerEntry).ToArray(), after.BienDongs.Select(LedgerEntry).ToArray());

        static (string, string, int, DateTime) LedgerEntry(BienDongKho entry)
            => (entry.MaBienDong, entry.KhoaSuKien, entry.SoLuongThayDoi, entry.ThoiDiemGhi);
    }
}
