using System.ComponentModel.DataAnnotations;

namespace Pos.Web.ViewModels.BanHang;

public sealed class BanHangPosViewModel
{
    public required string MaCaHienTai { get; init; }
    public required string TenThuNgan { get; init; }
    public required string MaYeuCauMacDinh { get; init; }
    public HoaDonViewModel? HoaDonNhap { get; init; }
    public string? ThongBaoLoi { get; init; }
    public string? TraCuuUrl { get; init; }
    public IReadOnlyList<string> DanhSachNhomHang { get; init; } = [];
    public IReadOnlyList<MatHangBanViewModel> DanhSachMatHang { get; init; } = [];
}

public sealed record MatHangBanViewModel(string MaHang, string TenHang, string TenNhom, string DonViTinh,
    decimal GiaBanHienHanh, int TonHienTai);

public sealed record DongBanYeuCauViewModel(
    [Required, StringLength(32)] string MaHang,
    [Range(1, 100000)] int SoLuong);

public sealed class GhiHoaDonRequestViewModel
{
    [Required, StringLength(128)]
    public string MaYeuCau { get; init; } = string.Empty;

    [StringLength(32)]
    public string? MaNhap { get; init; }

    [StringLength(64)]
    public string? PhienBan { get; init; }

    [StringLength(32)]
    public string? MaCa { get; init; }

    [Required]
    public string CheDoThanhToan { get; init; } = "TienMat";
    public decimal? TienMatPhanBo { get; init; }
    public decimal? TienKhachDua { get; init; }
    public decimal? TienChuyenKhoan { get; init; }
    public List<DongBanYeuCauViewModel> DongBans { get; init; } = [];
}
