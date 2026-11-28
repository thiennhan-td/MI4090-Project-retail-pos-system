namespace Pos.Web.ViewModels.TraHang;

public sealed record DongTraSqlRequestViewModel(string MaDongBan, int SoLuong, int NhapLai);

public sealed record GhiPhieuTraRequestViewModel(string MaHoaDon, string MaYeuCau, string? MaNhap,
    string? PhienBan, string? MaCa, DongTraSqlRequestViewModel[] DongTra, decimal TienMat, decimal ChuyenKhoan);

public record DongChonViewModel(int Dong, int SoLuong, int NhapLai);

public record YeuCauTraViewModel(
    string MaHoaDon,
    string MaYeuCau,
    string? MaNhap,
    bool CaMo,
    DongChonViewModel[] DongTra,
    decimal TienMat,
    decimal ChuyenKhoan,
    int PhienBan = 0,
    string? MaCa = null);

public record DongGocViewModel(
    int Dong,
    string MaHang,
    string TenHang,
    string Dvt,
    decimal Gia,
    int DaMua,
    int DaTra,
    string? MaDongBan = null);

public record LapTraViewModel(
    string? MaHoaDon,
    string? Loi,
    DongGocViewModel[] Dong,
    PhieuTraViewModel? NhapDangMo = null);

public record DongTraViewModel(
    int Dong,
    string TenHang,
    decimal Gia,
    int SoLuong,
    int NhapLai);

public record PhieuTraViewModel(
    string Ma,
    string HoaDon,
    string Ca,
    string Nguoi,
    DateTime Ngay,
    bool XacNhan,
    DongTraViewModel[] Dong,
    decimal TienMat,
    decimal ChuyenKhoan,
    int PhienBan = 0, DateTime? LucXacNhan = null)
{
    public string? PhienBanNhap { get; init; }
}

public record LocTraViewModel(
    string? Ma,
    string? HoaDon,
    DateOnly? TuNgay,
    DateOnly? DenNgay,
    string? Ca,
    string? TrangThai,
    string? VaiTro,
    string? Chon,
    bool CaMo = true);

public record TraCuuTraViewModel(
    LocTraViewModel Loc,
    PhieuTraViewModel[] Phieu,
    PhieuTraViewModel? Chon,
    string[] CacCa);
