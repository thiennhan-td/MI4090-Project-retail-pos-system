using Microsoft.AspNetCore.Mvc;
using Pos.Domain.Constants;
using Pos.Domain.Entities;
using Pos.Domain.Exceptions;
using Pos.Domain.Interfaces;
using Pos.Infrastructure.Repositories.Inventory;
using Pos.Inventory.Services;
using Pos.Web.ViewModels.Kho;

namespace Pos.Web.Controllers;

public sealed class KiemKhoController(StocktakeService stocktake, InventoryLedgerService ledger,
    IDanhMucRepository danhMuc, SqlPhieuNhapRepository phieuNhap, SqlBienDongKhoRepository bienDongRepo,
    IQuanTriTaiKhoanRepository taiKhoanRepo, TimeZoneInfo muiGio, TimeProvider clock) : KhoController
{
    [HttpGet]
    public Task<IActionResult> TheKho(KyBaoCaoViewModel ky) => TrongPhienAsync(async () =>
    {
        var matHangs = await danhMuc.TimMatHangAsync(null, null, Ct);
        ky.MaHang ??= matHangs.FirstOrDefault()?.MaHang;
        if (ky.MaHang is not null && !matHangs.Any(x => x.MaHang == ky.MaHang))
            return NotFound();

        KiemTraKyBaoCao(ky, muiGio, clock);
        var the = ModelState.IsValid && ky.MaHang is not null
            ? await ledger.TraTheKhoAsync(MaTaiKhoan, ky.MaHang, DauNgayUtc(ky.Tu, muiGio), DauNgayUtc(ky.Den.AddDays(1), muiGio), Ct)
            : null;
        var maDongNhap = the?.BienDongs.Select(x => x.MaDongNhap).OfType<string>() ?? [];
        var maPhieus = await phieuNhap.LayMaPhieuTheoDongAsync(maDongNhap, Ct);
        return View("~/Views/nv_KiemKho/TheKho.cshtml", new TheKhoViewModel(ky, matHangs, the, maPhieus));
    }, MaQuyenPos.KHO_TRA_SO_HANG);

    [HttpGet]
    public Task<IActionResult> Index(string? tuKhoa, string? trangThai) => TrongPhienAsync(async () =>
    {
        var tenTaiKhoan = (await taiKhoanRepo.TimTaiKhoanAsync(null, Ct))
            .ToDictionary(x => x.MaTaiKhoan, x => x.HoTen, StringComparer.Ordinal);
        var lichSu = await stocktake.LayLichSuAsync(MaTaiKhoan, Ct);
        var loc = tuKhoa?.Trim();
        var ketQua = lichSu
            .Where(x => string.IsNullOrEmpty(trangThai) || x.TrangThai == trangThai)
            .Where(x => string.IsNullOrEmpty(loc)
                || x.MaPhieuKiem.Contains(loc, StringComparison.OrdinalIgnoreCase)
                || x.MaNguoiLap.Contains(loc, StringComparison.OrdinalIgnoreCase)
                || tenTaiKhoan.GetValueOrDefault(x.MaNguoiLap, "").Contains(loc, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        return View("~/Views/nv_KiemKho/Index.cshtml", new SoKiemKhoViewModel(tuKhoa, trangThai, ketQua, tenTaiKhoan));
    }, MaQuyenPos.KHO_XEM_XET_KIEM);

    [HttpGet]
    public Task<IActionResult> Lap() => TrongPhienAsync(() => HienFormLapAsync(),
        MaQuyenPos.KHO_LAP_KIEM, NhanVienKho);

    [HttpPost]
    public Task<IActionResult> Lap(LapKiemFormViewModel form) => TrongPhienAsync(async () =>
    {
        if (ModelState.IsValid)
        {
            try
            {
                var phieu = await stocktake.LapPhieuKiemAsync(MaTaiKhoan, form.MaHangs, Ct);
                return RedirectToAction(nameof(ChiTiet), new { id = phieu.MaPhieuKiem });
            }
            catch (BusinessRuleViolationException ex)
            {
                GhiLoi(ex);
            }
        }
        if (Response.StatusCode < 400) Response.StatusCode = StatusCodes.Status400BadRequest;
        return await HienFormLapAsync(form.MaHangs);
    }, MaQuyenPos.KHO_LAP_KIEM, NhanVienKho);

    [HttpGet]
    public Task<IActionResult> ChiTiet(string? id) => TrongPhienAsync(async () =>
        id is null ? NotFound() : await HienChiTietAsync(await stocktake.LayPhieuKiemAsync(MaTaiKhoan, id, Ct)),
        MaQuyenPos.KHO_XEM_XET_KIEM);

    [HttpPost]
    public Task<IActionResult> GhiDem([FromRoute] string id, GhiDemFormViewModel form) => TrongPhienAsync(async () =>
    {
        if (form.GuiDuyet && !CoQuyen(MaQuyenPos.KHO_GIAI_TRINH_KIEM, NhanVienKho))
            return ThieuQuyen();

        if (ModelState.IsValid)
        {
            try
            {
                var giaiTrinh = CoQuyen(MaQuyenPos.KHO_GIAI_TRINH_KIEM, NhanVienKho);
                var dongs = form.Dongs.Select(x => new SoLuongDemDto(x.MaHang, x.SoLuong,
                    giaiTrinh ? x.GiaiTrinh : null)).ToArray();
                if (form.GuiDuyet)
                    await stocktake.GhiDemVaGuiDuyetAsync(MaTaiKhoan, id, form.PhienBan!, dongs, Ct);
                else
                    await stocktake.GhiDemAsync(MaTaiKhoan, id, form.PhienBan!, dongs, Ct);
                TempData["KhoSuccess"] = form.GuiDuyet ? "Đã gửi duyệt phiếu kiểm." : "Đã lưu số đếm.";
                return RedirectToAction(nameof(ChiTiet), new { id });
            }
            catch (PosDomainException ex) when (ex is not UnauthorizedActionException && ex is not EntityNotFoundException)
            {
                GhiLoi(ex);
            }
        }
        if (Response.StatusCode < 400) Response.StatusCode = StatusCodes.Status400BadRequest;
        var phieu = await stocktake.LayPhieuKiemAsync(MaTaiKhoan, id, Ct);
        ViewData["XungDot"] = Response.StatusCode == StatusCodes.Status409Conflict;
        return await HienChiTietAsync(phieu);
    }, MaQuyenPos.KHO_LAP_KIEM, NhanVienKho);

    [HttpPost]
    public Task<IActionResult> Duyet([FromRoute] string id) => TrongPhienAsync(() =>
        LuuAsync(nameof(ChiTiet), () => stocktake.DuyetAsync(MaTaiKhoan, id, Ct), id,
            thongBao: "Đã duyệt phiếu kiểm và điều chỉnh tồn kho."),
        MaQuyenPos.KHO_DUYET_DIEU_CHINH, QuanLy);

    [HttpPost]
    public Task<IActionResult> Huy([FromRoute] string id) => TrongPhienAsync(() =>
        LuuAsync(nameof(ChiTiet), () => stocktake.HuyAsync(MaTaiKhoan, id, Ct), id,
            thongBao: "Đã hủy phiếu kiểm kê."),
        MaQuyenPos.KHO_HUY_KIEM);

    private async Task<IActionResult> HienFormLapAsync(string[]? selection = null)
    {
        ViewData["DaChon"] = selection ?? Array.Empty<string>();
        var nhoms = (await danhMuc.LayNhomHangAsync(Ct))
            .Where(x => x.TrangThai == TrangThaiChungTu.HoatDong).ToArray();
        ViewData["NhomHangs"] = nhoms;
        ViewData["TenNhoms"] = nhoms.ToDictionary(x => x.MaNhom, x => x.TenNhom, StringComparer.Ordinal);
        ViewData["TonHienTai"] = await bienDongRepo.LayTonHienHanhTatCaAsync(Ct);
        ViewData["MocDuKien"] = TimeZoneInfo.ConvertTimeFromUtc(clock.GetUtcNow().UtcDateTime, muiGio).ToString("dd/MM/yyyy HH:mm");
        var hang = await danhMuc.TimMatHangAsync(null, null, Ct);
        return View("~/Views/nv_KiemKho/Lap.cshtml",
            hang.Where(x => x.TrangThai == TrangThaiChungTu.HoatDong).ToArray());
    }

    private async Task<IActionResult> HienChiTietAsync(PhieuKiem phieu)
    {
        var hang = await danhMuc.TimMatHangAsync(null, null, Ct);
        var tenTaiKhoan = (await taiKhoanRepo.TimTaiKhoanAsync(null, Ct))
            .ToDictionary(x => x.MaTaiKhoan, x => x.HoTen, StringComparer.Ordinal);
        var tonHienTai = await bienDongRepo.LayTonHienHanhTatCaAsync(Ct);
        return View("~/Views/nv_KiemKho/ChiTiet.cshtml",
            new ChiTietKiemViewModel(
                phieu,
                hang.ToDictionary(x => x.MaHang, x => x.TenHang, StringComparer.Ordinal),
                hang.ToDictionary(x => x.MaHang, x => x.DonViTinh, StringComparer.Ordinal),
                tenTaiKhoan.GetValueOrDefault(phieu.MaNguoiLap, phieu.MaNguoiLap),
                phieu.MaNguoiDuyet is null ? null : tenTaiKhoan.GetValueOrDefault(phieu.MaNguoiDuyet, phieu.MaNguoiDuyet),
                tonHienTai));
    }
}
