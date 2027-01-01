#if DEBUG
using System.Collections.Frozen;
using System.Collections.Immutable;
using OpenTK.Mathematics;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.App.Drawing;

/// <summary>Test viewer that fills the view with a changing color.</summary>
internal sealed class ColorViewer : GLBaseControl
{
    /// <summary>Names for <see cref="Mode"/>.</summary>
    public static readonly string[] Modes = ["Default", "Brightness", "Dark", "Bright", "Saturation", "Gray", "Full"];

    /// <summary>Indices of the <see cref="Modes"/> that are headers.</summary>
    public static readonly FrozenSet<int> ModeHeaders = FrozenSet.Create(1, 4);

    /// <summary>Duration of a full hue cycle in seconds.</summary>
    private const float Period = 10;

    /// <summary>Hue in degrees, from 0 to 360.</summary>
    private float CurrentHue;

    private bool IsCurrentlyPaused;

    /// <summary>Whether the user drags <see cref="Hue"/>.</summary>
    private bool IsHueHeld;

    /// <summary>Milliseconds that each frame takes longer.</summary>
    private float CurrentDelay;

    /// <summary>Index of <see cref="Mode"/>.</summary>
    private int CurrentMode;

    /// <summary>Set of <see cref="CheckedRows"/>.</summary>
    private ImmutableHashSet<string> CurrentlyChecked = [];

    public long PaintedFrames { get; private set; }

    /// <summary>Hue in degrees, which stands still while the user drags it.</summary>
    public ViewerValue<float> Hue { get; }

    /// <summary>Whether the hue stands still.</summary>
    public ViewerValue<bool> IsPaused { get; }

    /// <summary>Milliseconds that each frame takes longer, to try a slow viewer.</summary>
    public ViewerValue<float> Delay { get; }

    /// <summary>Index in <see cref="Modes"/>.</summary>
    public ViewerValue<int> Mode { get; }

    /// <summary>Checked rows of all trees and lists beside the viewer, which change nothing in the picture.</summary>
    public ViewerValue<ImmutableHashSet<string>> CheckedRows { get; }

    /// <param name="platform">Platform that creates the hidden window of the OpenGL context.</param>
    /// <param name="uiQueue">Queue of the UI thread.</param>
    /// <param name="firstHue">Hue of the first frame, from 0 to 1.</param>
    public ColorViewer(IPlatform platform, ThreadQueue uiQueue, float firstHue = 0)
        : base(new ViewerSetup(platform, uiQueue, new RendererContext(new GameFileLoader(null, null), new GuiLoggerAdapter(nameof(RendererContext)))))
    {
        CurrentHue = firstHue * 360;
        Hue = Value(() => CurrentHue, hue => CurrentHue = Math.Clamp(hue, 0, 360), isHeld => IsHueHeld = isHeld);
        IsPaused = Value(() => IsCurrentlyPaused, isPaused => IsCurrentlyPaused = isPaused);
        Delay = Value(() => CurrentDelay, delay => CurrentDelay = delay);
        Mode = Value(() => CurrentMode, mode => CurrentMode = mode);
        CheckedRows = Value(() => CurrentlyChecked, rows => CurrentlyChecked = rows);
    }

    /// <summary>Checks or unchecks an item of a tree with everything below. The viewer changes only these rows.</summary>
    public void Check(CheckItems tree, string path, bool isChecked)
    {
        var shown = tree.Check(CheckedRows.Value, path, isChecked);
        CheckedRows.Set(shown, () => CurrentlyChecked = tree.Check(CurrentlyChecked, path, isChecked));
    }

    /// <summary>Gets the saturation and value from 0 to 1 for an index in <see cref="Modes"/>.</summary>
    private static (float Saturation, float Value) GetSaturationAndValue(int mode) => mode switch
    {
        2 => (0.6f, 0.08f),
        3 => (0.05f, 1f),
        5 => (0f, 0.5f),
        6 => (1f, 1f),
        _ => (0.6f, 0.9f),
    };

    protected override void OnPaint(float frameTime, Framebuffer target)
    {
        Platform.Delay(TimeSpan.FromMilliseconds(CurrentDelay));

        if (!IsCurrentlyPaused && !IsHueHeld)
        {
            CurrentHue = (CurrentHue + frameTime / Period * 360) % 360;
        }

        var (saturation, value) = GetSaturationAndValue(CurrentMode);
        target.ClearColor = Color4.FromHsv(new OpenTK.Mathematics.Vector4(CurrentHue / 360, saturation, value, 1f));
        target.BindAndClear();
        PaintedFrames++;
    }

    protected override void DisposeGraphics()
    {
        base.DisposeGraphics();
        RendererContext.FileLoader.Dispose();
    }
}
#endif
