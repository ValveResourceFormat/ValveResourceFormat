using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>List of items that open to show more items below.</summary>
public static class TreeControl
{
    private sealed class State<T> : ListControl where T : notnull
    {
        private TreeRows<T> Tree => (TreeRows<T>)Rows;

        protected override bool KeepsSelection => true;

        /// <summary>Distance in pixels that each level is further to the right.</summary>
        private int LevelWidth => Scale.ToPixels(Theme.IconSize) + Scale.ToPixels(Theme.SmallSpacing);

        /// <summary>Whether the background is the lighter one of a list.</summary>
        public bool IsSoft { get; set; }

        protected override bool CutsMiddle(int row) => Tree.IsPath(row);

        /// <summary>Gets the number of levels left of the icon of a row.</summary>
        private int GetLevel(int row) => Tree.HasTopArrows ? Tree.GetDepth(row) + 1 : Tree.GetDepth(row);

        /// <summary>Gets the column left of the icon, which takes the clicks for the arrow. Empty for a row without an arrow.</summary>
        private Rectangle GetArrowPlace(int row)
        {
            var level = GetLevel(row);

            if (level == 0 || !Tree.IsParent(row))
            {
                return Rectangle.Empty;
            }

            var place = GetRowPlace(row);
            return place with { X = place.X + Scale.ToPixels(Theme.SmallSpacing) + (level - 1) * LevelWidth, Width = LevelWidth };
        }

        protected override void ClickRow(Ui ui, int row, in InputEvent input)
        {
            var arrow = GetArrowPlace(row);
            var isOnArrow = arrow.Contains(input.Position);

            if (isOnArrow != arrow.Contains(PressedAt))
            {
                return;
            }

            if (isOnArrow)
            {
                Toggle(ui, row);
                return;
            }

            base.ClickRow(ui, row, input);
        }

        protected override void OpenRow(Ui ui, int row, MouseButton? button)
        {
            if (Tree.IsParent(row))
            {
                Toggle(ui, row);
                return;
            }

            base.OpenRow(ui, row, button);
        }

        private void Toggle(Ui ui, int row)
        {
            if (Tree.IsOpen(row))
            {
                Tree.Collapse(row);
            }
            else
            {
                Expand(ui, row);
            }
        }

        private void Expand(Ui ui, int row)
        {
            var added = Tree.Expand(row);
            ShowRows(ui, row, added + 1, isSmooth: true);
        }

        protected override bool PressKey(Ui ui, in InputEvent input)
        {
            var row = Rows.Selected;

            if (input.HasCommandModifier || row < 0)
            {
                return base.PressKey(ui, input);
            }

            var isParent = Tree.IsParent(row);
            var isOpen = isParent && Tree.IsOpen(row);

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

                case Key.Left when isOpen:
                case Key.Minus when input.IsOnNumberPad:
                    if (isOpen)
                    {
                        Tree.Collapse(row);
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
            var canExpand = Tree.IsParent(row) && !Tree.IsOpen(row);
            var canCollapse = Tree.IsParent(row) && Tree.IsOpen(row);

            switch (action)
            {
                case ControlAction.Expand when canExpand:
                case ControlAction.Collapse when canCollapse:
                    RowsPlace.IsTouched = true;
                    Toggle(ui, row);
                    return true;

                default:
                    return base.OnRowAction(ui, action, row);
            }
        }

        public override RowEntry DescribeRow(int row) => base.DescribeRow(row) with
        {
            Depth = Tree.GetDepth(row),
            IsExpanded = Tree.IsParent(row) ? Tree.IsOpen(row) : null,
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
            var column = GetArrowPlace(row);

            if (!column.IsEmpty)
            {
                DrawArrow(painter, row, column);
            }

            var indent = GetLevel(row) * LevelWidth;
            base.DrawContent(painter, row, Rectangle.FromLTRB(place.Left + indent, place.Top, place.Right, place.Bottom));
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

        RowMenu<T>? menu = ui.GetMenu(tree)?.Target is T item ? new RowMenu<T>(item) : null;
        return new RowResult<T>(tree.Action, rows.SelectedItem, tree.Button, menu);
    }
}
