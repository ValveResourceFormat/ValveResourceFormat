using System.Runtime.InteropServices;
using SkiaSharp;
using Windows.Win32.Graphics.Gdi;

namespace ValveResourceFormat.App.Platform;

/// <summary>Uncompressed picture in the <c>CF_DIB</c> format of the clipboard, which every program for Windows can paste.</summary>
internal static unsafe class DeviceIndependentBitmap
{
    private const int BytesPerPixel = 4;

    /// <summary>Encodes a picture over light gray, because most programs ignore the alpha of the format.</summary>
    /// <returns>Header, and the rows of blue, green, red and an unused byte from the bottom to the top.</returns>
    public static byte[] Encode(SKBitmap picture)
    {
        var (width, height) = (picture.Width, picture.Height);
        var header = new BITMAPINFOHEADER
        {
            biSize = (uint)sizeof(BITMAPINFOHEADER),
            biWidth = width,
            biHeight = height,
            biPlanes = 1,
            biBitCount = BytesPerPixel * 8,
        };

        var data = new byte[checked(sizeof(BITMAPINFOHEADER) + width * height * BytesPerPixel)];
        MemoryMarshal.Write(data, header);

        fixed (byte* pixels = data.AsSpan(sizeof(BITMAPINFOHEADER)))
        {
            using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque), (nint)pixels);
            surface.Canvas.Clear(SKColors.LightGray);
            surface.Canvas.Scale(1, -1, 0, height / 2f);
            surface.Canvas.DrawBitmap(picture, 0, 0, SKSamplingOptions.Default);
        }

        return data;
    }
}
