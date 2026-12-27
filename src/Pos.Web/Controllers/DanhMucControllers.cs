using Microsoft.AspNetCore.Mvc;
using Pos.Domain.Constants;
using Pos.Domain.Interfaces;
using Pos.Infrastructure.Repositories.Inventory;
using Pos.Inventory.Services;
using Pos.Web.ViewModels.Kho;

namespace Pos.Web.Controllers;

public abstract class DanhMucController : KhoController
{
    protected static bool KhopTuKhoa(string ma, string ten, string? tuKhoa) =>
        string.IsNullOrWhiteSpace(tuKhoa) || ma.Contains(tuKhoa.Trim(), StringComparison.OrdinalIgnoreCase)
        || ten.Contains(tuKhoa.Trim(), StringComparison.OrdinalIgnoreCase);

    protected static bool KhopTrangThai(string giaTri, string? trangThai) =>
        trangThai is null || giaTri == trangThai;

    protected Task<IActionResult> LuuDanhMucAsync(string view, object form, Func<Task> save) =>
        LuuAsync("Index", save, hienLoi: () => Task.FromResult<IActionResult>(View(view, form)));
}

public sealed class NhomHangController(CatalogService catalog, IDanhMucRepository danhMuc) : DanhMucController
{
    private const string FormView = "~/Views/dm_NhomHang/Sua.cshtml";

    [HttpGet]
    public Task<IActionResult> Index(string? tuKhoa, string? trangThai) => TrongPhienAsync(
        () => HienDanhSachAsync(tuKhoa, trangThai), MaQuyenPos.DM_NHOM_XEM);

    private async Task<IActionResult> HienDanhSachAsync(string? tuKhoa = null, string? trangThai = null)
    {
        var nhomHangs = await catalog.LayNhomHangAsync(MaTaiKhoan, Ct);
        var dongs = nhomHangs.Where(x => KhopTuKhoa(x.MaNhom, x.TenNhom, tuKhoa) && KhopTrangThai(x.TrangThai, trangThai))
            .Select(x => new DanhMucDongViewModel(x.MaNhom, x.TenNhom, HoatDong: x.TrangThai == TrangThaiChungTu.HoatDong)).ToArray();
        return View("~/Views/dm_NhomHang/Index.cshtml", new DanhMucViewModel("Nhóm hàng", tuKhoa, trangThai,
            null, false, false, true, CoQuyen(MaQuyenPos.DM_NHOM_QL), dongs, []));
    }

    [HttpGet]
    public Task<IActionResult> Sua(string? id) => TrongPhienAsync(async () =>
    {
        var nhom = id is null ? null : (await danhMuc.LayNhomHangAsync(Ct)).FirstOrDefault(x => x.MaNhom == id);
        if (id is not null && nhom is null) return NotFound();
        ViewData["Ma"] = id;
        return View(FormView, new NhomHangFormViewModel { Ten = nhom?.TenNhom ?? "" });
    }, MaQuyenPos.DM_NHOM_QL);

    [HttpPost]
    public Task<IActionResult> Sua([FromRoute] string? id, NhomHangFormViewModel form) => TrongPhienAsync(() =>
    {
        ViewData["Ma"] = id;
        return LuuDanhMucAsync(FormView, form, () => catalog.LuuNhomAsync(MaTaiKhoan, id, form.Ten, Ct));
    }, MaQuyenPos.DM_NHOM_QL);

    [HttpPost]
    public Task<IActionResult> Ngung([FromRoute] string id) => TrongPhienAsync(() =>
        LuuAsync(nameof(Index), () => catalog.NgungNhomAsync(MaTaiKhoan, id, Ct),
            hienLoi: () => HienDanhSachAsync(),
            thongBao: "Đã ngừng sử dụng nhóm hàng."), MaQuyenPos.DM_NHOM_QL);

    [HttpPost]
    public Task<IActionResult> KichHoat([FromRoute] string id) => TrongPhienAsync(() =>
        LuuAsync(nameof(Index), () => catalog.KichHoatNhomAsync(MaTaiKhoan, id, Ct),
            hienLoi: () => HienDanhSachAsync(),
            thongBao: "Đã kích hoạt lại nhóm hàng."), MaQuyenPos.DM_NHOM_QL);
}

