using Moq;
using Pos.Contracts.Reports;
using Pos.Counter.Reports;
using Pos.Domain.Constants;
using Pos.Domain.Entities;
using Pos.Domain.Exceptions;
using Pos.Domain.Interfaces;
using static Pos.Tests.Counter.CounterFixture;

namespace Pos.Tests.Counter;

public sealed class CounterReportTests
{
    private static readonly TimeZoneInfo MuiGio = TimeZoneInfo.CreateCustomTimeZone("UTC+7",
        TimeSpan.FromHours(7), "UTC+7", "UTC+7");
    private static readonly DateOnly Ngay = new(2026, 11, 28);

    [Theory]
    [InlineData(MaQuyenPos.BC_CUOI_NGAY)]
    [InlineData(MaQuyenPos.BC_BAN_TRA)]
    [InlineData(MaQuyenPos.BC_THANH_TOAN_CA)]
    public async Task BaoCao_ThieuQuyenChanTruocTruyVan(string quyen)
    {
        var f = new CounterFixture();
        IBaoCaoNghiepVu baoCao = quyen switch
        {
            MaQuyenPos.BC_CUOI_NGAY => new BaoCaoTongHopCuoiNgay(f.Auth.Object, MuiGio, f.BaoCao.Object,
                f.BaoCaoKho.Object, f.Work.Object, f.Ca.Object, Mock.Of<IChiNccSoQuyRepository>()),
            MaQuyenPos.BC_BAN_TRA => new BaoCaoBanTra(f.Auth.Object, MuiGio, f.BaoCao.Object, f.Work.Object),
            _ => new BaoCaoThanhToanLechCa(f.Auth.Object, MuiGio, f.BaoCao.Object, f.Ca.Object,
                f.BaoCaoKho.Object, f.Work.Object, Mock.Of<IChiNccSoQuyRepository>())
        };
        f.Auth.Setup(a => a.KiemTraQuyenAsync(Actor, quyen, default)).ThrowsAsync(new UnauthorizedActionException(quyen));

        var ex = await Assert.ThrowsAsync<UnauthorizedActionException>(
            () => baoCao.ThucThiAsync(new(Ngay, Ngay), Actor, default));

        Assert.Equal(quyen, ex.MaQuyen);
        f.BaoCao.VerifyNoOtherCalls();
        f.Work.Verify(w => w.BeginTransactionAsync(default), Times.Never);
    }

    [Fact]
    public async Task BaoCaoBanTra_DungQuyenKhoangUtcVaTongHopTruocKhiXuat()
    {
        var f = new CounterFixture();
        IBaoCaoNghiepVu baoCao = new BaoCaoBanTra(f.Auth.Object, MuiGio, f.BaoCao.Object, f.Work.Object);
        var tu = new DateTime(2026, 11, 27, 17, 0, 0, DateTimeKind.Utc);
        var den = tu.AddDays(1);
        var steps = new List<string>();
        f.Auth.Setup(a => a.KiemTraQuyenAsync(Actor, MaQuyenPos.BC_BAN_TRA, default))
            .Callback(() => steps.Add("quyen")).Returns(Task.CompletedTask);
        f.BaoCao.Setup(r => r.LaySuKienAsync(tu, den, default))
            .Callback(() => steps.Add("truy van"))
            .ReturnsAsync(new SuKienBanTra[]
            {
                new(Luc, "HD-1", MaCa, "Ban", "MH-1", 3, 75_000m, null),
                new(Luc, "HD-2", MaCa, "DaoBan", "MH-1", 1, 25_000m, null),
                new(Luc, "PT-1", MaCa, "Tra", "MH-1", 1, 25_000m, null),
                new(Luc, "HD-1", MaCa, "ThuBan", null, 0, 75_000m, PhuongThucThanhToan.TienMat)
            });

        var result = await baoCao.ThucThiAsync(new BoLocBanTraDto(Ngay, Ngay, "mh-1"), Actor, default);

        Assert.Equal(new[] { "quyen", "truy van" }, steps);
        Assert.Equal(baoCao.TenBaoCao, result.TenBaoCao);
        Assert.Equal(new object?[] { "MH-1", 3L, 1L, 1L, 1L, 75_000m, 25_000m, 50_000m, 25_000m, 25_000m },
            result.Dong[0]);
        f.BaoCao.Verify(r => r.LaySuKienAsync(tu, den, default), Times.Once);
    }

