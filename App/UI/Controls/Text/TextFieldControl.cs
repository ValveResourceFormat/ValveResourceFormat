using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Field for a text on one line.</summary>
public static class TextFieldControl
{
    /// <summary>Shows a field for a text, which takes a share of the free width.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation. Empty in a row or column that has a name.</param>
    /// <param name="text">Text of the field, replaced after each change by the user.</param>
    /// <param name="placeholder">Text that shows while the field is empty.</param>
    /// <param name="size">Font size.</param>
    /// <param name="usualWidth">Width in em before the field grows into free space. A dialog has no free space.</param>
    /// <returns>Whether the user changed the text.</returns>
    public static bool TextField(this Ui ui, string name, ref string text, string placeholder = "", TextSize size = TextSize.Normal, int usualWidth = Theme.FieldWidth, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var field = Add(ui, name, ref text, placeholder, size, file, line);
        field.UsualWidth = usualWidth;
        field.CanSubmit = false;
        return field.IsChanged;
    }

    /// <summary>Shows a field for a text that Enter submits.</summary>
    /// <param name="isSubmitted">Whether the user pressed Enter, which leaves the text as it is.</param>
    /// <param name="repeats">Whether a held Enter submits again and again, also together with Alt. For a search that goes to the next match.</param>
    /// <inheritdoc cref="TextField(Ui, string, ref string, string, TextSize, int, string, int)"/>
    public static bool TextField(this Ui ui, string name, ref string text, out bool isSubmitted, string placeholder = "", TextSize size = TextSize.Normal, bool repeats = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var field = Add(ui, name, ref text, placeholder, size, file, line);
        field.CanSubmit = true;
        field.RepeatsSubmit = repeats;
        isSubmitted = field.IsSubmitted;
        return field.IsChanged;
    }

    /// <summary>Adds a field that replaces the text after each change by the user.</summary>
    internal static TextField Add(Ui ui, string name, ref string text, string placeholder, TextSize size, string file, int line)
    {
        var field = Add<TextField>(ui, Role.TextField, name, placeholder, size, file, line);

        if (field.IsChanged)
        {
            text = field.Text;
        }
        else if (field.Text != text)
        {
            field.SetText(ui, text);
        }

        field.ScrollToPointer(ui);
        return field;
    }

    /// <summary>Adds a field with the context menu. The caller sets the text, and then calls <see cref="Controls.TextField.ScrollToPointer"/>.</summary>
    /// <param name="spaceBesideText">Space between the text and both ends of the frame, in pixels at 100% scale.</param>
    internal static T Add<T>(Ui ui, Role role, string name, string placeholder, TextSize size, string file, int line, int spaceBesideText = Theme.Spacing) where T : TextField, new()
    {
        var padding = Theme.FramePadding with { Left = spaceBesideText, Right = spaceBesideText };
        var field = ui.Add<T>(role, name, file, line, new LayoutStyle { Width = Sizing.Grow, Padding = padding });

        field.FontSize = ui.Scale.ToFontPixels(size);
        field.Placeholder = ui.Fonts.Shape(placeholder);

        if (ui.Parent is FieldFrameControl.State frame)
        {
            frame.Field = field;
        }

        if (ui.GetMenu(field) != null)
        {
            BuildMenu(ui, field);
        }

        return field;
    }

    /// <summary>Builds the context menu, whose items change the field.</summary>
    private static void BuildMenu(Ui ui, TextField field)
    {
        using (ui.ContextMenu())
        {
            using (ui.Disable(!field.HasSelection))
            {
                if (ui.MenuItem("Cut", accessKey: 'T'))
                {
                    field.Copy(ui);
                    field.Delete(ui);
                }

                if (ui.MenuItem("Copy", accessKey: 'C'))
                {
                    field.Copy(ui);
                }
            }

            using (ui.Disable(!ui.CanPaste))
            {
                if (ui.MenuItem("Paste", accessKey: 'P'))
                {
                    ui.Paste(field);
                }
            }

            using (ui.Disable(!field.HasSelection))
            {
                if (ui.MenuItem("Delete", accessKey: 'D'))
                {
                    field.Delete(ui);
                }
            }

            ui.MenuSeparator();

            using (ui.Disable(field.IsAllSelected))
            {
                if (ui.MenuItem("Select all", accessKey: 'A'))
                {
                    field.SelectAll();
                }
            }
        }
    }
}
