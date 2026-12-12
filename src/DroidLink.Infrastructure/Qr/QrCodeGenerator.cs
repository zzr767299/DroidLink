using QRCoder;

namespace DroidLink.Infrastructure.Qr;

/// <summary>
/// 把二维码内容渲染成 PNG 字节（黑码白底，自带静默区）。
/// 只产出字节，与 UI 无关，便于在测试中验证。
/// </summary>
public static class QrCodeGenerator
{
    public static byte[] CreatePng(string payload, int pixelsPerModule = 6)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(payload);
        ArgumentOutOfRangeException.ThrowIfLessThan(pixelsPerModule, 2);

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.Q);
        var png = new PngByteQRCode(data);

        return png.GetGraphic(pixelsPerModule);
    }
}
