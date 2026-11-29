using System.ComponentModel.DataAnnotations;
using Pos.Web.ViewModels.CaBan;

namespace Pos.Web.ViewModels.BanHang;

public sealed class TraCuuHoaDonViewModel
{
    public int Trang { get; init; } = 1;
    public int TongSo { get; init; }
    public int TongTrang => Math.Max(1, (int)Math.Ceiling(TongSo / 20d));
    public string? MaHoaDon { get; init; }
    public DateOnly? TuNgay { get; init; }
    public DateOnly? DenNgay { get; init; }
    public string? MaCa { get; init; }
    public string TrangThai { get; init; } = "TatCa";
    public string? MaCaHienTai { get; init; }
    public string? CaDao { get; init; }
    public bool NgoaiBoLoc { get; init; }
    public string? ThongBaoThanhCong { get; init; }
    public string? ThongBaoLoi { get; init; }
    public string? ThongBaoLoiHuy { get; init; }
    public string? LyDoHuyNhap { get; init; }
    public bool CoTheSuaNhap { get; init; }

    public IReadOnlyList<CaBanTomTatViewModel> DanhSachCaBan { get; init; } = [];
    public IReadOnlyList<HoaDonViewModel> DanhSachHoaDon { get; init; } = [];
    public HoaDonViewModel? HoaDonDangChon { get; init; }
}

public sealed class HuyHoaDonRequestViewModel
{
    public int Trang { get; init; } = 1;
    [Required, StringLength(32)]
    public string MaHoaDon { get; init; } = string.Empty;

    [Required, StringLength(64)]
    public string PhienBan { get; init; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập lý do hủy hóa đơn.")]
    [StringLength(500, ErrorMessage = "Lý do hủy tối đa 500 ký tự.")]
    public string LyDoHuy { get; init; } = string.Empty;

    [StringLength(32)]
    public string? MaCaDao { get; init; }

    public string? LocMaHoaDon { get; init; }
    public DateOnly? TuNgay { get; init; }
    public DateOnly? DenNgay { get; init; }
    public string? MaCa { get; init; }
    public string? TrangThai { get; init; }
}

public sealed record DongBanViewModel(string MaHang, string TenHang, string DonViTinh, int SoLuongBan,
    decimal DonGiaThucBan)
{
    public decimal ThanhTien => SoLuongBan * DonGiaThucBan;
}

public sealed record ThanhToanNhapViewModel(string CheDoThanhToan, decimal? TienMatPhanBo,
    decimal? TienKhachDua, decimal? TienChuyenKhoan);

public sealed class HoaDonViewModel
{
    public required string MaHoaDon { get; init; }
    public required string MaCa { get; init; }
    public required string MaNguoiLap { get; init; }
    public required string TenNguoiLap { get; init; }
    public required DateTime LucLap { get; init; }
    public DateTime? LucXacNhan { get; init; }
    public required string TrangThai { get; init; }
    public required string PhienBan { get; init; }
    public DateTime? LucHuy { get; init; }
    public string? TenNguoiHuy { get; init; }
    public string? MaCaDao { get; init; }
    public string? LyDoHuy { get; init; }
    public bool CoPhieuTraHieuLuc { get; init; }
    public IReadOnlyList<DongBanViewModel> DongBans { get; init; } = [];
    public IReadOnlyList<Pos.Domain.Entities.ThanhToanBan> ThanhToans { get; init; } = [];
    public ThanhToanNhapViewModel? ThanhToanNhap { get; init; }

    public decimal TongTienHang { get; init; }
    public decimal TongTienMatPhanBo => ThanhToans.Where(t => t.PhuongThuc == "TienMat").Sum(t => t.SoTienThanhToan);
    public decimal TongChuyenKhoan => ThanhToans.Where(t => t.PhuongThuc == "ChuyenKhoan").Sum(t => t.SoTienThanhToan);
    public decimal TongTienKhachDua => ThanhToans.Sum(t => t.TienKhachDua ?? 0);
    public decimal TienThua => TongTienKhachDua - TongTienMatPhanBo;
}

public sealed class InHoaDonViewModel
{
    public required HoaDonViewModel HoaDon { get; init; }
    public string TenCuaHang { get; init; } = "Cửa hàng Retail Core POS";
    public string? QuayLaiUrl { get; init; }
}
