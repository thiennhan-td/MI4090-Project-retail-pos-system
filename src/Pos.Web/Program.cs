using Microsoft.AspNetCore.Authentication.Cookies;
using Pos.Web.Sql;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews(options => options.Filters.Add<PosIdentityFilter>());
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.LoginPath = "/HeThong/DangNhap";
    options.AccessDeniedPath = "/HeThong/TuChoi";
    options.ReturnUrlParameter = "troVe";
    options.Cookie.Name = ".RetailCorePos.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.ExpireTimeSpan = TimeSpan.FromHours(4);
    options.EventsType = typeof(PosCookieEvents);
});
builder.Services.AddScoped<PosCookieEvents>();
builder.Services.AddPosSql(builder.Configuration);

var app = builder.Build();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.Run();
