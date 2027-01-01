using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Export;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Syntax;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Tree of a shader, and the text of the selected row beside it.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="shader">Shader to show, which stays open longer than the view.</param>
internal sealed class ShaderView(Tab tab, CompiledShader shader) : View(tab)
{
    private readonly ShaderTree Tree = new(shader.Root, shader.OpenedProgram, tab.Context!.DisplayPath);

    private readonly TextPane Text = new(tab, nameof(CompiledShader));

    /// <summary>Row whose text or error shows, or loads.</summary>
    private ShaderItem ShownItem = shader.Root;

    /// <summary>Width of the tree in pixels at 100% scale.</summary>
    private float TreeWidth = 320;

    public override Task LoadAsync(Job job)
        => ShownItem.Content == null ? Task.CompletedTask : Text.LoadAsync(job, ShownItem.Text, token => CreateDocument(ShownItem, token));

    private TextDocument CreateDocument(ShaderItem item, CancellationToken cancellationToken)
    {
        var text = shader.CreateText(item, cancellationToken);
        return new TextDocument(new TextBlock(text.AsMemory(), SyntaxLanguage.Shader, cancellationToken));
    }

    public override void Build(Ui ui)
    {
        using (ui.Split())
        {
            using (ui.Panel("Shader files", ref TreeWidth))
            {
                BuildTree(ui);
            }

            using (ui.SplitRest())
            {
                Text.Build(ui);
            }
        }
    }

    private void BuildTree(Ui ui)
    {
        ui.NextIsMain();
        var result = ui.Tree("Shader files", Tree, isSoft: true);

        if (result is { Action: RowAction.Selected or RowAction.Folded, Item: { } item } && item != ShownItem)
        {
            Show(item);
        }

        if (result.Menu is { } menu)
        {
            BuildMenu(ui, menu.Item);
        }
    }

    private void Show(ShaderItem item)
    {
        ShownItem = item;

        if (item.Content == null)
        {
            Text.Clear();
        }
        else
        {
            Text.Show(item.Text, token => CreateDocument(item, token));
        }
    }

    private void BuildMenu(Ui ui, ShaderItem item)
    {
        using (ui.ContextMenu())
        {
            if (ui.MenuItem("Export bytecode", AppIcons.Icons["Export"]))
            {
                StartExport((VfxShaderFile)item.Content!);
            }
        }
    }

    // Apart from the menu, where the callback would allocate in each build
    private void StartExport(VfxShaderFile file) => Tab.Jobs.Start("Export bytecode", job => ExportBytecodeAsync(file, job));

    private async Task ExportBytecodeAsync(VfxShaderFile file, Job job)
    {
        var combo = file.ParentCombo;
        Debug.Assert(combo.ParentProgramData != null);

        var extension = file.SourceType == "VULKAN" ? "spv" : file.SourceType.ToLowerInvariant();
        var name = string.Create(CultureInfo.InvariantCulture, $"{combo.ParentProgramData.ShaderName}_{combo.StaticComboId:x08}_{file.ShaderFileId:x02}.{extension}");
        FileType[] types = [new($"{file.SourceType} bytecode (*.{extension})", extension), FileType.All];

        if (await AppFileDialogs.SaveFile(Tab.App, job, "Export bytecode", name, types) is not { } chosen)
        {
            return;
        }

        var context = Tab.Context!;
        ExportFile.StartTask(Tab.App, context, new FileToExport(name, context.DisplayPath, null, ExportFormat.AsIs, chosen.Path, file.Bytecode));
    }
}
