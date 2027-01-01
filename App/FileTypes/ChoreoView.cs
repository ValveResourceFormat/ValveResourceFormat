using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.Serialization.KeyValues;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Syntax;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Table of the scenes in a list, and the text of the selected one beside it.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="sceneList">List of scenes, which is the first row.</param>
internal sealed class ChoreoView(Tab tab, ChoreoSceneFileData sceneList) : View(tab)
{
    private static readonly TableColumn<ChoreoItem>[] Columns =
    [
        new("Name", static (item, ref text) => text.AppendLiteral(item.Name)),
        new("Version", static (item, ref text) => text.AppendFormatted(item.Version))
        {
            UsualText = "00",
            Comparison = static (first, second) => first.Version.CompareTo(second.Version),
        },
        new("Duration (s)", static (item, ref text) => AppendSeconds(ref text, item.Scene?.Duration))
        {
            UsualText = "000.000",
            Comparison = static (first, second) => Nullable.Compare(first.Scene?.Duration, second.Scene?.Duration),
        },
        new("Sound duration (s)", static (item, ref text) => AppendSeconds(ref text, item.Scene?.SoundDuration))
        {
            UsualText = "000.000",
            Comparison = static (first, second) => Nullable.Compare(first.Scene?.SoundDuration, second.Scene?.SoundDuration),
        },
        new("Has sounds", static (item, ref text) => AppendHasSounds(ref text, item.Scene?.HasSounds))
        {
            UsualText = "Yes",
        },
    ];

    private readonly TableRows<ChoreoItem> Rows = new(tab.Jobs, Columns, selectsSeveral: false);

    private readonly TextPane Text = new(tab, nameof(ChoreoView));

    /// <summary>Selected row, whose text or error shows or loads. Null for none.</summary>
    private ChoreoItem? ShownItem;

    /// <summary>Width of the table in pixels at 100% scale.</summary>
    private float TableWidth = 320;

    private static void AppendSeconds(ref DefaultInterpolatedStringHandler text, int? milliseconds)
    {
        if (milliseconds != null)
        {
            text.AppendFormatted(milliseconds.Value / 1000f, "0.000");
        }
    }

    private static void AppendHasSounds(ref DefaultInterpolatedStringHandler text, bool? hasSounds)
    {
        if (hasSounds != null)
        {
            var answer = hasSounds.Value ? "Yes" : "No";
            text.AppendLiteral(answer);
        }
    }

    public override async Task LoadAsync(Job job)
    {
        var items = await job.Run(CreateItems);
        Rows.Show(items);
        await job.Wait(Rows.Sorted);
    }

    private ChoreoItem[] CreateItems()
    {
        var scenes = sceneList.Scenes;
        var items = new ChoreoItem[scenes.Length + 1];
        var listName = Path.ChangeExtension(Path.GetFileName(Tab.Context!.FileName), ".vcdlist");
        items[0] = new ChoreoItem(listName, sceneList.Version, null);

        for (var i = 0; i < scenes.Length; i++)
        {
            items[i + 1] = new ChoreoItem(scenes[i].Name ?? string.Empty, scenes[i].Version, scenes[i]);
        }

        return items;
    }

    public override void Build(Ui ui)
    {
        using (ui.Split())
        {
            using (ui.Panel("Scenes", ref TableWidth))
            {
                ui.NextIsMain();
                var result = ui.Table("Scenes", Rows);

                if (result.Action != RowAction.None && Rows.SelectedItem != ShownItem)
                {
                    Show(Rows.SelectedItem);
                }
            }

            using (ui.SplitRest())
            {
                Text.Build(ui);
            }
        }
    }

    private void Show(ChoreoItem? item)
    {
        ShownItem = item;

        if (item == null)
        {
            Text.Clear();
        }
        else
        {
            Text.Show(item.Name, token => CreateDocument(item, token));
        }
    }

    private TextDocument CreateDocument(ChoreoItem item, CancellationToken cancellationToken)
    {
        if (item.Scene == null)
        {
            return new TextDocument(new TextBlock(CreateNames().AsMemory(), cancellationToken: cancellationToken));
        }

        var text = item.Scene.ToKeyValues().ToKV3String();
        return new TextDocument(new TextBlock(text.AsMemory(), SyntaxLanguage.KeyValues, cancellationToken));
    }

    /// <summary>Joins the names of all scenes to one line each, with an empty last line.</summary>
    private string CreateNames()
    {
        var names = new StringBuilder();

        foreach (var scene in sceneList.Scenes)
        {
            names.AppendLine(scene.Name);
        }

        return names.ToString();
    }
}
