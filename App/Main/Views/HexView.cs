using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Main;

/// <summary>View that shows bytes in the whole tab.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="bytes">Bytes to show.</param>
internal sealed class HexView(Tab tab, ReadOnlyMemory<byte> bytes) : View(tab)
{
    public override void Build(Ui ui)
    {
        ui.NextIsMain();
        ui.HexView("Hex", bytes);
    }
}
