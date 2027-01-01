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
    /// <param name="openedProgram">Program that is open too, or null for none.</param>
    /// <param name="path">Path of the opened file, for errors.</param>
    public ShaderTree(ShaderItem root, ShaderItem? openedProgram, string path)
    {
        Path = path;

        if (openedProgram != null)
        {
            Open(openedProgram);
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
        VfxShaderFile => AppIcons.ForExtension("ini"),
        _ => AppIcons.Icons["FolderShaders"],
    };

    protected override bool HasMenu(ShaderItem item) => item.Content is VfxShaderFile { Bytecode.Length: > 0 };
}
