using Microsoft.AspNetCore.Mvc;
using Pos.Contracts;
using Pos.Counter.Services;
using Pos.Domain.Entities;
using Pos.Domain.Exceptions;
using Pos.Domain.Interfaces;
using Pos.Infrastructure.Repositories.Counter;
using Pos.Web.ViewModels.TraHang;

namespace Pos.Web.Controllers;

public sealed class TraHangController(IAuthorizationService auth, ReturnService returns, IUnitOfWork work,
    ICaBanRepository shifts, IHoaDonRepository invoices, IPhieuTraRepository slips,
    IDanhMucRepository products, ITaiKhoanRepository accounts, SqlCounterLookupRepository lookup,
    TimeProvider clock, TimeZoneInfo zone) : QuayDemoController(auth)
{
    [HttpGet]
    public Task<IActionResult> Index(string? maHoaDon, string? maNhap, CancellationToken ct) =>
        QuaQuyenAsync("TRA_LAP_PHIEU", actor => DocAsync<IActionResult>(work, async () =>
        {
            var ca = await shifts.LayCaMoAsync(actor.Ma, ct);
            ViewData["CaMo"] = ca?.MaCa;
            ViewData["ActorId"] = actor.Ma;
            ViewData["ActorName"] = actor.HoTen;
            var ganDay = await lookup.TimTrangHoaDonAsync(null, null, null, "DaXacNhan", DateTime.MinValue, MocCuoiSql, 1, ct);
            ViewData["HoaDonGanDay"] = ganDay.Dongs;

            var maGoc = LocMa(maHoaDon);
            PhieuTra? nhap = null;
            if (LocMa(maNhap) is { } ma)
            {
                nhap = MaHopLe(ma) ? await slips.LayTheoMaAsync(ma, ct) : null;
                if (nhap is null || nhap.MaNguoiNhan != actor.Ma || nhap.MaCaNhan != ca?.MaCa || !nhap.CoTheHuy())
                    return TrangLap(new(maGoc, "Phiếu trả nháp không tồn tại hoặc không thuộc quyền sửa của bạn.", []));
                if (maGoc is not null && maGoc != nhap.MaHoaDon)
                    return TrangLap(new(maGoc, "Phiếu trả nháp không khớp với hóa đơn gốc.", []));
                maGoc = nhap.MaHoaDon;
            }
            if (maGoc is null)
                return TrangLap(new(null, null, []));

            var hoaDon = MaHopLe(maGoc) ? await invoices.LayTheoMaAsync(maGoc, ct) : null;
            if (hoaDon is null)
                return TrangLap(new(maGoc, "Không tìm thấy hóa đơn.", []));
            if (hoaDon.TrangThai != "DaXacNhan")
                return TrangLap(new(maGoc, "Chỉ nhận trả hóa đơn đã xác nhận và còn hiệu lực.", []));

            var dong = new List<DongGocViewModel>();
            foreach (var line in DongHoaDon(hoaDon))
            {
                var matHang = await products.LayMatHangAsync(line.MaHang, ct);
                dong.Add(new(dong.Count, line.MaHang, matHang?.TenHang ?? line.MaHang, matHang?.DonViTinh ?? "",
                    line.DonGiaThucBan, line.SoLuongBan, await slips.TinhLuongDaTraAsync(line.MaDongBan, ct), line.MaDongBan));
            }
            return TrangLap(new(hoaDon.MaHoaDon, null, dong.ToArray(),
                nhap is null ? null : await HienThiAsync(nhap, ct, hoaDon)));
        }, ct), ct, vaiTro: "ThuNgan");

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Ghi([FromBody] GhiPhieuTraRequestViewModel? req, bool xacNhan, CancellationToken ct) =>
        QuaQuyenAsync(xacNhan ? "TRA_XAC_NHAN" : "TRA_LAP_PHIEU", async actor =>
        {
            if (req is null || !ModelState.IsValid)
                return BadRequest(new { message = "Dữ liệu phiếu trả không hợp lệ." });

            var maHoaDon = LocMa(req.MaHoaDon);
            var maNhap = LocMa(req.MaNhap);
            var maCa = LocMa(req.MaCa);
            if (maHoaDon is null || !MaHopLe(maHoaDon) || !MaHopLe(maNhap) || !MaHopLe(maCa)
                || string.IsNullOrWhiteSpace(req.MaYeuCau) || req.MaYeuCau.Length > 128
                || (maNhap is null) != string.IsNullOrWhiteSpace(req.PhienBan) || req.PhienBan?.Length > 64
                || req.DongTra is not { Length: > 0 }
                || req.DongTra.Any(d => d is null || string.IsNullOrWhiteSpace(d.MaDongBan) || !MaHopLe(d.MaDongBan)
                    || d.SoLuong < 1 || d.NhapLai < 0 || d.NhapLai > d.SoLuong)
                || !TienHopLe(req.TienMat) || !TienHopLe(req.ChuyenKhoan))
                return BadRequest(new { message = "Kiểm tra số lượng trả, phiếu nháp và số tiền hoàn." });

            var dong = req.DongTra.OrderBy(d => d.MaDongBan, StringComparer.Ordinal)
                .Select(d => new DongTraNhapDto(d.MaDongBan, d.SoLuong, d.NhapLai)).ToArray();
            var hoan = new List<KhoanHoanNhapDto>();
            if (req.TienMat > 0) hoan.Add(new("TienMat", req.TienMat));
            if (req.ChuyenKhoan > 0) hoan.Add(new("ChuyenKhoan", req.ChuyenKhoan));
            try
            {
                var ca = await CaCuaThuNganAsync(shifts, work, maCa, actor.Ma, ct);
                var phieu = await returns.GhiPhieuAsync(maHoaDon, ca.MaCa, actor.Ma, maNhap, req.PhienBan,
                    dong, hoan, clock.GetUtcNow().UtcDateTime, req.MaYeuCau, xacNhan, ct);
                return Ok(new
                {
                    message = xacNhan ? "Đã xác nhận phiếu trả." : "Đã lưu phiếu trả nháp.",
                    ma = phieu.MaPhieuTra,
                    phienBan = PhienBanNhap.CuaPhieuTra(phieu),
                    traCuuUrl = Url.Action(nameof(TraCuu), new { chon = phieu.MaPhieuTra })
                });
            }
            catch (PosDomainException loi) when (loi is not UnauthorizedActionException)
            {
                var status = TrangThaiLoi(loi);
                return StatusCode(status, new
                {
                    message = loi.Message,
                    ma = maNhap,
                    conflict = status == StatusCodes.Status409Conflict,
                    traCuuUrl = Url.Action(nameof(TraCuu), new { chon = maNhap })
                });
            }
        }, ct, json: true, vaiTro: "ThuNgan");

    [HttpGet]
    public Task<IActionResult> TraCuu([FromQuery] LocTraViewModel loc, CancellationToken ct) =>
        QuaQuyenAsync("TRA_TRA_CUU", actor => DocAsync<IActionResult>(work, async () =>
        {
            var caMo = await shifts.LayCaMoAsync(actor.Ma, ct);
            ViewData["CaMo"] = caMo?.MaCa;
            var quanLy = actor.VaiTro == "QuanLy";
            loc = loc with { VaiTro = actor.VaiTro, CaMo = caMo is not null, TrangThai = LocMa(loc.TrangThai) };
            var ca = await shifts.LayTrongKyAsync(DateTime.MinValue, MocCuoiSql, ct);
            var caDuocXem = ca.Where(c => quanLy || c.MaNguoiMo == actor.Ma).ToArray();
            var maCa = caDuocXem.Select(c => c.MaCa).ToArray();
            var tenCa = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var c in caDuocXem)
            {
                var tenMo = (await accounts.LayTheoMaAsync(c.MaNguoiMo, ct))?.HoTen ?? c.MaNguoiMo;
                var tt = c.TrangThai == "DangMo" ? "Đang mở" : "Đã đóng";
                tenCa[c.MaCa] = $"{c.MaCa} · {tenMo} ({tt})";
            }
            ViewData["TenCa"] = tenCa;

            if (!ModelState.IsValid || loc.TuNgay > loc.DenNgay || !MaHopLe(LocMa(loc.Ma)) || !MaHopLe(LocMa(loc.HoaDon))
                || !MaHopLe(LocMa(loc.Ca)) || !MaHopLe(LocMa(loc.Chon))
                || loc.TrangThai is not (null or "Nhap" or "DaXacNhan"))
            {
                ViewData["FilterError"] = "Kiểm tra mã, khoảng ngày và trạng thái phiếu trả.";
                Response.StatusCode = StatusCodes.Status400BadRequest;
                return TrangTraCuu(new(loc, [], null, maCa));
            }

            var ketQua = await lookup.TimPhieuTraAsync(quanLy ? null : actor.Ma, LocMa(loc.Ma), LocMa(loc.HoaDon),
                LocMa(loc.Ca), loc.TrangThai, DauNgayUtc(loc.TuNgay, zone), SauNgayUtc(loc.DenNgay, zone), ct);
            var danhSach = new List<PhieuTraViewModel>();
            foreach (var ma in ketQua)
                if (await slips.LayTheoMaAsync(ma, ct) is { } p)
                    danhSach.Add(await HienThiAsync(p, ct, chiTiet: false));

            PhieuTraViewModel? daChon = null;
            if ((LocMa(loc.Chon) ?? danhSach.FirstOrDefault()?.Ma) is { } chon)
            {
                var phieu = await slips.LayTheoMaAsync(chon, ct);
                if (phieu is null)
                {
                    Response.StatusCode = StatusCodes.Status404NotFound;
                    ViewData["FilterError"] = "Không tìm thấy phiếu trả đã chọn.";
                }
                else if (!quanLy && phieu.MaNguoiNhan != actor.Ma)
                {
                    Response.StatusCode = StatusCodes.Status403Forbidden;
                    ViewData["FilterError"] = "Bạn không có quyền xem phiếu trả đã chọn.";
                }
                else
                    daChon = await HienThiAsync(phieu, ct);
            }
            return TrangTraCuu(new(loc, danhSach.ToArray(), daChon, maCa));
        }, ct), ct);

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Xoa(string ma, string? phienBan, [Bind(Prefix = "loc")] LocTraViewModel loc,
        CancellationToken ct) =>
        QuaQuyenAsync("TRA_LAP_PHIEU", async actor =>
        {
            bool daXoa = false;
            try
            {
                if (!ModelState.IsValid || string.IsNullOrWhiteSpace(ma) || !MaHopLe(ma)
                    || string.IsNullOrWhiteSpace(phienBan) || phienBan.Length > 64)
                    throw new BusinessRuleViolationException("Thông tin phiếu trả không hợp lệ.");
                var ca = await CaCuaThuNganAsync(shifts, work, null, actor.Ma, ct);
                await returns.XoaNhapAsync(ma, ca.MaCa, actor.Ma, phienBan, ct);
                TempData["F4Success"] = $"Đã xóa phiếu trả nháp {ma}.";
                daXoa = true;
            }
            catch (PosDomainException loi) when (loi is not UnauthorizedActionException)
            {
                TempData["F4Error"] = loi.Message;
            }
            return RedirectToAction(nameof(TraCuu), new
            {
                loc.Ma, loc.HoaDon, tuNgay = loc.TuNgay?.ToString("yyyy-MM-dd"),
                denNgay = loc.DenNgay?.ToString("yyyy-MM-dd"), loc.Ca, loc.TrangThai, chon = daXoa ? null : ma
            });
        }, ct, vaiTro: "ThuNgan");

    private async Task<PhieuTraViewModel> HienThiAsync(PhieuTra p, CancellationToken ct, HoaDon? hoaDon = null, bool chiTiet = true)
    {
        var dong = new List<DongTraViewModel>();
        if (chiTiet)
        {
            hoaDon ??= await invoices.LayTheoMaAsync(p.MaHoaDon, ct);
            var nhom = p.DongTras.ToLookup(d => d.MaDongBan, StringComparer.Ordinal);
            var stt = 0;
            foreach (var d in DongHoaDon(hoaDon))
            {
                if (nhom.Contains(d.MaDongBan))
                {
                    var hang = await products.LayMatHangAsync(d.MaHang, ct);
                    dong.Add(new(stt, hang?.TenHang ?? d.MaHang, d.DonGiaThucBan,
                        nhom[d.MaDongBan].Sum(t => t.SoLuongTra), nhom[d.MaDongBan].Sum(t => t.SoLuongNhapLai)));
                }
                stt++;
            }
        }
        var ten = (await accounts.LayTheoMaAsync(p.MaNguoiNhan, ct))?.HoTen ?? p.MaNguoiNhan;
        return new(p.MaPhieuTra, p.MaHoaDon, p.MaCaNhan, ten, GioDiaPhuong(p.LucLap, zone),
            p.TrangThai == "DaXacNhan", dong.ToArray(),
            p.KhoanHoans.Where(k => k.PhuongThuc == "TienMat").Sum(k => k.SoTienHoan),
            p.KhoanHoans.Where(k => k.PhuongThuc == "ChuyenKhoan").Sum(k => k.SoTienHoan),
            LucXacNhan: p.LucXacNhan is { } luc ? GioDiaPhuong(luc, zone) : null)
        {
            PhienBanNhap = PhienBanNhap.CuaPhieuTra(p)
        };
    }

    private static IEnumerable<DongBan> DongHoaDon(HoaDon? hoaDon) =>
        (hoaDon?.DongBans ?? []).OrderBy(d => d.MaDongBan, StringComparer.Ordinal);

    private ViewResult TrangLap(LapTraViewModel model) => View("~/Views/nv_TraHang/Index.cshtml", model);
    private ViewResult TrangTraCuu(TraCuuTraViewModel model) => View("~/Views/nv_TraHang/TraCuu.cshtml", model);
}
