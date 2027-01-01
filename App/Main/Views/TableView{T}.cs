using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Main;

/// <summary>View that shows values to read and copy in a table over the whole tab.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="items">Item of each row.</param>
/// <param name="columns">Columns from left to right.</param>
internal sealed class TableView<T>(Tab tab, T[] items, TableColumn<T>[] columns) : View(tab) where T : notnull
{
    private readonly TableRows<T> Rows = new(tab.Jobs, columns, isForReading: true);

    public override Task LoadAsync(Job job)
    {
        Rows.Show(items);
        return job.Wait(Rows.Sorted);
    }

    public override void Build(Ui ui)
    {
        ui.NextIsMain();
        ui.Table("Table", Rows);
    }
}
