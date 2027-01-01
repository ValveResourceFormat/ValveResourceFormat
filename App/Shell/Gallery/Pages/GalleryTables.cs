#if DEBUG
using System.Linq;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Tables with rows to select, and with values to read.</summary>
internal sealed class GalleryTables : GalleryPage
{
    private static readonly Dictionary<string, string> Values = new()
    {
        ["model"] = "materials/de_inferno/brick/inferno_brick_01.vmat_c",
        ["origin"] = "[ 1436.0, 1074.891235, -8.0 ]",
        ["vertices"] = string.Join(", ", Enumerable.Range(1000, 200)),
        ["object"] = "{\n\tname = \"door\"\n\topen = true\n}",
        ["empty"] = "",
    };

    private static readonly TableColumn<string>[] ValueColumns =
    [
        new("Name", static (item, ref text) => text.AppendLiteral(item)) { UsualText = "vertices" },
        new("Value", static (item, ref text) => text.AppendLiteral(Values[item])) { IsLink = true },
        TableColumn.CreateButton<string>("Press"),
    ];

    private readonly NumberTableRows Rows;
    private readonly NumberTableRows ShortRows;
    private readonly NumberTableRows DisabledRows;
    private readonly NumberTableRows NarrowRows;
    private readonly NumberTableRows NoRows;
    private readonly TableRows<string> ValueRows;

    private bool AreButtonsDisabled;

    /// <summary>Last opened or pressed row of the table with values.</summary>
    private string LastValue = "Double click a value";

    /// <summary>Number of rows in the short table.</summary>
    private int ShortCount = 2;

    public GalleryTables(Tab tab) : base(tab, "Tables")
    {
        Rows = new NumberTableRows(tab.Jobs, count: 200);
        ShortRows = new NumberTableRows(tab.Jobs, ShortCount, selectsSeveral: false, hasMenu: true);
        DisabledRows = new NumberTableRows(tab.Jobs, count: 20);
        NarrowRows = new NumberTableRows(tab.Jobs, count: 20);
        NoRows = new NumberTableRows(tab.Jobs, count: 0);
        ValueRows = new TableRows<string>(tab.Jobs, ValueColumns, isForReading: true);
        ValueRows.Show([.. Values.Keys]);
    }

    protected override void Build(Ui ui)
    {
        using (ui.Group("Rows to select"))
        using (ui.Area(ListHeight))
        {
            ui.Table("Table", Rows, hasStripes: true);
        }

        using (ui.Group("One selected row, and a menu on empty space"))
        using (ui.Area(ListHeight))
        {
            if (ui.Table("Short table", ShortRows).Menu != null)
            {
                BuildMenu(ui);
            }
        }

        using (ui.Group("Values to read, with links and buttons"))
        {
            BuildValues(ui);
        }

        using (ui.Group("Disabled table"))
        using (ui.Disable(true))
        using (ui.Area(ListHeight))
        {
            ui.Table("Disabled table", DisabledRows);
        }

        using (ui.Group("Narrow table, which hides a column"))
        {
            ui.NextMaxWidth(GalleryState.Width);

            using (ui.Area(ListHeight))
            {
                ui.Table("Narrow table", NarrowRows);
            }
        }

        using (ui.Group("Table without rows"))
        using (ui.Area(ListHeight))
        {
            ui.Table("Empty table", NoRows);
        }
    }

    private void BuildValues(Ui ui)
    {
        using (ui.Area(ListHeight))
        {
            var disabledReason = AreButtonsDisabled ? "The buttons are disabled." : null;
            var result = ui.Table("Values", ValueRows, isCode: true, buttonsDisabledReason: disabledReason);

            if (result.Action is RowAction.Opened or RowAction.Pressed)
            {
                LastValue = $"{result.Action}: {result.Item}";
            }
        }

        ui.Checkbox("Disable the buttons", ref AreButtonsDisabled);
        ui.Label(LastValue);
    }

    private void BuildMenu(Ui ui)
    {
        using (ui.ContextMenu())
        {
            if (ui.MenuItem("Add row"))
            {
                ShortCount++;
                ShortRows.Show([.. Enumerable.Range(1, ShortCount)]);
            }
        }
    }
}
#endif
