using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>List of items that open to show more items below.</summary>
public static class TreeControl
{
    internal class State<T> : ListControl where T : notnull
    {
        private TreeRows<T> Tree => (TreeRows<T>)Rows;

        protected override bool KeepsSelection => true;

        /// <summary>Distance in pixels that each level is further to the right.</summary>
        private int LevelWidth => Scale.ToPixels(IconSize) + Scale.ToPixels(Theme.SmallSpacing);

        /// <summary>Whether the background is the lighter one of a list.</summary>
        public bool IsSoft { get; set; }

        /// <summary>Whether the row was open at the last press, or at the first press of a double click.</summary>
        private bool WasOpen;

        /// <summary>Whether the user has scrolled since the last click on a row, key or row action.</summary>
        private bool HasScrolled;

        protected override bool CutsMiddle(int row, int column) => Tree.IsPath(row);

        /// <summary>Gets the number of levels left of the icon of a row.</summary>
        private int GetLevel(int row) => Tree.HasTopArrows ? Tree.GetDepth(row) + 1 : Tree.GetDepth(row);

        /// <inheritdoc cref="GetArrowPlace(int, Rectangle)"/>
        private Rectangle GetArrowPlace(int row) => GetArrowPlace(row, GetRowPlace(row));

        /// <summary>Gets the column left of the icon, which takes the clicks for the arrow. Empty for a row without an arrow.</summary>
        /// <param name="row">Index of the row.</param>
        /// <param name="place">Place of the row.</param>
        private Rectangle GetArrowPlace(int row, Rectangle place)
        {
            var level = GetLevel(row);

            if (level == 0 || !Tree.IsParent(row))
            {
                return Rectangle.Empty;
            }

            return place with { X = place.X + Scale.ToPixels(Theme.SmallSpacing) + (level - 1) * LevelWidth, Width = LevelWidth };
        }

        /// <summary>Whether a position in a row is on the arrow. Ignores the height, because the row can have moved since the last layout.</summary>
        private bool IsOnArrow(int row, Point position)
        {
            var arrow = GetArrowPlace(row);
            return position.X >= arrow.Left && position.X < arrow.Right;
        }

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            // A row to show scrolls only with the layout, so this is the wheel or the scrollbar
            var position = ScrollPosition;
            var isUsed = base.OnInput(ui, input);
            HasScrolled |= ScrollPosition != position;
            return isUsed;
        }

        protected override void ClickRow(Ui ui, int row, in InputEvent input)
        {
            var isOnArrow = IsOnArrow(row, input.Position);

            if (isOnArrow != IsOnArrow(row, PressedAt))
            {
                return;
            }

            if (isOnArrow)
            {
                Toggle(ui, row, MouseButton.Left);
                return;
            }

            HasScrolled = false;
            ClickItem(ui, row, input);
        }

        /// <summary>Handles a click on a row beside the arrow. One on a row that has to load opens the row too.</summary>
        protected virtual void ClickItem(Ui ui, int row, in InputEvent input)
        {
            if (IsDoubleClick && Tree.IsParent(row) && Tree.IsOpen(row) != WasOpen)
            {
                // The first click has opened the row already
                return;
            }

            base.ClickRow(ui, row, input);
            LoadByClick(ui, row);
        }

        /// <summary>Opens a row that has to load, after a left click.</summary>
        private void LoadByClick(Ui ui, int row)
        {
            if (Tree.NeedsLoad(row))
            {
                Load(ui, row);
            }
        }

        protected override void PressRow(in InputEvent input)
        {
            base.PressRow(input);

            if (!input.IsDoubleClick)
            {
                WasOpen = RowsPlace.PressedRow >= 0 && Tree.IsOpen(RowsPlace.PressedRow);
            }
        }

        protected override void OpenRow(Ui ui, int row, MouseButton? button)
        {
            if (Tree.IsParent(row))
            {
                Toggle(ui, row, button);
                return;
            }

            base.OpenRow(ui, row, button);
        }

