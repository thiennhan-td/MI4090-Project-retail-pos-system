using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Pos.Domain.Constants;
using Pos.Domain.Entities;
using Pos.Domain.Interfaces;
using Pos.Infrastructure.Security;

namespace Pos.Tests.Web;

public sealed class AuthenticationPipelineTests : IAsyncLifetime
{
    private readonly Mock<IQuanTriTaiKhoanRepository> _accounts = new();
    private readonly TaiKhoan _account = new("TK-1", "QuanLy", "Quản lý thử", "qa", new Pbkdf2PasswordHasher().Bam("Password-QA-2026!"));
    private readonly HashSet<string> _permissions = [MaQuyenPos.HT_QL_TAI_KHOAN, MaQuyenPos.HT_PHAN_QUYEN];
    private WebApplication _app = null!;
    private Uri _address = null!;

    public async Task InitializeAsync()
    {
        _accounts.Setup(r => r.LayTheoTenDangNhapAsync("qa", It.IsAny<CancellationToken>())).ReturnsAsync(_account);
        _accounts.Setup(r => r.LayHoSoDangNhapAsync("TK-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _account.TrangThai == TrangThaiChungTu.HoatDong ? new HoSoDangNhap(_account, _permissions) : null);
        _accounts.Setup(r => r.LayTapQuyenAsync("TK-1", It.IsAny<CancellationToken>())).ReturnsAsync(_permissions);
        _accounts.Setup(r => r.TimTaiKhoanAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync([_account]);
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "RetailCorePos.sln"))) root = root.Parent!;
        _app = PosApplication.Build(["--environment", "Development", "--contentRoot", Path.Combine(root.FullName, "src", "Pos.Web")], builder =>
        {
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Services.AddSingleton(_accounts.Object);
            builder.Services.AddSingleton<ITaiKhoanRepository>(_accounts.Object);
            builder.Services.AddSingleton<IPhienDangNhapRepository, MemorySessions>();
        });
        await _app.StartAsync();
        _address = new(_app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single());
    }

    public async Task DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private HttpClient Client(CookieContainer? cookies = null) => new(new HttpClientHandler
    {
        AllowAutoRedirect = false, CookieContainer = cookies ?? new CookieContainer()
    }) { BaseAddress = _address };

    private static string Token(string html) => WebUtility.HtmlDecode(Regex.Match(html,
        "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);

    private async Task Login(HttpClient client)
    {
        var html = await client.GetStringAsync("/HeThong/DangNhap");
        var token = Token(html);
        Assert.NotEmpty(token);
        var response = await client.PostAsync("/HeThong/DangNhap", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["TenDangNhap"] = "qa", ["MatKhau"] = "Password-QA-2026!", ["__RequestVerificationToken"] = token
        }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    [Fact]
    public async Task DangXuatA_CookieCuBiTuChoi_PhienBDocLapVanHoatDong()
    {
        var cookies = new CookieContainer();
        using var a = Client(cookies);
        using var b = Client();
        await Login(a);
        await Login(b);
        var oldCookie = cookies.GetCookieHeader(_address);
        var html = await a.GetStringAsync("/HeThong/TaiKhoan");
        var logout = await a.PostAsync("/HeThong/DangXuat", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Token(html)
        }));
        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
        using var replay = Client();
        replay.DefaultRequestHeaders.Add("Cookie", oldCookie);
        var denied = await replay.GetAsync("/HeThong/TaiKhoan");
        Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
        Assert.StartsWith("/HeThong/DangNhap", denied.Headers.Location!.PathAndQuery);
        Assert.Equal(HttpStatusCode.OK, (await b.GetAsync("/HeThong/TaiKhoan")).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ThuHoiQuyenHoacKhoaKhiPhienMo_PhanBiet403VaDangNhap_VoiFormHopLe(bool khoa)
    {
        using var client = Client();
        await Login(client);
        var form = await client.GetStringAsync("/HeThong/SuaTaiKhoan/TK-1");
        var token = Token(form);
        Assert.NotEmpty(token);
        var version = WebUtility.HtmlDecode(Regex.Match(form, "name=\"PhienBan\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
        Assert.NotEmpty(version);
        // The real cookie handler, MVC binding and antiforgery validation remain enabled.
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/HeThong/TuChoi")).StatusCode);
        if (khoa) _account.Khoa(); else _permissions.Remove(MaQuyenPos.HT_QL_TAI_KHOAN);
        var read = await client.GetAsync("/HeThong/TaiKhoan");
        var write = await client.PostAsync("/HeThong/SuaTaiKhoan/TK-1", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["PhienBan"] = version,
            ["HoTen"] = _account.HoTen, ["TenDangNhap"] = "qa", ["VaiTro"] = "QuanLy", ["HoatDong"] = "true"
        }));
        foreach (var response in new[] { read, write })
        {
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.StartsWith(khoa ? "/HeThong/DangNhap" : "/HeThong/TuChoi", response.Headers.Location!.PathAndQuery);
            if (!khoa)
                Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(response.Headers.Location)).StatusCode);
        }
        _accounts.Verify(r => r.CapNhatAsync(It.IsAny<TaiKhoan>(), It.IsAny<CancellationToken>()), Times.Never);
        _accounts.Verify(r => r.ThemAsync(It.IsAny<TaiKhoan>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private sealed class MemorySessions : IPhienDangNhapRepository
    {
        private readonly ConcurrentDictionary<string, (string Account, DateTime Expiry)> _sessions = new();
        public Task TaoAsync(string maPhien, string maTaiKhoan, DateTime hetHanUtc, CancellationToken ct)
        {
            Assert.True(_sessions.TryAdd(maPhien, (maTaiKhoan, hetHanUtc)));
            return Task.CompletedTask;
        }
        public Task<bool> ConHieuLucAsync(string maPhien, string maTaiKhoan, DateTime lucUtc, CancellationToken ct)
            => Task.FromResult(_sessions.TryGetValue(maPhien, out var session) && session.Account == maTaiKhoan && session.Expiry > lucUtc);
        public Task ThuHoiAsync(string maPhien, string maTaiKhoan, CancellationToken ct)
        {
            _sessions.TryRemove(maPhien, out _);
            return Task.CompletedTask;
        }
    }
}
