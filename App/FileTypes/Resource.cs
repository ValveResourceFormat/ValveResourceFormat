using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveKeyValue;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.Blocks;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Syntax;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Viewer for a compiled file, with an inner tab for each kind of block.</summary>
/// <param name="vrfGuiContext">Context of the file.</param>
/// <param name="file">Content of the file, which stays open, because some blocks are read when they first show.</param>
internal sealed class Resource(VrfGuiContext vrfGuiContext, ValveResourceFormat.Resource file) : IViewer
{
    /// <summary>Blocks of each type, at the place of the first one. Reads the blocks that are left, before the UI thread needs them.</summary>
    private readonly IGrouping<BlockType, Block>[] BlocksByType = [.. file.Blocks.GroupBy(static block => block.Type)];

    public static bool IsAccepted(ushort magicResourceVersion)
    {
        return magicResourceVersion == ValveResourceFormat.Resource.KnownHeaderVersion;
    }

    /// <summary>Reads the file. Mounts the game of a file on disk before, or that of the resource if no game was found.</summary>
    /// <param name="vrfGuiContext">Context of the file.</param>
    /// <param name="cancellationToken">Token that stops the load.</param>
    public static Resource Load(VrfGuiContext vrfGuiContext, CancellationToken cancellationToken)
    {
        vrfGuiContext.MountGameAndSearchPaths(cancellationToken);

#pragma warning disable CA2000 // The viewer closes the resource, which closes the stream
        var file = new ValveResourceFormat.Resource { FileName = vrfGuiContext.FileName };

        try
        {
            file.Read(vrfGuiContext.OpenFile());
#pragma warning restore CA2000
            vrfGuiContext.FindGameFromResource(file);
            return new Resource(vrfGuiContext, file);
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    public View CreateView(Tab tab)
    {
        var view = new InnerTabsView(tab);

        AddViewerTab(tab, view);

        // TODO: Add the reconstructed files behind the blocks
        AddBlockTabs(view);
        return view;
    }

    private void AddViewerTab(Tab tab, InnerTabsView view)
    {
        // TODO: Add the viewers for the other types of files
        if (file.ResourceType == ResourceType.Map || file.DataBlock is World)
        {
            view.AddViewer("MAP", () => new WorldView(tab, new GLWorldViewer(tab.CreateViewerSetup(), file)));
        }
        else if (file.DataBlock is WorldNode)
        {
            view.AddViewer("WORLD NODE", () => new WorldView(tab, new GLWorldViewer(tab.CreateViewerSetup(), file)));
        }
    }

    private void AddBlockTabs(InnerTabsView view)
    {
        // The viewer shows first, also with an error
        var hasViewer = view.Selected != null;

        foreach (var blocks in BlocksByType)
        {
            var block = blocks.First();
            var count = blocks.Count();

            // Models repeat their per mesh blocks, so these get a single tab listing them all
            if (count > 1)
            {
                // TODO: List the blocks beside the selected one
                view.AddContent($"{block.Type} ({count})", static _ => throw CreateMissingError());
                continue;
            }

            if (block.Type == BlockType.RERL)
            {
                // TODO: Show the references as a tree
                view.AddContent("References", static _ => throw CreateMissingError());
                continue;
            }

            // TODO: Show the structs and enums of NTRO as tables in tabs before the block
            var blockTab = view.AddContent(block.Type.ToString(), cancellationToken => GetBlockContent(block, cancellationToken));

            if (block.Type == BlockType.DATA && !hasViewer)
            {
                view.Select(blockTab, movesFocus: false);
            }
        }
    }

    /// <summary>Creates the error of a tab whose content has no control yet.</summary>
    private static NotSupportedException CreateMissingError() => new("This part of the file can't be shown yet.");

    private ViewerContent GetBlockContent(Block block, CancellationToken cancellationToken)
    {
        // Mesh buffers are compressed binary blobs whose layout is described in CTRL
        if (block.Type is BlockType.MVTX or BlockType.MIDX or BlockType.MADJ or BlockType.MSLT)
        {
            return GetBytesContent(block, cancellationToken);
        }

        try
        {
            return new ViewerContent.Text(new TextDocument(CreateText(block, cancellationToken)));
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            Log.Error(nameof(Resource), $"Failed to show the {block.Type} block of \"{vrfGuiContext.DisplayPath}\" as text, showing bytes instead: {e}");
            return GetBytesContent(block, cancellationToken);
        }
    }

    /// <summary>Reads the bytes of a block, and decodes bytes that count as text.</summary>
    private ViewerContent GetBytesContent(Block block, CancellationToken cancellationToken)
    {
        Debug.Assert(file.Reader != null);

        byte[] input;

        lock (file.ReaderLock)
        {
            file.Reader.BaseStream.Position = block.Offset;
            input = file.Reader.ReadBytes((int)block.Size);
        }

        if (TextDecoder.CreateDocument(input, cancellationToken) is { } document)
        {
            return new ViewerContent.Text(document);
        }

        return new ViewerContent.HexDump(input);
    }

    private static TextBlock CreateText(Block block, CancellationToken cancellationToken)
    {
        if (GetKeyValues(block) is { } document)
        {
            var (text, sourceMap) = KVSerializer.Create(KVSerializationFormat.KeyValues3Text).SerializeWithSourceMap(document);
            return new TextBlock(text.AsMemory(), KeyValuesTokens.Create(sourceMap), SyntaxLanguage.KeyValues, cancellationToken);
        }

        return new TextBlock(block.ToString().AsMemory(), SyntaxLanguage.KeyValues, cancellationToken);
    }

    private static KVDocument? GetKeyValues(Block block) => block switch
    {
        BinaryKV3 kv3 => kv3.Data,
        KeyValuesOrNTRO keyValues => new KVDocument(null, null, keyValues.Data),
        NTRO ntro => new KVDocument(null, null, ntro.Output),
        ResourceEditInfo2 editInfo => editInfo.Data,
        _ => null,
    };

    public ValueTask DisposeAsync()
    {
        file.Dispose();
        return ValueTask.CompletedTask;
    }
}
