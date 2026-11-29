using Moq;
using Pos.Contracts;
using Pos.Counter.Services;
using Pos.Domain.Entities;

namespace Pos.Tests.Counter;

public sealed class SaleLockOrderTests
{
    [Fact]
    public async Task GioNguocThuTu_KhoaHangTangDanTruocGhiChungTuVaKho()
    {
        var f = new CounterFixture();
        var steps = new List<string>();
        f.Kho.Setup(r => r.KhoaMatHangBanAsync(It.IsAny<IReadOnlyList<string>>(), default))
            .Callback(() => steps.Add("khoa")).Returns(Task.CompletedTask);
        f.Catalog.Setup(c => c.LayMatHangDangHoatDongAsync(It.IsAny<string>(), default))
            .ReturnsAsync((string ma, CancellationToken _) => new MatHangBanDto(ma, "NH-1", "Hàng", "Cái", 10_000));
        var seq = 0;
        f.HoaDon.Setup(r => r.SinhMaAsync(default)).ReturnsAsync("HD-NEW");
        f.HoaDon.Setup(r => r.SinhMaDongAsync(default)).ReturnsAsync(() => $"DB-{++seq}");
        f.HoaDon.Setup(r => r.SinhMaThanhToanAsync(default)).ReturnsAsync("TT-NEW");
        f.HoaDon.Setup(r => r.ThemAsync(It.IsAny<HoaDon>(), default))
            .Callback(() => steps.Add("ghi")).Returns(Task.CompletedTask);
        f.Kho.Setup(r => r.GhiNhanXuatBanAsync(It.IsAny<YeuCauXuatBanDto>(), default))
            .Callback(() => steps.Add("kho")).ReturnsAsync(new KetQuaGhiTheKhoDto(2, 0));
        await f.Sale().GhiHoaDonAsync(CounterFixture.Actor, CounterFixture.MaCa, null,
            [new("MH-Z", 1), new("MH-A", 1)], [new("TienMat", 20_000, 20_000)],
            CounterFixture.Luc, "request", null, true);
        Assert.Equal(new[] { "khoa", "ghi", "kho" }, steps);
    }
}
