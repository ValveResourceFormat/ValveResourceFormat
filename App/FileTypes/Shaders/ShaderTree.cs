using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Programs, static combos and shader files below one row for the shader.</summary>
internal sealed class ShaderTree : TreeRows<ShaderItem>
{
    /// <summary>Path of the opened file, for errors.</summary>
    private readonly string Path;

    /// <param name="root">Top row, which is selected and open.</param>
    /// <param name="openItems">Rows further below that are open too.</param>
    /// <param name="path">Path of the opened file, for errors.</param>
    public ShaderTree(ShaderItem root, ShaderItem[] openItems, string path)
    {
        Path = path;

        foreach (var item in openItems)
        {
            Open(item);
        }

        SetRoot(root);
    }

    protected override bool HasChildren(ShaderItem item) => item.Children.Length > 0;

    protected override ReadOnlySpan<ShaderItem> GetChildren(ShaderItem item) => item.Children;

    protected override bool NeedsLoad(ShaderItem item) => item.IsPacked;

    protected override async Task LoadChildrenAsync(Job job, ShaderItem item)
    {
        try
        {
            await job.RunLong(() =>
            {
                item.Unpack();
            });
        }
        catch (Exception e) when (!job.IsCancelled)
        {
            // The text of the selected row fails in the same way, and logs the error
            if (item != SelectedItem)
            {
                Log.Error(nameof(CompiledShader), $"Failed to display \"{item.Text} in {Path}\": {e}");
            }
        }
    }

    protected override void AppendItemText(ShaderItem item, ref DefaultInterpolatedStringHandler text) => text.AppendLiteral(item.Text);

    protected override string? GetItemTooltip(ShaderItem item) => item.Tooltip;

    protected override Icon GetItemIcon(ShaderItem item) => item.Content switch
    {
        VfxProgramData => AppIcons.ForExtension("vcs"),
        VfxStaticComboVcsEntry => AppIcons.ForExtension("pdi"),
        VfxShaderFile => AppIcons.ForExtension(item.IsOfMaterial ? "vmat" : "ini"),
        _ => AppIcons.Icons["FolderShaders"],
    };

    // The files of a game that are not in a package have their full path as the name
    protected override bool IsPath(ShaderItem item) => System.IO.Path.IsPathFullyQualified(item.Text);

    protected override bool HasMenu(ShaderItem item) => item.Content is VfxShaderFile { Bytecode.Length: > 0 };
}
