using Pos.Contracts;
using Pos.Counter.Reports;
using Pos.Counter.Services;
using Pos.Counter.Strategies;
using Pos.Domain.Interfaces;
using Pos.Infrastructure.Persistence;
using Pos.Infrastructure.Repositories.Counter;
using Pos.Infrastructure.Repositories.Inventory;
using Pos.Infrastructure.Security;
using Pos.Inventory.Decorators;
using Pos.Inventory.Reports;
using Pos.Inventory.Services;

namespace Pos.Web.Sql;

public static class PosSqlRegistration
{
    public static IServiceCollection AddPosSql(this IServiceCollection services, IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("RetailCorePos");
        if (string.IsNullOrWhiteSpace(connection))
        {
            connection = configuration["POS_TEST_SQL"]
                ?? Environment.GetEnvironmentVariable("POS_TEST_SQL");
        }
        if (string.IsNullOrWhiteSpace(connection))
        {
            connection = "Server=localhost;Database=RetailCorePosDemo;Integrated Security=True;Encrypt=True;TrustServerCertificate=True";
        }
        services.AddSingleton(new SqlConnectionFactory(connection));
        services.AddScoped<SqlUnitOfWork>();
        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<SqlUnitOfWork>());
        var muiGio = configuration["PosSettings:TimeZoneId"] ?? "Asia/Ho_Chi_Minh";
        services.AddSingleton(TimeZoneInfo.FindSystemTimeZoneById(muiGio));
        services.AddSingleton(TimeProvider.System);

        services.AddScoped<SqlTaiKhoanRepository>();
        services.AddScoped<ITaiKhoanRepository>(provider => provider.GetRequiredService<SqlTaiKhoanRepository>());
        services.AddScoped<IQuanTriTaiKhoanRepository>(provider => provider.GetRequiredService<SqlTaiKhoanRepository>());
        services.AddScoped<SqlDanhMucRepository>();
        services.AddScoped<IDanhMucRepository>(provider => provider.GetRequiredService<SqlDanhMucRepository>());
        services.AddScoped<IQuanLyDanhMucRepository>(provider => provider.GetRequiredService<SqlDanhMucRepository>());
        services.AddScoped<ICaBanRepository, SqlCaBanRepository>();
        services.AddScoped<IHoaDonRepository, SqlHoaDonRepository>();
        services.AddScoped<IPhieuTraRepository, SqlPhieuTraRepository>();
        services.AddScoped<IPhieuThuChiRepository, SqlPhieuThuChiRepository>();
        services.AddScoped<ICounterReportRepository, SqlCounterReportRepository>();
        services.AddScoped<SqlCounterLookupRepository>();
        services.AddScoped<IChiNccSoQuyRepository>(provider => provider.GetRequiredService<SqlCounterLookupRepository>());
        services.AddScoped<SoQuyQuery>();
        services.AddScoped<ICounterRequestRepository, SqlCounterRequestRepository>();
        services.AddScoped<ICounterAuthorizationRepository, SqlCounterAuthorizationRepository>();
        services.AddScoped<SqlPhieuNhapRepository>();
        services.AddScoped<IPhieuNhapRepository>(provider => provider.GetRequiredService<SqlPhieuNhapRepository>());
        services.AddScoped<IPhieuKiemRepository, SqlPhieuKiemRepository>();
        services.AddScoped<SqlBienDongKhoRepository>();
        services.AddScoped<IBienDongKhoRepository>(provider => provider.GetRequiredService<SqlBienDongKhoRepository>());
        services.AddScoped<IInventoryReportRepository, SqlInventoryReportRepository>();

        services.AddSingleton<IMatKhauHasher, Pbkdf2PasswordHasher>();
        services.AddScoped<AuthService>();
        services.AddScoped<IPhienDangNhapRepository, SqlPhienDangNhapRepository>();
        services.AddScoped<PhienDangNhapService>();
        services.AddScoped<TaiKhoanService>();
        services.AddScoped<IAuthorizationService, AuthorizationService>();
        services.AddScoped<ICatalogQueryService, CatalogQueryService>();
        services.AddScoped<CatalogService>();

        services.AddHttpContextAccessor();
        services.AddScoped<IInventoryCallerContext, PosInventoryCaller>();
        services.AddScoped<IInventoryAuditSink, PosInventoryAudit>();
        services.AddScoped<InventoryLedgerService>();
        services.AddScoped<IGhiBienDongKhoNoiBo>(provider => provider.GetRequiredService<InventoryLedgerService>());
        services.AddScoped<IInventoryService>(provider => new AuditingInventoryServiceDecorator(
            new AuthorizedInventoryServiceDecorator(provider.GetRequiredService<InventoryLedgerService>(),
                provider.GetRequiredService<IInventoryCallerContext>(), provider.GetRequiredService<IAuthorizationService>()),
            provider.GetRequiredService<IInventoryCallerContext>(), provider.GetRequiredService<IInventoryAuditSink>()));
        services.AddScoped<IInventoryReportQueryService, InventoryReportQueryService>();
        services.AddScoped<PurchaseService>();
        services.AddScoped<StocktakeService>();

        services.AddScoped<ShiftCashService>();
        services.AddScoped<IShiftCashService>(provider => provider.GetRequiredService<ShiftCashService>());
        services.AddSingleton<IPhuongThucThanhToanStrategy, TienMatStrategy>();
        services.AddSingleton<IPhuongThucThanhToanStrategy, ChuyenKhoanStrategy>();
        services.AddScoped<PaymentProcessorContext>();
        services.AddScoped<SaleService>();
        services.AddScoped<ReturnService>();
        services.AddScoped<CounterReportQueryService>();
        services.AddScoped<BaoCaoTongHopCuoiNgay>();
        services.AddScoped<BaoCaoTongQuanCuoiNgay>();
        services.AddScoped<BaoCaoBanTra>();
        services.AddScoped<BaoCaoThanhToanLechCa>();
        services.AddScoped<BaoCaoXuatNhapTon>();
        services.AddScoped<BaoCaoNhapCongNo>();
        return services;
    }
}
