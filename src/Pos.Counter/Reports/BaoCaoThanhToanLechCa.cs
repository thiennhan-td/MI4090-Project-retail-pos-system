using Pos.Contracts;
using Pos.Contracts.Reports;
using Pos.Counter.Services;
using Pos.Domain.Constants;
using Pos.Domain.Exceptions;
using Pos.Domain.Interfaces;

namespace Pos.Counter.Reports;

public sealed record BoLocThanhToanLechCaDto(DateOnly TuNgay, DateOnly DenNgay, string? MaCa = null,
    string? TrangThaiCa = null)
    : BoLocBaoCaoDto(TuNgay, DenNgay);

public sealed record KhoangThanhToanLechCa(DateTime TuUtc, DateTime DenUtc, string? MaCa, string? TrangThaiCa = null);

public sealed record DuLieuThanhToanLechCa(IReadOnlyList<SuKienBanTra> SuKien, IReadOnlyList<DoiSoatCaBaoCao> DoiSoatCa,
    TongHopChiNccTrongKyDto ChiNcc, IReadOnlyList<IReadOnlyList<object?>>? Bang = null);

public sealed class BaoCaoThanhToanLechCa(IAuthorizationService auth, TimeZoneInfo muiGio,
    ICounterReportRepository reports, ICaBanRepository caRepo, IInventoryReportQueryService kho, IUnitOfWork work,
    IChiNccSoQuyRepository chiNccRepo)
    : BaoCaoTemplateBase<KhoangThanhToanLechCa, DuLieuThanhToanLechCa>(auth, muiGio)
{
    public override string MaQuyenYeuCau => MaQuyenPos.BC_THANH_TOAN_CA;
    public override string TenBaoCao => "Thống kê thanh toán và chênh lệch ca";

    protected override KhoangThanhToanLechCa TaoBoLocTruyVan(BoLocBaoCaoDto boLoc, KhoangBaoCaoUtcDto ky)
    {
        var loc = boLoc as BoLocThanhToanLechCaDto;
        var maCa = loc?.MaCa?.Trim();
        if (maCa is { Length: > 32 })
        {
            throw new BusinessRuleViolationException("Mã ca vượt quá 32 ký tự.");
        }
        if (loc?.TrangThaiCa is not (null or TrangThaiChungTu.DangMo or TrangThaiChungTu.DaDong))
            throw new BusinessRuleViolationException("Trạng thái ca không hợp lệ.");
        return new(ky.TuUtc, ky.DenUtc, string.IsNullOrEmpty(maCa) ? null : maCa, loc?.TrangThaiCa);
    }

    protected override Task<DuLieuThanhToanLechCa> TruyVanDuLieuNguonAsync(KhoangThanhToanLechCa ky, CancellationToken ct)
        => work.ThucThiAsync(async () =>
        {
            var suKien = await reports.LaySuKienAsync(ky.TuUtc, ky.DenUtc, ct);
            var ca = await caRepo.LayTrongKyAsync(ky.TuUtc, ky.DenUtc, ct);
            HashSet<string>? cacMaLoc = null;
            if (ky.TrangThaiCa is { } trangThai)
            {
                var caTheoMa = ca.ToDictionary(c => c.MaCa, StringComparer.Ordinal);
                foreach (var ma in suKien.Select(s => s.MaCa).Distinct(StringComparer.Ordinal))
                {
                    if (!caTheoMa.ContainsKey(ma) && await caRepo.LayTheoMaAsync(ma, ct) is { } caGoc)
                        caTheoMa.Add(ma, caGoc);
                }
                ca = caTheoMa.Values.Where(c => c.LucMo < ky.DenUtc &&
                    (c.LucDong < ky.DenUtc ? TrangThaiChungTu.DaDong : TrangThaiChungTu.DangMo) == trangThai &&
                    (ky.MaCa is null || c.MaCa == ky.MaCa)).ToArray();
                var cacMa = ca.Select(c => c.MaCa).ToHashSet(StringComparer.Ordinal);
                suKien = suKien.Where(s => cacMa.Contains(s.MaCa)).ToArray();
                cacMaLoc = cacMa;
            }
            else if (ky.MaCa is { } maCa)
            {
                suKien = suKien.Where(s => s.MaCa == maCa).ToArray();
                ca = ca.Where(c => c.MaCa == maCa).ToArray();
                // Khoản từ quỹ cửa hàng không gắn với ca nên không thuộc kết quả lọc theo ca.
                cacMaLoc = new(StringComparer.Ordinal) { maCa };
            }

            var caDoiSoat = ca.Where(c => c.LucDong is null || c.LucDong >= ky.TuUtc).ToArray();
            var khoang = new KhoangBaoCaoUtcDto(ky.TuUtc, ky.DenUtc);
            var chiTuKet = await chiNccRepo.LayChiNccAsync(DoiSoatCaBaoCao.LayMocDau(khoang, caDoiSoat),
                ky.DenUtc, xemQuyCuaHang: false, ct);
            TongHopChiNccTrongKyDto chiNcc = cacMaLoc is null
                ? await kho.LayTongHopChiNccTheoKyAsync(ky.TuUtc, ky.DenUtc, ct)
                : new(chiTuKet.Where(c => c.LucUtc >= ky.TuUtc && c.MaCa is { } ma && cacMaLoc.Contains(ma))
                    .Sum(c => c.SoTien), 0, 0);
            var doiSoat = await DoiSoatCaBaoCao.DocAsync(caDoiSoat, khoang, suKien, reports, ct, chiTuKet);
            return new DuLieuThanhToanLechCa(suKien, doiSoat, chiNcc);
        }, ct);

    protected override DuLieuThanhToanLechCa TongHopSoLieu(DuLieuThanhToanLechCa duLieu)
    {
        List<IReadOnlyList<object?>> bang = [];
        foreach (var pt in new[] { PhuongThucThanhToan.TienMat, PhuongThucThanhToan.ChuyenKhoan })
        {
            var nhom = duLieu.SuKien.Where(s => s.PhuongThuc == pt).ToLookup(s => s.Loai);
            decimal Tong(string loai) => nhom[loai].Sum(s => s.SoTien);
            var chiNcc = pt == PhuongThucThanhToan.TienMat
                ? duLieu.ChiNcc.ChiTuKetCa + duLieu.ChiNcc.ChiQuyCuaHangTienMat
                : duLieu.ChiNcc.ChiQuyCuaHangChuyenKhoan;
            bang.Add([pt == PhuongThucThanhToan.TienMat ? "Tiền mặt" : "Chuyển khoản",
                Tong("ThuBan"), Tong("HoanTra"), Tong("DaoThanhToan"), Tong("ThuKet") + Tong("ThuQuy"),
                Tong("ChiKet") + Tong("ChiQuy"), chiNcc, null, null, null, null]);
        }
        foreach (var dong in duLieu.DoiSoatCa)
        {
            bang.Add([dong.Ca.MaCa, null, null, null, null, null, null,
                dong.Ca.TienMatDauCa, dong.TienDuKien, dong.DaDong ? dong.Ca.TienThucDem : null,
                dong.DaDong ? dong.Ca.ChenhLech : null]);
        }
        bang.Add(["Tổng chênh lệch", null, null, null, null, null, null, null, null, null,
            duLieu.DoiSoatCa.Where(dong => dong.DaDong).Sum(dong => dong.Ca.ChenhLech ?? 0m)]);
        return duLieu with { Bang = bang };
    }

    protected override KetQuaBaoCaoDto ChuyenThanhBangXuat(DuLieuThanhToanLechCa ketQua) => new(TenBaoCao,
        ["Phương thức / ca", "Thu bán", "Hoàn trả", "Đảo thanh toán", "Thu riêng", "Chi riêng", "Chi NCC",
            "Tiền đầu ca", "Dự kiến khi chốt", "Thực đếm", "Chênh lệch"], ketQua.Bang!);
}
