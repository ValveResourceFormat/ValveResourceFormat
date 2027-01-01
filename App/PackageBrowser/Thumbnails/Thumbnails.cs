using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Images of the files that the grid of a package shows, made one after another in the background. UI thread only.</summary>
/// <param name="tab">Tab of the package.</param>
internal sealed class Thumbnails(Tab tab)
{
    /// <summary>Thumbnail of a file, which can have failed.</summary>
    /// <param name="typeName">Extension of the file when the image was made.</param>
    /// <param name="image">Image, or null for a file that can't be drawn.</param>
    private sealed class Thumbnail(string typeName, Image? image)
    {
        public string TypeName => typeName;

        public Image? Image => image;

        /// <summary>Value of <see cref="BuildCount"/> when the file was last visible.</summary>
        public long LastShown { get; set; }
    }

    /// <summary>Largest size of all images together in bytes. Far more than a display can show at once.</summary>
    private const long LargestByteCount = 256 * 1024 * 1024;

    /// <summary>Thumbnails in the current <see cref="Size"/>. The entry is the key, because recovered files can share a path.</summary>
    private readonly Dictionary<PackageEntry, Thumbnail> Made = [];

    /// <summary>Visible items of the grid in reading order. Empty while the list shows.</summary>
    private readonly List<PackageItem> Visible = [];

    /// <summary>Width and height of the images in pixels.</summary>
    private int Size;

    /// <summary>Size of all images in <see cref="Made"/> in bytes.</summary>
    private long ByteCount;

    /// <summary>Number of calls of <see cref="Update"/>.</summary>
    private long BuildCount;

    /// <summary>Newest job that makes the missing images, or null before the first one.</summary>
    private Job? Making;

    /// <summary>File whose image is being made, or null.</summary>
    private PackageEntry? Current;

    /// <summary>Stops the work on <see cref="Current"/>, and <see cref="Making"/> goes on with the next file. Null without one.</summary>
    private CancellationTokenSource? Stopping;

    /// <summary>Finds the finished image of a file, or returns null.</summary>
    public Image? Find(PackageEntry file) => Made.GetValueOrDefault(file)?.Image;

    /// <summary>Takes the visible files over from the grid, and makes their missing images. Call in each build of the grid.</summary>
    /// <param name="files">Rows of the grid.</param>
    /// <param name="size">Width and height of the icons in pixels.</param>
    public void Update(PackageFiles files, int size)
    {
        if (size != Size)
        {
            Stop();
            Made.Clear();
            ByteCount = 0;
            Size = size;
        }

        BuildCount++;
        Visible.Clear();
        files.AddShownItems(Visible);

        var isCurrentVisible = false;

        foreach (var item in Visible)
        {
            if (item.File == null)
            {
                continue;
            }

            isCurrentVisible |= item.File == Current;

            if (Made.TryGetValue(item.File, out var thumbnail))
            {
                thumbnail.LastShown = BuildCount;
            }
        }

        if (!isCurrentVisible)
        {
            StopCurrent();
        }

        if (Making is null or { Ended.IsCompleted: true } && FindMissing() != null)
        {
            Making = tab.Jobs.Start("Make thumbnails", MakeMissingAsync);
        }
    }

    /// <summary>Makes no more images until the next <see cref="Update"/>. The finished ones stay.</summary>
    public void Stop()
    {
        Visible.Clear();
        StopCurrent();
    }

    private void StopCurrent() => Stopping?.CancelAsync();

    /// <summary>Forgets the images of files that were replaced or removed, or have another type after a rename.</summary>
    /// <param name="replaced">New file for each replaced one.</param>
    /// <param name="removed">Files that the package doesn't have any more.</param>
    public void FollowChange(Dictionary<PackageEntry, PackageEntry> replaced, HashSet<PackageEntry> removed)
    {
        // The current and the visible files can be among them. The next build of the grid goes on with the new ones.
        Stop();

        foreach (var (file, thumbnail) in Made)
        {
            if (replaced.ContainsKey(file) || removed.Contains(file) || file.TypeName != thumbnail.TypeName)
            {
                Forget(file, thumbnail);
            }
        }
    }

    private async Task MakeMissingAsync(Job job)
    {
        using var context = tab.Context!.CreateChild();

        while (FindMissing() is { } file)
        {
            await MakeAsync(file, context, job);
        }
    }

    /// <summary>Makes the image of a file, unless <see cref="StopCurrent"/> is called meanwhile.</summary>
    private async Task MakeAsync(PackageEntry file, VrfGuiContext context, Job job)
    {
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(job.Token);
        var token = stopping.Token;
        var size = Size;
        Current = file;
        Stopping = stopping;

        try
        {
            var image = await job.RunLong(() => Create(file, context, size, token));

            if (!token.IsCancellationRequested)
            {
                Add(file, image);
            }
        }
        finally
        {
            Current = null;
            Stopping = null;
        }
    }

    /// <summary>Finds the first visible file whose image is missing, or returns null.</summary>
    private PackageEntry? FindMissing()
    {
        foreach (var item in Visible)
        {
            if (item.File != null && ThumbnailFactory.IsSupported(item.File.TypeName) && !Made.ContainsKey(item.File))
            {
                return item.File;
            }
        }

        return null;
    }

    /// <summary>Reads a file and draws the content. Runs in the background, and logs an error.</summary>
    /// <returns>Null for a file that can't be drawn, and after a cancel.</returns>
    private static Image? Create(PackageEntry file, VrfGuiContext context, int size, CancellationToken cancellationToken)
    {
        var (path, typeName) = context.GetPathAndType(file);

        try
        {
            using var resource = new Resource { FileName = path };
            resource.Read(context.CurrentPackage!.GetMemoryMappedStreamIfPossible(file));
            cancellationToken.ThrowIfCancellationRequested();

            return ThumbnailFactory.Create(resource, typeName, size, cancellationToken);
        }
        catch (Exception e)
        {
            // A cancelled file is not needed any more, so no error counts
            if (!cancellationToken.IsCancellationRequested)
            {
                Log.Error(nameof(Thumbnails), $"Failed to render thumbnail for \"{path}\" in \"{context.FileName}\": {e.Message}");
            }

            return null;
        }
    }

    private void Add(PackageEntry file, Image? image)
    {
        Made.Add(file, new Thumbnail(file.TypeName, image) { LastShown = BuildCount });
        ByteCount += GetByteCount(image);

        // All images have the same size, so one makes room for one
        if (ByteCount > LargestByteCount)
        {
            // Failed files stay, or they would fail again
            var (oldest, thumbnail) = Made.Where(static made => made.Value.Image != null).MinBy(static made => made.Value.LastShown);
            Forget(oldest, thumbnail);
        }
    }

    private void Forget(PackageEntry file, Thumbnail thumbnail)
    {
        Made.Remove(file);
        ByteCount -= GetByteCount(thumbnail.Image);
    }

    private static int GetByteCount(Image? image) => image?.Pixels.Length ?? 0;
}
