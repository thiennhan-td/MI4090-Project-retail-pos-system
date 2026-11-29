using Moq;
using Pos.Infrastructure.Repositories.Counter;
using Pos.Contracts;
using Pos.Counter.Reports;
using Pos.Counter.Services;
using Pos.Domain.Constants;
using Pos.Domain.Entities;
using Pos.Domain.Exceptions;
using Pos.Domain.Interfaces;
using static Pos.Tests.Counter.CounterFixture;

namespace Pos.Tests.Counter;

public sealed class CounterReviewTests
{
    [Fact]
    public async Task XacNhanBan_TuChoiBanNhapDaThayDoi()
    {
        var f = new CounterFixture();
        var draft = f.TaoHoaDon();
        var daXem = PhienBanNhap.CuaHoaDon(draft);
        draft.ThemDongBan(new("DB-2", MaHoaDon, "MH-2", 1, 10_000));

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() =>
            f.Sale().XacNhanBanAsync(MaHoaDon, MaCa, Actor, Luc, daXem, "ban"));
        f.HoaDon.Verify(r => r.CapNhatAsync(It.IsAny<HoaDon>(), default), Times.Never);
        f.Kho.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task XacNhanBan_GuiLaiSauDongCaTraKetQuaGocVaChanNoiDungLech()
    {
        var f = new CounterFixture();
        LuuKetQua(f);
        var draft = f.TaoHoaDon();
        var version = PhienBanNhap.CuaHoaDon(draft);
        var sale = f.Sale();
        var first = await sale.XacNhanBanAsync(MaHoaDon, MaCa, Actor, Luc, version, "ban");
        f.Ca.Setup(r => r.KhoaTheoMaAsync(MaCa, default)).ThrowsAsync(new InvalidStateTransitionException("Ca đã đóng."));

        var replay = await sale.XacNhanBanAsync(MaHoaDon, MaCa, Actor, Luc.AddMinutes(1), version, "ban");
        await Assert.ThrowsAsync<DuplicateRequestException>(() =>
            sale.XacNhanBanAsync(MaHoaDon, MaCa, Actor, Luc, "le-phien-ban", "ban"));

        Assert.Equal(first.LucXacNhan, replay.LucXacNhan);
        Assert.Equal(first.DongBans[0].MaDongBan, replay.DongBans[0].MaDongBan);
        Assert.Equal(first.ThanhToanBans[0].TienKhachDua, replay.ThanhToanBans[0].TienKhachDua);
        f.Kho.Verify(k => k.GhiNhanXuatBanAsync(It.IsAny<YeuCauXuatBanDto>(), default), Times.Once);
    }

    [Fact]
    public async Task LuuNhap_GuiLaiKhongTaoHoaDonMoi()
    {
        var f = new CounterFixture();
        LuuKetQua(f);
        f.HoaDon.Setup(r => r.SinhMaAsync(default)).ReturnsAsync(MaHoaDon);
        var sale = f.Sale();

        var first = await sale.LuuNhapAsync(Actor, MaCa, null, [], [], Luc, "nhap");
        var replay = await sale.LuuNhapAsync(Actor, MaCa, null, [], [], Luc.AddMinutes(1), "nhap");

        Assert.Equal(first.MaHoaDon, replay.MaHoaDon);
        Assert.Equal(first.LucLap, replay.LucLap);
        f.HoaDon.Verify(r => r.ThemAsync(It.IsAny<HoaDon>(), default), Times.Once);
    }

    [Fact]
    public async Task LuuNhap_XoaThanhToanCuVanPhaiCoQuyen()
    {
        var f = new CounterFixture();
        f.TaoHoaDon();
        f.Auth.Setup(s => s.KiemTraQuyenAsync(Actor, MaQuyenPos.BAN_THANH_TOAN, default))
            .ThrowsAsync(new UnauthorizedActionException(MaQuyenPos.BAN_THANH_TOAN));

        await Assert.ThrowsAsync<UnauthorizedActionException>(() =>
            f.Sale().LuuNhapAsync(Actor, MaCa, MaHoaDon, [], [], Luc, "sua"));
        f.HoaDon.Verify(r => r.CapNhatAsync(It.IsAny<HoaDon>(), default), Times.Never);
    }

