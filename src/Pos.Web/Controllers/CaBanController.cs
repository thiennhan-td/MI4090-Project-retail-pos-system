using Microsoft.AspNetCore.Mvc;
using Pos.Contracts;
using Pos.Counter.Services;
using Pos.Domain.Exceptions;
using Pos.Domain.Interfaces;
using Pos.Web.Sql;
using Pos.Web.ViewModels.CaBan;

namespace Pos.Web.Controllers;

[AutoValidateAntiforgeryToken]
public sealed class CaBanController(IAuthorizationService auth, ShiftCashService cash, IUnitOfWork work,
    ICaBanRepository shifts, ITaiKhoanRepository accounts, SoQuyQuery soQuy,
    TimeProvider clock, TimeZoneInfo zone) : QuayDemoController(auth)
{
    [HttpGet]
    public Task<IActionResult> Index([FromQuery] LocCaViewModel loc, CancellationToken ct) =>
        TrangAsync(loc, nameof(Index), false, ct);

    [HttpGet]
    public Task<IActionResult> SoQuy([FromQuery] LocCaViewModel loc, CancellationToken ct) =>
        TrangAsync(loc, nameof(SoQuy), true, ct);

    private Task<IActionResult> TrangAsync(LocCaViewModel loc, string view, bool xemSoQuy, CancellationToken ct) =>
        QuaQuyenAsync(xemSoQuy ? "QUY_TRA_SO" : "CA_TRA_BAN_GIAO", actor => DocAsync<IActionResult>(work, async () =>
        {
            var quanLy = actor.VaiTro == "QuanLy";
            var tatCa = await shifts.LayTrongKyAsync(DateTime.MinValue, MocCuoiSql, ct);
            var duocXem = tatCa.Where(c => quanLy || c.MaNguoiMo == actor.Ma).ToDictionary(c => c.MaCa);
            var ca = new List<CaBanTomTatViewModel>();
            foreach (var c in duocXem.Values)
            {
                var ten = (await accounts.LayTheoMaAsync(c.MaNguoiMo, ct))?.HoTen ?? c.MaNguoiMo;
                ca.Add(new(c.MaCa, c.MaNguoiMo, ten, c.TrangThai, Local(c.LucMo),
                    c.LucDong is { } lucDong ? Local(lucDong) : null,
                    c.TienMatDauCa, c.TienDuKienKhiChot, c.TienThucDem));
            }
            var maChon = LocMa(loc.Chon);
            var locHopLe = ModelState.IsValid && !(loc.Tu > loc.Den)
                && MaHopLe(maChon) && MaHopLe(LocMa(loc.Ma))
                && loc.TrangThai is null or "DangMo" or "DaDong"
                && loc.PhuongThuc is null or "TienMat" or "ChuyenKhoan";
            var chon = maChon is null
                ? ca.FirstOrDefault(c => c.TrangThai == "DangMo")
                : ca.FirstOrDefault(c => c.MaCa.Equals(maChon, StringComparison.OrdinalIgnoreCase));
            if (!locHopLe)
            {
                Response.StatusCode = StatusCodes.Status400BadRequest;
                ViewData["F7FilterError"] = "Kiểm tra bộ lọc mã ca, trạng thái và khoảng ngày.";
            }
            else if (maChon is not null && chon is null)
            {
                var coCa = tatCa.Any(c => c.MaCa.Equals(maChon, StringComparison.OrdinalIgnoreCase));
                Response.StatusCode = coCa ? StatusCodes.Status403Forbidden : StatusCodes.Status404NotFound;
                ViewData["F7FilterError"] = coCa ? "Bạn không có quyền xem ca đã chọn." : "Không tìm thấy ca đã chọn.";
            }

            var locTu = DauNgayUtc(loc.Tu, zone);
            var locDen = SauNgayUtc(loc.Den, zone);
            var lichSu = !locHopLe ? [] : ca.Where(c =>
                !(DateOnly.FromDateTime(c.LucMo) < loc.Tu || DateOnly.FromDateTime(c.LucMo) > loc.Den)
                && c.MaCa.Contains(loc.Ma?.Trim() ?? "", StringComparison.OrdinalIgnoreCase)
                && (loc.TrangThai is null || c.TrangThai == loc.TrangThai)).OrderByDescending(c => c.LucMo).ToArray();

            DongQuyViewModel[] so = [];
            DongQuyViewModel[] dongCa = [];
            BanGiaoViewModel? banGiao = null;
            if (xemSoQuy && locHopLe && (maChon is null || chon is not null))
            {
                var maCaDuocXem = maChon is null ? duocXem.Keys.ToHashSet() : new HashSet<string> { chon!.MaCa };
                so = await soQuy.LayDongQuyAsync(locTu, locDen, maCaDuocXem, loc.PhuongThuc, ct,
                    xemQuyCuaHang: quanLy && maChon is null);
            }
            if (!xemSoQuy && chon is not null)
            {
                var c = duocXem[chon.MaCa];
                banGiao = new(c.TienMatDauCa, c.TienDuKienKhiChot, c.TienThucDem,
                    c.LucDong is { } dong ? Local(dong) : null);
                dongCa = await soQuy.LayDongQuyAsync(c.LucMo, MocCuoiSql, [c.MaCa], "TienMat", ct);
            }
            return View($"~/Views/nv_CaBanThuChi/{view}.cshtml", new CaBanSqlViewModel(loc, ca.ToArray(), lichSu,
                chon, banGiao, so, dongCa,
                actor.CoQuyen("CA_MO", "ThuNgan") && ca.All(c => c.TrangThai != "DangMo"),
                actor.CoQuyen("CA_DONG", "ThuNgan") && chon?.TrangThai == "DangMo" && chon.MaNguoiMo == actor.Ma,
                actor.CoQuyen("QUY_LAP_THU_CHI")));
        }, ct), ct);

    [HttpPost]
    public Task<IActionResult> Mo(long? dau, Guid? maYeuCau, CancellationToken ct) =>
        GhiThaoTacAsync("CA_MO", async actor =>
        {
            if (!ModelState.IsValid || dau is null || !TienHopLe(dau.Value) || maYeuCau is null || maYeuCau == Guid.Empty)
                return BadRequest(new { message = "Nhập số tiền đầu ca hợp lệ và tải lại biểu mẫu nếu thiếu mã yêu cầu." });
            var ca = await cash.MoCaAsync(actor.Ma, dau.Value, clock.GetUtcNow().UtcDateTime, maYeuCau.Value.ToString("N"), ct);
            return Ok(new { message = ca.MaCa });
        }, ct, vaiTro: "ThuNgan");

    [HttpPost]
    public Task<IActionResult> Dong(string ma, long? dem, CancellationToken ct) =>
        GhiThaoTacAsync("CA_DONG", async actor =>
        {
            if (!ModelState.IsValid || dem is null || !TienHopLe(dem.Value) || string.IsNullOrWhiteSpace(ma) || !MaHopLe(ma))
                return BadRequest(new { message = "Kiểm tra mã ca và số tiền thực đếm." });

            var ca = await cash.DongCaAsync(ma, actor.Ma, dem.Value, clock.GetUtcNow().UtcDateTime, ct);
            return Ok(new { message = ca.MaCa });
        }, ct, vaiTro: "ThuNgan");

    [HttpPost]
    public Task<IActionResult> Ghi(PhieuQuyViewModel form, CancellationToken ct) =>
        GhiThaoTacAsync("QUY_LAP_THU_CHI", async actor =>
        {
            if (!ModelState.IsValid || string.IsNullOrWhiteSpace(form.MaCa) || !MaHopLe(form.MaCa)
                || form.MaYeuCau == Guid.Empty || string.IsNullOrWhiteSpace(form.LyDo)
                || form.SoTien <= 0 || !TienHopLe(form.SoTien))
                return BadRequest(new { message = "Kiểm tra ca, số tiền, lý do và số chứng từ kèm theo." });

            var phieu = await cash.LapPhieuThuChiAsync(form.MaCa, actor.Ma, form.Loai, form.Nguon, form.PhuongThuc,
                form.SoTien, form.LyDo.Trim(), LocMa(form.ChungTu), clock.GetUtcNow().UtcDateTime,
                form.MaYeuCau.ToString("N"), ct);
            TempData["F7Success"] = $"Đã lưu phiếu thu, chi {phieu.MaPhieuThuChi}.";
            return Ok(new { message = phieu.MaPhieuThuChi });
        }, ct);

    private Task<IActionResult> GhiThaoTacAsync(string quyen, Func<NguoiDungQuay, Task<IActionResult>> ghi,
        CancellationToken ct, string? vaiTro = null) =>
        QuaQuyenAsync(quyen, async actor =>
        {
            try
            {
                return await ghi(actor);
            }
            catch (PosDomainException loi) when (loi is not UnauthorizedActionException)
            {
                return StatusCode(TrangThaiLoi(loi), new { message = loi.Message });
            }
        }, ct, json: true, vaiTro: vaiTro);

    private DateTime Local(DateTime luc) => GioDiaPhuong(luc, zone);
}
