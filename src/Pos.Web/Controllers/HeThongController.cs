using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Pos.Domain.Exceptions;
using Pos.Inventory.Services;
using Pos.Web.Sql;
using Pos.Web.ViewModels.Kho;

namespace Pos.Web.Controllers;

[Authorize, AutoValidateAntiforgeryToken]
public sealed class HeThongController(AuthService auth, TaiKhoanService accounts, PhienDangNhapService sessions) : Controller
{
    private string Actor => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet, AllowAnonymous]
    public IActionResult Index() => RedirectToAction(nameof(DangNhap));

    [HttpGet, AllowAnonymous]
    public IActionResult DangNhap(string? troVe) =>
        View(new DangNhapKhoViewModel { TroVe = Url.IsLocalUrl(troVe) ? troVe : null });

    [HttpPost, AllowAnonymous]
    public async Task<IActionResult> DangNhap(DangNhapKhoViewModel form,
        [FromServices] ILogger<HeThongController> logger, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var account = await auth.DangNhapAsync(form.TenDangNhap, form.MatKhau, ct);
                if (account is not null)
                {
                    var session = await sessions.TaoAsync(account.MaTaiKhoan, ct);
                    await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, PosIdentity.Create(account, session));
                    if (Url.IsLocalUrl(form.TroVe))
                        return LocalRedirect(form.TroVe!);
                    if (account.MaVaiTro == "QuanLy")
                        return RedirectToAction("Index", "Home");
                    if (account.Quyen.Contains("NHAP_TRA_CUU"))
                        return RedirectToAction("Index", "NhapHang");
                    if (account.Quyen.Contains("BAN_LAP_HD") && account.MaVaiTro == "ThuNgan")
                        return RedirectToAction("Index", "BanHang");
                    return RedirectToAction("Index", "Home");
                }

                ModelState.AddModelError("", "Thông tin đăng nhập không đúng hoặc tài khoản đã bị khóa.");
            }
            catch (SqlException ex)
            {
                logger.LogError(ex, "Không thể truy cập SQL Server khi đăng nhập POS.");
                Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                ModelState.AddModelError("", "Tạm thời không kết nối được cơ sở dữ liệu. Vui lòng thử lại sau.");
            }
        }

        ClearPassword(nameof(form.MatKhau), "Nhập mật khẩu hợp lệ.");
        form.MatKhau = "";
        return View(form);
    }

    [HttpPost]
    public async Task<IActionResult> DangXuat(CancellationToken ct)
    {
        if (User.FindFirstValue(PosIdentity.Session) is { } session)
            await sessions.ThuHoiAsync(session, Actor, ct);
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(DangNhap));
    }

    [HttpGet]
    public IActionResult TuChoi() => StatusCode(StatusCodes.Status403Forbidden);

    [HttpGet]
    public async Task<IActionResult> TaiKhoan(string? tuKhoa, string? vaiTro, string? trangThai, CancellationToken ct)
    {
        try
        {
            ViewData["TuKhoa"] = tuKhoa;
            ViewData["VaiTro"] = vaiTro;
            ViewData["TrangThai"] = trangThai;
            var list = await accounts.TimAsync(Actor, tuKhoa, ct);
            var filtered = list
                .Where(x => string.IsNullOrWhiteSpace(vaiTro) || x.MaVaiTro == vaiTro)
                .Where(x => string.IsNullOrWhiteSpace(trangThai)
                    || (trangThai == "HoatDong" && x.HoatDong)
                    || (trangThai == "BiKhoa" && !x.HoatDong))
                .ToArray();
            return View(filtered);
        }
        catch (UnauthorizedActionException) { return Forbid(); }
    }

    [HttpGet]
    public async Task<IActionResult> SuaTaiKhoan(string? id, CancellationToken ct)
    {
        try
        {
            var people = await accounts.TimAsync(Actor, null, ct);
            if (id is null && !User.HasClaim("pos_permission", "HT_PHAN_QUYEN"))
                return Forbid();
            var account = people.FirstOrDefault(x => x.MaTaiKhoan == id);
            if (id is not null && account is null)
                return NotFound();
            ViewData["Ma"] = id;
            ViewData["VaiTroHienTai"] = account?.MaVaiTro;
            return View(account is null ? new() : new TaiKhoanFormViewModel
            {
                HoTen = account.HoTen, TenDangNhap = account.TenDangNhap, VaiTro = account.MaVaiTro,
                HoatDong = account.HoatDong, PhienBan = account.PhienBan
            });
        }
        catch (UnauthorizedActionException) { return Forbid(); }
    }

    [HttpPost]
    public async Task<IActionResult> SuaTaiKhoan([FromRoute] string? id, TaiKhoanFormViewModel form, CancellationToken ct)
    {
        try
        {
            var people = await accounts.TimAsync(Actor, null, ct);
            var account = people.FirstOrDefault(x => x.MaTaiKhoan == id);
            if (id is not null && account is null)
                return NotFound();
            ViewData["Ma"] = id;
            ViewData["VaiTroHienTai"] = account?.MaVaiTro;
            if ((account is null || account.MaVaiTro != form.VaiTro) && !User.HasClaim("pos_permission", "HT_PHAN_QUYEN"))
                return Forbid();

            if (ModelState.IsValid)
            {
                await accounts.LuuAsync(Actor, new LuuTaiKhoanDto(
                    id, form.HoTen, form.TenDangNhap, form.VaiTro, form.MatKhau, form.HoatDong, form.PhienBan), ct);
                return RedirectToAction(nameof(TaiKhoan));
            }
        }
        catch (UnauthorizedActionException) { return Forbid(); }
        catch (EntityNotFoundException) { return NotFound(); }
        catch (PosDomainException ex) { ModelState.AddModelError("", ex.Message); }

        ClearPassword(nameof(form.MatKhau), "Mật khẩu cần từ 6 đến 100 ký tự.");
        form.MatKhau = null;
        return View(form);
    }

    [HttpGet]
    public async Task<IActionResult> PhanQuyen(string vaiTro = "QuanLy", CancellationToken ct = default)
    {
        try
        {
            var settings = await accounts.LayPhanQuyenAsync(Actor, vaiTro, ct);
            ViewData["PhanQuyen"] = settings;
            return View(new PhanQuyenViewModel { VaiTro = vaiTro, Quyen = settings.QuyenDaGan.ToArray() });
        }
        catch (UnauthorizedActionException) { return Forbid(); }
        catch (EntityNotFoundException) { return NotFound(); }
    }

    [HttpPost]
    public async Task<IActionResult> PhanQuyen(PhanQuyenViewModel form, CancellationToken ct)
    {
        try
        {
            ViewData["PhanQuyen"] = await accounts.LayPhanQuyenAsync(Actor, form.VaiTro, ct);
            if (ModelState.IsValid)
            {
                await accounts.CapNhatQuyenAsync(Actor, form.VaiTro, form.Quyen, ct);
                TempData["KhoSuccess"] = "Đã lưu quyền của vai trò.";
                return RedirectToAction(nameof(PhanQuyen), new { vaiTro = form.VaiTro });
            }
        }
        catch (UnauthorizedActionException) { return Forbid(); }
        catch (EntityNotFoundException) { return NotFound(); }
        catch (PosDomainException ex) { ModelState.AddModelError("", ex.Message); }

        return View(form);
    }

    private void ClearPassword(string key, string fallbackError)
    {
        var errors = ModelState[key]?.Errors.Select(e => e.ErrorMessage).Where(m => !string.IsNullOrWhiteSpace(m)).ToArray() ?? [];
        ModelState.Remove(key);
        if (errors.Length > 0)
        {
            foreach (var msg in errors) ModelState.AddModelError(key, msg);
        }
    }
}
