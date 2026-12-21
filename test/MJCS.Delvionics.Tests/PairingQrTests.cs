using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using MJCS.Delvionics.Companion;
using System.Drawing;
using System.Net;
using ZXing;

namespace MJCS.Delvionics.Tests;

/// <summary>Independently decode the PNG shown in the desktop window.</summary>
public sealed class PairingQrTests
{
    /// <summary>Confirm the camera payload is the current private URL, with the token in its fragment.</summary>
    [Theory]
    [InlineData("192.168.0.232")]
    [InlineData("10.0.0.1")]
    [InlineData("172.31.255.254")]
    public void RoundTrip(string ip)
    {
        IPAddress address = IPAddress.Parse(ip);
        using PairingSession session = new([address]);
        string[] parts = session.PairingCode(address, 7443).Split('#');
        string link = $"{parts[0]}/#{parts[2]}";
        Assert.Equal(link, Decode(link));
    }

    /// <summary>Reject a zero module size instead of producing an unreadable image.</summary>
    [Fact]
    public void RejectsInvalidScale() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PairingQr.Png("https://127.0.0.1:7443/", 0));

    internal static string Decode(string link)
    {
        byte[] png = PairingQr.Png(link, 8);
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], png[..4]);
        using MemoryStream stream = new(png);
        using Bitmap bitmap = new(stream);
        byte[] pixels = new byte[bitmap.Width * bitmap.Height];
        for (int y = 0; y < bitmap.Height; y++)
            for (int x = 0; x < bitmap.Width; x++)
                pixels[y * bitmap.Width + x] = (byte)(bitmap.GetPixel(x, y).GetBrightness() * 255);
        // This fixture has an exact, unrotated generated symbol; skip camera-image detection heuristics.
        BarcodeReaderGeneric reader = new() { Options = new() { PureBarcode = true } };
        Result result = reader.Decode(pixels, bitmap.Width, bitmap.Height, RGBLuminanceSource.BitmapFormat.Gray8);
        Assert.NotNull(result);
        Assert.Equal(BarcodeFormat.QR_CODE, result.BarcodeFormat);
        return result.Text;
    }
}
