using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Shows the picture of an <see cref="IViewport"/>.</summary>
public static class ViewportControl
{
    internal sealed class State : Control
    {
        public IViewport? Viewport { get; set; }

        /// <summary>Receiver of the input, or null. Stays until <see cref="OnLeftOut"/>, because a removed control still has to let go of the keys.</summary>
        public IViewportInput? Input { get; set; }

        /// <summary>Parts of the picture for automation, or null.</summary>
        public IViewportRows? Rows { get; set; }

        /// <summary>Wanted size of the picture in pixels, or null for the size of <see cref="Control.Place"/>.</summary>
        public Size? FixedSize { get; set; }

        /// <summary>Whether Escape is a <see cref="ViewportCommand"/>.</summary>
        public bool IsFullscreen { get; set; }

        /// <summary>Command of the last key.</summary>
        public ViewportCommand Command { get; private set; }

        public override bool IsInteractive => true;

        public override bool TakesWheel => Input != null;

        public override IViewportInput? ViewportInput => Input;

        /// <summary>Upper left part of <see cref="Control.Place"/> with the picture.</summary>
        public override Rectangle PointerPlace
        {
            get
            {
                if (FixedSize is not { } size)
                {
                    return Place;
                }

                return new Rectangle(Place.X, Place.Y, Math.Min(size.Width, Place.Width), Math.Min(size.Height, Place.Height));
            }
        }

        public override bool TakesButton(MouseButton button) => button switch
        {
            MouseButton.Left => true,
            MouseButton.Right => Input != null,
            MouseButton.Middle => Input is { TakesMiddleButton: true },
            _ => false,
        };

        public override bool EndsPress => Command == ViewportCommand.ToggleFullscreen;

        public override bool HasRows => Rows != null;

        public override RowEntry DescribeRow(int row) => Rows!.Describe(row);

        public override bool OnRowAction(Ui ui, ControlAction action, int row) => Rows!.Act(action, row);

        public override void BeforeBuild()
        {
            Viewport = null;
            Rows = null;
        }

        protected override void OnLeftOut() => Input = null;

        public override void ClearResult() => Command = ViewportCommand.None;

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            if (input.Kind == InputKind.KeyPressed)
            {
                var command = FindCommand(input);

                if (command != ViewportCommand.None)
                {
                    if (!input.IsRepeat)
                    {
                        Press(command);
                    }

                    return true;
                }
            }

            if (Input == null)
            {
                return false;
            }

            // The wheel turns without a position of its own
            var pointer = input.Kind == InputKind.WheelTurned ? ui.Pointer!.Value : input.Position;
            var position = new Point(pointer.X - Place.X, pointer.Y - Place.Y);
            return Input.OnInput(input with { Position = position });
        }

        private ViewportCommand FindCommand(in InputEvent input) => input.Key switch
        {
            Key.F11 => ViewportCommand.ToggleFullscreen,
            Key.Escape when IsFullscreen && Input is not { TakesEscape: true } => ViewportCommand.ToggleFullscreen,
            Key.C when input.Modifiers == KeyModifiers.Ctrl => ViewportCommand.CopyPicture,
            _ => ViewportCommand.None,
        };

        private void Press(ViewportCommand command)
        {
            Command = command;

            if (command == ViewportCommand.ToggleFullscreen)
            {
                // Releases the held keys and the hidden pointer, although the control keeps the focus
                Input?.OnInput(new InputEvent { Kind = InputKind.FocusLost });
            }
        }

        public override void Draw(Painter painter)
        {
            painter.Picture(PointerPlace, Viewport!);

            if (Look.HasFocusRing)
            {
                painter.Border(PointerPlace, Theme.Current.FocusedFrameLine);
            }
        }
    }

    /// <summary>Shows the picture of a viewport, which can have the focus, and grows into all free space in both directions.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="viewport">Owner of the picture.</param>
    /// <param name="input">Receiver of the mouse and keyboard, or null for a picture that uses neither.</param>
    /// <param name="isFullscreen">Whether the picture fills the display, so that Escape leaves fullscreen and no shortcut of the app works.</param>
    /// <param name="fixedSize">Size of the picture in pixels, at the upper left corner and cut to the free space. Null for all of the space.</param>
    /// <param name="rows">Parts of the picture for automation and screen readers, or null.</param>
    /// <param name="menu">Context menu over the picture, which the view keeps and builds, or null.</param>
    /// <returns>Command of a pressed key. A held key counts once.</returns>
    public static ViewportCommand Viewport(this Ui ui, string name, IViewport viewport, IViewportInput? input = null, bool isFullscreen = false, Size? fixedSize = null, IViewportRows? rows = null, ViewportMenu? menu = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var style = new LayoutStyle { Width = Sizing.Grow, Height = Sizing.Grow };
        var state = ui.Add<State>(Role.Viewport, name, file, line, style);
        state.Viewport = viewport;
        state.Input = input;
        state.IsFullscreen = isFullscreen;
        state.FixedSize = fixedSize;
        state.Rows = rows;
        state.Total = rows?.Count ?? 0;
        input?.DragDistance = ui.Scale.ToPixels(ui.InputSettings.DragDistance);
        input?.IsFullscreen = isFullscreen;
        menu?.Update(ui, state);
        return state.Command;
    }
}
