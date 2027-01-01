namespace ValveResourceFormat.App.Viewers;

/// <summary>
/// Zoom and place of flat content in a view, such as a texture. Steps glide to their end, and a drag follows at once.
/// Viewer thread only.
/// </summary>
/// <param name="canGlide">Function that returns whether a step glides. Called for each step.</param>
internal sealed class PanZoom(Func<bool> canGlide)
{
    /// <summary>Duration of a glide in seconds.</summary>
    private const float GlideTime = 0.4f;

    /// <summary>Factor of the zoom for each notch of the wheel.</summary>
    private const float ZoomStep = 1.25f;

    /// <summary>Size of the content in pixels at a zoom of 1.</summary>
    public Vector2 ContentSize { get; private set; }

    /// <summary>Size of the view in pixels.</summary>
    private Vector2 ViewSize;

    private float SmallestZoom;
    private float LargestZoom;

    /// <summary>Zoom at the end of the glide. 1 shows a pixel of the content on each pixel of the display.</summary>
    public float Zoom { get; private set; } = 1f;

    /// <summary>Place of the view over the content at the end of the glide, in pixels from the upper left corner.</summary>
    private Vector2 Position;

    /// <summary>Value of <see cref="Shown"/> before the last step.</summary>
    private (float Zoom, Vector2 Position) Start;

    /// <summary>Time since the start of the glide in seconds, or <see cref="GlideTime"/> without one.</summary>
    private float GlideElapsed = GlideTime;

    /// <summary>Speed of the view over the content, in pixels per second.</summary>
    private Vector2 Velocity;

    /// <summary>Whether the user has moved content that fits into the view. Otherwise it stays in the middle.</summary>
    private bool IsMoved;

    /// <summary>Whether the whole content fits into the view, also when its fitted size is off by a rounding error.</summary>
    private bool Fits
    {
        get
        {
            var size = Vector2.Round(ContentSize * Zoom);
            return size.X <= ViewSize.X && size.Y <= ViewSize.Y;
        }
    }

    /// <summary>Limit of <see cref="Position"/> opposite to zero. Negative where the content is smaller than the view.</summary>
    private Vector2 FarLimit => ContentSize * Zoom - ViewSize;

    private bool IsGliding => GlideElapsed < GlideTime;

    /// <summary>Whether <see cref="Shown"/> changes with the time.</summary>
    public bool IsChanging => IsGliding || Velocity != Vector2.Zero;

    /// <summary>Zoom and position to draw. The position is a whole pixel, except during a glide.</summary>
    public (float Zoom, Vector2 Position) Shown
    {
        get
        {
            var end = Vector2.Round(Position);

            if (!IsGliding)
            {
                return (Zoom, end);
            }

            var progress = 1f - MathF.Pow(1f - GlideElapsed / GlideTime, 5f);
            return (float.Lerp(Start.Zoom, Zoom, progress), Vector2.Lerp(Start.Position, end, progress));
        }
    }

    /// <summary>Sets the content. Call <see cref="Fit"/> once the size of the view is known.</summary>
    /// <param name="size">Size in pixels at a zoom of 1.</param>
    /// <param name="smallestZoom">Limit for <see cref="ZoomBy"/>.</param>
    /// <param name="largestZoom">Limit for <see cref="ZoomBy"/>.</param>
    public void SetContent(Vector2 size, float smallestZoom, float largestZoom)
    {
        ContentSize = size;
        SmallestZoom = smallestZoom;
        LargestZoom = largestZoom;
    }

    /// <summary>Glides to content of another size. The zoom stays.</summary>
    /// <param name="size">Size in pixels at a zoom of 1.</param>
    /// <param name="smallestZoom">Limit for <see cref="ZoomBy"/>.</param>
    /// <param name="largestZoom">Limit for <see cref="ZoomBy"/>.</param>
    /// <param name="shift">Distance of the view over the content in pixels at a zoom of 1, positive to the right and down.</param>
    public void ChangeContent(Vector2 size, float smallestZoom, float largestZoom, Vector2 shift)
    {
        BeginGlide();
        SetContent(size, smallestZoom, largestZoom);
        Position += shift * Zoom;
        LimitPosition();
    }

    /// <summary>Gives the content more or fewer pixels at once, such as for another scale of the display. The upper left corner stays.</summary>
    /// <param name="factor">New size divided by the old one.</param>
    public void Scale(float factor)
    {
        if (factor == 1f)
        {
            return;
        }

        ContentSize *= factor;
        Position *= factor;
        EndGlide();
        LimitPosition();
    }

