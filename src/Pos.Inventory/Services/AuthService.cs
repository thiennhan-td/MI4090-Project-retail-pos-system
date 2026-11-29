using System.Security.Cryptography;
using System.Text;
using Pos.Domain.Constants;
using Pos.Domain.Interfaces;

namespace Pos.Inventory.Services;

public sealed record DanhTinhPosDto(string MaTaiKhoan, string HoTen, string MaVaiTro, IReadOnlySet<string> Quyen)
{
    public string DauXacThuc { get; init; } = "";
}

public sealed class AuthService(IQuanTriTaiKhoanRepository repository, IMatKhauHasher hasher)
{
    public async Task<DanhTinhPosDto?> DangNhapAsync(string tenDangNhap, string matKhau, CancellationToken ct)
    {
        var ten = tenDangNhap.Trim();
        if (ten.Length is 0 or > 64 || string.IsNullOrEmpty(matKhau))
        {
            return null;
        }

        var taiKhoan = await repository.LayTheoTenDangNhapAsync(ten, ct);
        if (taiKhoan is null || taiKhoan.TrangThai != TrangThaiChungTu.HoatDong
            || !hasher.KiemTra(matKhau, taiKhoan.MatKhauBam))
        {
            return null;
        }

        var hoSo = await repository.LayHoSoDangNhapAsync(taiKhoan.MaTaiKhoan, ct);
        if (hoSo is null || hoSo.TaiKhoan.TenDangNhap != taiKhoan.TenDangNhap
            || hoSo.TaiKhoan.MatKhauBam != taiKhoan.MatKhauBam)
        {
            return null;
        }

        return TaoDanhTinh(hoSo);
    }

    public async Task<DanhTinhPosDto?> LayDanhTinhHienTaiAsync(string maTaiKhoan, CancellationToken ct)
    {
        var hoSo = await repository.LayHoSoDangNhapAsync(maTaiKhoan, ct);
        return hoSo?.TaiKhoan.TrangThai != TrangThaiChungTu.HoatDong ? null : TaoDanhTinh(hoSo);
    }

    private static DanhTinhPosDto TaoDanhTinh(HoSoDangNhap hoSo)
    {
        var account = hoSo.TaiKhoan;
        return new(account.MaTaiKhoan, account.HoTen, account.MaVaiTro, hoSo.Quyen)
        {
            DauXacThuc = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(account.MatKhauBam)))
        };
    }
}
