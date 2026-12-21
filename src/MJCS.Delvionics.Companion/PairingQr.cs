using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using QRCoder;

namespace MJCS.Delvionics.Companion;

/// <summary>Render a session link locally without writing a QR image to disk or sending it to an external service.</summary>
public static class PairingQr
{
    /// <summary>Encode the private browser link as an in-memory PNG with a full white quiet zone.</summary>
    /// <param name="browserLink">The HTTPS link including the private fragment.</param>
    /// <param name="pixelsPerModule">Square size of one QR module in pixels.</param>
    /// <returns>PNG bytes suitable for a desktop picture box. The caller must not persist them.</returns>
    public static byte[] Png(string browserLink, int pixelsPerModule = 6)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pixelsPerModule, 1);
        using QRCodeData data = QRCodeGenerator.GenerateQrCode(browserLink, QRCodeGenerator.ECCLevel.M);
        using PngByteQRCode png = new(data);
        return png.GetGraphic(pixelsPerModule, drawQuietZones: true);
    }
}
