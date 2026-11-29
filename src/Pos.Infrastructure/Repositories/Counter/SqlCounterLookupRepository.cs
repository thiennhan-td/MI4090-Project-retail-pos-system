using Microsoft.Data.SqlClient;
using Pos.Domain.Interfaces;
using Pos.Infrastructure.Persistence;
using static Pos.Infrastructure.Repositories.Counter.CounterSql;

namespace Pos.Infrastructure.Repositories.Counter;

public sealed record HoaDonTomTat(string MaHoaDon, string MaCa, string MaNguoiLap, string TenNguoiLap,
    DateTime LucLap, string TrangThai, decimal TongTien);
public sealed record TrangHoaDon(int Trang, int CoTrang, int TongSo, IReadOnlyList<HoaDonTomTat> Dongs);
public sealed record DongBanTraCuu(string MaHang, string TenHang, string DonViTinh, int SoLuong, decimal DonGia);

public sealed class SqlCounterLookupRepository(SqlUnitOfWork work) : IChiNccSoQuyRepository
{
    public async Task<IReadOnlyList<DongBanTraCuu>> LayDongBanAsync(string maHoaDon, CancellationToken ct)
    {
        await using var command = work.Lenh("""
            SELECT d.maHang, m.tenHang, m.donViTinh, d.soLuongBan, d.donGiaThucBan
            FROM dbo.DongBan d JOIN dbo.MatHang m ON m.maHang=d.maHang
            WHERE d.maHoaDon=@ma ORDER BY d.maDongBan;
            """, Ma("@ma", maHoaDon));
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<DongBanTraCuu>();
        while (await reader.ReadAsync(ct))
            rows.Add(new(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetInt32(3), reader.GetDecimal(4)));
        return rows;
    }

    private const string LocHoaDon = """
        FROM dbo.HoaDon h
        WHERE (@nguoi IS NULL OR h.maNguoiLap=@nguoi)
            AND (@ma IS NULL OR CHARINDEX(@ma, h.maHoaDon COLLATE Latin1_General_100_CI_AS)>0)
            AND (@ca IS NULL OR h.maCa=@ca)
            AND (@trangThai IS NULL OR h.trangThai=@trangThai)
            AND h.lucLap >= @tu AND h.lucLap < @den
        """;

    public async Task<TrangHoaDon> TimTrangHoaDonAsync(string? maNguoi, string? ma, string? ca,
        string? trangThai, DateTime tuUtc, DateTime denUtc, int trang, CancellationToken ct)
    {
        const int coTrang = 20;
        SqlParameter[] ThamSo() => [Ma("@nguoi", maNguoi), Ma("@ma", ma), Ma("@ca", ca),
            Ma("@trangThai", trangThai), Luc("@tu", tuUtc), Luc("@den", denUtc)];
        await using var count = work.Lenh("SELECT COUNT(*) " + LocHoaDon, ThamSo());
        var tongSo = (int)(await count.ExecuteScalarAsync(ct))!;
        trang = Math.Clamp(trang, 1, Math.Max(1, (int)Math.Ceiling(tongSo / (double)coTrang)));
        await using var command = work.Lenh($"""
            SELECT p.maHoaDon, p.maCa, p.maNguoiLap, t.hoTen, p.lucLap, p.trangThai,
                COALESCE((SELECT SUM(CONVERT(decimal(19,0),d.soLuongBan)*d.donGiaThucBan)
                    FROM dbo.DongBan d WHERE d.maHoaDon=p.maHoaDon),0)
            FROM (SELECT h.maHoaDon, h.maCa, h.maNguoiLap, h.lucLap, h.trangThai
                {LocHoaDon}
                ORDER BY h.lucLap DESC, h.maHoaDon DESC
                OFFSET @boQua ROWS FETCH NEXT @coTrang ROWS ONLY) p
            JOIN dbo.TaiKhoan t ON t.maTaiKhoan=p.maNguoiLap
            ORDER BY p.lucLap DESC, p.maHoaDon DESC;
            """, ThamSo().Concat([So("@boQua", (trang - 1) * coTrang), So("@coTrang", coTrang)]).ToArray());
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<HoaDonTomTat>();
        while (await reader.ReadAsync(ct))
            rows.Add(new(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.Utc(4), reader.GetString(5), reader.GetDecimal(6)));
        return new(trang, coTrang, tongSo, rows);
    }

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
