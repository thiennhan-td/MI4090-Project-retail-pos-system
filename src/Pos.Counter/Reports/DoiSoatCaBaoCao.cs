using Pos.Contracts.Reports;
using Pos.Domain.Constants;
using Pos.Domain.Entities;
using Pos.Domain.Interfaces;

namespace Pos.Counter.Reports;

public sealed record DoiSoatCaBaoCao(CaBan Ca, decimal TienDuKien, bool DaDong)
{
    internal static DateTime LayMocDau(KhoangBaoCaoUtcDto ky, IEnumerable<CaBan> caTrongKy) => caTrongKy
        .Where(c => c.LucMo < ky.TuUtc && !(c.LucDong < ky.DenUtc))
        .Select(c => c.LucMo).DefaultIfEmpty(ky.TuUtc).Min();

    internal static async Task<IReadOnlyList<DoiSoatCaBaoCao>> DocAsync(IReadOnlyCollection<CaBan> caTrongKy,
        KhoangBaoCaoUtcDto ky, IReadOnlyList<SuKienBanTra> suKien, ICounterReportRepository reports,
        CancellationToken ct, IReadOnlyList<ChiNhaCungCapSoQuy>? chiNcc = null)
    {
        var lucMoSomNhat = LayMocDau(ky, caTrongKy);
        var soQuy = (lucMoSomNhat < ky.TuUtc
                ? await reports.LaySuKienAsync(lucMoSomNhat, ky.DenUtc, ct) : suKien)
            .Where(s => s.PhuongThuc == PhuongThucThanhToan.TienMat)
            .ToLookup(s => s.MaCa, StringComparer.Ordinal);
        var chiNccTuKet = chiNcc?.Where(c => c.Nguon == NguonQuy.KetCa && c.PhuongThuc == PhuongThucThanhToan.TienMat)
            .ToLookup(c => c.MaCa, StringComparer.Ordinal);
        var doiSoat = new List<DoiSoatCaBaoCao>();
        foreach (var ca in caTrongKy.OrderBy(c => c.LucMo).ThenBy(c => c.MaCa, StringComparer.Ordinal))
        {
            if (ca.LucDong < ky.DenUtc)
            {
                doiSoat.Add(new(ca, ca.TienDuKienKhiChot!.Value, true));
                continue;
            }

            var chiTuKet = chiNccTuKet is null
                ? await reports.TinhChiNccTuKetTrongKyAsync(ca.MaCa, ca.LucMo, ky.DenUtc, ct)
                : chiNccTuKet[ca.MaCa].Where(c => c.LucUtc >= ca.LucMo).Sum(c => c.SoTien);
            var phatSinh = soQuy[ca.MaCa].Sum(s => s.Loai switch
            {
                "ThuBan" or "ThuKet" => s.SoTien,
                "HoanTra" or "ChiKet" or "DaoThanhToan" => -s.SoTien,
                _ => 0m
            });
            doiSoat.Add(new(ca, ca.TienMatDauCa + phatSinh - chiTuKet, false));
        }
        return doiSoat;
    }
}