        private void Toggle(Ui ui, int row, MouseButton? button)
        {
            if (!Tree.IsOpen(row))
            {
                Expand(ui, row);
            }
            else if (Tree.Collapse(row, GetAnimatedPlace(row)))
            {
                Report(RowAction.Selected, button);
            }
        }

        /// <summary>Gets the place for the transition when a row opens or closes. Null for a row that is out of view, or that a motion scrolls out of view.</summary>
        private ListPlace? GetAnimatedPlace(int row)
        {
            var isShown = RowsPlace.ShownRows.Exists(shown => shown.Row == row);
            return isShown && row >= (int)RowsPlace.TopRow ? RowsPlace : null;
        }

        /// <summary>Opens a closed row, at once or after the load of its children.</summary>
        private void Expand(Ui ui, int row)
        {
            if (Tree.NeedsLoad(row))
            {
                Load(ui, row);
                return;
            }

            Tree.Expand(row, GetAnimatedPlace(row));
            ShowRow(ui, row, isSmooth: true);
        }

        /// <summary>Loads the children of a row unless that has begun, and then opens the row. A row without children stays closed, also after an error.</summary>
        private void Load(Ui ui, int row)
        {
            // The view can show other rows meanwhile
            var tree = Tree;

            if (!tree.TryBeginLoad(row, out var item))
            {
                return;
            }

            Page!.Jobs!.Start("Open row", async job =>
            {
                if (!await tree.LoadAsync(job, item))
                {
                    return;
                }

                var loaded = tree.FindRow(item);

                if (loaded < 0)
                {
                    // The user has closed a row around meanwhile
                    tree.Open(item);
                }
                else if (!tree.IsOpen(loaded))
                {
                    if (Rows == tree)
                    {
                        ShowLoadedRows(ui, loaded);
                    }
                    else
                    {
                        tree.Expand(loaded);
                    }
                }
            });
        }

        /// <summary>Opens a row after the load, and keeps the focused row in view unless the user has scrolled.</summary>
        private void ShowLoadedRows(Ui ui, int row)
        {
            var followsFocus = !HasScrolled && Rows.Focused >= 0;
            var isFocusBelow = followsFocus && Rows.Focused > row;

            // A transition would move a focused row below down and back
            var place = isFocusBelow ? null : GetAnimatedPlace(row);
            Tree.Expand(row, place);

            if (followsFocus)
            {
                ShowRow(ui, Rows.Focused, isSmooth: !isFocusBelow);
            }
        }

        protected override bool PressKey(Ui ui, in InputEvent input)
        {
            HasScrolled = false;
            var row = Rows.Focused;

            if (input.HasCommandModifier || row < 0)
            {
                return base.PressKey(ui, input);
            }

            var isParent = Tree.IsParent(row);
            var isOpen = isParent && Tree.IsOpen(row);
            var canClose = isOpen && Tree.CanFold(row);

            switch (input.Key)
            {
                case Key.Right when isOpen:
                    SelectByKey(ui, row + 1, isSmooth: false);
                    return true;

                case Key.Right:
                // The signs of the main keyboard belong to a typed name
                case Key.Plus when input.IsOnNumberPad:
                    if (isParent && !isOpen)
                    {
                        Expand(ui, row);
                    }

                    return true;

                case Key.Left when canClose:
                case Key.Minus when input.IsOnNumberPad:
                    if (canClose)
                    {
                        Tree.Collapse(row, GetAnimatedPlace(row));
                    }

                    return true;

                case Key.Left:
                case Key.Backspace:
                    var parent = Tree.FindParent(row);

                    if (parent >= 0)
                    {
                        SelectByKey(ui, parent, isSmooth: !input.IsRepeat);
                    }

                    return true;

                default:
                    return base.PressKey(ui, input);
            }
        }