public sealed class MatHangController(CatalogService catalog, IDanhMucRepository danhMuc,
    SqlBienDongKhoRepository bienDongRepo, SqlPhieuNhapRepository phieuNhapRepo) : DanhMucController
{
    private const string FormView = "~/Views/dm_MatHang/Sua.cshtml";

    [HttpGet]
    public Task<IActionResult> Index(string? tuKhoa, string? trangThai, string? maNhom) => TrongPhienAsync(async () =>
    {
        var nhomHangs = await danhMuc.LayNhomHangAsync(Ct);
        var nhoms = nhomHangs.ToDictionary(x => x.MaNhom, x => x.TenNhom);
        var hang = await catalog.TimMatHangAsync(MaTaiKhoan, tuKhoa, maNhom, Ct);
        var xemTon = CoQuyen(MaQuyenPos.KHO_TRA_SO_HANG) || CoQuyen(MaQuyenPos.DM_HANG_QL);
        var tonKho = xemTon ? await bienDongRepo.LayTonHienHanhTatCaAsync(Ct) : null;
        var dongs = hang.Where(x => KhopTrangThai(x.TrangThai, trangThai))
            .Select(x => new DanhMucDongViewModel(x.MaHang, x.TenHang, nhoms.GetValueOrDefault(x.MaNhom, x.MaNhom),
                x.DonViTinh, x.GiaBanHienHanh, x.TrangThai == TrangThaiChungTu.HoatDong,
                TonHienTai: tonKho is null ? null : tonKho.GetValueOrDefault(x.MaHang, 0))).ToArray();
        return View("~/Views/dm_MatHang/Index.cshtml", new DanhMucViewModel("Mặt hàng", tuKhoa, trangThai,
            maNhom, true, false, true, CoQuyen(MaQuyenPos.DM_HANG_QL), dongs, nhomHangs, CoTonKho: xemTon));
    }, MaQuyenPos.DM_HANG_XEM);

    [HttpGet]
    public Task<IActionResult> Sua(string? id) => TrongPhienAsync(async () =>
    {
        var hang = id is null ? null : await danhMuc.LayMatHangAsync(id, Ct);
        if (id is not null && hang is null) return NotFound();
        await NapFormAsync(id);
        return View(FormView, hang is null ? new MatHangFormViewModel() : new MatHangFormViewModel
        { Ten = hang.TenHang, MaNhom = hang.MaNhom, DonVi = hang.DonViTinh, GiaBan = hang.GiaBanHienHanh });
    }, MaQuyenPos.DM_HANG_QL);

    [HttpPost]
    public Task<IActionResult> Sua([FromRoute] string? id, MatHangFormViewModel form) => TrongPhienAsync(async () =>
    {
        await NapFormAsync(id);
        return await LuuDanhMucAsync(FormView, form, () => catalog.LuuHangAsync(MaTaiKhoan,
            new LuuMatHangDto(id, form.MaNhom, form.Ten, form.DonVi, form.GiaBan!.Value), Ct));
    }, MaQuyenPos.DM_HANG_QL);

    [HttpPost]
    public Task<IActionResult> Ngung([FromRoute] string id) => TrongPhienAsync(() =>
        LuuAsync(nameof(Index), () => catalog.NgungHangAsync(MaTaiKhoan, id, Ct)), MaQuyenPos.DM_HANG_QL);

    [HttpPost]
    public Task<IActionResult> KichHoat([FromRoute] string id) => TrongPhienAsync(() =>
        LuuAsync(nameof(Index), () => catalog.KichHoatHangAsync(MaTaiKhoan, id, Ct)), MaQuyenPos.DM_HANG_QL);

    private async Task NapFormAsync(string? id)
    {
        ViewData["Ma"] = id;
        ViewData["NhomHangs"] = (await danhMuc.LayNhomHangAsync(Ct))
            .Where(x => x.TrangThai == TrangThaiChungTu.HoatDong).ToArray();
        if (id is not null)
        {
            var giaNhap = await phieuNhapRepo.LayGiaNhapGanNhatAsync(Ct);
            if (giaNhap.TryGetValue(id, out var giaCu))
                ViewData["GiaNhapGanNhat"] = giaCu;
        }
    }
}

public sealed class NhaCungCapController(CatalogService catalog, IDanhMucRepository danhMuc) : DanhMucController
{
    private const string FormView = "~/Views/dm_NhaCungCap/Sua.cshtml";

    [HttpGet]
    public Task<IActionResult> Index(string? tuKhoa, string? trangThai) => TrongPhienAsync(async () =>
    {
        var nccs = await catalog.LayNhaCungCapAsync(MaTaiKhoan, Ct);
        var dongs = nccs.Where(x => KhopTuKhoa(x.MaNhaCungCap, x.TenNhaCungCap, tuKhoa)
                && KhopTrangThai(x.HoatDong ? TrangThaiChungTu.HoatDong : TrangThaiChungTu.NgungSuDung, trangThai))
            .Select(x => new DanhMucDongViewModel(x.MaNhaCungCap, x.TenNhaCungCap, LienHe: x.ThongTinLienHe,
                HoatDong: x.HoatDong)).ToArray();
        return View("~/Views/dm_NhaCungCap/Index.cshtml", new DanhMucViewModel("Nhà cung cấp", tuKhoa, trangThai,
            null, false, true, true, CoQuyen(MaQuyenPos.DM_NCC_QL), dongs, []));
    }, MaQuyenPos.DM_NCC_XEM);

    [HttpPost]
    public Task<IActionResult> Ngung([FromRoute] string id) => TrongPhienAsync(() =>
        LuuAsync(nameof(Index), () => catalog.DoiTrangThaiNhaCungCapAsync(MaTaiKhoan, id, false, Ct)), MaQuyenPos.DM_NCC_QL);

    [HttpPost]
    public Task<IActionResult> KichHoat([FromRoute] string id) => TrongPhienAsync(() =>
        LuuAsync(nameof(Index), () => catalog.DoiTrangThaiNhaCungCapAsync(MaTaiKhoan, id, true, Ct)), MaQuyenPos.DM_NCC_QL);

    [HttpGet]
    public Task<IActionResult> Sua(string? id) => TrongPhienAsync(async () =>
    {
        var ncc = id is null ? null : await danhMuc.LayNhaCungCapAsync(id, Ct);
        if (id is not null && ncc is null) return NotFound();
        ViewData["Ma"] = id;
        return View(FormView, new NhaCungCapFormViewModel { Ten = ncc?.TenNhaCungCap ?? "", LienHe = ncc?.ThongTinLienHe });
    }, MaQuyenPos.DM_NCC_QL);

    [HttpPost]
    public Task<IActionResult> Sua([FromRoute] string? id, NhaCungCapFormViewModel form) => TrongPhienAsync(() =>
    {
        ViewData["Ma"] = id;
        return LuuDanhMucAsync(FormView, form,
            () => catalog.LuuNhaCungCapAsync(MaTaiKhoan, id, form.Ten, form.LienHe, Ct));
    }, MaQuyenPos.DM_NCC_QL);
}
