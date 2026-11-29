using System.Security.Cryptography;
using Pos.Domain.Interfaces;

namespace Pos.Inventory.Services;

public sealed class PhienDangNhapService(IPhienDangNhapRepository repository, TimeProvider clock)
{
    public async Task<string> TaoAsync(string maTaiKhoan, CancellationToken ct)
    {
        var maPhien = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await repository.TaoAsync(maPhien, maTaiKhoan, clock.GetUtcNow().UtcDateTime.AddHours(4), ct);
        return maPhien;
    }

    public Task<bool> ConHieuLucAsync(string maPhien, string maTaiKhoan, CancellationToken ct)
        => repository.ConHieuLucAsync(maPhien, maTaiKhoan, clock.GetUtcNow().UtcDateTime, ct);

    public Task ThuHoiAsync(string maPhien, string maTaiKhoan, CancellationToken ct)
        => repository.ThuHoiAsync(maPhien, maTaiKhoan, ct);
}
