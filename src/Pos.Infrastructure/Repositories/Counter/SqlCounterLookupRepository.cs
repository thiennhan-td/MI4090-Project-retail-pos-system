using Microsoft.Data.SqlClient;
using Pos.Infrastructure.Persistence;
using static Pos.Infrastructure.Repositories.Counter.CounterSql;

namespace Pos.Infrastructure.Repositories.Counter;

public sealed record ChiNhaCungCapSoQuy(string Ma, string? MaCa, DateTime LucUtc,
    string Nguon, string PhuongThuc, decimal SoTien, string MaPhieuNhap);

public sealed class SqlCounterLookupRepository(SqlUnitOfWork work)
{
    public Task<IReadOnlyList<string>> TimHoaDonAsync(string? maNguoi, string? ma, string? ca,
        string? trangThai, DateTime tuUtc, DateTime denUtc, CancellationToken ct) =>
        DocMaAsync("""
            SELECT maHoaDon FROM dbo.HoaDon
            WHERE (@nguoi IS NULL OR maNguoiLap=@nguoi)
                AND (@ma IS NULL OR CHARINDEX(@ma, maHoaDon COLLATE Latin1_General_100_CI_AS)>0)
                AND (@ca IS NULL OR maCa=@ca)
                AND (@trangThai IS NULL OR trangThai=@trangThai)
                AND lucLap >= @tu AND lucLap < @den
            ORDER BY lucLap DESC, maHoaDon DESC;
            """, ct, Ma("@nguoi", maNguoi), Ma("@ma", ma), Ma("@ca", ca), Ma("@trangThai", trangThai),
            Luc("@tu", tuUtc), Luc("@den", denUtc));

    public Task<IReadOnlyList<string>> TimPhieuTraAsync(string? maNguoi, string? ma, string? hoaDon,
        string? ca, string? trangThai, DateTime tuUtc, DateTime denUtc, CancellationToken ct) =>
        DocMaAsync("""
            SELECT maPhieuTra FROM dbo.PhieuTra
            WHERE (@nguoi IS NULL OR maNguoiNhan=@nguoi)
                AND (@ma IS NULL OR CHARINDEX(@ma, maPhieuTra COLLATE Latin1_General_100_CI_AS)>0)
                AND (@hoaDon IS NULL OR CHARINDEX(@hoaDon, maHoaDon COLLATE Latin1_General_100_CI_AS)>0)
                AND (@ca IS NULL OR maCaNhan=@ca)
                AND (@trangThai IS NULL OR trangThai=@trangThai)
                AND lucLap >= @tu AND lucLap < @den
            ORDER BY lucLap DESC, maPhieuTra DESC;
            """, ct, Ma("@nguoi", maNguoi), Ma("@ma", ma), Ma("@hoaDon", hoaDon), Ma("@ca", ca),
            Ma("@trangThai", trangThai), Luc("@tu", tuUtc), Luc("@den", denUtc));

    public async Task<IReadOnlyList<ChiNhaCungCapSoQuy>> LayChiNccAsync(DateTime tuUtc, DateTime denUtc,
        bool xemQuyCuaHang, CancellationToken ct)
    {
        await using var command = work.Lenh("""
            SELECT maKhoanTra, maCaChi, lucTra, nguonChi, phuongThuc, soTienTra, maPhieuNhap
            FROM dbo.TraNhaCungCap
            WHERE (nguonChi='KetCa' OR (@xemQuy=1 AND nguonChi='QuyCuaHang'))
                AND lucTra >= @tu AND lucTra < @den;
            """, Luc("@tu", tuUtc), Luc("@den", denUtc), So("@xemQuy", xemQuyCuaHang ? 1 : 0));
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<ChiNhaCungCapSoQuy>();
        while (await reader.ReadAsync(ct))
            rows.Add(new(reader.GetString(0), reader.ChuNull(1), reader.Utc(2), reader.GetString(3),
                reader.GetString(4), reader.GetDecimal(5), reader.GetString(6)));
        return rows;
    }

    private async Task<IReadOnlyList<string>> DocMaAsync(string sql, CancellationToken ct, params SqlParameter[] parameters)
    {
        await using var command = work.Lenh(sql, parameters);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<string>();
        while (await reader.ReadAsync(ct))
            rows.Add(reader.GetString(0));
        return rows;
    }
}
