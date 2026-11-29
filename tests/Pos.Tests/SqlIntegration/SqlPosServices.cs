using Pos.Counter.Reports;
using Pos.Counter.Services;
using Pos.Counter.Strategies;
using Pos.Domain.Entities;
using Pos.Infrastructure.Persistence;
using Pos.Infrastructure.Repositories.Counter;
using Pos.Infrastructure.Repositories.Inventory;
using Pos.Inventory.Reports;
using Pos.Inventory.Services;

namespace Pos.Tests.SqlIntegration;

internal sealed class SqlPosServices : IAsyncDisposable
{
    private readonly SqlUnitOfWork _work;
    private readonly SqlHoaDonRepository _hoaDons;
    private readonly SqlPhieuTraRepository _phieuTras;

    public SqlPosServices(SqlConnectionFactory factory, DateTime lucUtc)
    {
        _work = new SqlUnitOfWork(factory);
        _hoaDons = new SqlHoaDonRepository(_work);
        _phieuTras = new SqlPhieuTraRepository(_work);
        var taiKhoans = new SqlTaiKhoanRepository(_work, factory);
        var danhMuc = new SqlDanhMucRepository(_work, factory);
        var caBans = new SqlCaBanRepository(_work);
        var counterAuth = new SqlCounterAuthorizationRepository(_work);
        var requests = new SqlCounterRequestRepository(_work);
        var inventoryReports = new SqlInventoryReportRepository(_work, factory);
        var storeTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");

        var auth = new AuthorizationService(taiKhoans);
        Ledger = new InventoryLedgerService(new SqlBienDongKhoRepository(_work, factory), danhMuc, auth, _work);
        var payments = new PaymentProcessorContext([new TienMatStrategy(), new ChuyenKhoanStrategy()]);
        Sale = new SaleService(_hoaDons, caBans, _phieuTras, Ledger, new CatalogQueryService(danhMuc), auth,
            _work, payments, requests, counterAuth);
        Return = new ReturnService(_phieuTras, _hoaDons, caBans, Ledger, auth, _work, requests);
        ShiftCash = new ShiftCashService(caBans, new SqlPhieuThuChiRepository(_work),
            new InventoryReportQueryService(inventoryReports), auth, _work, counterAuth, requests);
        Purchase = new PurchaseService(new SqlPhieuNhapRepository(_work, factory), danhMuc, taiKhoans, auth,
            ShiftCash, Ledger, _work, requests, new FixedTimeProvider(lucUtc));
        SalesReport = new BaoCaoBanTra(auth, storeTimeZone, new SqlCounterReportRepository(_work), _work);
        StockReport = new BaoCaoXuatNhapTon(inventoryReports, auth, storeTimeZone);
        DebtReport = new BaoCaoNhapCongNo(inventoryReports, auth, storeTimeZone);
    }

    public SaleService Sale { get; }
    public ReturnService Return { get; }
    public PurchaseService Purchase { get; }
    public ShiftCashService ShiftCash { get; }
    public InventoryLedgerService Ledger { get; }
    public BaoCaoBanTra SalesReport { get; }
    public BaoCaoXuatNhapTon StockReport { get; }
    public BaoCaoNhapCongNo DebtReport { get; }

    public Task<HoaDon?> ReadInvoiceAsync(string maHoaDon) => ReadAsync(() => _hoaDons.LayTheoMaAsync(maHoaDon, default));

    public Task<PhieuTra?> ReadReturnAsync(string maPhieuTra) => ReadAsync(() => _phieuTras.LayTheoMaAsync(maPhieuTra, default));

    private async Task<T> ReadAsync<T>(Func<Task<T>> read)
    {
        await _work.BeginTransactionAsync();
        try
        {
            var result = await read();
            await _work.CommitAsync();
            return result;
        }
        catch
        {
            await _work.RollbackAsync();
            throw;
        }
    }

    public ValueTask DisposeAsync() => _work.DisposeAsync();

    private sealed class FixedTimeProvider(DateTime lucUtc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(lucUtc);
    }
}
