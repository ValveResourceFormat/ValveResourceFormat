using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Frame of a <see cref="Dialog"/>: the title with the close button, the introduction, the body that scrolls, and the buttons.</summary>
internal static class DialogControl
{
    /// <summary>Largest width in pixels at 100% scale, at which the lines of a text are still easy to read.</summary>
    private const int LargestWidth = 600;

    private static readonly LayoutStyle TitleStyle = new()
    {
        Arrangement = Arrangement.Row,
        Width = Sizing.Grow,
        Padding = new Edges(Theme.Spacing, Theme.SmallSpacing, Theme.SmallSpacing, Theme.SmallSpacing),
        Gap = Theme.Spacing,
        AlignY = Alignment.Center,
    };

    /// <summary>Background of a dialog. Gets the keys that no control inside uses, and moves the dialog by the title.</summary>
    private sealed class Frame : Control
    {
        /// <summary>Distance from <see cref="Dialog.Offset"/> to the pointer that holds the title, at 100% scale.</summary>
        private Vector2 GrabbedAt;

        /// <summary>Button that Enter has pressed, or null. The build with the result can choose another <see cref="Dialog.DefaultButton"/>.</summary>
        private Control? PressedButton;

        public ItemCloseButton? CloseButton { get; set; }

        public ScrollArea? Body { get; set; }

        /// <summary>First part below the title, which is the introduction or <see cref="Body"/>.</summary>
        public Control? FirstPart { get; set; }

        public override string? Description => Dialog!.Message ?? Dialog.Introduction;

        public override bool TakesFocus => false;

        /// <summary>Title of the dialog.</summary>
        public override Rectangle PointerPlace => Place with { Height = FirstPart!.Place.Top - Place.Top };

        public override bool IsInteractive => true;

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            switch (input.Kind)
            {
                case InputKind.ButtonPressed:
                    GrabbedAt = GetUnscaled(ui, input.Position) - Dialog!.Offset;
                    return true;

                case InputKind.PointerMoved:
                    Dialog!.Offset = GetUnscaled(ui, input.Position) - GrabbedAt;
                    return false;

                case InputKind.KeyPressed:
                    return PressKey(ui, input);

                default:
                    return false;
            }
        }

        private static Vector2 GetUnscaled(Ui ui, Point position) => new Vector2(position.X, position.Y) / ui.Scale.Factor;

        private bool PressKey(Ui ui, in InputEvent input)
        {
            var isSinglePress = input is { IsRepeat: false, Modifiers: KeyModifiers.None };

            switch (input.Key)
            {
                case Key.Escape when isSinglePress:
                    Dialog!.Cancel();
                    return true;

                case Key.Enter when isSinglePress && Dialog!.DefaultButton is { } button && ui.CanTakeInput(button):
                    PressedButton = button;
                    return button.Press(ui, isByKey: true);

                default:
                    // The buttons are outside of the body, which still scrolls while one has the focus
                    return Body!.OnInput(ui, input);
            }
        }

        public override void ClearResult()
        {
            PressedButton?.ClearResult();
            PressedButton = null;
        }

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;
            CloseButton!.CircleColor = CloseButton.Look.IsHoveredOrPressed ? theme.SelectedTabCloseButton : Color.Transparent;

            painter.Shadow(Place, Theme.LargeRadius);
            painter.Box(Place, theme.DialogTitle, Theme.LargeRadius);

            // The same shape below the title, which keeps the round lower corners
            painter.ClipTo(Rectangle.FromLTRB(Place.Left, FirstPart!.Place.Top, Place.Right, Place.Bottom));
            painter.Box(Place, theme.App, Theme.LargeRadius);

