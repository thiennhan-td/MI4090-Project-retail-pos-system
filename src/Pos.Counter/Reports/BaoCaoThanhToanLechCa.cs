using Pos.Contracts;
using Pos.Contracts.Reports;
using Pos.Counter.Services;
using Pos.Domain.Constants;
using Pos.Domain.Entities;
using Pos.Domain.Exceptions;
using Pos.Domain.Interfaces;

namespace Pos.Counter.Reports;

public sealed record BoLocThanhToanLechCaDto(DateOnly TuNgay, DateOnly DenNgay, string? MaCa = null,
    string? TrangThaiCa = null)
    : BoLocBaoCaoDto(TuNgay, DenNgay);

public sealed record KhoangThanhToanLechCa(DateTime TuUtc, DateTime DenUtc, string? MaCa, string? TrangThaiCa = null);

public sealed record DuLieuThanhToanLechCa(IReadOnlyList<SuKienBanTra> SuKien, IReadOnlyList<CaBan> CaDaChot,
    TongHopChiNccTrongKyDto ChiNcc, IReadOnlyList<IReadOnlyList<object?>>? Bang = null);

public sealed class BaoCaoThanhToanLechCa(IAuthorizationService auth, TimeZoneInfo muiGio,
    ICounterReportRepository reports, ICaBanRepository caRepo, IInventoryReportQueryService kho, IUnitOfWork work)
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
            TongHopChiNccTrongKyDto chiNcc;
            if (ky.TrangThaiCa is { } trangThai)
            {
                ca = ca.Where(c => c.TrangThai == trangThai && (ky.MaCa is null || c.MaCa == ky.MaCa)).ToArray();
                var cacMa = ca.Select(c => c.MaCa).ToHashSet(StringComparer.Ordinal);
                suKien = suKien.Where(s => cacMa.Contains(s.MaCa)).ToArray();
                decimal chiTuKet = 0;
                foreach (var ma in cacMa)
                    chiTuKet += await reports.TinhChiNccTuKetTrongKyAsync(ma, ky.TuUtc, ky.DenUtc, ct);
                chiNcc = new(chiTuKet, 0, 0);
            }
            else if (ky.MaCa is { } maCa)
            {
                suKien = suKien.Where(s => s.MaCa == maCa).ToArray();
                ca = ca.Where(c => c.MaCa == maCa).ToArray();
                // Khoản từ quỹ cửa hàng không gắn với ca nên không thuộc kết quả lọc theo ca.
                chiNcc = new(await reports.TinhChiNccTuKetTrongKyAsync(maCa, ky.TuUtc, ky.DenUtc, ct), 0, 0);
            }
            else
            {
                chiNcc = await kho.LayTongHopChiNccTheoKyAsync(ky.TuUtc, ky.DenUtc, ct);
            }
            return new DuLieuThanhToanLechCa(suKien,
                ca.Where(c => c.LucDong >= ky.TuUtc && c.LucDong < ky.DenUtc).ToArray(), chiNcc);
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
        foreach (var ca in duLieu.CaDaChot)
        {
            bang.Add([ca.MaCa, null, null, null, null, null, null,
                ca.TienMatDauCa, ca.TienDuKienKhiChot, ca.TienThucDem, ca.ChenhLech]);
        }
        bang.Add(["Tổng chênh lệch", null, null, null, null, null, null, null, null, null,
            duLieu.CaDaChot.Sum(ca => ca.ChenhLech ?? 0m)]);
        return duLieu with { Bang = bang };
    }

    protected override KetQuaBaoCaoDto ChuyenThanhBangXuat(DuLieuThanhToanLechCa ketQua) => new(TenBaoCao,
        ["Phương thức / ca", "Thu bán", "Hoàn trả", "Đảo thanh toán", "Thu riêng", "Chi riêng", "Chi NCC",
            "Tiền đầu ca", "Dự kiến khi chốt", "Thực đếm", "Chênh lệch"], ketQua.Bang!);
}
