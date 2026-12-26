using System.Text;
using System.Threading.Tasks;
using SkiaSharp;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.UI.Text;

/// <summary>Fonts of the system for characters that our own font lacks, looked up in the background.</summary>
/// <param name="mainFont">Font that shows a box for a character that no font has.</param>
/// <param name="jobs">Owner of the lookups.</param>
/// <param name="onFound">Callback on the UI thread after new characters have a font.</param>
internal sealed class FallbackFonts(FontFace mainFont, JobOwner jobs, Action onFound)
{
    private readonly Dictionary<Rune, FontFace> Fonts = [];

    /// <summary>Characters to look up, including those of the running job.</summary>
    private readonly HashSet<Rune> Missing = [];

    /// <summary>All fonts in use. Only the job reads and changes the list.</summary>
    private readonly List<FontFace> OpenFonts = [];

    private Job? Lookup;

    /// <summary>Gets the font for a character, or starts the lookup and returns null.</summary>
    public FontFace? Find(Rune character)
    {
        if (Fonts.TryGetValue(character, out var font))
        {
            return font;
        }

        if (Missing.Add(character) && Lookup is null or { Ended.IsCompleted: true })
        {
            Lookup = jobs.Start("Find fallback fonts", LookUpAsync);
        }

        return null;
    }

    private async Task LookUpAsync(Job job)
    {
        while (Missing.Count > 0)
        {
            Rune[] characters = [.. Missing];
            var fonts = await job.Run(() => Array.ConvertAll(characters, LookUp));

            for (var i = 0; i < characters.Length; i++)
            {
                Fonts.Add(characters[i], fonts[i]);
            }

            Missing.ExceptWith(characters);
            onFound();
        }
    }

    private FontFace LookUp(Rune character)
    {
        var typeface = SKFontManager.Default.MatchCharacter(character.Value);

        if (typeface == null)
        {
            return mainFont;
        }

        // Skia returns the same object for the same file
        var font = OpenFonts.Find(font => font.Typeface == typeface);

        if (font == null)
        {
            font = new FontFace(typeface, fitsPixels: false);
            OpenFonts.Add(font);
        }

        return font;
    }
}