        public override bool OnRowAction(Ui ui, ControlAction action, int row)
        {
            HasScrolled = false;
            var canExpand = Tree.CanFold(row) && !Tree.IsOpen(row);
            var canCollapse = Tree.CanFold(row) && Tree.IsOpen(row);

            switch (action)
            {
                case ControlAction.Expand when canExpand:
                case ControlAction.Collapse when canCollapse:
                    RowsPlace.IsTouched = true;
                    Toggle(ui, row, MouseButton.Left);
                    return true;

                case ControlAction.Select:
                    base.OnRowAction(ui, action, row);
                    LoadByClick(ui, row);
                    return true;

                case ControlAction.Open when Tree.IsParent(row) && !Rows.IsSelected(row):
                    base.OnRowAction(ui, action, row);

                    // The first click of a double click reports the selected row
                    Report(RowAction.Selected, MouseButton.Left);
                    return true;

                default:
                    return base.OnRowAction(ui, action, row);
            }
        }

        public override RowEntry DescribeRow(int row) => base.DescribeRow(row) with
        {
            Depth = Tree.GetDepth(row),
            IsExpanded = Tree.CanFold(row) ? Tree.IsOpen(row) : null,
        };

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;

            if (IsSoft)
            {
                painter.Box(Place, theme.AppSoft);
            }

            if (ShowsFocusLine)
            {
                painter.Border(Place, theme.FocusedFrameLine);
            }

            base.Draw(painter);
        }

        protected override void DrawContent(Painter painter, int row, Rectangle place)
        {
            var column = GetArrowPlace(row, place);

            if (!column.IsEmpty)
            {
                DrawArrow(painter, row, column);
            }

            var indent = GetLevel(row) * LevelWidth;
            DrawItem(painter, row, Rectangle.FromLTRB(place.Left + indent, place.Top, place.Right, place.Bottom));
        }

        /// <summary>Draws the icon and the text of a row.</summary>
        protected virtual void DrawItem(Painter painter, int row, Rectangle place)
        {
            if (Tree.GetIcon(row) == null)
            {
                // A text without an icon begins as far from the edge as in a table
                place = Rectangle.FromLTRB(place.Left + Scale.ToPixels(Theme.SmallSpacing), place.Top, place.Right, place.Bottom);
            }

            DrawCell(painter, row, column: 0, place);
        }

        private void DrawArrow(Painter painter, int row, Rectangle column)
        {
            var theme = Theme.Current;
            var isOpen = Tree.IsOpen(row);
            var color = isOpen ? theme.OpenTreeArrow : theme.ClosedTreeArrow;

            if (Look.IsHoveredOrPressed && IsPointed(column))
            {
                color = isOpen ? theme.HoveredOpenTreeArrow : theme.OpenTreeArrow;
            }

            if (!IsEnabled)
            {
                color = theme.ContrastSoft;
            }

            var size = Scale.ToPixels(Theme.ArrowSize);
            var left = column.X + (column.Width - size) / 2;
            var top = column.Y + (column.Height - size) / 2;
            painter.Chevron(new Rectangle(left, top, size, size), isOpen, color);
        }
    }

    /// <summary>
    /// Shows a tree that takes the free space and scrolls.
    /// The control opens and closes rows by itself, and the view only gets the selected and opened ones.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="rows">Rows of the tree, which the view keeps.</param>
    /// <param name="isSoft">Whether the background is the lighter one of a list.</param>
    /// <param name="place">Place from the rows for a second tree with the same rows, or null for the usual one.</param>
    public static RowResult<T> Tree<T>(this Ui ui, string name, TreeRows<T> rows, bool isSoft = false, ListPlace? place = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) where T : notnull
    {
        var tree = ui.Add<State<T>>(Role.Tree, name, file, line, ListControl.Style);
        tree.IsSoft = isSoft;
        tree.Update(ui, rows, place);

        var menu = (RowMenu<T>?)ui.GetMenu(tree)?.Target;
        return new RowResult<T>(tree.Action, rows.SelectedItem, tree.Button, menu);
    }
}