    /// <summary>Changes the size of the view at once. The zoom stays, and so does the upper left corner of content that is moved or doesn't fit.</summary>
    public void Resize(Vector2 viewSize)
    {
        if (viewSize == ViewSize)
        {
            return;
        }

        ViewSize = viewSize;
        EndGlide();
        LimitPosition();
    }

    /// <summary>Shows all of the content in the middle at once, at a zoom of 1 if that fits. Tiny content gets the smallest zoom.</summary>
    /// <param name="fillsView">Whether content that fits is enlarged as far as the view allows.</param>
    public void Fit(bool fillsView = false)
    {
        var fitting = ViewSize / ContentSize;
        var largestFitting = Math.Min(fitting.X, fitting.Y);

        var zoom = fillsView || largestFitting < 1f ? largestFitting : Math.Max(1f, SmallestZoom);

        ShowAll(zoom);
    }

    /// <summary>Shows the middle of the content in the middle of the view at once.</summary>
    /// <param name="zoom">Zoom at which the whole content fits.</param>
    public void ShowAll(float zoom)
    {
        Zoom = zoom;
        IsMoved = false;
        EndGlide();
        LimitPosition();
    }

    /// <summary>Glides to a zoom of 1, around the middle of the view. Content that fits goes back to the middle.</summary>
    public void Reset()
    {
        IsMoved = false;
        ZoomTo(1f, ViewSize / 2f);
    }

    /// <summary>Zooms in steps within the limits.</summary>
    /// <param name="steps">Number of steps, negative to zoom out.</param>
    /// <param name="point">Pixel of the view that keeps the content below it, or null for the middle.</param>
    public void ZoomBy(int steps, Vector2? point = null)
    {
        var zoom = Math.Clamp(Zoom * MathF.Pow(ZoomStep, steps), SmallestZoom, LargestZoom);

        if (zoom != Zoom)
        {
            ZoomTo(zoom, point ?? ViewSize / 2f);
        }
    }

    private void ZoomTo(float zoom, Vector2 point)
    {
        BeginGlide();

        Zoom = zoom;
        Position = (point + Start.Position) / Start.Zoom * zoom - point;
        LimitPosition();
    }

    /// <summary>Glides the view over the content.</summary>
    /// <param name="distance">Distance in pixels, positive to the right and down.</param>
    public void PanBy(Vector2 distance)
    {
        BeginGlide();
        Pan(distance);
    }

    /// <summary>Moves the content with the pointer, and ends a glide where it is.</summary>
    /// <param name="distance">Movement of the pointer in pixels.</param>
    public void Drag(Vector2 distance)
    {
        if (IsGliding)
        {
            (Zoom, Position) = Shown;
            EndGlide();
        }

        Pan(-distance);
    }

    /// <summary>Moves the view from now on, until the next call. The start is soft.</summary>
    /// <param name="velocity">Speed in pixels per second, or zero to stop at once.</param>
    public void SetVelocity(Vector2 velocity)
    {
        if (Velocity == Vector2.Zero && velocity != Vector2.Zero)
        {
            BeginGlide();
        }

        Velocity = velocity;
    }

    /// <summary>Lets time pass.</summary>
    /// <param name="time">Time in seconds.</param>
    public void Update(float time)
    {
        GlideElapsed = Math.Min(GlideElapsed + time, GlideTime);

        if (Velocity != Vector2.Zero)
        {
            Pan(Velocity * time);
        }
    }

    private void BeginGlide()
    {
        Start = Shown;
        GlideElapsed = canGlide() ? 0f : GlideTime;
    }

    /// <summary>Shows the end of the glide.</summary>
    public void EndGlide() => GlideElapsed = GlideTime;

    private void Pan(Vector2 distance)
    {
        // A drag can end a glide outside of the limits. The view then only moves back towards them.
        var smallest = Vector2.Min(Position, Vector2.Min(Vector2.Zero, FarLimit));
        var largest = Vector2.Max(Position, Vector2.Max(Vector2.Zero, FarLimit));

        Position = Vector2.Clamp(Position + distance, smallest, largest);
        IsMoved = Fits;
    }

    /// <summary>Keeps large content over the whole view and small content inside. Centers small content that isn't moved.</summary>
    private void LimitPosition()
    {
        if (Fits && !IsMoved)
        {
            Position = FarLimit / 2f;
            return;
        }

        Position = Vector2.Clamp(Position, Vector2.Min(Vector2.Zero, FarLimit), Vector2.Max(Vector2.Zero, FarLimit));
        IsMoved = Fits;
    }
}
