using System.Globalization;
using Pos.Contracts;
using Pos.Counter.Services;
using Pos.Domain.Constants;
using Pos.Domain.Interfaces;

namespace Pos.Counter.Reports;

public static class KyBieuDoTongQuan
{
    public const string HomNay = "hom_nay";
    public const string BayNgay = "7_ngay";
    public const string ThangNay = "thang_nay";
    public const string ThangTruoc = "thang_truoc";
    public const string NamNay = "nam_nay";

    public static string ChuanHoa(string? ky) => ky switch
    {
        HomNay => HomNay,
        BayNgay => BayNgay,
        ThangTruoc => ThangTruoc,
        NamNay => NamNay,
        _ => ThangNay
    };
}

public sealed record KetQuaBanHangNgayDto(
    DateOnly Ngay,
    decimal DoanhThu,
    int SoHoaDon,
    int SoHoaDonHuy,
    decimal GiaTriTraHang,
    int SoPhieuTra,
    decimal DoanhThuThuan,
    decimal DoanhThuThuanHomQua,
    decimal TyLeSoVoiHomQua,
    decimal DoanhThuThuanCungKyThangTruoc,
    decimal TyLeSoVoiThangTruoc);

public sealed record DiemBieuDoDoanhThuDto(
    string Nhan,
    string TieuDeChiTiet,
    decimal DoanhThuBan,
    decimal GiaTriDaoVaTra,
    decimal DoanhThuThuan);

public sealed record BieuDoDoanhThuDto(
    string Ky,
    DateOnly TuNgay,
    DateOnly DenNgay,
    decimal TongDoanhThuThuan,
    IReadOnlyList<DiemBieuDoDoanhThuDto> TheoNgay,
    IReadOnlyList<DiemBieuDoDoanhThuDto> TheoGio,
    IReadOnlyList<DiemBieuDoDoanhThuDto> TheoThu);

public sealed record MatHangBanChayDto(
    string MaHang,
    string TenHang,
    string DonViTinh,
    long SoLuongThuan,
    decimal DoanhThuThuan);

public sealed record TopHangBanChayDto(
    string Ky,
    DateOnly TuNgay,
    DateOnly DenNgay,
    IReadOnlyList<MatHangBanChayDto> TheoDoanhThu,
    IReadOnlyList<MatHangBanChayDto> TheoSoLuong);

public sealed record DuLieuTongQuanCuoiNgay(
    KetQuaBanHangNgayDto KetQuaTrongNgay,
    BieuDoDoanhThuDto BieuDoDoanhThu,
    TopHangBanChayDto TopHangBanChay);

