using Microsoft.AspNetCore.Mvc;
using Pos.Contracts;
using Pos.Counter.Services;
using Pos.Domain.Entities;
using Pos.Domain.Exceptions;
using Pos.Domain.Interfaces;
using Pos.Infrastructure.Repositories.Counter;
using Pos.Web.ViewModels.BanHang;
using Pos.Web.ViewModels.CaBan;

namespace Pos.Web.Controllers;

public sealed class BanHangController(IAuthorizationService auth, SaleService sales, IUnitOfWork work,
    ICaBanRepository shifts, IHoaDonRepository invoices, IPhieuTraRepository returns, ICatalogQueryService catalog,
    IBienDongKhoRepository stock, ITaiKhoanRepository accounts,
    SqlCounterLookupRepository lookup, TimeProvider clock, TimeZoneInfo zone) : QuayDemoController(auth)
{
    [HttpGet]
    public Task<IActionResult> Index(string? maNhap, CancellationToken ct) =>
        QuaQuyenAsync("BAN_LAP_HD", actor => DocAsync<IActionResult>(work, async () =>
        {
            var ca = await shifts.LayCaMoAsync(actor.Ma, ct);
            var nhom = (await catalog.LayNhomHangHoatDongAsync(ct)).ToDictionary(n => n.MaNhom, n => n.TenNhom);
            var matHangs = new List<MatHangBanViewModel>();
            foreach (var m in await catalog.TimKiemMatHangBanAsync(null, null, ct))
                matHangs.Add(new(m.MaHang, m.TenHang, nhom.GetValueOrDefault(m.MaNhom, m.MaNhom),
                    m.DonViTinh, m.GiaBanHienHanh, await stock.LayTonHienHanhAsync(m.MaHang, ct)));

            HoaDonViewModel? nhap = null;
            string? loi = null;
            string? traCuuUrl = null;
            if (LocMa(maNhap) is { } ma)
            {
                var hoaDon = MaHopLe(ma) ? await invoices.LayTheoMaAsync(ma, ct) : null;
                if (hoaDon is null)
                {
                    Response.StatusCode = StatusCodes.Status404NotFound;
                    loi = "Không tìm thấy hóa đơn nháp.";
                }
                else if (hoaDon.MaNguoiLap != actor.Ma || hoaDon.MaCa != ca?.MaCa)
                {
                    Response.StatusCode = StatusCodes.Status403Forbidden;
                    loi = "Thu ngân chỉ được sửa hóa đơn nháp thuộc ca đang mở của chính mình.";
                    if (hoaDon.MaNguoiLap == actor.Ma)
                        traCuuUrl = Url.Action(nameof(TraCuu), new { chon = hoaDon.MaHoaDon });
                }
                else if (hoaDon.TrangThai != "Nhap")
                {
                    Response.StatusCode = StatusCodes.Status409Conflict;
                    loi = $"Hóa đơn {hoaDon.MaHoaDon} đã xác nhận hoặc đã hủy.";
                    traCuuUrl = Url.Action(nameof(TraCuu), new { chon = hoaDon.MaHoaDon });
                }
                else
                {
                    nhap = await HienThiAsync(hoaDon, ct);
                }
            }
            return View("~/Views/nv_BanHang/Index.cshtml", new BanHangPosViewModel
            {
                MaCaHienTai = ca?.MaCa ?? "",
                TenThuNgan = actor.HoTen,
                MaYeuCauMacDinh = Guid.NewGuid().ToString("N"),
                HoaDonNhap = nhap,
                ThongBaoLoi = loi,
                TraCuuUrl = traCuuUrl,
                DanhSachNhomHang = matHangs.Select(m => m.TenNhom).Distinct().ToArray(),
                DanhSachMatHang = matHangs
            });
        }, ct), ct, vaiTro: "ThuNgan");

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> LuuNhap([FromBody] GhiHoaDonRequestViewModel? req, CancellationToken ct) =>
        QuaQuyenAsync("BAN_LAP_HD", a => GhiAsync(a, req, false, ct), ct, json: true, vaiTro: "ThuNgan");

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> XacNhanBan([FromBody] GhiHoaDonRequestViewModel? req, CancellationToken ct) =>
        QuaQuyenAsync("BAN_XAC_NHAN", a => GhiAsync(a, req, true, ct), ct, json: true, vaiTro: "ThuNgan");

    private async Task<IActionResult> GhiAsync(NguoiDungQuay actor, GhiHoaDonRequestViewModel? req,
        bool xacNhan, CancellationToken ct)
    {
        if (req is null || !ModelState.IsValid)
            return Loi("form", "Dữ liệu hóa đơn không hợp lệ. Kiểm tra số lượng, phiên bản và thanh toán.");

        var maNhap = LocMa(req.MaNhap);
        var maCa = LocMa(req.MaCa);
        if ((maNhap is null) != string.IsNullOrWhiteSpace(req.PhienBan) || !MaHopLe(maNhap) || !MaHopLe(maCa))
            return Loi("form", "Cần gửi đúng mã và phiên bản của hóa đơn nháp.");

        if (req.DongBans is not { Count: > 0 } || req.DongBans.Any(d => d is null || !MaHopLe(d.MaHang)))
            return Loi("cart", "Giỏ hàng cần ít nhất một mặt hàng hợp lệ.");

        var gioHang = req.DongBans.GroupBy(d => d.MaHang, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new { Ma = g.Key, SoLuong = g.Sum(d => (long)d.SoLuong) })
            .ToArray();
        if (gioHang.Any(d => d.SoLuong is < 1 or > int.MaxValue))
            return Loi("cart", "Tổng số lượng bán vượt giới hạn cho phép.");
        var dong = gioHang.Select(d => new DongBanNhapDto(d.Ma, (int)d.SoLuong)).ToArray();

        var mat = req.TienMatPhanBo.GetValueOrDefault();
        var khoan = req.TienChuyenKhoan.GetValueOrDefault();
        var dua = req.TienKhachDua;
        if (req.CheDoThanhToan is not ("TienMat" or "ChuyenKhoan" or "HonHop")
            || !TienHopLe(mat) || !TienHopLe(khoan) || !TienHopLe(dua.GetValueOrDefault())
            || (req.CheDoThanhToan == "TienMat" && khoan > 0) || (req.CheDoThanhToan == "ChuyenKhoan" && mat > 0))
            return Loi("payment", "Kiểm tra phương thức và số tiền thanh toán.");

        if (xacNhan && mat > 0 && (dua is null || dua < mat))
            return Loi("cash-given", "Tiền mặt khách đưa phải đủ số tiền mặt phân bổ.");

        var thanhToan = new List<ThanhToanNhapDto>();
        if (mat > 0 && dua >= mat)
            thanhToan.Add(new("TienMat", mat, dua));
        if (khoan > 0)
            thanhToan.Add(new("ChuyenKhoan", khoan, null));
        try
        {
            var ca = await CaCuaThuNganAsync(shifts, work, maCa, actor.Ma, ct);
            var hoaDon = await sales.GhiHoaDonAsync(actor.Ma, ca.MaCa, maNhap, dong, thanhToan,
                clock.GetUtcNow().UtcDateTime, req.MaYeuCau, req.PhienBan, xacNhan, ct);
            var tienThua = hoaDon.ThanhToanBans.Sum(t => t.TienThua);
            return Ok(new
            {
                ok = true,
                maHoaDon = hoaDon.MaHoaDon,
                phienBan = PhienBanNhap.CuaHoaDon(hoaDon),
                suaUrl = xacNhan ? null : Url.Action(nameof(Index), new { maNhap = hoaDon.MaHoaDon }),
                tongTien = hoaDon.TinhGiaTriAnhHuong(),
                tienMatPhanBo = hoaDon.ThanhToanBans.Where(t => t.PhuongThuc == "TienMat").Sum(t => t.SoTienThanhToan),
                tienChuyenKhoan = hoaDon.ThanhToanBans.Where(t => t.PhuongThuc == "ChuyenKhoan").Sum(t => t.SoTienThanhToan),
                tienThua,
                traCuuUrl = Url.Action(nameof(TraCuu), new { chon = hoaDon.MaHoaDon }),
                inUrl = xacNhan ? Url.Action(nameof(InHoaDon), new { maHoaDon = hoaDon.MaHoaDon }) : null
            });
        }
        catch (PosDomainException loi) when (loi is not UnauthorizedActionException)
        {
            var status = TrangThaiLoi(loi);
            return StatusCode(status, new
            {
                ok = false,
                conflict = status == StatusCodes.Status409Conflict,
                field = loi is InsufficientStockException ? "cart" : "form",
                message = loi.Message,
                suaUrl = maNhap is null ? null : Url.Action(nameof(Index), new { maNhap }),
                traCuuUrl = Url.Action(nameof(TraCuu), new { chon = maNhap })
            });
        }
    }

    [HttpGet]
    public Task<IActionResult> TraCuu(string? maHoaDon, DateOnly? tuNgay, DateOnly? denNgay, string? maCa,
        string? trangThai, string? chon, CancellationToken ct, int trang = 1, [FromQuery(Name = "page")] int? page = null) =>
        QuaQuyenAsync("BAN_TRA_IN_HD", actor => DocAsync<IActionResult>(work, async () =>
        {
            var caMo = await shifts.LayCaMoAsync(actor.Ma, ct);
            var laQuanLy = actor.VaiTro == "QuanLy";
            trang = page ?? trang;
            var cacCa = await shifts.LayTrongKyAsync(DateTime.MinValue, MocCuoiSql, ct);
            var caHienThi = new List<CaBanTomTatViewModel>();
            foreach (var ca in cacCa.Where(c => laQuanLy || c.MaNguoiMo == actor.Ma))
                caHienThi.Add(new(ca.MaCa, ca.MaNguoiMo, await TenAsync(ca.MaNguoiMo, ct), ca.TrangThai, Local(ca.LucMo)));

            trangThai = LocMa(trangThai) ?? "TatCa";
            maCa = LocMa(maCa);
            maHoaDon = LocMa(maHoaDon);
            chon = LocMa(chon);
            string? loi = null;
            var danhSach = new List<HoaDonViewModel>();
            var tongSo = 0;
            HoaDonViewModel? dangChon = null;
            if (!ModelState.IsValid || tuNgay > denNgay || !MaHopLe(maCa) || !MaHopLe(maHoaDon)
                || !MaHopLe(chon) || trangThai is not ("TatCa" or "Nhap" or "DaXacNhan" or "DaHuy"))
            {
                Response.StatusCode = StatusCodes.Status400BadRequest;
                loi = "Kiểm tra mã, khoảng ngày và trạng thái hóa đơn.";
            }
            else
            {
                var maNguoi = laQuanLy ? null : actor.Ma;
                var ketQua = await lookup.TimTrangHoaDonAsync(maNguoi, maHoaDon, maCa,
                    trangThai == "TatCa" ? null : trangThai, DauNgayUtc(tuNgay, zone), SauNgayUtc(denNgay, zone), trang, ct);
                trang = ketQua.Trang;
                tongSo = ketQua.TongSo;
                danhSach.AddRange(ketQua.Dongs.Select(h => new HoaDonViewModel
                {
                    MaHoaDon = h.MaHoaDon, MaCa = h.MaCa, MaNguoiLap = h.MaNguoiLap,
                    TenNguoiLap = h.TenNguoiLap, LucLap = Local(h.LucLap), TrangThai = h.TrangThai,
                    TongTienHang = h.TongTien, PhienBan = ""
                }));

                var maChon = chon ?? danhSach.FirstOrDefault()?.MaHoaDon;
                if (maChon is not null)
                {
                    var h = await invoices.LayTheoMaAsync(maChon, ct);
                    if (h is null)
                    {
                        Response.StatusCode = StatusCodes.Status404NotFound;
                        loi = "Không tìm thấy hóa đơn đã chọn.";
                    }
                    else if (!laQuanLy && h.MaNguoiLap != actor.Ma)
                    {
                        Response.StatusCode = StatusCodes.Status403Forbidden;
                        loi = "Bạn không có quyền xem hóa đơn đã chọn.";
                    }
                    else
                    {
                        dangChon = await HienThiAsync(h, ct);
                    }
                }
            }

            var hienLoiHuy = dangChon is not null && (string?)TempData.Peek("F3CancelInvoice") == dangChon.MaHoaDon;
            if (hienLoiHuy)
                TempData.Remove("F3CancelInvoice");
            return View("~/Views/nv_BanHang/TraCuu.cshtml", new TraCuuHoaDonViewModel
            {
                MaHoaDon = maHoaDon,
                Trang = Math.Max(1, trang),
                TongSo = tongSo,
                TuNgay = tuNgay,
                DenNgay = denNgay,
                MaCa = maCa,
                TrangThai = trangThai,
                CaDao = dangChon is { TrangThai: "DaXacNhan", TongTienMatPhanBo: > 0 } && laQuanLy
                    ? TimCaDao(cacCa, dangChon.MaCa) : null,
                MaCaHienTai = caMo?.MaCa,
                NgoaiBoLoc = dangChon is not null &&
                    ((!string.IsNullOrEmpty(maHoaDon) && !dangChon.MaHoaDon.Contains(maHoaDon, StringComparison.OrdinalIgnoreCase))
                    || (maCa is not null && dangChon.MaCa != maCa)
                    || (trangThai != "TatCa" && dangChon.TrangThai != trangThai)
                    || (tuNgay is not null && DateOnly.FromDateTime(dangChon.LucLap) < tuNgay)
                    || (denNgay is not null && DateOnly.FromDateTime(dangChon.LucLap) > denNgay)),
                ThongBaoThanhCong = TempData["F3Success"] as string,
                ThongBaoLoi = loi ?? TempData["F3Error"] as string,
                ThongBaoLoiHuy = hienLoiHuy ? TempData["F3CancelError"] as string : null,
                LyDoHuyNhap = hienLoiHuy ? TempData["F3CancelReason"] as string : null,
                CoTheSuaNhap = actor.CoQuyen("BAN_LAP_HD", "ThuNgan") && dangChon is { TrangThai: "Nhap" }
                    && dangChon.MaNguoiLap == actor.Ma && dangChon.MaCa == caMo?.MaCa,
                DanhSachCaBan = caHienThi,
                DanhSachHoaDon = danhSach,
                HoaDonDangChon = dangChon
            });
        }, ct), ct);

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> HuyHoaDon(HuyHoaDonRequestViewModel req, CancellationToken ct) =>
        QuaQuyenAsync("BAN_TRA_IN_HD", async actor =>
        {
            string? loi = null;
            if (!ModelState.IsValid || !MaHopLe(req.MaHoaDon) || !MaHopLe(LocMa(req.MaCaDao)))
                loi = "Thông tin hủy hóa đơn chưa hợp lệ.";
            else
            {
                try
                {
                    var hoaDon = await DocAsync(work, () => invoices.LayTheoMaAsync(req.MaHoaDon, ct), ct)
                        ?? throw new EntityNotFoundException("Không tìm thấy hóa đơn.");
                    if (actor.VaiTro != "QuanLy" && hoaDon.MaNguoiLap != actor.Ma)
                        return TuChoi(false);
                    string? caDao = null;
                    if (hoaDon.TrangThai == "DaXacNhan" && hoaDon.ThanhToanBans.Any(t => t.PhuongThuc == "TienMat"))
                    {
                        if (!actor.CoQuyen("BAN_HUY_HD_XAC_NHAN", "QuanLy"))
                            return TuChoi(false);
                        var cacCa = await DocAsync(work, () => shifts.LayCaDangMoAsync(ct), ct);
                        caDao = TimCaDao(cacCa, hoaDon.MaCa);
                        if (caDao is null || caDao != LocMa(req.MaCaDao))
                            throw new ConcurrencyConflictException("Ca đảo tiền mặt đã thay đổi. Kiểm tra ca hiện tại trước khi hủy lại.");
                    }
                    await sales.HuyHoaDonAsync(hoaDon.MaHoaDon, actor.Ma, req.LyDoHuy, caDao,
                        clock.GetUtcNow().UtcDateTime, req.PhienBan, ct);
                    TempData["F3Success"] = $"Đã hủy hóa đơn {hoaDon.MaHoaDon}.";
                }
                catch (PosDomainException ex) when (ex is not UnauthorizedActionException)
                {
                    loi = ex.Message;
                }
            }
            if (loi is not null)
            {
                TempData["F3CancelError"] = loi;
                TempData["F3CancelInvoice"] = req.MaHoaDon;
                TempData["F3CancelReason"] = req.LyDoHuy is { Length: <= 500 } ? req.LyDoHuy : null;
            }
            return RedirectToAction(nameof(TraCuu), null, new
            {
                chon = req.MaHoaDon, maHoaDon = req.LocMaHoaDon,
                tuNgay = req.TuNgay?.ToString("yyyy-MM-dd"), denNgay = req.DenNgay?.ToString("yyyy-MM-dd"),
                maCa = req.MaCa, trangThai = req.TrangThai, trang = req.Trang
            }, loi is null ? null : "huy-hoa-don");
        }, ct);

    [HttpGet]
    public Task<IActionResult> InHoaDon(string maHoaDon, CancellationToken ct, string? troVe = null) =>
        QuaQuyenAsync("BAN_TRA_IN_HD", actor => DocAsync<IActionResult>(work, async () =>
        {
            var hoaDon = MaHopLe(maHoaDon) ? await invoices.LayTheoMaAsync(maHoaDon, ct) : null;
            if (hoaDon is null)
                return NotFound();
            if (actor.VaiTro != "QuanLy" && hoaDon.MaNguoiLap != actor.Ma)
                return TuChoi(false);
            if (hoaDon.LucXacNhan is null)
            {
                TempData["F3Error"] = "Chỉ in hóa đơn đã từng xác nhận.";
                return RedirectToAction(nameof(TraCuu), new { chon = hoaDon.MaHoaDon });
            }
            return View("~/Views/nv_BanHang/InHoaDon.cshtml", new InHoaDonViewModel
            {
                HoaDon = await HienThiAsync(hoaDon, ct),
                QuayLaiUrl = Url.IsLocalUrl(troVe) ? troVe : Url.Action(nameof(TraCuu), new { chon = hoaDon.MaHoaDon })
            });
        }, ct), ct);

    private async Task<HoaDonViewModel> HienThiAsync(HoaDon h, CancellationToken ct, bool chiTiet = true)
    {
        var dong = new List<DongBanViewModel>();
        if (chiTiet)
        {
            dong.AddRange((await lookup.LayDongBanAsync(h.MaHoaDon, ct))
                .Select(d => new DongBanViewModel(d.MaHang, d.TenHang, d.DonViTinh, d.SoLuong, d.DonGia)));
        }
        var tienMat = h.ThanhToanBans.Where(t => t.PhuongThuc == "TienMat").Sum(t => t.SoTienThanhToan);
        var khoan = h.ThanhToanBans.Where(t => t.PhuongThuc == "ChuyenKhoan").Sum(t => t.SoTienThanhToan);
        var tongTien = h.TinhGiaTriAnhHuong();
        var conThieuTienMat = h.TrangThai == "Nhap" && tienMat == 0 && khoan > 0 && khoan < tongTien;
        var tienMatDuKien = conThieuTienMat ? tongTien - khoan : tienMat;
        return new()
        {
            MaHoaDon = h.MaHoaDon, MaCa = h.MaCa, MaNguoiLap = h.MaNguoiLap,
            TenNguoiLap = await TenAsync(h.MaNguoiLap, ct),
            LucLap = Local(h.LucLap), LucXacNhan = h.LucXacNhan is { } xacNhan ? Local(xacNhan) : null,
            LucHuy = h.LucHuy is { } huy ? Local(huy) : null, TrangThai = h.TrangThai, MaCaDao = h.MaCaDao,
            TenNguoiHuy = h.MaNguoiHuy is { } nguoi ? await TenAsync(nguoi, ct) : null, LyDoHuy = h.LyDoHuy,
            CoPhieuTraHieuLuc = chiTiet && await returns.CoPhieuTraHieuLucAsync(h.MaHoaDon, ct),
            PhienBan = PhienBanNhap.CuaHoaDon(h), TongTienHang = tongTien,
            DongBans = dong, ThanhToans = h.ThanhToanBans,
            ThanhToanNhap = h.ThanhToanBans.Count == 0 ? null : new(
                tienMatDuKien > 0 && khoan > 0 ? "HonHop" : khoan > 0 ? "ChuyenKhoan" : "TienMat",
                tienMatDuKien, conThieuTienMat ? null : h.ThanhToanBans.Sum(t => t.TienKhachDua ?? 0), khoan)
        };
    }

    private DateTime Local(DateTime luc) => GioDiaPhuong(luc, zone);
    private async Task<string> TenAsync(string ma, CancellationToken ct) => (await accounts.LayTheoMaAsync(ma, ct))?.HoTen ?? ma;
    private static string? TimCaDao(IEnumerable<CaBan> ca, string maCa) => ca.Where(c => c.TrangThai == "DangMo")
        .OrderByDescending(c => c.MaCa == maCa).ThenBy(c => c.LucMo).Select(c => c.MaCa).FirstOrDefault();
    private BadRequestObjectResult Loi(string field, string message) => BadRequest(new { ok = false, field, message });
}
