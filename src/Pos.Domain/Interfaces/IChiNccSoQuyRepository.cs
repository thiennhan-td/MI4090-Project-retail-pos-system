namespace Pos.Domain.Interfaces;

public sealed record ChiNhaCungCapSoQuy(string Ma, string? MaCa, DateTime LucUtc,
    string Nguon, string PhuongThuc, decimal SoTien, string MaPhieuNhap);

public interface IChiNccSoQuyRepository
{
    Task<IReadOnlyList<ChiNhaCungCapSoQuy>> LayChiNccAsync(DateTime tuUtc, DateTime denUtc,
        bool xemQuyCuaHang, CancellationToken ct);
}
