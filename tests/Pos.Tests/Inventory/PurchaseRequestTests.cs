using Moq;
using Pos.Contracts;
using Pos.Domain.Entities;
using Pos.Domain.Exceptions;
using Pos.Domain.Interfaces;
using Pos.Inventory.Services;

namespace Pos.Tests.Inventory;

public sealed class PurchaseRequestTests
{
    private readonly Mock<IPhieuNhapRepository> _phieus = new();
    private readonly Mock<IDanhMucRepository> _catalog = new();
    private readonly Mock<ICounterRequestRepository> _requests = new();
    private readonly Mock<IUnitOfWork> _work = new();
    private readonly Dictionary<string, KetQuaYeuCauQuay> _saved = new();
    private int _sequence;

    private PurchaseService Create()
    {
        _catalog.Setup(r => r.LayNhaCungCapAsync("NCC-1", default)).ReturnsAsync(new NhaCungCap("NCC-1", "NCC", null));
        _catalog.Setup(r => r.LayMatHangAsync("MH-1", default)).ReturnsAsync(new MatHang("MH-1", "NH-1", "Hàng", "Cái", 20_000));
        _phieus.Setup(r => r.SinhMaPhieuNhapAsync(default)).ReturnsAsync(() => $"PN-{++_sequence}");
        _phieus.Setup(r => r.SinhMaDongNhapAsync(default)).ReturnsAsync(() => $"DN-{_sequence}");
        _requests.Setup(r => r.KhoaVaDocAsync(It.IsAny<string>(), default))
            .ReturnsAsync((string key, CancellationToken _) => _saved.GetValueOrDefault(key));
        _requests.Setup(r => r.ThemAsync(It.IsAny<string>(), It.IsAny<KetQuaYeuCauQuay>(), default))
            .Callback((string key, KetQuaYeuCauQuay value, CancellationToken _) => _saved.Add(key, value))
            .Returns(Task.CompletedTask);
        return new(_phieus.Object, _catalog.Object, Mock.Of<IQuanTriTaiKhoanRepository>(),
            Mock.Of<IAuthorizationService>(), Mock.Of<IShiftCashService>(), Mock.Of<IGhiBienDongKhoNoiBo>(),
            _work.Object, _requests.Object);
    }

    [Fact]
    public async Task GuiLaiSauCommit_TraCungPhieuVaDong_CungMaKhacNoiDungBiChan()
    {
        var service = Create();
        var first = await service.LapNhapAsync("TK-1", "NCC-1", null, [new("MH-1", 3, 25_000m)], "yeu-cau");
        var replay = await service.LapNhapAsync("TK-1", "NCC-1", null, [new("MH-1", 3, 25_000.00m)], "yeu-cau");
        Assert.Equal(first.MaPhieuNhap, replay.MaPhieuNhap);
        Assert.Equal(first.LucLap, replay.LucLap);
        Assert.Equal(Assert.Single(first.DongNhaps).MaDongNhap, Assert.Single(replay.DongNhaps).MaDongNhap);
        Assert.Equal(75_000, replay.TongTien);
        await Assert.ThrowsAsync<DuplicateRequestException>(() =>
            service.LapNhapAsync("TK-1", "NCC-1", null, [new("MH-1", 4, 25_000)], "yeu-cau"));
        _phieus.Verify(r => r.ThemAsync(It.IsAny<PhieuNhap>(), default), Times.Once);
        _work.Verify(r => r.CommitAsync(default), Times.Exactly(2));
        _work.Verify(r => r.RollbackAsync(CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task HaiMaYeuCauKhacNhau_TaoHaiPhieuCoChuY()
    {
        var service = Create();
        var a = await service.LapNhapAsync("TK-1", "NCC-1", null, [new("MH-1", 3, 25_000)], "a");
        var b = await service.LapNhapAsync("TK-1", "NCC-1", null, [new("MH-1", 3, 25_000)], "b");
        Assert.NotEqual(a.MaPhieuNhap, b.MaPhieuNhap);
        Assert.Equal(2, _saved.Count);
    }

    [Fact]
    public async Task LoiGhiPhieu_KhongGhiKetQuaVaChoPhepGuiLaiCungMa()
    {
        var service = Create();
        var failure = new InvalidOperationException("Lỗi trước commit");
        _phieus.SetupSequence(r => r.ThemAsync(It.IsAny<PhieuNhap>(), default))
            .ThrowsAsync(failure).Returns(Task.CompletedTask);
        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.LapNhapAsync("TK-1", "NCC-1", null, [new("MH-1", 3, 25_000)], "a")));
        Assert.Empty(_saved);
        var retry = await service.LapNhapAsync("TK-1", "NCC-1", null, [new("MH-1", 3, 25_000)], "a");
        Assert.Single(_saved);
        Assert.Equal(75_000, retry.TongTien);
    }
}