            painter.ReplaceClip(Clip);
            painter.Border(Place, theme.Border, radius: Theme.LargeRadius);
        }
    }

    /// <summary>Builds the open dialogs of the window above the content, from the lowest to the topmost one.</summary>
    public static void BuildAll(Ui ui)
    {
        ui.Layers.CloseLostPopover(ui);

        foreach (var dialog in ui.Layers.Dialogs)
        {
            using (ui.Item(dialog))
            using (ui.EnterDialog(dialog))
            {
                if (dialog is Popover popover)
                {
                    PopoverControl.Build(ui, popover);
                }
                else
                {
                    Build(ui, dialog);
                }
            }
        }
    }

    private static void Build(Ui ui, Dialog dialog, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        // Space to the edges of the window
        using (ui.OpenContainer(new LayoutStyle
        {
            Width = Sizing.Grow,
            Height = Sizing.Grow,
            Padding = new Edges(Theme.Spacing),
            AlignX = Alignment.Center,
            AlignY = Alignment.Center,
        }))
        {
            var frame = ui.Add<Frame>(Role.Dialog, dialog.Title, file, line, new LayoutStyle
            {
                Width = new Sizing(Grows: false, Largest: LargestWidth, FitsContent: true),
                Height = new Sizing(Grows: false, FitsContent: true),
            });

            dialog.Frame = frame;
            dialog.DefaultButton = null;

            using (ui.Enter(frame))
            {
                ui.GroupName = dialog.Title;

                using (ui.OpenContainer(TitleStyle))
                {
                    ItemText.Add(ui, dialog.Title, TextSize.Normal);

                    // Tells the close button from those of the dialog and the window for automation
                    ui.RowName = dialog.Title;
                    frame.CloseButton = ItemCloseButton.Add(ui, new LayoutStyle { MovesToEndX = true });
                }

                if (frame.CloseButton.IsClicked)
                {
                    dialog.Cancel();
                }

                using (ui.Page(dialog.Page))
                {
                    ui.RunPage(dialog.Page);
                }
            }
        }
    }

    /// <summary>Builds the body and the buttons of a dialog.</summary>
    public static void BuildContent(Ui ui, Dialog dialog, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var introduction = dialog.Introduction == null ? null : AddIntroduction(ui, dialog.Introduction);

        // Without a width that grows, which would ignore the width of the content
        var body = ui.Add<ScrollArea>(Role.ScrollArea, dialog.Title, file, line, new LayoutStyle { ScrollsY = true });

        body.Update(ui);

        var frame = (Frame)dialog.Frame!;
        frame.Body = body;
        frame.FirstPart = introduction ?? body;

        // The padding scrolls with the content, up to the edges of the area
        using (ui.Enter(body))
        using (ui.OpenContainer(new LayoutStyle
        {
            Width = Sizing.Grow,
            Padding = new Edges(Theme.Spacing, Theme.Spacing, Theme.Spacing, Theme.SmallSpacing),
            Gap = Theme.Spacing,
        }))
        {
            dialog.Build(ui);
        }

        using (ui.OpenContainer(new LayoutStyle
        {
            Arrangement = Arrangement.WrappingRow,
            Width = Sizing.Grow,
            Padding = new Edges(Theme.Spacing, Theme.SmallSpacing, Theme.Spacing, Theme.Spacing),
            Gap = Theme.Spacing,
            AlignX = Alignment.End,
        }))
        {
            dialog.BuildButtons(ui);
        }

        dialog.Page.Main ??= FindFirstField(ui, dialog) ?? dialog.DefaultButton;
    }

    private static Control AddIntroduction(Ui ui, string text, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var introduction = ui.Add<Control>(Role.Group, string.Empty, file, line, new LayoutStyle
        {
            Padding = new Edges(Theme.Spacing, Theme.Spacing, Theme.Spacing, 0),
        });

        using (ui.Enter(introduction))
        {
            ui.Label(text, wraps: true);
        }

        return introduction;
    }

    private static TextField? FindFirstField(Ui ui, Dialog dialog)
    {
        foreach (var node in ui.Nodes)
        {
            if (node is TextField field && field.Dialog == dialog && ui.CanTakeInput(field))
            {
                return field;
            }
        }

        return null;
    }
}
