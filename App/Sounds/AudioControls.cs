using System.Globalization;
using System.Runtime.CompilerServices;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.Sounds;

/// <summary>Waveform, sliders, buttons and keys of an <see cref="AudioPlayer"/>.</summary>
internal static class AudioControls
{
    private static readonly TimeSpan SeekStep = TimeSpan.FromSeconds(5);

    private const float VolumeStep = 0.05f;

    /// <summary>Width and height of the picture before the volume, in pixels at 100% scale.</summary>
    private const int VolumeIconSize = 24;

    /// <summary>Largest width of the volume slider, in pixels at 100% scale.</summary>
    private const int VolumeWidth = 140;

    public static KeyHint[] KeyHints { get; } =
    [
        new("Space", "Play/Pause", AppIcons.Icons["Keys.Space"]),
        new("←→", "Seek ±5s", AppIcons.Icons["Keys.ArrowsHorizontal"]),
        new("↑↓", "Volume", AppIcons.Icons["Keys.ArrowsVertical"]),
        new("Home/End", "Jump", AppIcons.Icons["Keys.Home"], AppIcons.Icons["Keys.End"]),
        new("L", "Loop", AppIcons.Icons["Keys.L"]),
    ];

    /// <summary>Builds the player into all free space. The position is the main control of the page.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="player">Player to control.</param>
    /// <param name="facts">Texts about the sound above the waveform, or null for none.</param>
    public static void AudioPlayer(this Ui ui, AudioPlayer player, string[]? facts = null)
    {
        if (player.IsPlaying)
        {
            ui.WakeAt(ui.Time);
        }

        using (ui.Column(hasSpacing: true))
        {
            if (facts != null)
            {
                ui.Labels(facts);
            }

            var position = player.Position;
            var isMoved = ui.Waveform("Waveform", player.Peaks, ref position, player.Length);

            ui.NextIsMain();
            isMoved |= ui.TimeSlider("Position", ref position, player.Length);

            if (isMoved)
            {
                player.Seek(position);
            }

            BuildButtons(ui, player, position);
        }

        ReadKeys(ui, player);
    }

    private static void BuildButtons(Ui ui, AudioPlayer player, TimeSpan position)
    {
        using (ui.Row(hasSpacing: true))
        {
            var playIcon = player.IsPlaying ? "AudioPause" : "AudioPlay";

            if (ui.IconButton("Play/Pause", AppIcons.Icons[playIcon], focusesMain: true))
            {
                Toggle(player);
            }

            var isLooping = player.IsLooping;
            var loopIcon = isLooping ? "AudioRepeatPressed" : "AudioRepeat";

            if (ui.ToggleButton("Loop", AppIcons.Icons[loopIcon], ref isLooping, focusesMain: true))
            {
                player.IsLooping = isLooping;
            }

            if (ui.IconButton("Back to start", AppIcons.Icons["AudioRewindLeft"], focusesMain: true))
            {
                player.Seek(TimeSpan.Zero);
                player.Play();
            }

            var hasHours = player.Length.TotalHours >= 1;
            var times = new DefaultInterpolatedStringHandler(0, 0, CultureInfo.InvariantCulture);
            TimeFormat.Append(ref times, position, hasHours, TimeSliderControl.PositionFormat);
            times.AppendLiteral(" / ");
            TimeFormat.Append(ref times, player.Length, hasHours, TimeSliderControl.PositionFormat);
            ui.Label(ref times, TextSize.Large, hasEqualDigits: true);

            ui.Space();
            ui.Icon(AppIcons.Icons["AudioVolume"], VolumeIconSize);
            ui.NextMaxWidth(VolumeWidth);
            ui.Slider("Volume", Settings.Volume, 0, 1, takesKeys: false);
        }
    }

    private static void ReadKeys(Ui ui, AudioPlayer player)
    {
        // Both ask in each build
        var toggles = ui.Shortcut(new(Key.Space));
        toggles |= ui.Shortcut(new(Key.Enter));

        if (toggles)
        {
            Toggle(player);
        }

        if (ui.Shortcut(new(Key.Left), repeats: true))
        {
            player.Seek(player.Position - SeekStep);
        }

        if (ui.Shortcut(new(Key.Right), repeats: true))
        {
            player.Seek(player.Position + SeekStep);
        }

        if (ui.Shortcut(new(Key.Up), repeats: true))
        {
            ChangeVolume(VolumeStep);
        }

        if (ui.Shortcut(new(Key.Down), repeats: true))
        {
            ChangeVolume(-VolumeStep);
        }

        if (ui.Shortcut(new(Key.Home)))
        {
            player.Seek(TimeSpan.Zero);
        }

        if (ui.Shortcut(new(Key.End)))
        {
            player.Seek(player.Length);
        }

        if (ui.Shortcut(new(Key.L)))
        {
            player.IsLooping = !player.IsLooping;
        }
    }

    private static void Toggle(AudioPlayer player)
    {
        if (player.IsPlaying)
        {
            player.Pause();
        }
        else
        {
            player.Play();
        }
    }

    private static void ChangeVolume(float step) => Settings.Volume.Set(Math.Clamp(Settings.Volume.Value + step, 0, 1));
}
