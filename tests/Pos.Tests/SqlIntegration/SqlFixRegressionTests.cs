using Microsoft.Data.SqlClient;
using Pos.Counter.Services;
using Pos.Domain.Exceptions;
using Pos.Infrastructure.Persistence;
using Pos.Infrastructure.Repositories.Counter;
using Pos.Infrastructure.Repositories.Inventory;

namespace Pos.Tests.SqlIntegration;

[Trait("Category", "SqlServer")]
public sealed class SqlFixRegressionTests : IAsyncLifetime
{
    private readonly SqlServerDatabase _database = new();
    private static readonly DateTime Luc = new(2026, 11, 29, 2, 0, 0, DateTimeKind.Utc);
    public Task InitializeAsync() => _database.InitializeAsync();
    public Task DisposeAsync() => _database.DisposeAsync().AsTask();
    private SqlPosServices Services(DateTime? luc = null) => new(_database.Factory, luc ?? Luc);

    private async Task Execute(string sql)
    {
        await using var connection = _database.Factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    [SqlServerFact]
    public async Task PhanTrang46HoaDonTrungGio_20_20_6_KhongTrungVaXuLyTrangNgoaiPhamVi()
    {
        await Execute("""
            DECLARE @i int=1;
            WHILE @i<=46 BEGIN
                INSERT dbo.HoaDon(maHoaDon,maCa,maNguoiLap,lucLap)
                VALUES(CONCAT('QA-PAGE-',FORMAT(@i,'000')),'S-CA-1126','S-TK-TN1','2026-11-29T02:00:00');
                SET @i+=1;
            END;
            """);
        await using var work = new SqlUnitOfWork(_database.Factory);
        await work.BeginTransactionAsync();
        var repo = new SqlCounterLookupRepository(work);
        Task<TrangHoaDon> Page(int page, string filter = "QA-PAGE-") => repo.TimTrangHoaDonAsync(
            null, filter, "S-CA-1126", "Nhap", Luc.AddDays(-1), Luc.AddDays(1), page, default);
        var a = await Page(1);
        var b = await Page(2);
        var c = await Page(3);
        Assert.Equal(new[] { 20, 20, 6 }, new[] { a.Dongs.Count, b.Dongs.Count, c.Dongs.Count });
        var ids = a.Dongs.Concat(b.Dongs).Concat(c.Dongs).Select(x => x.MaHoaDon).ToArray();
        Assert.Equal(46, ids.Distinct().Count());
        Assert.Equal(ids.OrderByDescending(x => x, StringComparer.Ordinal), ids);
        Assert.Equal(1, (await Page(-10)).Trang);
        Assert.Equal(3, (await Page(int.MaxValue)).Trang);
        Assert.Equal(46, c.TongSo);
        Assert.Empty((await Page(3, "KHONG-CO")).Dongs);
        Assert.Equal(1, (await Page(3, "QA-PAGE-001")).Trang);
        var detail = await repo.LayDongBanAsync("S-HD-NOV-09", default);
        Assert.Equal(2, detail.Count);
        Assert.All(detail, line => Assert.False(string.IsNullOrWhiteSpace(line.TenHang)));
        await work.CommitAsync();
    }

    [SqlServerFact]
    public async Task NhapGuiDongThoiBaLuot_CungMaMotPhieu_NoiDungDoiXungDot_XacNhanMotLan()
    {
        for (var round = 0; round < 3; round++)
        {
            var key = $"nhap-{round}";
            await using var a = Services();
            await using var b = Services();
            var both = await Task.WhenAll(
                a.Purchase.LapNhapAsync("S-TK-KHO", "S-NCC-SUA", null, [new("S-SUA", 3, 25_000)], key),
                b.Purchase.LapNhapAsync("S-TK-KHO", "S-NCC-SUA", null, [new("S-SUA", 3, 25_000)], key));
            Assert.Equal(both[0].MaPhieuNhap, both[1].MaPhieuNhap);
            var id = both[0].MaPhieuNhap;
            Assert.Equal(1, await _database.ReadScalarAsync<int>($"SELECT COUNT(*) FROM dbo.DongNhap WHERE maPhieuNhap='{id}';"));
            await Assert.ThrowsAsync<DuplicateRequestException>(() =>
                a.Purchase.LapNhapAsync("S-TK-KHO", "S-NCC-SUA", null, [new("S-SUA", 4, 25_000)], key));
            var first = await a.Purchase.XacNhanNhapAsync(id, "S-TK-KHO", both[0].PhienBan);
            await a.Purchase.XacNhanNhapAsync(id, "S-TK-KHO", first.PhienBan);
            Assert.Equal(1, await _database.ReadScalarAsync<int>($"""
                SELECT COUNT(*) FROM dbo.BienDongKho k JOIN dbo.DongNhap d ON d.maDongNhap=k.maDongNhap
                WHERE d.maPhieuNhap='{id}';
                """));
            var replay = await b.Purchase.LapNhapAsync("S-TK-KHO", "S-NCC-SUA", null, [new("S-SUA", 3, 25_000)], key);
            Assert.Equal(id, replay.MaPhieuNhap);
            var distinct = await b.Purchase.LapNhapAsync("S-TK-KHO", "S-NCC-SUA", null, [new("S-SUA", 3, 25_000)], key + "-new");
            Assert.NotEqual(id, distinct.MaPhieuNhap);
        }
    }

    [SqlServerFact]
    public async Task NhapLoiGhiKetQua_RollbackPhieuVaKhoa_ChoGuiLai()
    {
        var before = await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.PhieuNhap;");
        await Execute("""
            CREATE TRIGGER dbo.QA_FailRequest ON dbo.YeuCauGhiQuay AFTER INSERT AS
            BEGIN THROW 51090, 'QA failure before commit', 1; END;
            """);
        await using var pos = Services();
        var error = await Assert.ThrowsAsync<SqlException>(() => pos.Purchase.LapNhapAsync(
            "S-TK-KHO", "S-NCC-SUA", null, [new("S-SUA", 3, 25_000)], "rollback"));
        Assert.Equal(51090, error.Number);
        Assert.Equal(before, await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.PhieuNhap;"));
        Assert.Equal(0, await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.YeuCauGhiQuay;"));
        await Execute("DROP TRIGGER dbo.QA_FailRequest;");
        await pos.Purchase.LapNhapAsync("S-TK-KHO", "S-NCC-SUA", null, [new("S-SUA", 3, 25_000)], "rollback");
        Assert.Equal(before + 1, await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.PhieuNhap;"));
    }

    [SqlServerFact]
    public async Task HaiThuNganTranhTon_CungHangVaGioNguoc_MoiLoaiBaLuot()
    {
        await using var setup = Services();
        var ca2 = await setup.ShiftCash.MoCaAsync("S-TK-TN2", 0, Luc.AddMinutes(-1));
        for (var round = 0; round < 6; round++)
        {
            var roundTime = Luc.AddMinutes(round * 2);
            await using var stock = Services(roundTime);
            var topup = await stock.Purchase.LapNhapAsync("S-TK-KHO", "S-NCC-SUA", null,
                [new("S-SUA", 3, 15_000), new("S-BANH", 3, 8_000)], $"topup-{round}");
            await stock.Purchase.XacNhanNhapAsync(topup.MaPhieuNhap, "S-TK-KHO", topup.PhienBan);
            var sua = await stock.Ledger.LayTonHienHanhAsync("S-SUA", default);
            var banh = await stock.Ledger.LayTonHienHanhAsync("S-BANH", default);
            var multi = round >= 3;
            DongBanNhapDto[] lines = multi ? [new("S-SUA", sua), new("S-BANH", banh)] : [new("S-SUA", sua)];
            var priceSua = await _database.ReadScalarAsync<decimal>("SELECT giaBanHienHanh FROM dbo.MatHang WHERE maHang='S-SUA';");
            var priceBanh = await _database.ReadScalarAsync<decimal>("SELECT giaBanHienHanh FROM dbo.MatHang WHERE maHang='S-BANH';");
            var total = sua * priceSua + (multi ? banh * priceBanh : 0);
            await using var a = Services();
            await using var b = Services();
            async Task<Exception?> Sell(SqlPosServices pos, string actor, string ca, bool reverse)
                => await Record.ExceptionAsync(() => pos.Sale.GhiHoaDonAsync(actor, ca, null,
                    reverse ? lines.Reverse().ToArray() : lines, [new("ChuyenKhoan", total, null)],
                    roundTime.AddSeconds(1), $"race-{round}-{actor}", null, true));
            var before = await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.HoaDon;");
            var paymentsBefore = await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.ThanhToanBan;");
            var requestsBefore = await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.YeuCauGhiQuay;");
            var ledgerBefore = await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.BienDongKho;");
            var outcomes = await Task.WhenAll(Sell(a, "S-TK-TN1", "S-CA-1126", false), Sell(b, "S-TK-TN2", ca2.MaCa, true));
            Assert.Single(outcomes, e => e is null);
            Assert.IsType<InsufficientStockException>(Assert.Single(outcomes, e => e is not null));
            Assert.Equal(before + 1, await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.HoaDon;"));
            Assert.Equal(paymentsBefore + 1, await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.ThanhToanBan;"));
            Assert.Equal(requestsBefore + 1, await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.YeuCauGhiQuay;"));
            Assert.Equal(ledgerBefore + lines.Length, await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.BienDongKho;"));
            Assert.Equal(0, await stock.Ledger.LayTonHienHanhAsync("S-SUA", default));
            Assert.Equal(round + 1, await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.HoaDon WHERE maHoaDon NOT LIKE 'S-%';"));
            var winner = outcomes[0] is null ? 0 : 1;
            var actor = winner == 0 ? "S-TK-TN1" : "S-TK-TN2";
            var replay = await (winner == 0 ? a : b).Sale.GhiHoaDonAsync(actor,
                winner == 0 ? "S-CA-1126" : ca2.MaCa, null, winner == 0 ? lines : lines.Reverse().ToArray(),
                [new("ChuyenKhoan", total, null)], roundTime.AddSeconds(2), $"race-{round}-{actor}", null, true);
            Assert.Equal(replay.MaHoaDon, await _database.ReadScalarAsync<string>($"""
                SELECT TOP(1) maHoaDon FROM dbo.HoaDon WHERE maNguoiLap='{actor}' ORDER BY lucLap DESC;
                """));
            Assert.Equal(before + 1, await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.HoaDon;"));
        }
    }

    [SqlServerFact]
    public async Task DocNguonHoaDon_KhongChoDongBanCuaHoaDonKhacDangBiKhoa()
    {
        await using var blocker = new SqlUnitOfWork(_database.Factory);
        await blocker.BeginTransactionAsync();
        await using (var command = blocker.CreateCommand("""
            UPDATE dbo.DongBan SET donGiaThucBan=donGiaThucBan WHERE maDongBan='S-DB-02-1';
            """))
            Assert.Equal(1, await command.ExecuteNonQueryAsync());
        await using var reader = new SqlUnitOfWork(_database.Factory);
        await reader.BeginTransactionAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var repo = new SqlBienDongKhoRepository(reader, _database.Factory);
        var sources = await repo.LayCacNguonAsync("XuatBan", "S-HD-01", timeout.Token);
        Assert.NotEmpty(sources);
        Assert.All(sources, source => Assert.Equal("S-HD-01", source.MaChungTu));
        await reader.CommitAsync();
        await blocker.RollbackAsync();
    }

    [SqlServerFact]
    public async Task HaiGioKhacMatHang_KhongScanDongBanCuaGiaoDichKhac_BaLuot()
    {
        await using var setup = Services();
        var ca2 = await setup.ShiftCash.MoCaAsync("S-TK-TN2", 0, Luc.AddMinutes(-1));
        var suaPrice = await _database.ReadScalarAsync<decimal>("SELECT giaBanHienHanh FROM dbo.MatHang WHERE maHang='S-SUA';");
        var banhPrice = await _database.ReadScalarAsync<decimal>("SELECT giaBanHienHanh FROM dbo.MatHang WHERE maHang='S-BANH';");
        for (var round = 0; round < 3; round++)
        {
            await using var a = Services();
            await using var b = Services();
            var results = await Task.WhenAll(
                a.Sale.GhiHoaDonAsync("S-TK-TN1", "S-CA-1126", null, [new("S-SUA", 1)],
                    [new("ChuyenKhoan", suaPrice, null)], Luc.AddSeconds(round), $"disjoint-a-{round}", null, true),
                b.Sale.GhiHoaDonAsync("S-TK-TN2", ca2.MaCa, null, [new("S-BANH", 1)],
                    [new("ChuyenKhoan", banhPrice, null)], Luc.AddSeconds(round), $"disjoint-b-{round}", null, true));
            Assert.NotEqual(results[0].MaHoaDon, results[1].MaHoaDon);
        }
        Assert.Equal(6, await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.YeuCauGhiQuay;"));
    }

    [SqlServerFact]
    public async Task SessionSql_ThuHoiRiengVaHetHan_MigrationChayLaiGiuDuLieu()
    {
        var repo = new SqlPhienDangNhapRepository(_database.Factory);
        await repo.TaoAsync("A", "S-TK-TN1", Luc.AddHours(4), default);
        await repo.TaoAsync("B", "S-TK-TN1", Luc.AddHours(4), default);
        await repo.ThuHoiAsync("A", "S-TK-TN1", default);
        Assert.False(await repo.ConHieuLucAsync("A", "S-TK-TN1", Luc, default));
        Assert.True(await repo.ConHieuLucAsync("B", "S-TK-TN1", Luc, default));
        Assert.False(await repo.ConHieuLucAsync("B", "S-TK-TN2", Luc, default));
        Assert.False(await repo.ConHieuLucAsync("B", "S-TK-TN1", Luc.AddHours(4), default));
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Database", "003_PhienDangNhap.sql"));
        await Execute(script);
        await Execute(script);
        Assert.Equal(2, await _database.ReadScalarAsync<int>("SELECT COUNT(*) FROM dbo.PhienDangNhap;"));
    }

    [SqlServerFact]
    public async Task TruyVanGiaNhapGanNhatVaTonKhoTatCa_TraDungTheoPhieuDaXacNhan()
    {
        await using var pos = Services();
        var nhapRepo = new SqlPhieuNhapRepository(new SqlUnitOfWork(_database.Factory), _database.Factory);
        var khoRepo = new SqlBienDongKhoRepository(new SqlUnitOfWork(_database.Factory), _database.Factory);

        var giaBanDau = await nhapRepo.LayGiaNhapGanNhatAsync(default);
        Assert.True(giaBanDau.ContainsKey("S-SUA"));

        var nhap = await pos.Purchase.LapNhapAsync("S-TK-KHO", "S-NCC-SUA", null,
            [new("S-SUA", 2, 19500m)], "gia-nhap-gan-nhat-test", default);
        var giaKhiConNhap = await nhapRepo.LayGiaNhapGanNhatAsync(default);
        Assert.Equal(giaBanDau["S-SUA"], giaKhiConNhap["S-SUA"]);

        await pos.Purchase.XacNhanNhapAsync(nhap.MaPhieuNhap, "S-TK-KHO", nhap.PhienBan, default);
        var giaSauXacNhan = await nhapRepo.LayGiaNhapGanNhatAsync(default);
        Assert.Equal(19500m, giaSauXacNhan["S-SUA"]);

        var tonTatCa = await khoRepo.LayTonHienHanhTatCaAsync(default);
        Assert.Equal(await khoRepo.LayTonHienHanhAsync("S-SUA", default), tonTatCa["S-SUA"]);
        Assert.Equal(await khoRepo.LayTonHienHanhAsync("S-BANH", default), tonTatCa["S-BANH"]);
    }
}
