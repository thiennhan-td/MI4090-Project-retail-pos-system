using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Pos.Inventory.Decorators;
using Pos.Inventory.Services;
using Pos.Web.Demo;

namespace Pos.Web.Sql;

public sealed class PosCookieEvents(AuthService auth, PhienDangNhapService sessions) : CookieAuthenticationEvents
{
    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var id = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        var session = context.Principal?.FindFirstValue(PosIdentity.Session);
        var current = string.IsNullOrEmpty(id) || string.IsNullOrEmpty(session)
            || !await sessions.ConHieuLucAsync(session, id, context.HttpContext.RequestAborted)
            ? null : await auth.LayDanhTinhHienTaiAsync(id, context.HttpContext.RequestAborted);
        if (current is null || !string.Equals(context.Principal?.FindFirstValue(PosIdentity.Stamp),
            current.DauXacThuc, StringComparison.Ordinal))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return;
        }

        context.ReplacePrincipal(PosIdentity.Create(current, session!, includePermissions: true));
    }
}

internal static class PosIdentity
{
    private const string Permission = "pos_permission";
    internal const string Stamp = "pos_credential_stamp";
    internal const string Session = "pos_session";

    public static ClaimsPrincipal Create(DanhTinhPosDto account, string session, bool includePermissions = false)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, account.MaTaiKhoan),
            new(ClaimTypes.Name, account.HoTen),
            new(ClaimTypes.Role, account.MaVaiTro),
            new(Stamp, account.DauXacThuc),
            new(Session, session)
        };
        if (includePermissions)
            claims.AddRange(account.Quyen.Select(value => new Claim(Permission, value)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    public static DanhTinhKhoDemo? Read(ClaimsPrincipal user)
    {
        var id = user.FindFirstValue(ClaimTypes.NameIdentifier);
        return id is null ? null : new DanhTinhKhoDemo(id, user.Identity?.Name ?? id,
            user.FindFirstValue(ClaimTypes.Role) ?? "",
            user.FindAll(Permission).Select(claim => claim.Value).ToHashSet(StringComparer.Ordinal));
    }
}

public sealed class PosIdentityFilter : IActionFilter
{
    public void OnActionExecuting(ActionExecutingContext context)
    {
        if (context.Controller is Controller controller)
            controller.ViewData["KhoDanhTinh"] = PosIdentity.Read(context.HttpContext.User);
    }

    public void OnActionExecuted(ActionExecutedContext context) { }
}

internal sealed class PosInventoryCaller(IHttpContextAccessor context) : IInventoryCallerContext
{
    public string? MaTaiKhoan => context.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
}

internal sealed class PosInventoryAudit(ILogger<PosInventoryAudit> logger) : IInventoryAuditSink
{
    public void Ghi(NhatKyGoiTheKho item)
    {
        if (item.Loi is null)
            logger.LogInformation("Ledger operation {Event} for {Document} by {Actor} returned {Result}",
                item.LoaiSuKien, item.MaChungTu, item.MaTaiKhoan, item.KetQua);
        else
            logger.LogWarning("Ledger operation {Event} for {Document} by {Actor} failed with {ErrorType}",
                item.LoaiSuKien, item.MaChungTu, item.MaTaiKhoan, item.Loi.GetType().Name);
    }
}
