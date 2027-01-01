using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Path whose folders can be clicked, and which becomes a text field after a click on the space behind them.</summary>
public static class PathFieldControl
{
    private sealed class State : Control
    {
        /// <summary>Names from the view, one for each row of automation.</summary>
        private IReadOnlyList<string> NameTexts = [];

        private string Path = string.Empty;

        private string? Lead;

        /// <summary>Tooltip of the cross behind the names, or null for no cross.</summary>
        private string? CrossName;

        /// <summary>Names of the last build without <see cref="Field"/>.</summary>
        private PathNames? Names;

        /// <summary>Text field of the last edit, or null.</summary>
        private TextField? Field;

        /// <summary>Whether the path shows as a text field.</summary>
        private bool IsEditing;

        private string EditedText = string.Empty;

        /// <summary>Whether the text field gets the focus with the next build.</summary>
        private bool NeedsFocus;

        /// <summary>Whether the text field had the focus in the last build.</summary>
        private bool HadFocus;

        /// <summary>Result of the last input.</summary>
        private PathResult Result;

        public override string? Value => IsEditing ? EditedText : Path;

        public override string? Description => Lead;

        public override bool IsInteractive => true;

        public override bool TakesFocus => !IsEditing;

        public override bool TakesFocusAt(Point position) => false;

        /// <summary>Place of the part under the pointer, which tells one part from another.</summary>
        public override int PointedPart => Names?.Hovered?.Place.X ?? 0;

        protected override ReadOnlySpan<char> HiddenText
        {
            get
            {
                if (IsEditing || Names == null)
                {
                    return default;
                }

                if (Names.Hovered is { Text: null })
                {
                    return CrossName;
                }

                // The top folder has no path
                var whole = Path.Length > 0 ? Path : NameTexts[0];
                return Names.IsShortened ? whole : default;
            }
        }

        public override PointerShape PointerShape
        {
            get
            {
                if (Names?.Hovered is not { } part)
                {
                    return PointerShape.Text;
                }

                return Names.LeadsElsewhere(part) ? PointerShape.Hand : PointerShape.Arrow;
            }
        }

        public override bool HasRows => Total > 0;

        /// <summary>Builds the names or the text field.</summary>
        /// <returns>Result of the last input.</returns>
        public PathResult Build(Ui ui, IReadOnlyList<string> names, string path, string? lead, string? crossName)
        {
            if (names != NameTexts)
            {
                NameTexts = names;
                IsEditing = false;
                Names?.ResetKeys();
            }

            Path = path;
            Lead = lead;
            CrossName = crossName;
            Total = names.Count;
            UpdateFocus();

            if (!IsEditing)
            {
                Names = PathNames.Add(ui, names, lead, hasCross: crossName != null);
                return Result;
            }

            return BuildField(ui);
        }

        /// <summary>Ends the edit when the user has moved the focus elsewhere.</summary>
        private void UpdateFocus()
        {
            var hasFocus = Field is { IsFocused: true };
            IsEditing &= hasFocus || !HadFocus;
            HadFocus = IsEditing && hasFocus;
        }

        private PathResult BuildField(Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        {
            Field = TextFieldControl.Add(ui, "Edit path", ref EditedText, placeholder: string.Empty, TextSize.Normal, file, line);
            Field.CanSubmit = true;

            if (NeedsFocus)
            {
                NeedsFocus = false;
                Field.SelectAll();
                MoveFocus(Field);
            }

            if (Field.IsSubmitted)
            {
                EndEdit();
                return new PathResult(Name: null, EditedText);
            }

            return Result with { IsEditing = true };
        }

        private void BeginEdit(string text)
        {
            EditedText = text;
            IsEditing = true;
            NeedsFocus = true;
        }

        /// <summary>Shows the names again, with the focus.</summary>
        private void EndEdit()
        {
            IsEditing = false;
            MoveFocus(this);
        }

        private void MoveFocus(Control control)
        {
            Page!.LastFocused = control;
            Page.FocusLast();
        }

        private void Open(PathNames.Part part)
        {
            if (Names!.LeadsElsewhere(part))
            {
                Result = new PathResult(part.Name, Entered: null, IsCrossPressed: part.Name == null);
            }
        }

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            if (input is not { Kind: InputKind.KeyPressed, Modifiers: KeyModifiers.None })
            {
                return false;
            }

            if (IsEditing)
            {
                if (input.Key != Key.Escape)
                {
                    return false;
                }

                EndEdit();
                return true;
            }

            switch (input.Key)
            {
                case Key.Enter or Key.Space:
                    if (!input.IsRepeat)
                    {
                        Open(Names!.ChosenPart);
                    }

                    return true;

                case Key.F4:
                    BeginEdit(Path);
                    return true;

                default:
                    return Names!.PressKey(input.Key);
            }
        }

        public override void OnClick(Ui ui, in InputEvent input)
        {
            if (Names!.FindPart(input.Position) is { } part)
            {
                Open(part);
            }
            else
            {
                BeginEdit(Path);
            }
        }

        public override bool OnAction(Ui ui, ControlAction action, string? value)
        {
            switch (action)
            {
                case ControlAction.Set when value != null:
                    BeginEdit(value);
                    return true;

                case ControlAction.Submit:
                    Result = new PathResult(Name: null, Value);
                    EndEdit();
                    return true;

                default:
                    return false;
            }
        }

        public override RowEntry DescribeRow(int row) => new(row, NameTexts[row]) { IsSelected = row == Total - 1 };

        public override bool OnRowAction(Ui ui, ControlAction action, int row)
        {
            if (action != ControlAction.Select)
            {
                return false;
            }

            Result = new PathResult(row, Entered: null);
            return true;
        }

        public override void ClearResult() => Result = default;
    }

    /// <summary>
    /// Shows the names of a path over the free width. In a narrow row, those in the middle go first.
    /// A click on a name returns the index. One on the space behind opens a text field, as F4 does.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="names">Names of the folders from the top one on, at least one. Another list after each change.</param>
    /// <param name="path">Path that the text field begins with.</param>
    /// <param name="lead">Text in front of the names, or null for none.</param>
    /// <param name="crossName">Tooltip of a cross behind the last name, or null for no cross.</param>
    public static PathResult PathField(this Ui ui, string name, IReadOnlyList<string> names, string path, string? lead = null, string? crossName = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var field = ui.Add<State>(Role.TextField, name, file, line, new LayoutStyle { Width = Sizing.Grow });

        using (ui.Enter(field, file, line))
        {
            return field.Build(ui, names, path, lead, crossName);
        }
    }
}
