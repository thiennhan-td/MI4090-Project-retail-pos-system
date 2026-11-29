using Pos.Domain.Interfaces;
using Pos.Infrastructure.Repositories.Counter;
using Pos.Web.ViewModels.CaBan;

namespace Pos.Web.Sql;

public sealed class SoQuyQuery(ICounterReportRepository reports, IPhieuThuChiRepository vouchers,
    IHoaDonRepository invoices, SqlCounterLookupRepository lookup, TimeZoneInfo zone)
{
    public async Task<DongQuyViewModel[]> LayDongQuyAsync(DateTime tu, DateTime den, HashSet<string> ca,
        string? phuongThuc, CancellationToken ct, bool xemQuyCuaHang = false)
    {
        if (ca.Count == 0 && !xemQuyCuaHang)
            return [];

        return await TaoDongQuyAsync(await reports.LaySuKienAsync(tu, den, ct), tu, den,
            ca, phuongThuc, ct, xemQuyCuaHang);
    }

    public async Task<DongQuyViewModel[]> TaoDongQuyAsync(IReadOnlyList<SuKienBanTra> suKien,
        DateTime tu, DateTime den, HashSet<string>? ca, string? phuongThuc, CancellationToken ct, bool xemQuyCuaHang)
    {
        bool DuocChon(string maCa, string phuongThucDong) => (ca is null || ca.Contains(maCa))
            && (phuongThuc is null || phuongThuc == phuongThucDong);
        var dong = new List<DongQuyViewModel>();
        foreach (var e in suKien)
        {
            if (e.PhuongThuc is not { } pt || !DuocChon(e.MaCa, pt))
                continue;
            var nguon = pt == "TienMat" && e.Loai is not ("ThuQuy" or "ChiQuy") ? "KetCa" : "QuyCuaHang";
            var luc = TimeZoneInfo.ConvertTimeFromUtc(e.LucUtc, zone);
            switch (e.Loai)
            {
                case "ThuBan":
                    dong.Add(new(e.MaCa, luc, e.MaChungTu, "Thu bán", nguon, pt, e.SoTien));
                    break;
                case "HoanTra":
                    dong.Add(new(e.MaCa, luc, e.MaChungTu, "Hoàn trả", nguon, pt, -e.SoTien));
                    break;
                case "DaoThanhToan":
                    var hoaDon = await invoices.LayTheoMaAsync(e.MaChungTu, ct);
                    dong.Add(new(e.MaCa, luc, e.MaChungTu, "Đảo hủy", nguon, pt, -e.SoTien,
                        hoaDon?.LyDoHuy ?? "", MaNguoiLapHoaDon: hoaDon?.MaNguoiLap));
                    break;
                case "ThuKet" or "ChiKet" or "ThuQuy" or "ChiQuy":
                    var phieu = await vouchers.LayTheoMaAsync(e.MaChungTu, ct);
                    var thu = e.Loai is "ThuKet" or "ThuQuy";
                    dong.Add(new(e.MaCa, luc, e.MaChungTu, thu ? "Thu riêng" : "Chi riêng", nguon, pt,
                        thu ? e.SoTien : -e.SoTien, phieu?.LyDo ?? "", phieu?.SoChungTuKemTheo));
                    break;
            }
        }
        foreach (var e in await lookup.LayChiNccAsync(tu, den, xemQuyCuaHang, ct))
            if (e.MaCa is { } maCa ? DuocChon(maCa, e.PhuongThuc)
                : xemQuyCuaHang && e.Nguon == "QuyCuaHang" && (phuongThuc is null || phuongThuc == e.PhuongThuc))
                dong.Add(new(e.MaCa ?? "", TimeZoneInfo.ConvertTimeFromUtc(e.LucUtc, zone), e.Ma, "Trả nhà cung cấp", e.Nguon, e.PhuongThuc,
                    -e.SoTien, "Thanh toán phiếu nhập", e.MaPhieuNhap));
        return dong.OrderByDescending(d => d.Luc).ThenBy(d => d.Ma, StringComparer.Ordinal).ToArray();
    }

}