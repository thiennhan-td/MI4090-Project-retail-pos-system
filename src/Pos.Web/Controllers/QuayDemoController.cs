using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Pos.Contracts;
using Pos.Domain.Entities;
using Pos.Domain.Exceptions;
using Pos.Domain.Interfaces;

namespace Pos.Web.Controllers;

public sealed record NguoiDungQuay(string Ma, string HoTen, string VaiTro, IReadOnlySet<string> Quyen)
{
    public bool CoQuyen(string ma, string? vaiTro = null) =>
        (vaiTro is null || VaiTro == vaiTro) && Quyen.Contains(ma);
}

public abstract class QuayDemoController(IAuthorizationService auth) : Controller
{
    protected static DateTime MocCuoiSql { get; } =
        DateTime.MaxValue.AddTicks(1 - TimeSpan.TicksPerMillisecond);

    protected async Task<IActionResult> QuaQuyenAsync(string quyen, Func<NguoiDungQuay, Task<IActionResult>> action,
        CancellationToken ct, bool json = false, string? vaiTro = null)
    {
        var ma = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(ma))
        {
            if (!json)
                return RedirectToAction("DangNhap", "HeThong", new { troVe = Request.Path + Request.QueryString });
            return Unauthorized(new { ok = false, message = "Phiên đăng nhập đã hết. Vui lòng đăng nhập lại." });
        }

        var actor = new NguoiDungQuay(ma, User.Identity.Name ?? ma, User.FindFirstValue(ClaimTypes.Role) ?? "",
            await auth.LayTapQuyenAsync(ma, ct));
        ViewData["NguoiDungQuay"] = actor;
        if (!actor.CoQuyen(quyen, vaiTro))
            return TuChoi(json);

        try
        {
            return await action(actor);
        }
        catch (UnauthorizedActionException)
        {
            return TuChoi(json);
        }
    }

    protected IActionResult TuChoi(bool json)
    {
        const string message = "Tài khoản hiện tại không có quyền thực hiện thao tác này.";
        if (json)
            return StatusCode(StatusCodes.Status403Forbidden, new { ok = false, message });
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return View("~/Views/Shared/QuayDenied.cshtml", message);
    }

    protected static int TrangThaiLoi(PosDomainException loi) => loi switch
    {
        EntityNotFoundException => StatusCodes.Status404NotFound,
        ConcurrencyConflictException or DuplicateRequestException or InvalidStateTransitionException =>
            StatusCodes.Status409Conflict,
        _ => StatusCodes.Status400BadRequest
    };

    protected static async Task<T> DocAsync<T>(IUnitOfWork work, Func<Task<T>> doc, CancellationToken ct)
    {
        await work.BeginTransactionAsync(ct);
        try
        {
            var ketQua = await doc();
            await work.CommitAsync(ct);
            return ketQua;
        }
        catch (Exception original)
        {
            try
            {
                await work.RollbackAsync(CancellationToken.None);
            }
            catch (Exception rollback)
            {
                original.Data["Counter.Web.RollbackException"] = rollback;
            }
            throw;
        }
    }

    protected static DateTime GioDiaPhuong(DateTime utc, TimeZoneInfo muiGio) =>
        TimeZoneInfo.ConvertTimeFromUtc(utc, muiGio);

    protected static DateTime DauNgayUtc(DateOnly? ngay, TimeZoneInfo muiGio) =>
        ngay is null || ngay == DateOnly.MinValue ? DateTime.MinValue
            : TimeZoneInfo.ConvertTimeToUtc(ngay.Value.ToDateTime(TimeOnly.MinValue), muiGio);

    protected static DateTime SauNgayUtc(DateOnly? ngay, TimeZoneInfo muiGio) =>
        ngay is null || ngay == DateOnly.MaxValue ? MocCuoiSql
            : TimeZoneInfo.ConvertTimeToUtc(ngay.Value.AddDays(1).ToDateTime(TimeOnly.MinValue), muiGio);

    protected static async Task<CaBan> CaCuaThuNganAsync(ICaBanRepository caRepo, IUnitOfWork work,
        string? maCa, string actor, CancellationToken ct)
    {
        var ca = await DocAsync(work, () => maCa is null
            ? caRepo.LayCaMoAsync(actor, ct)
            : caRepo.LayTheoMaAsync(maCa, ct), ct);
        if (ca?.MaNguoiMo != actor)
            throw new BusinessRuleViolationException("Cần mở ca của tài khoản hiện tại trước khi ghi chứng từ.");
        return ca;
    }

    protected static string? LocMa(string? ma) => string.IsNullOrWhiteSpace(ma) ? null : ma.Trim();
    protected static bool MaHopLe(string? ma) => ma is null || ma is { Length: <= 32 } &&
        ma.All(kyTu => kyTu is > ' ' and <= '~');

    protected static bool TienHopLe(decimal giaTri) =>
        giaTri >= 0 && giaTri <= 9007199254740991m && decimal.Truncate(giaTri) == giaTri;
}
