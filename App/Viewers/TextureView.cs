using System.Globalization;
using System.Threading.Tasks;
using SkiaSharp;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Viewers;

/// <summary>View with the picture of a <see cref="GLTextureViewer"/>.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="viewer">Viewer that draws the picture, not started yet.</param>
internal sealed class TextureView(Tab tab, GLTextureViewer viewer) : FlatView<GLTextureViewer>(tab, viewer)
{
    private static readonly KeyHint[] Hints =
    [
        new("←→↑↓", "Pan", AppIcons.Icons["Keys.ArrowsHorizontal"], AppIcons.Icons["Keys.ArrowsVertical"]),
        new("Scroll", "Zoom", AppIcons.Icons["Keys.MouseScroll"]),
        new("Ctrl+Scroll", "Pan H", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.MouseScroll"]),
        new("Shift+Scroll", "Pan V", AppIcons.Icons["Keys.Shift"], AppIcons.Icons["Keys.MouseScroll"]),
        new("Ctrl+0", "Reset zoom", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.0"]),
        new("Ctrl+±", "Zoom", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.Plus"], AppIcons.Icons["Keys.Minus"]),
        new("Ctrl+C", "Copy", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.C"]),
        new("F11", "Fullscreen", AppIcons.Icons["Keys.F11"]),
    ];

    private static readonly string[] ProjectionNames = Enum.GetNames<CubemapProjection>();
    private static readonly string[] FaceNames = Enum.GetNames<Texture.CubemapFace>();

    /// <summary>Last value of <see cref="GLTextureViewer.MissingPicture"/> that a job has started with, or null. Not tried again after an error.</summary>
    private PictureRequest? TriedRequest;

    /// <summary>Last job that creates a picture, or null.</summary>
    private Job? PictureJob;

    /// <summary>Last picture from a job, which the viewer disposes after the upload. Null before the first one.</summary>
    private SKBitmap? LastPicture;

    /// <summary>Texts for the levels of a texture, set by <see cref="LoadAsync"/>.</summary>
    private string[] LevelNames = [];

    /// <summary>Texts for the slices of the chosen level.</summary>
    private string[] SliceNames = [];

    private readonly CheckRows ConversionRows = new(TextureConversions.Items);

    /// <summary>Controls of a sprite sheet, or null for any other content. Set by <see cref="LoadAsync"/>.</summary>
    private SpriteGroup? Sprites;

    public override KeyHint[] KeyHints => Hints;

    /// <summary>False for an image file, whose sidebar is at the left in each view.</summary>
    protected override bool HasSidebarAtRight => Viewer.IsResource && base.HasSidebarAtRight;

    public override async Task LoadAsync(Job job)
    {
        await base.LoadAsync(job);

        if (Viewer.TextureData is { } texture)
        {
            LevelNames = new string[texture.NumMipLevels];

            for (var level = 0; level < LevelNames.Length; level++)
            {
                LevelNames[level] = GetLevelName(texture, level);
            }
        }

        if (Viewer.Sprites is { } player)
        {
            Sprites = new SpriteGroup(player);
        }
    }

    private static string GetLevelName(Texture texture, int level)
    {
        var width = MathUtils.MipLevelSize(texture.Width, level);
        var height = MathUtils.MipLevelSize(texture.Height, level);
        var name = string.Create(CultureInfo.InvariantCulture, $"(#{level}) {width}x{height}");

        if ((texture.Flags & VTexFlags.VOLUME_TEXTURE) == 0)
        {
            return name;
        }

        var depth = MathUtils.MipLevelSize(texture.Depth, level);
        return string.Create(CultureInfo.InvariantCulture, $"{name}x{depth}");
    }

    public override void Build(Ui ui)
    {
        var request = Viewer.MissingPicture.Value;

        // One at a time, and only for the newest request
        if (request != null && request != TriedRequest && PictureJob is not { Ended.IsCompleted: false })
        {
            TriedRequest = request;
            PictureJob = Tab.Jobs.Start(request.Title, CreatePictureAsync);
        }

        base.Build(ui);
    }

    /// <summary>Creates the picture of <see cref="TriedRequest"/>. The old one stays until then. After an error, a vector image keeps it and a texture is black.</summary>
    private async Task CreatePictureAsync(Job job)
    {
        var request = TriedRequest!;

        try
        {
            LastPicture = await job.RunLong(request.Create);
            await job.Wait(Viewer.ShowPicture(request, LastPicture));
        }
        catch (OperationCanceledException) when (Viewer.Error != null)
        {
            // The tab shows the error of the viewer
        }
        catch (Exception e) when (!job.IsCancelled && Viewer.Svg != null)
        {
            Log.Error(nameof(TextureView), $"Failed to draw the vector image: {e}");
        }
        catch (Exception) when (!job.IsCancelled)
        {
            LastPicture = new SKBitmap(1, 1);
            LastPicture.Erase(SKColors.Black);
            await job.Wait(Viewer.ShowPicture(request, LastPicture));
            throw;
        }
    }

    protected override void BuildSidebar(Ui ui)
    {
        if (ui.Button("Reset zoom"))
        {
            Viewer.ViewportInput.ResetZoom();
        }

        if (Viewer.TextureData is { } texture)
        {
            BuildTexture(ui, texture);
            ui.CheckList("Texture Conversion", ConversionRows, Viewer.Conversions);

            using (ui.Group("View"))
            {
                BuildChannels(ui);
                BuildSoftwareDecode(ui, texture);
                ui.Checkbox("Show UV Tiling", Viewer.ShowsTiling);
            }

            Sprites?.Build(ui);
        }
        else if (Viewer.ColorCorrection is { } colorCorrection)
        {
            var hasColorCorrection = colorCorrection.HasColorCorrection() ? "Yes" : "No";
            ui.Label($"Color correction: {hasColorCorrection}");
            ui.Label($"Resolution: {colorCorrection.GetColorCorrectionLUTDimension()}");
            BuildSlices(ui);
        }
        else
        {
            BuildChannels(ui);
        }
    }

    private void BuildTexture(Ui ui, Texture texture)
    {
        using (ui.Group("Texture"))
        {
            ui.Label($"Size: {texture.Width}x{texture.Height}");
            ui.Label($"Format: {texture.Format}");

            if (LevelNames.Length > 1)
            {
                BuildLevels(ui);
            }

            if (texture.Depth > 1)
            {
                BuildSlices(ui);
            }

            if ((texture.Flags & VTexFlags.CUBE_TEXTURE) != 0)
            {
                BuildCubemap(ui);
            }
        }
    }

    private void BuildLevels(Ui ui)
    {
        var choice = Viewer.Choice.Value;
        var level = choice.Level;

        using (ui.Column("Mip level:"))
        {
            if (ui.Dropdown("", ref level, LevelNames))
            {
                // A smaller level of a volume has fewer slices
                var lastSlice = Math.Max(0, Viewer.GetSliceCount(level) - 1);
                Viewer.Choice.Set(choice with { Level = level, Slice = Math.Min(choice.Slice, lastSlice) });
            }
        }
    }

    private void BuildSlices(Ui ui)
    {
        var choice = Viewer.Choice.Value;
        var sliceCount = Viewer.GetSliceCount(choice.Level);

        if (SliceNames.Length != sliceCount)
        {
            SliceNames = new string[sliceCount];

            for (var i = 0; i < sliceCount; i++)
            {
                SliceNames[i] = string.Create(CultureInfo.InvariantCulture, $"#{i}");
            }
        }

        var slice = sliceCount == 0 ? -1 : choice.Slice;

        using (ui.Column("Depth:"))
        {
            if (ui.Dropdown("", ref slice, SliceNames))
            {
                Viewer.Choice.Set(choice with { Slice = slice });
            }
        }
    }

    private void BuildCubemap(Ui ui)
    {
        var choice = Viewer.Choice.Value;
        var projection = (int)choice.Projection;
        var face = (int)choice.Face;

        using (ui.Column("Projection type:"))
        using (ui.Disable(choice.IsSoftwareDecoded))
        {
            if (ui.Dropdown("", ref projection, ProjectionNames))
            {
                Viewer.Choice.Set(choice with { HardwareProjection = (CubemapProjection)projection });
            }
        }

        using (ui.Column("Cube face:"))
        using (ui.Disable(choice.Projection != CubemapProjection.None))
        {
            if (ui.Dropdown("", ref face, FaceNames))
            {
                Viewer.Choice.Set(choice with { Face = (Texture.CubemapFace)face });
            }
        }
    }

    private void BuildSoftwareDecode(Ui ui, Texture texture)
    {
        var choice = Viewer.Choice.Value;
        var isSoftwareDecoded = choice.IsSoftwareDecoded;

        using (ui.Disable(texture.IsRawAnyImage))
        {
            if (ui.Checkbox("Software decode", ref isSoftwareDecoded))
            {
                Viewer.Choice.Set(choice with { IsSoftwareDecoded = isSoftwareDecoded });
            }
        }
    }

    private void BuildChannels(Ui ui)
    {
        using (ui.Column("Channels:"))
        {
            ui.Dropdown("", Viewer.Channels, ChannelChoice.Names);
        }

        using (ui.Column("Sampling:"))
        {
            ui.Dropdown("", Viewer.Sampling, GLTextureViewer.SamplingNames);
        }
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();

        // The viewer has ended, and so have the jobs of the tab
        LastPicture?.Dispose();
        Viewer.Svg?.Dispose();
    }
}
