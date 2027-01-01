using System.Drawing;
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
        new("Drag", "Orbit", AppIcons.Icons["Keys.MouseLeftDrag"]),
        new("Right drag", "Pan", AppIcons.Icons["Keys.MouseRight"]),
        new("Scroll", "Zoom", AppIcons.Icons["Keys.MouseScroll"]),
        new("Ctrl+Drag", "Adjust sun", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.MouseLeftDrag"]),
        new("F11", "Fullscreen", AppIcons.Icons["Keys.F11"]),
        new("Ctrl+C", "Screenshot", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.C"]),
    ];

    private readonly Action OpenShader;

    public override KeyHint[] KeyHints => Hints;

    /// <param name="tab">Tab that owns the view.</param>
    /// <param name="viewer">Viewer that draws the picture, not started yet.</param>
    /// <param name="openShader">Callback that shows the shader of the material beside the view.</param>
    public MaterialView(Tab tab, GLMaterialViewer viewer, Action openShader) : base(tab, viewer)
    {
        OpenShader = openShader;

        if (tab.PreviewedIn == null)
        {
            // Room for up to four fields beside a name
            SidebarWidth = 450;
        }
    }

    protected override void BuildSidebar(Ui ui)
    {
        BuildShaderButton(ui);
        ui.SidebarGap();
        BuildObject(ui);
        ui.SidebarGap();

        if (Viewer.Parameters.Length > 0)
        {
            BuildParameters(ui);
            ui.SidebarGap();
        }

        BuildDisplay(ui, hasGrid: false);
        BuildDebug(ui);
    }

    private void BuildShaderButton(Ui ui)
    {
        // A preview has no inner tabs to show the shader in
        using (ui.Disable(Tab.PreviewedIn != null))
        using (ui.Disable(!Viewer.HasShaderFiles, "Shader files not found"))
        {
            if (ui.Button(Viewer.ShaderName))
            {
                OpenShader();
            }
        }
    }

    private void BuildObject(Ui ui)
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
    }

    private void BuildParameters(Ui ui)
    {
        using (ui.PropertyRows())
        {
            foreach (var section in Viewer.Parameters)
            {
                using (ui.Item(section))
                using (ui.PropertySection(section.Title, isTitleAtEnd: true))
                {
                    foreach (var parameter in section.Parameters)
                    {
                        using (ui.Item(parameter))
                        using (ui.Disable(!parameter.IsEnabled))
                        using (ui.PropertyRow(parameter.Name, isNameAtEnd: true))
                        {
                            BuildParameter(ui, parameter);
                        }
                    }
                }
            }
        }
    }

    private void BuildParameter(Ui ui, MaterialParameter parameter)
    {
        switch (parameter)
        {
            case MaterialParameter.Number number:
                ui.SliderWithField("", number.Value, number.Min, number.Max);
                break;

            case MaterialParameter.Integer integer:
                ui.NumberField("", integer.Value, integer.Min, integer.Max);
                break;

            case MaterialParameter.Flag flag:
                ui.Checkbox("", flag.Value, fillsRow: true);
                break;

            case MaterialParameter.Vector vector:
                ui.VectorField(vector.Value, vector.Count);
                break;

            case MaterialParameter.Tint tint:
                if (ui.ColorButton("", MaterialParameter.ToColor(tint.Value.Value)))
                {
                    StartPicking(tint);
                }

                break;
        }
    }

    private async Task PickColorAsync(Job job)
    {
        await new ColorPickerDialog(Tab.App, Window, Viewer.RenderColor.Value, Viewer.RenderColor.Set).Ask(Window.Content, job);
    }

    // Apart from the row, where the callback would allocate in each build
    private void StartPicking(MaterialParameter.Tint tint) => Tab.Jobs.Start("Pick color", job => PickTintAsync(tint, job));

    private async Task PickTintAsync(MaterialParameter.Tint tint, Job job)
    {
        var oldValue = tint.Value.Value;

        void Change(Color color) => tint.Value.Set(new Vector4(MaterialParameter.ToVector(color), oldValue.W));

        var picked = await new ColorPickerDialog(Tab.App, Window, MaterialParameter.ToColor(oldValue), Change).Ask(Window.Content, job);

        // The dialog brings back only the color that the button can show
        if (picked == null && tint.Value.Value != oldValue)
        {
            tint.Value.Set(oldValue);
        }
    }
}
