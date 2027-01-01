using System.Globalization;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using static ValveResourceFormat.ResourceTypes.Texture;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Group "Sprite Sheet" in the sidebar of a texture.</summary>
/// <param name="player">Player of the sheet in the viewer.</param>
internal sealed class SpriteGroup(SpritePlayer player)
{
    /// <summary>Names of <see cref="SpriteDisplay"/>.</summary>
    private static readonly string[] DisplayNames = ["Full sheet", "Outline current frame", "Crop to current frame"];

    private readonly string[] SequenceNames = Array.ConvertAll(player.Sheet.Sequences, GetName);

    /// <summary>Gets the id and the number of frames, with the name in between unless it is generated or a number.</summary>
    private static string GetName(SpritesheetData.Sequence sequence)
    {
        var isNumber = uint.TryParse(sequence.Name, CultureInfo.InvariantCulture, out _);
        var name = sequence.IsNamed && !isNumber ? $" {sequence.Name}" : string.Empty;
        var unit = sequence.Frames.Length == 1 ? "frame" : "frames";

        return string.Create(CultureInfo.InvariantCulture, $"#{sequence.Id}{name} ({sequence.Frames.Length} {unit})");
    }

    public void Build(Ui ui)
    {
        using (ui.Group("Sprite Sheet"))
        {
            if (SequenceNames.Length > 1)
            {
                using (ui.Column("Sequence:"))
                {
                    ui.Dropdown("", player.Sequence, SequenceNames);
                }
            }

            var speed = player.Speed.Value;
            var unit = speed.IsInFrames ? "frames/s" : "passes/s";

            using (ui.Column())
            {
                ui.Label($"Frame: {player.Frame.Value + 1} / {player.FrameCount.Value}", hasEqualDigits: true);
                ui.Label($"Rate: {speed.Rate:0.##} {unit}", hasEqualDigits: true);
            }

            using (ui.Column("Display:"))
            {
                ui.Dropdown("", player.Display, DisplayNames);
            }

            ui.Checkbox("Autoplay", player.Autoplays);
            ui.Checkbox("Loop", player.Loops);
            ui.FrameSlider("Sprite Frame", player.Frame, player.FrameCount.Value);
            BuildSpeed(ui);
        }
    }

    private void BuildSpeed(Ui ui)
    {
        var speed = player.Speed.Value;
        var isInFrames = speed.IsInFrames;
        var rate = speed.Rate;

        if (ui.Checkbox("Animate in FPS", ref isInFrames))
        {
            player.Speed.Set(speed with { IsInFrames = isInFrames });
        }

        if (ui.Slider("Sprite Speed", ref rate, 0, speed.LargestRate))
        {
            player.Speed.Set(speed with { Part = rate / speed.LargestRate });
        }
    }
}
