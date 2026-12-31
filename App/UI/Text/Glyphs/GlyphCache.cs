using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.UI.Text;

/// <summary>Rasterized glyphs and icons in two atlases. UI thread only.</summary>
/// <param name="jobs">Owner of the background work.</param>
internal sealed class GlyphCache(JobOwner jobs)
{
    /// <summary>Number of glyphs per background task, so that a long text appears piece by piece.</summary>
    private const int GlyphsAtOnce = 32;

    private readonly Dictionary<GlyphKey, Glyph> Glyphs = [];

    /// <summary>Number of the last painted build of each window, oldest first.</summary>
    private readonly List<long> WindowBuilds = [];

    /// <summary>Glyphs to rasterize in the background.</summary>
    private readonly Queue<GlyphKey> Requests = new();

    private Job? Rasterizing;

    /// <summary>Whether a glyph found no room in its atlas.</summary>
    private bool LacksRoom;

    /// <summary>Atlas of the glyphs and marks that take the color of the text.</summary>
    public GlyphAtlas CoverageAtlas { get; } = new();

    /// <summary>Atlas of the images with colors of their own, such as icons and emoji.</summary>
    public GlyphAtlas ColorAtlas { get; } = new();

    /// <summary>Number that changes when glyphs have moved, which outdates every <see cref="Drawing.DrawList"/>.</summary>
    public int AtlasVersion { get; private set; }

    /// <summary>Number of the current or last build, counted over all windows.</summary>
    public long Build { get; private set; }

    /// <summary>Starts a build of a window that is painted.</summary>
    /// <param name="lastBuild">Number of the last painted build of the window, or 0 before the first one.</param>
    /// <returns>Number of the new build.</returns>
    public long BeginBuild(long lastBuild)
    {
        Build++;
        WindowBuilds.Remove(lastBuild);
        WindowBuilds.Add(Build);
        return Build;
    }

    /// <summary>Starts a build that is not painted. The window still shows the glyphs of the last painted one.</summary>
    /// <returns>Number of the new build.</returns>
    public long BeginUnpaintedBuild() => ++Build;

    /// <summary>Whether a window may still show a glyph or text.</summary>
    /// <param name="lastBuild">Number of the last build that contained the glyph or text.</param>
    public bool IsRecent(long lastBuild) => lastBuild >= WindowBuilds[0];

    /// <summary>Gets a glyph, which has no image until it is rasterized.</summary>
    /// <param name="key">Glyph to get.</param>
    /// <param name="isUrgent">Whether to rasterize a new glyph at once and not in the background.</param>
    public Glyph Get(GlyphKey key, bool isUrgent)
    {
        if (!Glyphs.TryGetValue(key, out var glyph))
        {
            glyph = new Glyph();
            Glyphs.Add(key, glyph);

            if (!isUrgent)
            {
                Request(key);
            }
        }

        if (isUrgent && glyph.Image == null)
        {
            SetImage(glyph, Rasterize(key));
        }

        glyph.LastBuild = Build;
        return glyph;
    }

    private void Request(GlyphKey key)
    {
        Requests.Enqueue(key);

        if (Rasterizing is null or { Ended.IsCompleted: true })
        {
            Rasterizing = jobs.Start("Rasterize glyphs", RasterizeAsync);
        }
    }

    private async Task RasterizeAsync(Job job)
    {
        while (Requests.Count > 0)
        {
            var keys = TakeRequests();
            var images = await job.Run(() => keys.ConvertAll(Rasterize));

            for (var i = 0; i < keys.Count; i++)
            {
                if (FindRequested(keys[i]) is { } glyph)
                {
                    SetImage(glyph, images[i]);
                }
            }
        }
    }

    /// <summary>Finds the glyph of a request. Null when an urgent call has rasterized the glyph meanwhile.</summary>
    private Glyph? FindRequested(GlyphKey key) => Glyphs.TryGetValue(key, out var glyph) && glyph.Image == null ? glyph : null;

    /// <summary>Rasterizes a glyph, or logs the error and returns an empty image. Any thread.</summary>
    private static GlyphImage Rasterize(GlyphKey key)
    {
        try
        {
            return key.Source.Rasterize(key);
        }
        catch (Exception e)
        {
            Log.Error(nameof(GlyphCache), $"Failed to rasterize a glyph or icon: {e}");
            return GlyphRasterizer.EmptyImage;
        }
    }

    /// <summary>Takes the next glyphs to rasterize, and drops those that no window shows any more, such as after a zoom.</summary>
    private List<GlyphKey> TakeRequests()
    {
        var keys = new List<GlyphKey>(GlyphsAtOnce);

        while (keys.Count < GlyphsAtOnce && Requests.TryDequeue(out var key))
        {
            if (FindRequested(key) is not { } glyph)
            {
                continue;
            }

            if (IsRecent(glyph.LastBuild))
            {
                keys.Add(key);
            }
            else
            {
                Glyphs.Remove(key);
            }
        }

        return keys;
    }

    private void SetImage(Glyph glyph, GlyphImage image)
    {
        glyph.Image = image;

        if (!image.Bounds.IsEmpty && !GetAtlas(image).TryAdd(glyph))
        {
            LacksRoom = true;
        }
    }

    private GlyphAtlas GetAtlas(GlyphImage image) => image.HasColors ? ColorAtlas : CoverageAtlas;

    /// <summary>Drops the glyphs that no window shows any more when an atlas is full, and places all others again.</summary>
    /// <returns>Whether glyphs have moved, so that the build has to be painted again.</returns>
    public bool MakeRoom()
    {
        if (!LacksRoom)
        {
            return false;
        }

        LacksRoom = false;

        var coverageGlyphs = new List<Glyph>();
        var colorGlyphs = new List<Glyph>();

        foreach (var (key, glyph) in Glyphs)
        {
            // Keep a glyph without image, which the job still rasterizes
            if (glyph.Image == null)
            {
                continue;
            }

            if (!IsRecent(glyph.LastBuild))
            {
                Glyphs.Remove(key);
            }
            else if (!glyph.Image.Bounds.IsEmpty)
            {
                var glyphs = glyph.Image.HasColors ? colorGlyphs : coverageGlyphs;
                glyphs.Add(glyph);
            }
        }

        CoverageAtlas.Repack(coverageGlyphs);
        ColorAtlas.Repack(colorGlyphs);
        AtlasVersion++;
        return true;
    }
}
