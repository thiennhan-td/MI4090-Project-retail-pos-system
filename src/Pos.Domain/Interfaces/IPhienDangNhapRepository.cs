namespace Pos.Domain.Interfaces;

public interface IPhienDangNhapRepository
{
    Task TaoAsync(string maPhien, string maTaiKhoan, DateTime hetHanUtc, CancellationToken ct);
    Task<bool> ConHieuLucAsync(string maPhien, string maTaiKhoan, DateTime lucUtc, CancellationToken ct);
    Task ThuHoiAsync(string maPhien, string maTaiKhoan, CancellationToken ct);
}
