using Microsoft.Data.SqlClient;
using Pos.Domain.Interfaces;
using Pos.Infrastructure.Persistence;
using static Pos.Infrastructure.Repositories.Counter.CounterSql;

namespace Pos.Infrastructure.Repositories.Inventory;

public sealed class SqlPhienDangNhapRepository(SqlConnectionFactory factory) : IPhienDangNhapRepository
{
    public async Task TaoAsync(string maPhien, string maTaiKhoan, DateTime hetHanUtc, CancellationToken ct)
    {
        await using var connection = factory.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("""
            INSERT dbo.PhienDangNhap(maPhien, maTaiKhoan, hetHanUtc) VALUES(@phien, @taiKhoan, @hetHan);
            """, connection);
        command.Parameters.AddRange([Chu("@phien", maPhien, 64), Ma("@taiKhoan", maTaiKhoan), Luc("@hetHan", hetHanUtc)]);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<bool> ConHieuLucAsync(string maPhien, string maTaiKhoan, DateTime lucUtc, CancellationToken ct)
    {
        await using var connection = factory.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("""
            SELECT COUNT(*) FROM dbo.PhienDangNhap
            WHERE maPhien=@phien AND maTaiKhoan=@taiKhoan AND lucThuHoiUtc IS NULL AND hetHanUtc>@luc;
            """, connection);
        command.Parameters.AddRange([Chu("@phien", maPhien, 64), Ma("@taiKhoan", maTaiKhoan), Luc("@luc", lucUtc)]);
        return (int)(await command.ExecuteScalarAsync(ct))! == 1;
    }

    public async Task ThuHoiAsync(string maPhien, string maTaiKhoan, CancellationToken ct)
    {
        await using var connection = factory.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("""
            UPDATE dbo.PhienDangNhap SET lucThuHoiUtc=COALESCE(lucThuHoiUtc,SYSUTCDATETIME())
            WHERE maPhien=@phien AND maTaiKhoan=@taiKhoan;
            """, connection);
        command.Parameters.AddRange([Chu("@phien", maPhien, 64), Ma("@taiKhoan", maTaiKhoan)]);
        await command.ExecuteNonQueryAsync(ct);
    }
}