    [Fact]
    public async Task HuyNhap_ChanThuNganKhiCaGocDaDong()
    {
        var f = new CounterFixture();
        var draft = f.TaoHoaDon();
        var ca = new CaBan(MaCa, Actor, Luc, 300_000);
        ca.Dong(Actor, Luc.AddMinutes(1), 300_000, 300_000);
        f.Ca.Setup(r => r.KhoaTheoMaAsync(MaCa, default)).ReturnsAsync(ca);

        await Assert.ThrowsAsync<InvalidStateTransitionException>(() =>
            f.Sale().HuyHoaDonAsync(MaHoaDon, Actor, "Hủy nháp", null, Luc.AddMinutes(2)));
        Assert.Equal(TrangThaiChungTu.Nhap, draft.TrangThai);
    }

    [Fact]
    public async Task HuyNhap_QuanLyCoQuyenVanHuyDuocSauKhiCaDong()
    {
        var f = new CounterFixture();
        f.TaoHoaDon();
        const string quanLy = "TK-QL";
        f.CounterAuth.Setup(r => r.LayVaiTroCoQuyenAsync(quanLy, MaQuyenPos.BAN_HUY_HD_NHAP, default))
            .ReturnsAsync("QuanLy");

        var result = await f.Sale().HuyHoaDonAsync(MaHoaDon, quanLy, "Hủy nháp", null, Luc);

        Assert.Equal(TrangThaiChungTu.DaHuy, result.TrangThai);
        f.Ca.Verify(r => r.KhoaTheoMaAsync(It.IsAny<string>(), default), Times.Never);
        f.CounterAuth.Verify(r => r.LayVaiTroCoQuyenAsync(quanLy, MaQuyenPos.BAN_HUY_HD_NHAP, default), Times.Once);
    }

    [Fact]
    public async Task HuyBan_ChanNeuTruocGioMoCaDao()
    {
        var f = new CounterFixture();
        f.TaoHoaDon(true);
        f.Ca.Setup(r => r.KhoaTheoMaAsync(MaCa, default))
            .ReturnsAsync(new CaBan(MaCa, Actor, Luc.AddMinutes(2), 300_000));

        await Assert.ThrowsAsync<BusinessRuleViolationException>(() =>
            f.Sale().HuyHoaDonAsync(MaHoaDon, Actor, "Hủy bán", MaCa, Luc.AddMinutes(1)));
        f.Kho.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("ThuNgan", false)]
    [InlineData("QuanLy", true)]
    public async Task ThuChi_CaKhacChiDanhChoQuanLy(string vaiTro, bool duocGhi)
    {
        var f = new CounterFixture();
        const string nguoiLap = "TK-2";
        f.CounterAuth.Setup(r => r.LayVaiTroCoQuyenAsync(nguoiLap, MaQuyenPos.QUY_LAP_THU_CHI, default))
            .ReturnsAsync(vaiTro);
        f.ThuChi.Setup(r => r.SinhMaAsync(default)).ReturnsAsync("TC-1");

        Task<PhieuThuChi> Ghi() => f.Shift().LapPhieuThuChiAsync(MaCa, nguoiLap, "Thu", NguonQuy.KetCa,
            PhuongThucThanhToan.TienMat, 10_000, "Thu bổ sung", null, Luc, "thu");
        if (duocGhi)
        {
            Assert.Equal("TC-1", (await Ghi()).MaPhieuThuChi);
        }
        else
        {
            await Assert.ThrowsAsync<UnauthorizedActionException>(Ghi);
        }

        f.Auth.Verify(a => a.KiemTraQuyenAsync(nguoiLap, MaQuyenPos.NCC_GHI_TRA_TIEN, default), Times.Never);
    }

    [Theory]
    [InlineData("Thu", "TT-1")]
    [InlineData("Chi", "KH-1")]
    public async Task ThuChi_ChanGhiLaiKhoanDaHachToan(string loai, string soChungTu)
    {
        var f = new CounterFixture();
        f.ThuChi.Setup(r => r.SinhMaAsync(default)).ReturnsAsync("TC-1");
        f.ThuChi.Setup(r => r.DaHachToanAsync(soChungTu, default)).ReturnsAsync(true);

        await Assert.ThrowsAsync<BusinessRuleViolationException>(() =>
            f.Shift().LapPhieuThuChiAsync(MaCa, Actor, loai, NguonQuy.KetCa,
                PhuongThucThanhToan.TienMat, 10_000, "Khoản đã ghi", soChungTu, Luc, "req"));

        f.ThuChi.Verify(r => r.DaHachToanAsync(soChungTu, default), Times.Once);
        f.ThuChi.Verify(r => r.ThemAsync(It.IsAny<PhieuThuChi>(), default), Times.Never);
        f.Work.Verify(w => w.RollbackAsync(default), Times.Once);
    }

