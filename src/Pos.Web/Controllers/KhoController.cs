using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Pos.Domain.Exceptions;
using Pos.Web.Demo;
using Pos.Web.ViewModels.Kho;

namespace Pos.Web.Controllers;

[AutoValidateAntiforgeryToken]
public abstract class KhoController : Controller
{
    protected const string NhanVienKho = "NhanVienKho";
    protected const string QuanLy = "QuanLy";

    protected string MaTaiKhoan => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    protected CancellationToken Ct => HttpContext.RequestAborted;

    protected bool CoQuyen(string maQuyen, string? vaiTro = null) =>
        ViewData["KhoDanhTinh"] is DanhTinhKhoDemo danhTinh && danhTinh.CoQuyen(maQuyen, vaiTro);

    protected async Task<IActionResult> TrongPhienAsync(Func<Task<IActionResult>> operation,
        string? quyen = null, string? vaiTro = null)
    {
        if (User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(MaTaiKhoan))
        {
            return HttpMethods.IsGet(Request.Method)
                ? RedirectToAction("DangNhap", "HeThong", new { troVe = Request.Path + Request.QueryString })
                : TuChoi(StatusCodes.Status401Unauthorized, "Cần đăng nhập lại", "DangNhap", "HeThong", "Đăng nhập lại");
        }

        if (quyen is not null && !CoQuyen(quyen, vaiTro))
            return ThieuQuyen();

        try
        {
            return await operation();
        }
        catch (UnauthorizedActionException)
        {
            return ThieuQuyen();
        }
        catch (EntityNotFoundException)
        {
            return NotFound();
        }
        catch (PosDomainException ex)
        {
            GhiLoi(ex);
            return View("~/Views/Shared/KhoRejected.cshtml",
                new KhoRejectedViewModel("Dữ liệu cần kiểm tra", null, Url.Action("Index", "Home"), "Về trang chủ"));
        }
    }

    protected async Task<IActionResult> LuuAsync(string action, Func<Task> save, string? id = null,
        Func<Task<IActionResult>>? hienLoi = null, string thongBao = "Đã cập nhật dữ liệu.")
    {
        if (ModelState.IsValid)
        {
            try
            {
                await save();
                TempData["KhoSuccess"] = thongBao;
                return RedirectToAction(action, new { id });
            }
            catch (PosDomainException ex) when (ex is not UnauthorizedActionException && ex is not EntityNotFoundException)
            {
                GhiLoi(ex);
            }
        }

        if (Response.StatusCode < 400)
            Response.StatusCode = StatusCodes.Status400BadRequest;
        return hienLoi is not null ? await hienLoi() : View("~/Views/Shared/KhoRejected.cshtml",
            new KhoRejectedViewModel("Dữ liệu cần kiểm tra", null, Url.Action(action, new { id }), "Quay lại"));
    }

    protected void GhiLoi(PosDomainException ex)
    {
        ModelState.AddModelError("", ex.Message);
        Response.StatusCode = ex is ConcurrencyConflictException or DuplicateRequestException
            ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest;
    }

    protected IActionResult ThieuQuyen() => TuChoi(StatusCodes.Status403Forbidden,
        "Bạn chưa có quyền thao tác", "Index", "Home", "Về trang chủ");

    private IActionResult TuChoi(int status, string tieuDe, string action, string controller, string nhan)
    {
        Response.StatusCode = status;
        return View("~/Views/Shared/KhoRejected.cshtml",
            new KhoRejectedViewModel(tieuDe, null, Url.Action(action, controller), nhan));
    }

    protected void KiemTraKy(DateOnly? tu, DateOnly? den)
    {
        if (tu > den)
            ModelState.AddModelError("", "Từ ngày phải trước hoặc bằng đến ngày.");
        if (tu == DateOnly.MinValue || den == DateOnly.MaxValue)
            ModelState.AddModelError("", "Khoảng ngày nằm ngoài phạm vi hỗ trợ.");
    }

    protected void KiemTraKyBaoCao(KyBaoCaoViewModel ky, TimeZoneInfo muiGio, TimeProvider clock)
    {
        var homNay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), muiGio).DateTime);
        if (!ModelState.ContainsKey(nameof(ky.Tu))) ky.Tu = new DateOnly(homNay.Year, homNay.Month, 1);
        if (!ModelState.ContainsKey(nameof(ky.Den))) ky.Den = homNay;
        KiemTraKy(ky.Tu, ky.Den);
    }

    protected static DateTime DauNgayUtc(DateOnly ngay, TimeZoneInfo muiGio) =>
        TimeZoneInfo.ConvertTimeToUtc(ngay.ToDateTime(TimeOnly.MinValue), muiGio);
}