    [Fact]
    public async Task BaoCaoCuoiNgay_DungMotLanDocChiNccChoTongHopChiTietVaDoiSoat()
    {
        var f = new CounterFixture();
        var tu = Luc.Date;
        var den = tu.AddDays(1);
        var lucMo = tu.AddHours(-2);
        var ca = new CaBan(MaCa, Actor, lucMo, 100_000m);
        ca.Dong(Actor, den.AddHours(1), 200_000m, 200_000m);
        f.Ca.Setup(r => r.LayTrongKyAsync(tu, den, default)).ReturnsAsync(new[] { ca });
        var suKien = new SuKienBanTra[]
        {
            new(Luc, MaHoaDon, MaCa, "Ban", "MH-1", 2, 50_000m, null),
            new(Luc, MaHoaDon, MaCa, "ThuBan", null, 0, 50_000m, PhuongThucThanhToan.TienMat)
        };
        f.BaoCao.Setup(r => r.LaySuKienAsync(tu, den, default)).ReturnsAsync(suKien);
        f.BaoCao.Setup(r => r.LaySuKienAsync(lucMo, den, default)).ReturnsAsync(suKien);
        var chiNcc = new Mock<IChiNccSoQuyRepository>(MockBehavior.Strict);
        chiNcc.Setup(r => r.LayChiNccAsync(lucMo, den, true, default)).ReturnsAsync(new ChiNhaCungCapSoQuy[]
        {
            new("NCC-HOM-TRUOC", MaCa, lucMo.AddHours(1), NguonQuy.KetCa, PhuongThucThanhToan.TienMat, 5_000m, "PN-1"),
            new("NCC-1", MaCa, Luc, NguonQuy.KetCa, PhuongThucThanhToan.TienMat, 10_000m, "PN-2"),
            new("NCC-2", null, Luc, NguonQuy.QuyCuaHang, PhuongThucThanhToan.TienMat, 20_000m, "PN-3"),
            new("NCC-3", null, Luc, NguonQuy.QuyCuaHang, PhuongThucThanhToan.ChuyenKhoan, 30_000m, "PN-4")
        });
        var baoCao = new BaoCaoTongHopCuoiNgay(f.Auth.Object, TimeZoneInfo.Utc, f.BaoCao.Object,
            f.BaoCaoKho.Object, f.Work.Object, f.Ca.Object, chiNcc.Object);

        var ketQua = await baoCao.ThucThiChiTietAsync(new(Ngay, Ngay), Actor, default);

        Assert.Equal(MaHoaDon, Assert.Single(ketQua.ChungTu).MaChungTu);
        Assert.Equal(new[] { "NCC-1", "NCC-2", "NCC-3" }, ketQua.ChiNcc.Select(c => c.Ma));
        Assert.Equal(new[] { 10_000m, 20_000m, 30_000m }, ketQua.TongHop.Dong.Skip(9).Take(3).Select(r => (decimal)r[2]!));
        var doiSoat = Assert.Single(ketQua.Ca);
        Assert.False(doiSoat.DaDong);
        Assert.Equal(135_000m, doiSoat.TienDuKien);
        chiNcc.Verify(r => r.LayChiNccAsync(lucMo, den, true, default), Times.Once);
        f.BaoCaoKho.VerifyNoOtherCalls();
        f.BaoCao.Verify(r => r.TinhChiNccTuKetTrongKyAsync(It.IsAny<string>(), It.IsAny<DateTime>(),
            It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task BaoCaoTongQuanCuoiNgay_TinhDungKpiTangTruongBieuDoVaTopHang()
    {
        var f = new CounterFixture();
        var danhMuc = new Mock<IDanhMucRepository>();
        danhMuc.Setup(d => d.TimMatHangAsync(null, null, default)).ReturnsAsync(new[]
        {
            new MatHang("MH-1", "NH-1", "Sữa tươi 1L", "Hộp", 25_000m),
            new MatHang("MH-2", "NH-1", "Bánh quy bơ", "Gói", 40_000m)
        });

        // 2026-10-15 (Thứ 5) theo UTC+7 -> UTC [2026-10-14 17:00, 2026-10-15 17:00)
        var ngay = new DateOnly(2026, 10, 15);
        var tuThangUtc = new DateTime(2026, 9, 30, 17, 0, 0, DateTimeKind.Utc);
        var denThangUtc = new DateTime(2026, 10, 31, 17, 0, 0, DateTimeKind.Utc);
        var tuThangTruocNgayUtc = new DateTime(2026, 9, 14, 17, 0, 0, DateTimeKind.Utc);
        var denThangTruocNgayUtc = new DateTime(2026, 9, 15, 17, 0, 0, DateTimeKind.Utc);

        // Hôm nay 2026-10-15 lúc 09:00 giờ VN (02:00 UTC): bán 4 MH-1 (100k) + 1 MH-2 (40k), trả 1 MH-1 (25k) => DoanhThu = 140k, Tra = 25k, Thuan = 115k
        var lucHomNay = new DateTime(2026, 10, 15, 2, 0, 0, DateTimeKind.Utc);
        // Hôm qua 2026-10-14 lúc 14:00 giờ VN (07:00 UTC): bán 2 MH-1 (50k) => Thuan = 50k => tăng (115-50)/50 = +130%
        var lucHomQua = new DateTime(2026, 10, 14, 7, 0, 0, DateTimeKind.Utc);
        // Cùng kỳ tháng trước 2026-09-15 lúc 10:00 giờ VN (03:00 UTC): bán 200k => giảm (115-200)/200 = -42.5%
        var lucThangTruoc = new DateTime(2026, 9, 15, 3, 0, 0, DateTimeKind.Utc);

        f.BaoCao.Setup(r => r.LaySuKienAsync(tuThangUtc, denThangUtc, default)).ReturnsAsync(new SuKienBanTra[]
        {
            new(lucHomNay, "HD-1", MaCa, "Ban", "MH-1", 4, 100_000m, null),
            new(lucHomNay, "HD-1", MaCa, "Ban", "MH-2", 1, 40_000m, null),
            new(lucHomNay, "PT-1", MaCa, "Tra", "MH-1", 1, 25_000m, null),
            new(lucHomQua, "HD-0", MaCa, "Ban", "MH-1", 2, 50_000m, null)
        });
        f.BaoCao.Setup(r => r.LaySuKienAsync(tuThangTruocNgayUtc, denThangTruocNgayUtc, default))
            .ReturnsAsync(new SuKienBanTra[]
            {
                new(lucThangTruoc, "HD-OLD", MaCa, "Ban", "MH-2", 5, 200_000m, null)
            });

        var svc = new BaoCaoTongQuanCuoiNgay(f.Auth.Object, MuiGio, f.BaoCao.Object, danhMuc.Object, f.Work.Object);
        var kq = await svc.LayDuLieuAsync(ngay, KyBieuDoTongQuan.ThangNay, KyBieuDoTongQuan.ThangNay, Actor, default);

        Assert.Equal(140_000m, kq.KetQuaTrongNgay.DoanhThu);
        Assert.Equal(1, kq.KetQuaTrongNgay.SoHoaDon);
        Assert.Equal(25_000m, kq.KetQuaTrongNgay.GiaTriTraHang);
        Assert.Equal(1, kq.KetQuaTrongNgay.SoPhieuTra);
        Assert.Equal(115_000m, kq.KetQuaTrongNgay.DoanhThuThuan);
        Assert.Equal(130m, kq.KetQuaTrongNgay.TyLeSoVoiHomQua);
        Assert.Equal(-42.5m, kq.KetQuaTrongNgay.TyLeSoVoiThangTruoc);

        // Biểu đồ tháng 10: tổng thuần = 115k + 50k = 165k
        Assert.Equal(165_000m, kq.BieuDoDoanhThu.TongDoanhThuThuan);
        Assert.Equal(31, kq.BieuDoDoanhThu.TheoNgay.Count);
        Assert.Equal(115_000m, kq.BieuDoDoanhThu.TheoNgay[14].DoanhThuThuan); // ngày 15
        Assert.Equal(50_000m, kq.BieuDoDoanhThu.TheoNgay[13].DoanhThuThuan);  // ngày 14
        Assert.Equal(115_000m, kq.BieuDoDoanhThu.TheoGio[9].DoanhThuThuan);   // 09:00 VN
        Assert.Equal(50_000m, kq.BieuDoDoanhThu.TheoGio[14].DoanhThuThuan);   // 14:00 VN
        Assert.Equal(115_000m, kq.BieuDoDoanhThu.TheoThu[3].DoanhThuThuan);   // Thứ 5

        // Top hàng tháng 10: MH-1 = (4-1+2)=5 hộp, 125k; MH-2 = 1 gói, 40k
        Assert.Equal(2, kq.TopHangBanChay.TheoDoanhThu.Count);
        Assert.Equal("Sữa tươi 1L", kq.TopHangBanChay.TheoDoanhThu[0].TenHang);
        Assert.Equal(125_000m, kq.TopHangBanChay.TheoDoanhThu[0].DoanhThuThuan);
        Assert.Equal(5L, kq.TopHangBanChay.TheoSoLuong[0].SoLuongThuan);
    }
}