    [Theory]
    [InlineData("ThanhToanBan", "t", "HoaDon", "h", "maThanhToan", "maHoaDon")]
    [InlineData("KhoanHoan", "k", "PhieuTra", "p", "maKhoanHoan", "maPhieuTra")]
    public void TruyVanDaHachToan_DoiChieuMaKhoanVaDauXacNhan(string bangKhoan, string k,
        string bangGoc, string g, string maKhoan, string maGoc)
    {
        Assert.Matches(
            $@"FROM dbo\.{bangKhoan} AS {k} WITH \(HOLDLOCK\)\s+INNER JOIN dbo\.{bangGoc} AS {g} WITH \(HOLDLOCK\)" +
            $@"\s+ON {g}\.{maGoc} = {k}\.{maGoc}\s+WHERE {k}\.{maKhoan}=@so AND {g}\.lucXacNhan IS NOT NULL",
            SqlPhieuThuChiRepository.SqlDaHachToan);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PhanQuyen_CungMotLanDocVaiTroVaQuyenTrongTransaction(bool thuChi)
    {
        var f = new CounterFixture();
        const string quanLy = "TK-QL";
        var maQuyen = thuChi ? MaQuyenPos.QUY_LAP_THU_CHI : MaQuyenPos.BAN_HUY_HD_NHAP;
        var steps = new List<string>();
        f.Work.Setup(w => w.BeginTransactionAsync(default)).Callback(() => steps.Add("begin"));
        f.CounterAuth.Setup(r => r.LayVaiTroCoQuyenAsync(quanLy, maQuyen, default))
            .Callback(() => steps.Add("quyen-va-vai-tro")).ReturnsAsync("QuanLy");
        f.Work.Setup(w => w.CommitAsync(default)).Callback(() => steps.Add("commit"));
        f.TaoHoaDon();
        f.ThuChi.Setup(r => r.SinhMaAsync(default)).ReturnsAsync("TC-1");
        f.ThuChi.Setup(r => r.ThemAsync(It.IsAny<PhieuThuChi>(), default)).Callback(() => steps.Add("ghi"));
        f.HoaDon.Setup(r => r.CapNhatAsync(It.IsAny<HoaDon>(), default)).Callback(() => steps.Add("ghi"));

        if (thuChi)
        {
            await f.Shift().LapPhieuThuChiAsync(MaCa, quanLy, "Thu", NguonQuy.KetCa,
                PhuongThucThanhToan.TienMat, 10_000, "Thu bổ sung", null, Luc, "req");
        }
        else
        {
            await f.Sale().HuyHoaDonAsync(MaHoaDon, quanLy, "Hủy nháp", null, Luc);
        }

        Assert.Equal(new[] { "begin", "quyen-va-vai-tro", "ghi", "commit" }, steps);
        f.Auth.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("ThuNgan")]
    [InlineData(null)]
    public async Task HuyBan_ChanNeuKhongPhaiQuanLyCoQuyen(string? vaiTroCoQuyen)
    {
        var f = new CounterFixture();
        var hoaDon = f.TaoHoaDon(true);
        f.CounterAuth.Setup(r => r.LayVaiTroCoQuyenAsync(Actor, MaQuyenPos.BAN_HUY_HD_XAC_NHAN, default))
            .ReturnsAsync(vaiTroCoQuyen);

        var error = await Assert.ThrowsAsync<UnauthorizedActionException>(() =>
            f.Sale().HuyHoaDonAsync(MaHoaDon, Actor, "Hủy bán", MaCa, Luc));

        Assert.Equal(MaQuyenPos.BAN_HUY_HD_XAC_NHAN, error.MaQuyen);
        Assert.Equal(TrangThaiChungTu.DaXacNhan, hoaDon.TrangThai);
        f.CounterAuth.Verify(r => r.LayVaiTroCoQuyenAsync(Actor, MaQuyenPos.BAN_HUY_HD_XAC_NHAN, default), Times.Once);
        f.HoaDon.Verify(r => r.CapNhatAsync(It.IsAny<HoaDon>(), default), Times.Never);
        f.Kho.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ThuChi_ChanChungTuDaHachToanVaGuiLaiKhongGhiTrung()
    {
        var f = new CounterFixture();
        LuuKetQua(f);
        f.ThuChi.Setup(r => r.SinhMaAsync(default)).ReturnsAsync("TC-1");
        f.ThuChi.Setup(r => r.DaHachToanAsync(MaHoaDon, default)).ReturnsAsync(true);
        Task<PhieuThuChi> Ghi(string? chungTu, decimal tien = 10_000) =>
            f.Shift().LapPhieuThuChiAsync(MaCa, Actor, "Thu", NguonQuy.KetCa,
                PhuongThucThanhToan.TienMat, tien, "Thu bổ sung", chungTu, Luc, "thu");

        await Assert.ThrowsAsync<BusinessRuleViolationException>(() => Ghi(MaHoaDon));
        var first = await Ghi(null);
        var replay = await Ghi(null, 10_000.00m);
        await Assert.ThrowsAsync<DuplicateRequestException>(() => Ghi(null, 20_000));

        Assert.Equal(first.MaPhieuThuChi, replay.MaPhieuThuChi);
        Assert.Equal(first.SoTien, replay.SoTien);
        f.ThuChi.Verify(r => r.ThemAsync(It.IsAny<PhieuThuChi>(), default), Times.Once);
    }

    [Fact]
    public async Task SuaNhapTra_GiuMaVaNgayLap_ChanLuuHoacXacNhanBanCu()
    {
        var f = new CounterFixture();
        f.TaoHoaDon(true);
        var draft = f.TaoPhieuTra();
        var version = PhienBanNhap.CuaPhieuTra(draft);
        f.Tra.Setup(r => r.SinhMaDongAsync(default)).ReturnsAsync("DT-2");
        f.Tra.Setup(r => r.SinhMaHoanAsync(default)).ReturnsAsync("KH-2");
        var service = f.Return();

        var updated = await service.CapNhatNhapAsync(MaPhieu, MaCa, Actor, version,
            [new(MaDong, 2, 1)], [new(PhuongThucThanhToan.TienMat, 50_000)]);
        f.Tra.Setup(r => r.KhoaTheoMaAsync(MaPhieu, default)).ReturnsAsync(updated);

        Assert.Equal(MaPhieu, updated.MaPhieuTra);
        Assert.Equal(draft.LucLap, updated.LucLap);
        Assert.Equal(2, Assert.Single(updated.DongTras).SoLuongTra);
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() =>
            service.CapNhatNhapAsync(MaPhieu, MaCa, Actor, version, [], []));
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() =>
            service.XacNhanTraAsync(MaPhieu, MaCa, Actor, Luc, version));
        f.Tra.Verify(r => r.CapNhatAsync(It.IsAny<PhieuTra>(), default), Times.Once);
    }

