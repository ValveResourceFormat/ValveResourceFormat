using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>View with the picture of a <see cref="GLMaterialViewer"/>.</summary>
internal sealed class MaterialView : SingleNodeView<GLMaterialViewer>
{
    private static readonly KeyHint[] Hints =
    [
        new("Drag", "Orbit", AppIcons.Icons["Keys.MouseLeft"]),
        new("Right drag", "Pan", AppIcons.Icons["Keys.MouseRight"]),
        new("Scroll", "Zoom", AppIcons.Icons["Keys.MouseScroll"]),
        new("Ctrl+Drag", "Adjust sun", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.MouseLeft"]),
        new("F11", "Fullscreen", AppIcons.Icons["Keys.F11"]),
        new("Ctrl+C", "Screenshot", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.C"]),
    ];

    public override KeyHint[] KeyHints => Hints;

    /// <param name="tab">Tab that owns the view.</param>
    /// <param name="viewer">Viewer that draws the picture, not started yet.</param>
    public MaterialView(Tab tab, GLMaterialViewer viewer) : base(tab, viewer)
    {
        if (tab.PreviewedIn == null)
        {
            // Room for up to four fields beside a name
            SidebarWidth = 450;
        }
    }

    protected override void BuildSidebar(Ui ui)
    {
        using (ui.PropertyRows())
        {
            using (ui.PropertyRow("Render Color", isNameAtEnd: true))
            {
                if (ui.ColorButton("", Viewer.RenderColor.Value))
                {
                    Tab.Jobs.Start("Pick color", PickColorAsync);
                }
            }

            using (ui.PropertyRow("Render Mesh", isNameAtEnd: true))
            {
                ui.Dropdown("", Viewer.ShownObject, Viewer.ObjectNames);
            }
        }

        BuildDisplay(ui, hasGrid: false);
        BuildDebug(ui);
    }

    private async Task PickColorAsync(Job job)
    {
        await new ColorPickerDialog(Tab.App, Window, Viewer.RenderColor.Value, Viewer.RenderColor.Set).Ask(Window.Content, job);
    }
}
