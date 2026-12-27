using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Pos.Domain.Constants;
using Pos.Domain.Exceptions;
using Pos.Domain.Interfaces;
using Pos.Infrastructure.Repositories.Inventory;
using Pos.Inventory.Services;
using Pos.Web.ViewModels.Kho;

namespace Pos.Web.Controllers;

public sealed class NhapHangController(PurchaseService purchase,
    IQuanLyDanhMucRepository danhMuc, SqlPhieuNhapRepository phieuNhapRepo,
    SqlBienDongKhoRepository bienDongRepo, IQuanTriTaiKhoanRepository taiKhoanRepo,
    TimeZoneInfo muiGio, TimeProvider clock) : KhoController
{
    [HttpGet]
    public Task<IActionResult> Index(string? tuKhoa, string? maNcc, string? trangThai,
        [ModelBinder(BinderType = typeof(NgayKhoModelBinder))] DateOnly? tu,
        [ModelBinder(BinderType = typeof(NgayKhoModelBinder))] DateOnly? den) => TrongPhienAsync(async () =>
    {
        KiemTraKy(tu, den);
        if (trangThai is not (null or TrangThaiChungTu.Nhap or TrangThaiChungTu.DaXacNhan or TrangThaiChungTu.DaHuy))
            ModelState.AddModelError("", "Trạng thái phiếu nhập không hợp lệ.");

        var nccs = await danhMuc.LayNhaCungCapAsync(Ct);
        if (maNcc is not null && !nccs.Any(x => x.MaNhaCungCap == maNcc))
            ModelState.AddModelError("", "Nhà cung cấp không hợp lệ.");

        var tenNcc = nccs.ToDictionary(x => x.MaNhaCungCap, x => x.TenNhaCungCap);
        var tenTaiKhoan = (await taiKhoanRepo.TimTaiKhoanAsync(null, Ct))
            .ToDictionary(x => x.MaTaiKhoan, x => x.HoTen, StringComparer.Ordinal);
        var xemNo = CoQuyen(MaQuyenPos.NCC_TRA_NO);
        IReadOnlyList<TomTatPhieuNhap> phieus = ModelState.IsValid
            ? await purchase.TraCuuAsync(MaTaiKhoan, maNcc, trangThai,
                tu is null ? null : DauNgayUtc(tu.Value, muiGio),
                den is null ? null : DauNgayUtc(den.Value.AddDays(1), muiGio), xemNo, Ct)
            : [];
        var loc = tuKhoa?.Trim();
        var dongs = phieus.Select(x => new SoNhapDongViewModel(x,
                tenNcc.GetValueOrDefault(x.MaNhaCungCap, x.MaNhaCungCap),
                tenTaiKhoan.GetValueOrDefault(x.MaNguoiLap, x.MaNguoiLap)))
            .Where(x => string.IsNullOrEmpty(loc) || x.Phieu.MaPhieuNhap.Contains(loc, StringComparison.OrdinalIgnoreCase)
                || x.TenNcc.Contains(loc, StringComparison.OrdinalIgnoreCase)
                || (x.TenNguoiLap?.Contains(loc, StringComparison.OrdinalIgnoreCase) == true))
            .ToArray();
        return View("~/Views/nv_NhapHang/Index.cshtml",
            new SoNhapViewModel(tuKhoa, maNcc, trangThai, tu, den, nccs, dongs, xemNo ? dongs.Sum(x => x.Phieu.DuNo) : null));
    }, MaQuyenPos.NHAP_TRA_CUU);

    [HttpGet]
    public Task<IActionResult> ChiTiet(string? id) => TrongPhienAsync(async () =>
    {
        var phieu = id is null ? null : await purchase.LayPhieuNhapAsync(id, MaTaiKhoan, Ct);
        return phieu is null ? NotFound() : await HienChiTietAsync(phieu);
    }, MaQuyenPos.NHAP_TRA_CUU);

    [HttpGet]
    public Task<IActionResult> Lap(string? id) => TrongPhienAsync(async () =>
    {
        if (id is null)
            return await HienFormAsync(null, new PhieuNhapFormViewModel { MaYeuCau = Guid.NewGuid().ToString("N"), Dongs = [new() { SoLuong = 1 }] });
        var phieu = await purchase.LayPhieuNhapAsync(id, MaTaiKhoan, Ct);
        if (phieu is null) return NotFound();
        if (phieu.TrangThai != TrangThaiChungTu.Nhap) return RedirectToAction(nameof(ChiTiet), new { id });
        return await HienFormAsync(id, new PhieuNhapFormViewModel
        {
            MaYeuCau = Guid.NewGuid().ToString("N"),
            PhienBan = phieu.PhienBan,
            MaNcc = phieu.MaNhaCungCap,
            HanThanhToan = phieu.HanThanhToan,
            Dongs = phieu.DongNhaps.Select(x => new DongNhapFormViewModel
            { MaHang = x.MaHang, SoLuong = x.SoLuongNhap, DonGia = x.DonGiaNhap }).ToList()
        });
    }, MaQuyenPos.NHAP_LAP_NHAP);

    [HttpPost]
    public Task<IActionResult> Lap([FromRoute] string? id, PhieuNhapFormViewModel form) => TrongPhienAsync(async () =>
    {
        var homNay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), muiGio).DateTime);
        if (id is not null && string.IsNullOrWhiteSpace(form.PhienBan))
            ModelState.AddModelError(nameof(form.PhienBan), "Mở lại phiếu nhập để lấy phiên bản hiện tại.");
        if (form.HanThanhToan is DateOnly han && han < homNay)
            ModelState.AddModelError(nameof(form.HanThanhToan),
                $"Hạn thanh toán ({han:dd/MM/yyyy}) không được trước ngày hôm nay ({homNay:dd/MM/yyyy}).");
        if (form.Dongs.Count is < 1 or > 100)
            ModelState.AddModelError("", "Phiếu nhập cần từ 1 đến 100 dòng.");
        if (ModelState.IsValid)
        {
            try
            {
                var dongs = form.Dongs.Select(x => new DuLieuDongNhapDto(x.MaHang, x.SoLuong!.Value, x.DonGia!.Value)).ToArray();
                var phieu = id is null
                    ? await purchase.LapNhapAsync(MaTaiKhoan, form.MaNcc, form.HanThanhToan, dongs, form.MaYeuCau, Ct)
                    : await purchase.SuaNhapAsync(id, MaTaiKhoan, form.PhienBan!, form.MaNcc, form.HanThanhToan, dongs, Ct);
                TempData["KhoSuccess"] = "Đã lưu phiếu nhập nháp.";
                return RedirectToAction(nameof(ChiTiet), new { id = phieu.MaPhieuNhap });
            }
            catch (PosDomainException ex) when (ex is not UnauthorizedActionException)
            {
                GhiLoi(ex);
            }
        }
        if (form.Dongs.Count == 0) form.Dongs.Add(new() { SoLuong = 1 });
        if (Response.StatusCode < 400) Response.StatusCode = StatusCodes.Status400BadRequest;
        return await HienFormAsync(id, form);
    }, MaQuyenPos.NHAP_LAP_NHAP);

    [HttpPost]
    public Task<IActionResult> XacNhan([FromRoute] string id, [FromForm, BindRequired] string phienBan) =>
        TrongPhienAsync(() => LuuAsync(nameof(ChiTiet),
            () => purchase.XacNhanNhapAsync(id, MaTaiKhoan, phienBan, Ct), id,
            thongBao: "Đã xác nhận nhập kho và cập nhật tồn kho."),
            MaQuyenPos.NHAP_XAC_NHAN, NhanVienKho);

    [HttpPost]
    public Task<IActionResult> Huy([FromRoute] string id, HuyNhapFormViewModel form) => TrongPhienAsync(async () =>
    {
        if (!CoQuyen(MaQuyenPos.NHAP_HUY_NHAP) && !CoQuyen(MaQuyenPos.NHAP_HUY_XAC_NHAN, QuanLy))
            return ThieuQuyen();

        return await LuuAsync(nameof(ChiTiet),
            () => purchase.HuyNhapAsync(id, MaTaiKhoan, form.TrangThai, form.PhienBan, form.LyDo, Ct), id,
            () => HienLoiChiTietAsync(id, huyDaNhap: form),
            thongBao: "Đã hủy phiếu nhập.");
    });

    [HttpPost]
    public Task<IActionResult> TraTien([FromRoute] string id, TraTienNccViewModel form) => TrongPhienAsync(() =>
    {
        if (form.KhoaYeuCau == Guid.Empty)
            ModelState.AddModelError("", "Tải lại trang trước khi ghi khoản trả.");
        return LuuAsync(nameof(ChiTiet), () => purchase.GhiTraNhaCungCapAsync(id, MaTaiKhoan,
            form.SoTien!.Value, form.PhuongThuc, form.Nguon, form.MaCa, form.KhoaYeuCau!.Value, Ct), id,
            () => HienLoiChiTietAsync(id, traTienDaNhap: form),
            thongBao: "Đã ghi nhận khoản trả nhà cung cấp.");
    }, MaQuyenPos.NCC_GHI_TRA_TIEN, QuanLy);

    private async Task<IActionResult> HienLoiChiTietAsync(string id, TraTienNccViewModel? traTienDaNhap = null,
        HuyNhapFormViewModel? huyDaNhap = null)
    {
        var phieu = await purchase.LayPhieuNhapAsync(id, MaTaiKhoan, Ct);
        return phieu is null ? NotFound() : await HienChiTietAsync(phieu, traTienDaNhap, huyDaNhap);
    }

    private async Task<IActionResult> HienChiTietAsync(PhieuNhapDto phieu, TraTienNccViewModel? traTienDaNhap = null,
        HuyNhapFormViewModel? huyDaNhap = null)
    {
        var lichSu = CoQuyen(MaQuyenPos.NCC_TRA_NO)
            ? await purchase.LayLichSuTraAsync(phieu.MaPhieuNhap, MaTaiKhoan, Ct) : null;
        var traTien = CoQuyen(MaQuyenPos.NCC_GHI_TRA_TIEN, QuanLy);
        var caDangMo = traTien && phieu.TrangThai == TrangThaiChungTu.DaXacNhan
            ? await purchase.LayDanhSachCaChiAsync(MaTaiKhoan, Ct) : [];
        var ncc = await danhMuc.LayNhaCungCapAsync(phieu.MaNhaCungCap, Ct);
        var matHangs = await danhMuc.TimMatHangAsync(null, null, Ct);
        var tenHangs = matHangs.ToDictionary(x => x.MaHang, x => x.TenHang, StringComparer.Ordinal);
        var donViTinhs = matHangs.ToDictionary(x => x.MaHang, x => x.DonViTinh, StringComparer.Ordinal);
        var giaBans = matHangs.ToDictionary(x => x.MaHang, x => x.GiaBanHienHanh, StringComparer.Ordinal);
        var tenTaiKhoan = (await taiKhoanRepo.TimTaiKhoanAsync(null, Ct))
            .ToDictionary(x => x.MaTaiKhoan, x => x.HoTen, StringComparer.Ordinal);
        return View("~/Views/nv_NhapHang/ChiTiet.cshtml", new ChiTietNhapViewModel(phieu,
            ncc?.TenNhaCungCap ?? phieu.MaNhaCungCap, tenHangs, lichSu, caDangMo,
            traTienDaNhap?.KhoaYeuCau is Guid khoa && khoa != Guid.Empty ? khoa : Guid.NewGuid(),
            traTienDaNhap, huyDaNhap,
            tenTaiKhoan.GetValueOrDefault(phieu.MaNguoiLap, phieu.MaNguoiLap),
            phieu.MaNguoiHuy is null ? null : tenTaiKhoan.GetValueOrDefault(phieu.MaNguoiHuy, phieu.MaNguoiHuy),
            donViTinhs, giaBans, tenTaiKhoan));
    }

    private async Task<IActionResult> HienFormAsync(string? id, PhieuNhapFormViewModel form)
    {
        ViewData["Ma"] = id;
        ViewData["XungDot"] = Response.StatusCode == StatusCodes.Status409Conflict;
        ViewData["NhaCungCaps"] = (await danhMuc.LayNhaCungCapAsync(Ct)).Where(ncc => ncc.HoatDong || ncc.MaNhaCungCap == form.MaNcc).ToArray();
        ViewData["MatHangs"] = (await danhMuc.TimMatHangAsync(null, null, Ct))
            .Where(x => x.TrangThai == TrangThaiChungTu.HoatDong).ToArray();
        ViewData["GiaNhapGanNhat"] = await phieuNhapRepo.LayGiaNhapGanNhatAsync(Ct);
        ViewData["TonHienTai"] = await bienDongRepo.LayTonHienHanhTatCaAsync(Ct);
        ViewData["HomNay"] = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), muiGio).DateTime);
        return View("~/Views/nv_NhapHang/Lap.cshtml", form);
    }
}
