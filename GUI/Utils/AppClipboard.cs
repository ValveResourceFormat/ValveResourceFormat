using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

#pragma warning disable RS0030 // Banned API: this is where all of the winforms clipboard code lives, it will be gone when we switch UI

namespace GUI.Utils;

public static class AppClipboard
{
    public static void SetText(string text) => SetDataObject(text);

    public static string GetText() => Clipboard.GetText();

    public static void SetImage(SkiaSharp.SKBitmap bitmap)
    {
        var data = new DataObject();

        using var bitmapWindows = bitmap.ToBitmap();
        data.SetData(DataFormats.Bitmap, true, bitmapWindows);

        using var pngStream = new MemoryStream();
        using var pixels = bitmap.PeekPixels();
        pixels.Encode(pngStream, new SkiaSharp.SKPngEncoderOptions(SkiaSharp.SKPngEncoderFilterFlags.Sub, zLibLevel: 1));

        data.SetData("PNG", false, pngStream);

        SetDataObject(data);
    }

    private static void SetDataObject(object data)
    {
        try
        {
            Clipboard.SetDataObject(data, copy: true);
        }
        catch (ExternalException e)
        {
            Log.Warn(nameof(AppClipboard), $"Error after copying to clipboard: {e.Message}");
        }
    }
}