public sealed class BaoCaoTongQuanCuoiNgay(
    IAuthorizationService auth,
    TimeZoneInfo muiGio,
    ICounterReportRepository reports,
    IDanhMucRepository danhMuc,
    IUnitOfWork work)
{
    public async Task<DuLieuTongQuanCuoiNgay> LayDuLieuAsync(
        DateOnly ngay,
        string? kyDoanhThu,
        string? kyTopHang,
        string maTaiKhoan,
        CancellationToken ct)
    {
        await auth.KiemTraQuyenAsync(maTaiKhoan, MaQuyenPos.BC_CUOI_NGAY, ct);

        var kyDt = KyBieuDoTongQuan.ChuanHoa(kyDoanhThu);
        var kyTop = KyBieuDoTongQuan.ChuanHoa(kyTopHang);
        var (tuDt, denDt) = TinhKhoangNgay(ngay, kyDt);
        var (tuTop, denTop) = TinhKhoangNgay(ngay, kyTop);
        var homQua = ngay.AddDays(-1);
        var cungKyThangTruoc = ngay.AddMonths(-1);

        return await work.ThucThiAsync(async () =>
        {
            var suKienDt = await LaySuKienBanTraAsync(tuDt, denDt, ct);
            var suKienTop = kyTop == kyDt ? suKienDt : await LaySuKienBanTraAsync(tuTop, denTop, ct);

            var suKienNgay = await LaySuKienMotNgayAsync(ngay, tuDt, denDt, suKienDt, ct);
            var suKienHomQua = await LaySuKienMotNgayAsync(homQua, tuDt, denDt, suKienDt, ct);
            var suKienThangTruoc = await LaySuKienMotNgayAsync(cungKyThangTruoc, tuDt, denDt, suKienDt, ct);

            var matHangs = suKienTop.Count > 0
                ? (await danhMuc.TimMatHangAsync(null, null, ct))
                    .ToDictionary(m => m.MaHang, StringComparer.Ordinal)
                : new Dictionary<string, Pos.Domain.Entities.MatHang>(StringComparer.Ordinal);

            var ketQuaNgay = TongHopKetQuaNgay(ngay, suKienNgay, suKienHomQua, suKienThangTruoc);
            var bieuDoDt = TongHopBieuDoDoanhThu(kyDt, tuDt, denDt, suKienDt);
            var topHang = TongHopTopHang(kyTop, tuTop, denTop, suKienTop, matHangs);

            return new DuLieuTongQuanCuoiNgay(ketQuaNgay, bieuDoDt, topHang);
        }, ct);
    }

    public async Task<BieuDoDoanhThuDto> LayBieuDoDoanhThuAsync(
        DateOnly ngay, string? kyDoanhThu, string maTaiKhoan, CancellationToken ct)
    {
        await auth.KiemTraQuyenAsync(maTaiKhoan, MaQuyenPos.BC_CUOI_NGAY, ct);
        var ky = KyBieuDoTongQuan.ChuanHoa(kyDoanhThu);
        var (tu, den) = TinhKhoangNgay(ngay, ky);
        var suKien = await work.ThucThiAsync(() => LaySuKienBanTraAsync(tu, den, ct), ct);
        return TongHopBieuDoDoanhThu(ky, tu, den, suKien);
    }

    public async Task<TopHangBanChayDto> LayTopHangBanChayAsync(
        DateOnly ngay, string? kyTopHang, string maTaiKhoan, CancellationToken ct)
    {
        await auth.KiemTraQuyenAsync(maTaiKhoan, MaQuyenPos.BC_CUOI_NGAY, ct);
        var ky = KyBieuDoTongQuan.ChuanHoa(kyTopHang);
        var (tu, den) = TinhKhoangNgay(ngay, ky);
        return await work.ThucThiAsync(async () =>
        {
            var suKien = await LaySuKienBanTraAsync(tu, den, ct);
            var matHangs = suKien.Count > 0
                ? (await danhMuc.TimMatHangAsync(null, null, ct))
                    .ToDictionary(m => m.MaHang, StringComparer.Ordinal)
                : new Dictionary<string, Pos.Domain.Entities.MatHang>(StringComparer.Ordinal);
            return TongHopTopHang(ky, tu, den, suKien, matHangs);
        }, ct);
    }

    private async Task<IReadOnlyList<SuKienBanTra>> LaySuKienBanTraAsync(DateOnly tu, DateOnly den, CancellationToken ct)
    {
        var (tuUtc, denUtc) = ChuyenSangUtc(tu, den);
        var tatCa = await reports.LaySuKienAsync(tuUtc, denUtc, ct);
        return tatCa.Where(s => s.Loai is "Ban" or "DaoBan" or "Tra").ToArray();
    }

    private async Task<IReadOnlyList<SuKienBanTra>> LaySuKienMotNgayAsync(
        DateOnly ngay, DateOnly tuCache, DateOnly denCache, IReadOnlyList<SuKienBanTra> cache, CancellationToken ct)
    {
        if (ngay >= tuCache && ngay <= denCache)
        {
            var (tuUtc, denUtc) = ChuyenSangUtc(ngay, ngay);
            return cache.Where(s => s.LucUtc >= tuUtc && s.LucUtc < denUtc).ToArray();
        }
        return await LaySuKienBanTraAsync(ngay, ngay, ct);
    }

    private (DateTime TuUtc, DateTime DenUtc) ChuyenSangUtc(DateOnly tu, DateOnly den) => (
        TimeZoneInfo.ConvertTimeToUtc(tu.ToDateTime(TimeOnly.MinValue), muiGio),
        TimeZoneInfo.ConvertTimeToUtc(den.AddDays(1).ToDateTime(TimeOnly.MinValue), muiGio));

    private DateTime GioDiaPhuong(DateTime lucUtc)
        => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(lucUtc, DateTimeKind.Utc), muiGio);

    private static (DateOnly Tu, DateOnly Den) TinhKhoangNgay(DateOnly ngay, string ky) => ky switch
    {
        KyBieuDoTongQuan.HomNay => (ngay, ngay),
        KyBieuDoTongQuan.BayNgay => (ngay.AddDays(-6), ngay),
        KyBieuDoTongQuan.ThangTruoc => TinhThang(ngay.AddMonths(-1)),
        KyBieuDoTongQuan.NamNay => (new DateOnly(ngay.Year, 1, 1), new DateOnly(ngay.Year, 12, 31)),
        _ => TinhThang(ngay)
    };

    private static (DateOnly Tu, DateOnly Den) TinhThang(DateOnly moc) => (
        new DateOnly(moc.Year, moc.Month, 1),
        new DateOnly(moc.Year, moc.Month, DateTime.DaysInMonth(moc.Year, moc.Month)));

    private static KetQuaBanHangNgayDto TongHopKetQuaNgay(
        DateOnly ngay,
        IReadOnlyList<SuKienBanTra> suKienNgay,
        IReadOnlyList<SuKienBanTra> suKienHomQua,
        IReadOnlyList<SuKienBanTra> suKienThangTruoc)
    {
        var ban = TongTien(suKienNgay, "Ban");
        var dao = TongTien(suKienNgay, "DaoBan");
        var tra = TongTien(suKienNgay, "Tra");
        var doanhThu = ban - dao;
        var doanhThuThuan = doanhThu - tra;
        var soHoaDon = DemChungTu(suKienNgay, "Ban");
        var soHoaDonHuy = DemChungTu(suKienNgay, "DaoBan");
        var soPhieuTra = DemChungTu(suKienNgay, "Tra");

        var thuanHomQua = TinhDoanhThuThuan(suKienHomQua);
        var thuanThangTruoc = TinhDoanhThuThuan(suKienThangTruoc);

        return new KetQuaBanHangNgayDto(
            ngay,
            doanhThu,
            soHoaDon,
            soHoaDonHuy,
            tra,
            soPhieuTra,
            doanhThuThuan,
            thuanHomQua,
            TinhTyLeTangTruong(doanhThuThuan, thuanHomQua),
            thuanThangTruoc,
            TinhTyLeTangTruong(doanhThuThuan, thuanThangTruoc));
    }

    private BieuDoDoanhThuDto TongHopBieuDoDoanhThu(
        string ky, DateOnly tu, DateOnly den, IReadOnlyList<SuKienBanTra> suKien)
    {
        var tongThuan = TinhDoanhThuThuan(suKien);

        // 1. Theo ngày (hoặc theo tháng khi chọn Năm nay)
        var theoNgay = new List<DiemBieuDoDoanhThuDto>();
        if (ky == KyBieuDoTongQuan.NamNay)
        {
            var nhomThang = suKien.GroupBy(s => GioDiaPhuong(s.LucUtc).Month)
                .ToDictionary(g => g.Key, g => g.ToArray());
            for (var thang = 1; thang <= 12; thang++)
            {
                nhomThang.TryGetValue(thang, out var ds);
                theoNgay.Add(TaoDiem($"T{thang:00}", $"Tháng {thang:00}/{tu.Year}", ds));
            }
        }
        else
        {
            var nhomNgay = suKien.GroupBy(s => DateOnly.FromDateTime(GioDiaPhuong(s.LucUtc)))
                .ToDictionary(g => g.Key, g => g.ToArray());
            var dinhDangNhan = ky is KyBieuDoTongQuan.ThangNay or KyBieuDoTongQuan.ThangTruoc ? "dd" : "dd/MM";
            for (var d = tu; d <= den; d = d.AddDays(1))
            {
                nhomNgay.TryGetValue(d, out var ds);
                theoNgay.Add(TaoDiem(
                    d.ToString(dinhDangNhan, CultureInfo.InvariantCulture),
                    $"Ngày {d:dd/MM/yyyy}",
                    ds));
            }
        }

        // 2. Theo giờ (00..23)
        var nhomGio = suKien.GroupBy(s => GioDiaPhuong(s.LucUtc).Hour)
            .ToDictionary(g => g.Key, g => g.ToArray());
        var theoGio = new List<DiemBieuDoDoanhThuDto>(24);
        for (var gio = 0; gio < 24; gio++)
        {
            nhomGio.TryGetValue(gio, out var ds);
            theoGio.Add(TaoDiem($"{gio:00}", $"{gio:00}:00 – {gio:00}:59", ds));
        }

        // 3. Theo thứ (Thứ 2 .. Chủ nhật)
        var nhomThu = suKien.GroupBy(s => GioDiaPhuong(s.LucUtc).DayOfWeek)
            .ToDictionary(g => g.Key, g => g.ToArray());
        (DayOfWeek Thu, string Nhan, string ChiTiet)[] cacThu =
        [
            (DayOfWeek.Monday, "Thứ 2", "Thứ 2"),
            (DayOfWeek.Tuesday, "Thứ 3", "Thứ 3"),
            (DayOfWeek.Wednesday, "Thứ 4", "Thứ 4"),
            (DayOfWeek.Thursday, "Thứ 5", "Thứ 5"),
            (DayOfWeek.Friday, "Thứ 6", "Thứ 6"),
            (DayOfWeek.Saturday, "Thứ 7", "Thứ 7"),
            (DayOfWeek.Sunday, "Chủ nhật", "Chủ nhật")
        ];
        var theoThu = new List<DiemBieuDoDoanhThuDto>(7);
        foreach (var (thu, nhan, chiTiet) in cacThu)
        {
            nhomThu.TryGetValue(thu, out var ds);
            theoThu.Add(TaoDiem(nhan, chiTiet, ds));
        }

        return new BieuDoDoanhThuDto(ky, tu, den, tongThuan, theoNgay, theoGio, theoThu);
    }

    private static TopHangBanChayDto TongHopTopHang(
        string ky, DateOnly tu, DateOnly den,
        IReadOnlyList<SuKienBanTra> suKien,
        IReadOnlyDictionary<string, Pos.Domain.Entities.MatHang> matHangs)
    {
        var danhSach = suKien
            .Where(s => !string.IsNullOrWhiteSpace(s.MaHang))
            .GroupBy(s => s.MaHang!, StringComparer.Ordinal)
            .Select(g =>
            {
                var slBan = g.Where(s => s.Loai == "Ban").Sum(s => (long)s.SoLuong);
                var slDao = g.Where(s => s.Loai == "DaoBan").Sum(s => (long)s.SoLuong);
                var slTra = g.Where(s => s.Loai == "Tra").Sum(s => (long)s.SoLuong);
                var slThuan = slBan - slDao - slTra;

                var tienThuan = TinhDoanhThuThuan(g);
                var hasInfo = matHangs.TryGetValue(g.Key, out var mh);
                var ten = hasInfo ? mh!.TenHang : g.Key;
                var dvt = hasInfo ? mh!.DonViTinh : "";
                return new MatHangBanChayDto(g.Key, ten, dvt, slThuan, tienThuan);
            })
            .ToArray();

        var theoDoanhThu = danhSach
            .Where(x => x.DoanhThuThuan > 0)
            .OrderByDescending(x => x.DoanhThuThuan)
            .ThenByDescending(x => x.SoLuongThuan)
            .ThenBy(x => x.TenHang, StringComparer.OrdinalIgnoreCase)
            .Take(10)
            .ToArray();

        var theoSoLuong = danhSach
            .Where(x => x.SoLuongThuan > 0)
            .OrderByDescending(x => x.SoLuongThuan)
            .ThenByDescending(x => x.DoanhThuThuan)
            .ThenBy(x => x.TenHang, StringComparer.OrdinalIgnoreCase)
            .Take(10)
            .ToArray();

        return new TopHangBanChayDto(ky, tu, den, theoDoanhThu, theoSoLuong);
    }

    private static DiemBieuDoDoanhThuDto TaoDiem(string nhan, string chiTiet, SuKienBanTra[]? ds)
    {
        if (ds is null || ds.Length == 0)
            return new DiemBieuDoDoanhThuDto(nhan, chiTiet, 0m, 0m, 0m);

        var ban = TongTien(ds, "Ban");
        var dao = TongTien(ds, "DaoBan");
        var tra = TongTien(ds, "Tra");
        return new DiemBieuDoDoanhThuDto(nhan, chiTiet, ban, dao + tra, ban - dao - tra);
    }

    private static decimal TongTien(IEnumerable<SuKienBanTra> rows, string loai)
        => rows.Where(s => s.Loai == loai).Sum(s => s.SoTien);

    private static int DemChungTu(IEnumerable<SuKienBanTra> rows, string loai)
        => rows.Where(s => s.Loai == loai).Select(s => s.MaChungTu).Distinct(StringComparer.Ordinal).Count();

    private static decimal TinhDoanhThuThuan(IEnumerable<SuKienBanTra> rows)
    {
        decimal tong = 0m;
        foreach (var s in rows)
        {
            if (s.Loai == "Ban") tong += s.SoTien;
            else if (s.Loai is "DaoBan" or "Tra") tong -= s.SoTien;
        }
        return tong;
    }

    private static decimal TinhTyLeTangTruong(decimal hienTai, decimal kyTruoc)
    {
        if (kyTruoc == 0m)
        {
            if (hienTai == 0m) return 0m;
            return hienTai > 0m ? 100m : -100m;
        }
        return Math.Round((hienTai - kyTruoc) / Math.Abs(kyTruoc) * 100m, 2, MidpointRounding.AwayFromZero);
    }
}