    [Fact]
    public async Task BaoCaoLechCa_LocCaChoThanhToanChiNccVaTongChenhLech()
    {
        var f = new CounterFixture();
        var ca = new CaBan(MaCa, Actor, Luc, 300_000);
        ca.Dong(Actor, Luc, 300_000, 298_000);
        var caKhac = new CaBan("CA-2", "TK-2", Luc, 300_000);
        caKhac.Dong("TK-2", Luc, 300_000, 299_000);
        var ngay = DateOnly.FromDateTime(Luc);
        var tu = Luc.Date;
        var den = tu.AddDays(1);
        f.Ca.Setup(r => r.LayTrongKyAsync(tu, den, default)).ReturnsAsync(new[] { ca, caKhac });
        f.BaoCao.Setup(r => r.LaySuKienAsync(tu, den, default)).ReturnsAsync(new SuKienBanTra[]
        {
            new(Luc, MaHoaDon, MaCa, "DaoThanhToan", null, 0, 10_000, PhuongThucThanhToan.TienMat),
            new(Luc, MaHoaDon, caKhac.MaCa, "DaoThanhToan", null, 0, 20_000, PhuongThucThanhToan.ChuyenKhoan)
        });
        var chiNcc = new Mock<IChiNccSoQuyRepository>();
        chiNcc.Setup(r => r.LayChiNccAsync(tu, den, false, default)).ReturnsAsync(
            [new("NCC-1", MaCa, Luc, NguonQuy.KetCa, PhuongThucThanhToan.TienMat, 15_000m, "PN-1"),
             new("NCC-2", caKhac.MaCa, Luc, NguonQuy.KetCa, PhuongThucThanhToan.TienMat, 99_000m, "PN-2")]);
        var report = new BaoCaoThanhToanLechCa(f.Auth.Object, TimeZoneInfo.Utc, f.BaoCao.Object, f.Ca.Object,
            f.BaoCaoKho.Object, f.Work.Object, chiNcc.Object);

        var result = await report.ThucThiAsync(new BoLocThanhToanLechCaDto(ngay, ngay, MaCa), Actor, default);

        Assert.Equal(4, result.Dong.Count);
        Assert.Equal(10_000m, result.Dong[0][3]);
        Assert.Equal(15_000m, result.Dong[0][6]);
        Assert.Equal(0m, result.Dong[1][3]);
        Assert.Equal(MaCa, result.Dong[2][0]);
        Assert.Equal(-2_000m, result.Dong[3][10]);
        chiNcc.Verify(r => r.LayChiNccAsync(tu, den, false, default), Times.Once);
    }

