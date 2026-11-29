using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Pos.Contracts.Reports;
using Pos.Domain.Constants;
using Pos.Domain.Interfaces;
using Pos.Inventory.Reports;
using Pos.Web.ViewModels.Kho;

namespace Pos.Web.Controllers;

public sealed class BaoCaoController(BaoCaoXuatNhapTon xuatNhapTon, BaoCaoNhapCongNo congNo,
    IQuanLyDanhMucRepository danhMuc, TimeZoneInfo muiGio, TimeProvider clock) : KhoController
{
    [HttpGet]
    public Task<IActionResult> XuatNhapTon(KyBaoCaoViewModel ky, bool csv = false) => TrongPhienAsync(async () =>
    {
        var nhomHangs = await danhMuc.LayNhomHangAsync(Ct);
        if (ky.MaNhom is not null && !nhomHangs.Any(x => x.MaNhom == ky.MaNhom))
            return NotFound();

        KiemTraKyBaoCao(ky, muiGio, clock);
        var ketQua = ModelState.IsValid
            ? await xuatNhapTon.ThucThiAsync(new BoLocXuatNhapTonDto(ky.Tu, ky.Den, ky.MaNhom), MaTaiKhoan, Ct) : null;
        return csv
            ? CsvHoacLoi("xuat-nhap-ton", ketQua)
            : View("~/Views/nv_BaoCao/XuatNhapTon.cshtml", new XuatNhapTonViewModel(ky, nhomHangs, ketQua));
    }, MaQuyenPos.BC_XUAT_NHAP_TON);

    [HttpGet]
    public Task<IActionResult> CongNoNcc(KyBaoCaoViewModel ky, bool csv = false) => TrongPhienAsync(async () =>
    {
        var nhaCungCaps = await danhMuc.LayNhaCungCapAsync(Ct);
        if (ky.MaNcc is not null && !nhaCungCaps.Any(x => x.MaNhaCungCap == ky.MaNcc))
            return NotFound();

        KiemTraKyBaoCao(ky, muiGio, clock);
        var ketQua = ModelState.IsValid
            ? await congNo.ThucThiAsync(new BoLocNhapCongNoDto(ky.Tu, ky.Den, ky.MaNcc), MaTaiKhoan, Ct) : null;
        return csv
            ? CsvHoacLoi("cong-no-ncc", ketQua)
            : View("~/Views/nv_BaoCao/CongNoNcc.cshtml", new CongNoNccViewModel(ky, nhaCungCaps, ketQua));
    }, MaQuyenPos.BC_NHAP_CONG_NO);

    private IActionResult CsvHoacLoi(string ten, KetQuaBaoCaoDto? ketQua)
    {
        if (ketQua is null)
            return BadRequest("Khoảng ngày báo cáo không hợp lệ.");

        var csv = new StringBuilder();
        foreach (var dong in ketQua.Dong.Prepend(ketQua.Cot))
            csv.AppendJoin(',', dong.Select(TruongCsv)).Append("\r\n");
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        return File([.. utf8.GetPreamble(), .. utf8.GetBytes(csv.ToString())], "text/csv; charset=utf-8", $"{ten}.csv");
    }

    private static string TruongCsv(object? value)
    {
        var text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        if (value is string && text.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@')
            text = "'" + text;
        return $"\"{text.Replace("\"", "\"\"")}\"";
    }
}
