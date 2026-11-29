using Pos.Contracts;
using Pos.Contracts.Reports;
using Pos.Counter.Services;
using Pos.Domain.Interfaces;
using Pos.Domain.Constants;

namespace Pos.Counter.Reports;

public sealed record DuLieuCuoiNgay(IReadOnlyList<SuKienBanTra> SuKien, TongHopChiNccTrongKyDto ChiNcc,
    IReadOnlyList<IReadOnlyList<object?>>? Bang = null);

public sealed record BaoCaoCuoiNgayChiTiet(KetQuaBaoCaoDto TongHop, IReadOnlyList<SuKienBanTra> ChungTu,
    IReadOnlyList<ChiNhaCungCapSoQuy> ChiNcc, IReadOnlyList<DoiSoatCaBaoCao> Ca);

public sealed class BaoCaoTongHopCuoiNgay(IAuthorizationService auth, TimeZoneInfo muiGio,
    ICounterReportRepository reports, IInventoryReportQueryService kho, IUnitOfWork work, ICaBanRepository caRepo,
    IChiNccSoQuyRepository chiNccRepo)
    : BaoCaoTemplateBase<KhoangBaoCaoUtcDto, DuLieuCuoiNgay>(auth, muiGio)
{
    public override string MaQuyenYeuCau => MaQuyenPos.BC_CUOI_NGAY;
    public override string TenBaoCao => "Báo cáo cuối ngày";

    public async Task<BaoCaoCuoiNgayChiTiet> ThucThiChiTietAsync(BoLocBaoCaoDto boLoc, string maTaiKhoan,
        CancellationToken ct)
    {
        var ky = TaoBoLocTruyVan(boLoc, await KiemTraVaChuanHoaKhoangNgayAsync(boLoc, maTaiKhoan, ct));
        return await work.ThucThiAsync(async () =>
        {
            var suKien = await reports.LaySuKienAsync(ky.TuUtc, ky.DenUtc, ct);
            var chungTu = suKien.Where(s => s.PhuongThuc is not null).ToArray();
            var caTheoMa = (await caRepo.LayTrongKyAsync(ky.TuUtc, ky.DenUtc, ct))
                .ToDictionary(c => c.MaCa, StringComparer.Ordinal);
            foreach (var maCa in chungTu.Select(s => s.MaCa).Distinct(StringComparer.Ordinal))
            {
                if (!caTheoMa.ContainsKey(maCa) && await caRepo.LayTheoMaAsync(maCa, ct) is { } ca)
                    caTheoMa.Add(maCa, ca);
            }

            var tuDoiSoat = DoiSoatCaBaoCao.LayMocDau(ky, caTheoMa.Values);
            var chiNcc = await chiNccRepo.LayChiNccAsync(tuDoiSoat, ky.DenUtc, xemQuyCuaHang: true, ct);
            var chiNccTrongNgay = chiNcc.Where(c => c.LucUtc >= ky.TuUtc).ToArray();
            var theoNguon = chiNccTrongNgay.ToLookup(c => (c.Nguon, c.PhuongThuc));
            var tongChiNcc = new TongHopChiNccTrongKyDto(
                theoNguon[(NguonQuy.KetCa, PhuongThucThanhToan.TienMat)].Sum(c => c.SoTien),
                theoNguon[(NguonQuy.QuyCuaHang, PhuongThucThanhToan.TienMat)].Sum(c => c.SoTien),
                theoNguon[(NguonQuy.QuyCuaHang, PhuongThucThanhToan.ChuyenKhoan)].Sum(c => c.SoTien));
            var tongHop = ChuyenThanhBangXuat(TongHopSoLieu(new(suKien, tongChiNcc)));
            var doiSoat = await DoiSoatCaBaoCao.DocAsync(caTheoMa.Values, ky, suKien, reports, ct, chiNcc);
            return new BaoCaoCuoiNgayChiTiet(tongHop, chungTu, chiNccTrongNgay, doiSoat);
        }, ct);
    }

    protected override KhoangBaoCaoUtcDto TaoBoLocTruyVan(BoLocBaoCaoDto boLoc, KhoangBaoCaoUtcDto ky)
        => boLoc.TuNgay == boLoc.DenNgay ? ky
            : throw new Pos.Domain.Exceptions.BusinessRuleViolationException("Chọn một ngày cho báo cáo cuối ngày.");

    protected override Task<DuLieuCuoiNgay> TruyVanDuLieuNguonAsync(KhoangBaoCaoUtcDto ky, CancellationToken ct)
        => work.ThucThiAsync(() => DocDuLieuAsync(ky, ct), ct);

    private async Task<DuLieuCuoiNgay> DocDuLieuAsync(KhoangBaoCaoUtcDto ky, CancellationToken ct)
        => new(
            await reports.LaySuKienAsync(ky.TuUtc, ky.DenUtc, ct),
            await kho.LayTongHopChiNccTheoKyAsync(ky.TuUtc, ky.DenUtc, ct));

    protected override DuLieuCuoiNgay TongHopSoLieu(DuLieuCuoiNgay duLieu)
    {
        var tong = CounterReportQueryService.TongHop(duLieu.SuKien);
        List<IReadOnlyList<object?>> bang =
        [
            new object?[] { "Số hóa đơn xác nhận", tong.SoHoaDon, null },
            new object?[] { "Giá trị bán", null, tong.TongGiaTriBan },
            new object?[] { "Thu bán tiền mặt", null, tong.ThuBanTienMat },
            new object?[] { "Thu bán chuyển khoản", null, tong.ThuBanChuyenKhoan },
            new object?[] { "Hoàn tiền mặt", null, tong.HoanTienMat },
            new object?[] { "Hoàn chuyển khoản", null, tong.HoanChuyenKhoan },
            new object?[] { "Hóa đơn đảo", tong.SoHoaDonHuy, null },
            new object?[] { "Đảo tiền mặt", null, tong.DaoHuyTienMat },
            new object?[] { "Đảo chuyển khoản", null, tong.DaoHuyChuyenKhoan },
            new object?[] { "Chi NCC từ két", null, duLieu.ChiNcc.ChiTuKetCa },
            new object?[] { "Chi NCC từ quỹ bằng tiền mặt", null, duLieu.ChiNcc.ChiQuyCuaHangTienMat },
            new object?[] { "Chi NCC từ quỹ bằng chuyển khoản", null, duLieu.ChiNcc.ChiQuyCuaHangChuyenKhoan }
        ];
        foreach (var nhom in duLieu.SuKien.Where(s => s.Loai is "ThuKet" or "ChiKet" or "ThuQuy" or "ChiQuy")
            .GroupBy(s => (s.Loai, s.PhuongThuc)))
        {
            var loai = nhom.Key.Loai switch
            {
                "ThuKet" => "Thu riêng từ két",
                "ChiKet" => "Chi riêng từ két",
                "ThuQuy" => "Thu riêng quỹ cửa hàng",
                _ => "Chi riêng quỹ cửa hàng"
            };
            var phuongThuc = nhom.Key.PhuongThuc == PhuongThucThanhToan.TienMat ? "tiền mặt" : "chuyển khoản";
            bang.Add([$"{loai} ({phuongThuc})", null, nhom.Sum(s => s.SoTien)]);
        }
        return duLieu with { Bang = bang };
    }

    protected override KetQuaBaoCaoDto ChuyenThanhBangXuat(DuLieuCuoiNgay ketQua)
        => new(TenBaoCao, ["Chỉ tiêu", "Số chứng từ", "Số tiền"], ketQua.Bang!);
}
