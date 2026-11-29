using System.Security.Cryptography;
using System.Text.Json;
using Pos.Domain.Exceptions;
using Pos.Domain.Interfaces;

namespace Pos.Inventory.Services;

internal static class PurchaseRequest
{
    public static async Task<PhieuNhapDto> GhiMotLanAsync(ICounterRequestRepository repository, string actor,
        string maYeuCau, object noiDung, Func<Task<PhieuNhapDto>> ghi, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(maYeuCau) || maYeuCau.Length > 128)
            throw new BusinessRuleViolationException("Mã yêu cầu phải có từ 1 đến 128 ký tự.");
        var khoa = Bam(new { thaoTac = "LapNhapKho", actor, maYeuCau });
        var dauVanTay = Bam(noiDung);
        var daGhi = await repository.KhoaVaDocAsync(khoa, ct);
        if (daGhi is not null)
        {
            if (daGhi.DauVanTay != dauVanTay)
                throw new DuplicateRequestException("Mã yêu cầu đã dùng cho nội dung khác. Phiếu cũ được giữ nguyên.");
            return JsonSerializer.Deserialize<PhieuNhapDto>(daGhi.NoiDungKetQua)!;
        }
        var ketQua = await ghi();
        await repository.ThemAsync(khoa, new(dauVanTay, JsonSerializer.Serialize(ketQua)), ct);
        return ketQua;
    }

    private static string Bam<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
}