    [Theory]
    [InlineData("DaDong", 0, 20_000)]
    [InlineData("DangMo", 50_000, 0)]
    public async Task BaoCaoLechCa_LocTheoCuoiKyVaGiuDaoTuCaDaDongTruocKy(string trangThai,
        int thuTienMat, int daoChuyenKhoan)
    {
        var f = new CounterFixture();
        var tu = Luc.Date;
        var den = tu.AddDays(1);
        var caCu = new CaBan("CA-CU", Actor, tu.AddDays(-1), 100_000m);
        caCu.Dong(Actor, tu.AddHours(-1), 100_000m, 100_000m);
        var caTrongKy = new CaBan(MaCa, Actor, Luc, 100_000m);
        caTrongKy.Dong(Actor, den.AddHours(1), 150_000m, 150_000m);
        f.Ca.Setup(r => r.LayTrongKyAsync(tu, den, default)).ReturnsAsync(new[] { caTrongKy });
        f.Ca.Setup(r => r.LayTheoMaAsync(caCu.MaCa, default)).ReturnsAsync(caCu);
        f.BaoCao.Setup(r => r.LaySuKienAsync(tu, den, default)).ReturnsAsync(new SuKienBanTra[]
        {
            new(Luc, "HD-CU", caCu.MaCa, "DaoThanhToan", null, 0, 20_000m, PhuongThucThanhToan.ChuyenKhoan),
            new(Luc, MaHoaDon, MaCa, "ThuBan", null, 0, 50_000m, PhuongThucThanhToan.TienMat)
        });
        var chiNcc = new Mock<IChiNccSoQuyRepository>();
        chiNcc.Setup(r => r.LayChiNccAsync(tu, den, false, default)).ReturnsAsync([]);
        var report = new BaoCaoThanhToanLechCa(f.Auth.Object, TimeZoneInfo.Utc, f.BaoCao.Object, f.Ca.Object,
            f.BaoCaoKho.Object, f.Work.Object, chiNcc.Object);
        var ngay = DateOnly.FromDateTime(Luc);

        var result = await report.ThucThiAsync(new BoLocThanhToanLechCaDto(ngay, ngay, TrangThaiCa: trangThai), Actor, default);

        Assert.Equal((decimal)thuTienMat, result.Dong[0][1]);
        Assert.Equal((decimal)daoChuyenKhoan, result.Dong[1][3]);
        if (trangThai == "DangMo")
        {
            Assert.Equal(4, result.Dong.Count);
            Assert.Equal(MaCa, result.Dong[2][0]);
            Assert.Equal(150_000m, result.Dong[2][8]);
            Assert.Null(result.Dong[2][9]);
            Assert.Null(result.Dong[2][10]);
        }
        else
        {
            Assert.Equal(3, result.Dong.Count);
        }
    }

    private static void LuuKetQua(CounterFixture f)
    {
        var store = new Dictionary<string, KetQuaYeuCauQuay>();
        f.Requests.Setup(r => r.KhoaVaDocAsync(It.IsAny<string>(), default))
            .ReturnsAsync((string khoa, CancellationToken _) => store.GetValueOrDefault(khoa));
        f.Requests.Setup(r => r.ThemAsync(It.IsAny<string>(), It.IsAny<KetQuaYeuCauQuay>(), default))
            .Callback((string khoa, KetQuaYeuCauQuay ketQua, CancellationToken _) => store.Add(khoa, ketQua))
            .Returns(Task.CompletedTask);
    }
}
