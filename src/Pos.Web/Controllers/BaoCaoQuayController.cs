using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Pos.Contracts;
using Pos.Contracts.Reports;
using Pos.Counter.Reports;
using Pos.Domain.Constants;
using Pos.Domain.Exceptions;
using Pos.Domain.Interfaces;
using Pos.Web.Sql;
using Pos.Web.ViewModels.BaoCaoQuay;
using Pos.Web.ViewModels.CaBan;

namespace Pos.Web.Controllers;

public sealed class BaoCaoQuayController(IAuthorizationService auth, BaoCaoTongHopCuoiNgay cuoiNgay,
    BaoCaoTongQuanCuoiNgay tongQuan, BaoCaoBanTra banTra, BaoCaoThanhToanLechCa thanhToan,
    ICaBanRepository shifts, IDanhMucRepository danhMuc, ITaiKhoanRepository taiKhoan,
    IUnitOfWork work, SoQuyQuery soQuy, TimeProvider clock, TimeZoneInfo zone)
    : QuayDemoController(auth)
{
    [HttpGet]
    public Task<IActionResult> CuoiNgay([FromQuery] LocBaoCaoQuayViewModel loc, CancellationToken ct,
        bool csv = false, string? kyDoanhThu = null, string? kyTopHang = null)
    {
        var ngay = loc.Ngay ?? HomNay;
        return HienThiAsync(loc with { Ngay = ngay }, csv, nameof(CuoiNgay), cuoiNgay, new(ngay, ngay), 2, ct,
            kyDoanhThu, kyTopHang);
    }

    [HttpGet]
    public Task<IActionResult> BieuDoDoanhThu(DateOnly? ngay, string? ky, CancellationToken ct) =>
        QuaQuyenAsync(MaQuyenPos.BC_CUOI_NGAY, async actor =>
        {
            var moc = ngay ?? HomNay;
            if (moc == DateOnly.MaxValue)
                return BadRequest("Ngày không hợp lệ.");
            return Json(await tongQuan.LayBieuDoDoanhThuAsync(moc, ky, actor.Ma, ct));
        }, ct);

    [HttpGet]
    public Task<IActionResult> TopHangBanChay(DateOnly? ngay, string? ky, CancellationToken ct) =>
        QuaQuyenAsync(MaQuyenPos.BC_CUOI_NGAY, async actor =>
        {
            var moc = ngay ?? HomNay;
            if (moc == DateOnly.MaxValue)
                return BadRequest("Ngày không hợp lệ.");
            return Json(await tongQuan.LayTopHangBanChayAsync(moc, ky, actor.Ma, ct));
        }, ct);

    [HttpGet]
    public Task<IActionResult> BanTra([FromQuery] LocBaoCaoQuayViewModel loc, CancellationToken ct, bool csv = false)
    {
        loc = TrongThang(loc);
        return HienThiAsync(loc, csv, nameof(BanTra), banTra,
            new BoLocBanTraDto(loc.Tu!.Value, loc.Den!.Value, LocMa(loc.MaHang)), 5, ct);
    }

    [HttpGet]
    public Task<IActionResult> ThanhToanLechCa([FromQuery] LocBaoCaoQuayViewModel loc, CancellationToken ct, bool csv = false)
    {
        loc = TrongThang(loc);
        return HienThiAsync(loc, csv, nameof(ThanhToanLechCa), thanhToan,
            new BoLocThanhToanLechCaDto(loc.Tu!.Value, loc.Den!.Value, LocMa(loc.MaCa), loc.TrangThaiCa), 1, ct);
    }

    private Task<IActionResult> HienThiAsync(LocBaoCaoQuayViewModel loc, bool csv, string hanhDong,
        IBaoCaoNghiepVu baoCao, BoLocBaoCaoDto boLoc, int cotTien, CancellationToken ct,
        string? kyDoanhThu = null, string? kyTopHang = null) =>
        QuaQuyenAsync(baoCao.MaQuyenYeuCau, async actor =>
        {
            ViewData["ReportToday"] = HomNay;
            var loi = LoiBoLoc(loc);
            KetQuaBaoCaoDto? ketQua = null;
            BaoCaoCuoiNgayChiTiet? cuoiNgayChiTiet = null;
            DuLieuTongQuanCuoiNgay? duLieuTongQuan = null;
            if (loi is null)
            {
                try
                {
                    if (baoCao is BaoCaoTongHopCuoiNgay baoCaoNgay)
                    {
                        cuoiNgayChiTiet = await baoCaoNgay.ThucThiChiTietAsync(boLoc, actor.Ma, ct);
                        ketQua = cuoiNgayChiTiet.TongHop;
                        if (!csv && loc.Ngay is { } ngay)
                            duLieuTongQuan = await tongQuan.LayDuLieuAsync(ngay, kyDoanhThu, kyTopHang, actor.Ma, ct);
                    }
                    else
                        ketQua = await baoCao.ThucThiAsync(boLoc, actor.Ma, ct);
                }
                catch (BusinessRuleViolationException ex)
                {
                    loi = ex.Message;
                }
            }
            string[]? cacCa = null;
            if (hanhDong == nameof(ThanhToanLechCa) && !csv)
            {
                var dsCa = await DocAsync(work, () => shifts.LayTrongKyAsync(DateTime.MinValue, MocCuoiSql, ct), ct);
                cacCa = dsCa.Select(c => c.MaCa).ToArray();
                var tenCaMap = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var c in dsCa)
                {
                    var tenMo = (await taiKhoan.LayTheoMaAsync(c.MaNguoiMo, ct))?.HoTen ?? c.MaNguoiMo;
                    var tt = c.TrangThai == "DangMo" ? "Đang mở" : "Đã đóng";
                    tenCaMap[c.MaCa] = $"{c.MaCa} · {tenMo} ({tt})";
                }
                ViewData["TenCaBaoCao"] = tenCaMap;
            }
            if (hanhDong == nameof(BanTra) && !csv)
            {
                var hangs = await danhMuc.TimMatHangAsync(null, null, ct);
                ViewData["TenHangBaoCao"] = hangs.ToDictionary(h => h.MaHang, h => h.TenHang, StringComparer.Ordinal);
            }
            if (loi is not null)
            {
                if (csv)
                    return BadRequest(loi);
                Response.StatusCode = StatusCodes.Status400BadRequest;
                ViewData["F8FilterError"] = loi;
                return View($"~/Views/nv_BaoCao/{hanhDong}.cshtml",
                    new BaoCaoQuayViewModel(loc, hanhDong, baoCao.TenBaoCao, [], [], cacCa));
            }

            var bang = new BangBaoCaoQuayViewModel(ketQua!.TenBaoCao, ketQua.Cot.ToArray(),
                ketQua.Dong.Select(d => d.ToArray()).ToArray(), cotTien,
                hanhDong == nameof(ThanhToanLechCa) ? 10 : null);
            BangBaoCaoQuayViewModel[] cacBang = cuoiNgayChiTiet is null ? [bang] :
                [bang, await BangChungTuAsync(cuoiNgayChiTiet, ct), BangDoiSoatCa(cuoiNgayChiTiet)];
            var model = new BaoCaoQuayViewModel(loc, hanhDong, baoCao.TenBaoCao, [], cacBang, cacCa,
                TongQuan: duLieuTongQuan);
            return csv ? Csv(model) : View($"~/Views/nv_BaoCao/{hanhDong}.cshtml", model);
        }, ct);

    private async Task<BangBaoCaoQuayViewModel> BangChungTuAsync(BaoCaoCuoiNgayChiTiet baoCao, CancellationToken ct)
    {
        var dong = await DocAsync(work, () => soQuy.TaoDongQuyAsync(baoCao.ChungTu, baoCao.ChiNcc,
            null, null, ct, xemQuyCuaHang: true), ct);
        return new("Chi tiết chứng từ trong ngày",
            ["Thời điểm", "Chứng từ", "Ca", "Nghiệp vụ", "Nguồn quỹ", "Phương thức", "Diễn giải", "Giá trị"],
            dong.OrderBy(s => s.Luc).ThenBy(s => s.Ma, StringComparer.Ordinal).Select(s => new object?[]
            {
                s.Luc, s, s.MaCa, s.Loai, s.Nguon == "KetCa" ? "Két ca" : "Quỹ cửa hàng",
                s.PhuongThuc == "TienMat" ? "Tiền mặt" : "Chuyển khoản", s.LyDo, s.GiaTri
            }).ToArray(), 7);
    }

    private BangBaoCaoQuayViewModel BangDoiSoatCa(BaoCaoCuoiNgayChiTiet baoCao) => new(
        "Đối soát ca", ["Ca", "Mở ca", "Đóng ca", "Trạng thái", "Tiền đầu ca", "Dự kiến", "Thực đếm", "Chênh lệch"],
        baoCao.Ca.Select(s => new object?[]
        {
            s.Ca.MaCa, GioDiaPhuong(s.Ca.LucMo, zone),
            s.DaDong && s.Ca.LucDong is { } lucDong ? GioDiaPhuong(lucDong, zone) : null,
            s.DaDong ? "Đã đóng" : "Đang mở", s.Ca.TienMatDauCa, s.TienDuKien,
            s.DaDong ? s.Ca.TienThucDem : null, s.DaDong ? s.Ca.ChenhLech : null
        }).ToArray(), 4, 7);

    private DateOnly HomNay => DateOnly.FromDateTime(GioDiaPhuong(clock.GetUtcNow().UtcDateTime, zone));

    private LocBaoCaoQuayViewModel TrongThang(LocBaoCaoQuayViewModel loc)
    {
        var homNay = HomNay;
        return loc with { Ngay = null, Tu = loc.Tu ?? new(homNay.Year, homNay.Month, 1), Den = loc.Den ?? homNay,
            TrangThaiCa = LocMa(loc.TrangThaiCa) };
    }

    private string? LoiBoLoc(LocBaoCaoQuayViewModel loc)
    {
        if (!ModelState.IsValid)
            return "Bộ lọc không hợp lệ. Kiểm tra định dạng ngày và tham số xuất CSV.";
        if (loc.Tu > loc.Den)
            return "Từ ngày phải trước hoặc bằng đến ngày.";
        if (loc.Ngay == DateOnly.MaxValue || loc.Den == DateOnly.MaxValue
            || !MaHopLe(LocMa(loc.MaHang)) || !MaHopLe(LocMa(loc.MaCa)))
            return "Kiểm tra khoảng ngày và mã lọc.";
        if (loc.TrangThaiCa is not (null or "DangMo" or "DaDong"))
            return "Trạng thái ca không hợp lệ.";
        return null;
    }

    private FileContentResult Csv(BaoCaoQuayViewModel model)
    {
        var csv = new StringBuilder();
        void GhiDong(IEnumerable<object?> cells) => csv.AppendJoin(',', cells.Select(TruongCsv)).Append("\r\n");
        if (model.ChiSo.Length > 0)
        {
            GhiDong(["Chỉ số", "Giá trị"]);
            foreach (var chiSo in model.ChiSo) GhiDong([chiSo.Nhan, chiSo.GiaTri]);
            csv.AppendLine();
        }
        foreach (var bang in model.Bang)
        {
            GhiDong([bang.TieuDe]);
            GhiDong(bang.Cot);
            foreach (var dong in bang.Dong) GhiDong(dong);
            if (bang.Tong is not null) GhiDong(bang.Tong);
            csv.AppendLine();
        }

        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        return File([.. utf8.GetPreamble(), .. utf8.GetBytes(csv.ToString())], "text/csv; charset=utf-8",
            $"bao-cao-quay-{model.HanhDong.ToLowerInvariant()}.csv");
    }

    private static string TruongCsv(object? value)
    {
        var text = value switch
        {
            DateTime luc => luc.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
            DongQuyViewModel chungTu => chungTu.Ma,
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""
        };
        if (value is (string or DongQuyViewModel) && text.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@')
            text = "'" + text;
        return $"\"{text.Replace("\"", "\"\"")}\"";
    }
}
