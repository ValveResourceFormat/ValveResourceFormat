using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Open panel. Disposing adds the splitter beside the content. Always write <c>using (ui.Panel(...))</c> with braces.</summary>
public readonly ref struct PanelScope
{
    private readonly Ui Ui;
    private readonly Scope Content;
    private readonly SplitControl.SidePanel Panel;
    private readonly string Name;
    private readonly string File;
    private readonly int Line;

    internal PanelScope(Ui ui, Scope content, SplitControl.SidePanel panel, string name, string file, int line)
    {
        Ui = ui;
        Content = content;
        Panel = panel;
        Name = name;
        File = file;
        Line = line;
    }

    public void Dispose()
    {
        Content.Dispose();
        SplitControl.AddSplitter(Ui, Panel, Name, File, Line);
    }
}
