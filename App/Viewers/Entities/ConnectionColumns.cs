using System.Runtime.CompilerServices;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Columns of the tables with the connections of an entity.</summary>
internal static class ConnectionColumns
{
    private static readonly TableColumn<EntityLump.Connection> Source = new("Source", static (connection, ref text) => text.AppendLiteral(EntityText.GetName(connection.SourceEntity)));

    // AppendFormatted takes null, for the missing texts of a damaged connection
    private static readonly TableColumn<EntityLump.Connection> Output = new("Output", static (connection, ref text) => text.AppendFormatted(connection.OutputName));
    private static readonly TableColumn<EntityLump.Connection> TargetEntity = new("Target Entity", static (connection, ref text) => text.AppendFormatted(connection.TargetName));
    private static readonly TableColumn<EntityLump.Connection> TargetInput = new("Target Input", static (connection, ref text) => text.AppendFormatted(connection.InputName));
    private static readonly TableColumn<EntityLump.Connection> Parameter = new("Parameter", static (connection, ref text) => text.AppendFormatted(connection.OverrideParam));

    private static readonly TableColumn<EntityLump.Connection> Delay = new("Delay", static (connection, ref text) => text.AppendFormatted(connection.Delay))
    {
        UsualText = "0.25",
        Comparison = static (first, second) => first.Delay.CompareTo(second.Delay),
    };

    private static readonly TableColumn<EntityLump.Connection> TimesToFire = new("Times To Fire", AppendTimesToFire) { UsualText = "Only Once" };

    /// <summary>Columns for the connections that an entity fires.</summary>
    public static readonly TableColumn<EntityLump.Connection>[] Outputs = [Output, TargetEntity, TargetInput, Parameter, Delay, TimesToFire];

    /// <summary>Columns for the connections that fire an input of an entity.</summary>
    public static readonly TableColumn<EntityLump.Connection>[] Inputs = [Source, Output, TargetInput, Parameter, Delay, TimesToFire];

    private static void AppendTimesToFire(EntityLump.Connection connection, ref DefaultInterpolatedStringHandler text)
    {
        switch (connection.TimesToFire)
        {
            case 1:
                text.AppendLiteral("Only Once");
                break;

            case > 1:
                text.AppendLiteral("Only ");
                text.AppendFormatted(connection.TimesToFire);
                text.AppendLiteral(" Times");
                break;

            default:
                text.AppendLiteral("Infinite");
                break;
        }
    }
}
