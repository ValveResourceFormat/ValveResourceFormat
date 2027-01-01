using System.Drawing;
using System.Runtime.ExceptionServices;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Core;

/// <summary>Handles the input of a window, and builds, lays out and paints the content, without a native window or GPU. UI thread only.</summary>
public sealed class UiWindow
{
    private readonly Fonts Fonts;

    /// <summary>Page with the whole content, and with all controls that are not in another page.</summary>
    private readonly Page Page;

    private readonly Layout Layout = new();
    private readonly Layout PopupLayout = new();
    private readonly Layout TooltipLayout = new();
    private readonly Ui Ui;
    private readonly Focus Focus;
    private readonly InputRouter Input;
    private readonly Painter Painter;

#if DEBUG
    private readonly LayoutInspector Inspector;
#endif

    /// <summary><see cref="Fonts.AtlasVersion"/> that <see cref="DrawList"/> was painted with.</summary>
    private int AtlasVersion;

    /// <summary>Number of the last painted build from <see cref="Fonts.BeginBuild"/>, or 0 before the first one.</summary>
    private long LastPaintedBuild;

    /// <summary>Whether the content may have changed since the last build, or by an input in that build.</summary>
    private bool IsOutdated;

    /// <summary>Painted content of the last call of <see cref="Build"/>.</summary>
    public DrawList DrawList { get; } = new();

    /// <summary>Scale of the last call of <see cref="Build"/>, 1 for 100%.</summary>
    public float Scale => Ui.Scale.Factor;

    /// <summary>Time of the next build when nothing else happens until then, or null.</summary>
    public TimeSpan? WakeTime => Ui.WakeTime;

    /// <summary>Time of the next <see cref="InputKind.ButtonRepeated"/> for <see cref="HandleInput"/>, or null while no button repeats.</summary>
    public TimeSpan? NextRepeat => Input.NextRepeat;

    /// <summary>Shape of the pointer over the content of the last call of <see cref="Build"/>.</summary>
    public PointerShape PointerShape { get; private set; }

    /// <inheritdoc cref="InputRouter.HeldPointer"/>
    public Point? HeldPointer => Input.HeldPointer;

    /// <summary>Whether the focused control uses Alt+Space, which opens the system menu otherwise.</summary>
    public bool KeepsSystemKeys => Focus.Control is { ViewportInput.IsMoving: true };

    /// <summary>Place of the caret in the last call of <see cref="Build"/>. Null when the focused control takes no text, or while a menu is open.</summary>
    public Rectangle? CaretPlace => Input.TakesText ? Focus.Control?.CaretPlace : null;

    /// <summary>Settings of the system for mouse, keyboard and transitions.</summary>
    public InputSettings InputSettings
    {
        get => Ui.InputSettings;
        set => Ui.InputSettings = value;
    }

    /// <summary>Whether the window is in front and has the keyboard, as of the last input. False behind a file dialog of the system.</summary>
    public bool IsActive
    {
        get => Ui.IsWindowActive;
        init => Ui.IsWindowActive = value;
    }

    /// <summary>Whether the clipboard has a text to paste.</summary>
    public bool CanPaste
    {
        get => Ui.CanPaste;
        set => Ui.CanPaste = value;
    }

    /// <summary>Owner of jobs whose dialogs never wait and show over any open one, or null.</summary>
    public JobOwner? UrgentJobs
    {
        get => Ui.Layers.UrgentJobs;
        init => Ui.Layers.UrgentJobs = value;
    }

    /// <summary>Dialog that takes the input, or null.</summary>
    public Dialog? TopDialog => Ui.Layers.TopDialog;

    /// <summary>Whether the window takes no input of the mouse and keyboard, because a native dialog is open.</summary>
    public bool HasNativeDialog
    {
        get => Input.HasNativeDialog;
        set
        {
            Input.HasNativeDialog = value;
            IsOutdated = true;
        }
    }

    /// <summary>Whether the user can reach the content. False behind a dialog, while <see cref="HasNativeDialog"/>, and after <see cref="BlockContent"/>.</summary>
    public bool TakesInput => !HasNativeDialog && !Ui.Layers.IsOutOfReach(dialog: null);

    /// <param name="fonts">Fonts of all windows.</param>
    /// <param name="buildContent">Callback that builds the content. Can run several times per frame, and must change state only for the result of a control.</param>
    public UiWindow(Fonts fonts, Action<Ui> buildContent)
    {
        Fonts = fonts;
        Page = new Page(ui =>
        {
            // First, because a dialog decides which shortcuts of the content count
            ui.Layers.UpdateDialogs();
            buildContent(ui);
            DialogControl.BuildAll(ui);
        });
        Ui = new Ui(Layout, PopupLayout, fonts);
        Focus = Ui.Focus;
        Input = new InputRouter(Ui, Focus, Ui.Layers);
        Painter = new Painter(DrawList, fonts);
#if DEBUG
        Inspector = new LayoutInspector(Ui, Layout, PopupLayout);
#endif
    }

    /// <inheritdoc cref="Ui.Layers"/>
    internal Layers Layers => Ui.Layers;

    /// <summary>Makes the next input or frame build the content. Call after other code has run, which may have changed the content.</summary>
    public void SetOutdated() => IsOutdated = true;

    /// <summary>
    /// Passes an input to a control. When the control uses the input, builds the content once to return the result to the view.
    /// Call <see cref="Build"/> after the last input of a frame.
    /// </summary>
    /// <param name="input">Input to handle.</param>
    /// <param name="time">Time of the frame.</param>
    /// <returns>False when a control has only returned a change to the view. Run the posted work, and pass the same input again.</returns>
    public bool HandleInput(in InputEvent input, TimeSpan time)
    {
#if DEBUG
        if (Inspector.Handle(input))
        {
            IsOutdated = true;
            return true;
        }
#endif

        Ui.Time = time;

        // Let the input reach a control that has just opened, and none that was removed, disabled or hidden
        if (IsOutdated && BuildUnpainted())
        {
            return false;
        }

        var received = input;
        var pastes = input is { Kind: InputKind.KeyPressed, Text: not null, PasteTarget: null };

        if (pastes && Ui.CopiedText is { } copied)
        {
            // A text that was copied in the same frame has not reached the clipboard yet
            received = input with { Text = copied };
        }

        var menu = Ui.Layers.Menu;
        var focused = Focus.Control;
        var (control, isRepeated) = Input.Handle(received);
        Input.UpdatePointerHolder();

        if (Ui.PressedShortcut != null && Focus.TakeChange() is { } changed)
        {
            // The command has to see what the user has typed
            Ui.PressedShortcut = null;
            control = changed;
            isRepeated = true;
        }

        IsOutdated |= HasFailedPage() || Ui.Layers.Menu != menu || Focus.Control != focused;

        if (control != null)
        {
            ReturnResult(control);
        }
        else if (Ui.PressedShortcut != null)
        {
            ReturnShortcut();
        }

        return !isRepeated;
    }

    /// <summary>
    /// Keeps the mouse and keyboard from everything but the dialogs that open from now on, until <see cref="UnblockContent"/>.
    /// The focused control returns its last change to the view first. Call between two builds.
    /// </summary>
    public void BlockContent()
    {
        Ui.Layers.Block();
        BuildUnpainted();
        IsOutdated = true;
    }

    /// <summary>Ends <see cref="BlockContent"/>, and returns the focus.</summary>
    public void UnblockContent()
    {
        Ui.Layers.Unblock();
        IsOutdated = true;
    }

    /// <summary>Takes the text that a control has copied since the last call, or null.</summary>
    public string? TakeCopiedText()
    {
        var text = Ui.CopiedText;
        Ui.CopiedText = null;
        return text;
    }

    /// <summary>
    /// Takes the oldest input that a control has requested with <see cref="Ui.Paste"/>, or null.
    /// Pass the input to <see cref="HandleInput"/>, with the text of the clipboard.
    /// </summary>
    public InputEvent? TakeRequestedPaste() => Ui.RequestedPastes.TryDequeue(out var paste) ? paste : null;

    /// <summary>Whether a control has called <see cref="Ui.EndComposition"/> since the last call.</summary>
    public bool TakeEndedComposition()
    {
        var hasEnded = Ui.HasEndedComposition;
        Ui.HasEndedComposition = false;
        return hasEnded;
    }

    /// <summary>Describes all controls of the last call of <see cref="Build"/> in reading order, hidden ones included. Leaves out those in <see cref="Ui.Behind"/>.</summary>
    public List<ControlEntry> Describe()
    {
        var entries = new List<ControlEntry>();

        foreach (var node in Ui.Nodes)
        {
            if (node is not Control { IsPictureOnly: false, IsBehind: false } control)
            {
                continue;
            }

            var entry = new ControlEntry(control, GetFinalPlace(control), Ui.Layers.Covers(control));

            // Leave out empty labels, and the label with the name of a row
            if (entry.Name.Length > 0)
            {
                entries.Add(entry);
            }
        }

        return entries;
    }

    /// <summary>
    /// Builds the content without layout and painting, and describes it as <see cref="Describe"/> does, without places.
    /// <see cref="Act"/> works after that. For a window that nobody sees.
    /// </summary>
    /// <param name="scale">Scale of the window, 1 for 100%.</param>
    public List<ControlEntry> DescribeUnpainted(float scale)
    {
        Ui.Scale = new Scale(scale);
        BuildUnpainted();
        return Describe();
    }

    /// <summary>Gets the place of a control after the areas around have scrolled to their targets.</summary>
    private static Rectangle GetFinalPlace(Control control)
    {
        var place = control.Place;

        for (var area = Ui.FindArea(control); area != null; area = Ui.FindArea(area))
        {
            place.Offset(0, area.RemainingMove);
        }

        return place;
    }

#if DEBUG
    /// <summary>Describes the innermost box at a position in pixels of the window, as of the last call of <see cref="Build"/>.</summary>
    /// <returns>Null outside of the window.</returns>
    public LayoutInspection? InspectLayout(Point position) => Inspector.Inspect(position);

    /// <summary>Describes the box of a control, as of the last call of <see cref="Build"/>.</summary>
    /// <param name="entry">Entry of a control that is not hidden.</param>
    public LayoutInspection InspectLayout(ControlEntry entry) => Inspector.Inspect(entry.Control);

    /// <summary>Searches the last call of <see cref="Build"/> for missing names, and for content and texts that don't fit.</summary>
    public LayoutFindings CheckLayout() => Inspector.Check();
#endif

    /// <summary>
    /// Performs an action on a control, and builds the content once to return the result to the view.
    /// Call between two frames, and only for a control that a user can reach. The next frame shows the change.
    /// </summary>
    /// <param name="entry">Entry of the control from <see cref="Describe"/> after the last frame.</param>
    /// <param name="action">Action to perform.</param>
    /// <param name="value">New value for <see cref="ControlAction.Set"/>, or null.</param>
    /// <param name="row">Index of the row in a list that the action is for, or null for the control.</param>
    /// <param name="path">Path from <see cref="ControlEntry.ItemStates"/> of the item to <see cref="ControlAction.Set"/>, or null for the control.</param>
    /// <returns>False when the control does not support the action, or was removed, disabled or hidden since the last frame.</returns>
    public bool Act(ControlEntry entry, ControlAction action, string? value = null, int? row = null, string? path = null)
    {
        var control = entry.Control;

        if (IsOutdated)
        {
            // Another action since the last frame can have removed, disabled or hidden the control
            BuildUnpainted();
        }

        if (action == ControlAction.Press && !control.IsInPopup && Focus.TakeChange() is { } changed)
        {
            // As after a press of the mouse, the command has to see what the user has typed
            ReturnResult(changed);
            BuildUnpainted();
        }

        var canTakeInput = Ui.CanTakeInput(control);

        bool isDone;

        if (row is { } index)
        {
            canTakeInput &= index < control.Total;
            isDone = canTakeInput && (action == ControlAction.Set ? control.SetRow(Ui, index, value) : control.OnRowAction(Ui, action, index));
        }
        else if (path != null)
        {
            isDone = canTakeInput && control.SetItem(path, value);
        }
        else
        {
            isDone = action switch
            {
                // Scrolling also reaches a disabled control
                ControlAction.ScrollIntoView => TryScrollTo(control),
                ControlAction.Focus => TryFocus(control),
                ControlAction.Press => canTakeInput && control.Press(Ui, isByKey: false),
                _ => canTakeInput && control.OnAction(Ui, action, value),
            };
        }

        if (isDone)
        {
            ReturnResult(control);
        }

        // BuildUnpainted has reset the flag, also when the action failed
        IsOutdated = true;
        return isDone;
    }

    /// <summary>Moves the focus to a control. The control with the focus returns its last change to the view first.</summary>
    /// <returns>False when the control takes no focus, or was removed, disabled or hidden by that last change.</returns>
    private bool TryFocus(Control control)
    {
        if (!control.TakesFocus)
        {
            return false;
        }

        // Check again after each last change, because the view can also move the focus then
        while (control != Focus.Control)
        {
            if (!Ui.CanTakeInput(control))
            {
                return false;
            }

            if (Focus.Lose() is { } previous)
            {
                ReturnResult(previous);
                BuildUnpainted();
                continue;
            }

            Focus.Set(control);
            Ui.ScrollIntoView(control, isSmooth: true);
            control.Send(Ui, new InputEvent { Kind = InputKind.FocusGained });
        }

        return true;
    }

    /// <summary>Scrolls to a control with the next build.</summary>
    /// <returns>False when no area around the control scrolls, or the control was removed or hidden.</returns>
    private bool TryScrollTo(Control control)
    {
        if (!Ui.IsBuilt(control) || control.IsHidden || Ui.FindArea(control) == null)
        {
            return false;
        }

        Ui.ScrollIntoView(control, isSmooth: true);
        return true;
    }

    /// <summary>
    /// Whether the focus is on a viewport or elsewhere in the same page, such as in the sidebar.
    /// While a menu or dialog is open, the place counts that gets the focus back.
    /// </summary>
    public bool HasFocusAround(IViewport viewport)
    {
        foreach (var node in Ui.Nodes)
        {
            if (node is ViewportControl.State control && control.Viewport == viewport)
            {
                return Focus.IsInPage(control.Page!);
            }
        }

        return false;
    }

    /// <summary>Whether the focus is in a page, or in a page inside. While a menu or dialog is open, the place counts that gets the focus back.</summary>
    public bool HasFocusIn(Page page) => Focus.IsInPage(page);

    /// <summary>
    /// Whether <see cref="DrawList"/> is outdated.
    /// A new picture in a viewport needs a build only when the size of the picture has changed.
    /// </summary>
    /// <param name="size">Size of the window in pixels.</param>
    /// <param name="scale">Scale of the window, 1 for 100%.</param>
    /// <param name="time">Time of the frame.</param>
    public bool NeedsBuild(Size size, float scale, TimeSpan time)
    {
        var isAtlasNew = AtlasVersion != Fonts.AtlasVersion;

        if (IsOutdated || IsResized(size, scale) || isAtlasNew || time >= WakeTime)
        {
            return true;
        }

        foreach (var place in DrawList.Viewports)
        {
            if (place.PictureSize != place.Viewport.PictureSize)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether the size or scale of the window differs from the last call of <see cref="Build"/>.</summary>
    private bool IsResized(Size size, float scale) => size != DrawList.Size || scale != Scale;

    /// <summary>Builds the content without input, and paints into <see cref="DrawList"/>.</summary>
    /// <param name="size">Size of the window in pixels.</param>
    /// <param name="scale">Scale of the window, 1 for 100%.</param>
    /// <param name="time">Time of the frame.</param>
    /// <param name="isUrgent">Whether to rasterize all new glyphs and icons at once and not in the background.</param>
    public void Build(Size size, float scale, TimeSpan time, bool isUrgent = false)
    {
        if (IsResized(size, scale) && Ui.Layers.Dropdown != null)
        {
            Ui.Layers.Close();
        }

        Ui.Scale = new Scale(scale);
        Ui.Time = time;
        OpenRequestedMenu();

        do
        {
            do
            {
                LastPaintedBuild = Fonts.BeginBuild(LastPaintedBuild);
                Ui.Run(Page, LastPaintedBuild, isPainted: true);
            }
            while (HasFailedPage() || UpdateFocus());

            Ui.RemoveOldItems();
            IsOutdated = false;
            CalculateLayouts(size);

            if (Ui.ScrollToTarget())
            {
                CalculateLayouts(size);
            }

            // The layout of a narrow row can hide the button of a popover
            if (Ui.Layers.CloseLostPopover(Ui) || Focus.NeedsUpdate(Ui.Layers.Opener))
            {
                // Build again before the next input, and in the next frame
                IsOutdated = true;
                Ui.WakeAt(time);
            }

            Input.OnShown();
            UpdateTitleBar();
            Paint(size, isUrgent);

            if (Fonts.MakeRoom())
            {
                Paint(size, isUrgent);
            }

            PointerShape = Input.GetPointerShape();
        }
        while (HasFailedPage());

        AtlasVersion = Fonts.AtlasVersion;
    }

    /// <summary>Lays out the content, the dialogs below the title bar, and the open popup.</summary>
    private void CalculateLayouts(Size size)
    {
        Layout.Calculate(size);
        var top = Ui.Find(Role.TitleBar)?.Place.Bottom ?? 0;

        foreach (var dialog in Ui.Layers.Dialogs)
        {
            dialog.CalculateLayout(new Rectangle(0, top, size.Width, size.Height - top), Ui.Scale);
        }

        if (Ui.Layers.Menu is { } menu)
        {
            PopupLayout.CalculatePopup(size, menu.Anchor ?? menu.Opener.Place);
        }
    }

    /// <summary>Sets the size, menu state and controls of <see cref="DrawList.TitleBar"/> from the new layout.</summary>
    private void UpdateTitleBar()
    {
        var titleBar = DrawList.TitleBar;

        titleBar.ClearControls();
        titleBar.Height = 0;
        titleBar.SmallestWidth = 0;
        titleBar.IsMenuOpen = Ui.Layers.Menu != null;
        titleBar.IsMenuActive = Ui.Layers.IsActive;

        // Before the controls, because Add needs the height
        if (Ui.Find(Role.TitleBar) is { } bar)
        {
            titleBar.Height = bar.Place.Bottom;
            titleBar.SmallestWidth = Layout.GetSmallestWidth(bar.Element) / Scale;
        }

        foreach (var control in Input.Shown)
        {
            var place = control.Call(static (control, _) => control.PointerPlace, Ui, otherwise: Rectangle.Empty);
            titleBar.Add(Rectangle.Intersect(place, control.Clip), control.TitleBarPart);
        }
    }

    private void OpenRequestedMenu()
    {
        foreach (var page in Ui.Pages)
        {
            if (page.RequestedMenu is { } menu)
            {
                page.RequestedMenu = null;
                Ui.Layers.Open(menu);
            }
        }
    }

    /// <summary>Whether an error interrupted a page since that page was built, so that the page has to show the error.</summary>
    private bool HasFailedPage()
    {
        foreach (var page in Ui.Pages)
        {
            if (page is { HasFailed: true, RepeatedError: { } error })
            {
                // The callback has not replaced the page, which would fail in each build
                ExceptionDispatchInfo.Throw(error);
            }

            if (page.HasFailed)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Builds the content without input and without painting.</summary>
    /// <returns>Whether the content was built more than once, such as after the last change of a control.</returns>
    private bool BuildUnpainted()
    {
        OpenRequestedMenu();
        RunUnpainted(Page);
        var isRepeated = false;

        while (HasFailedPage() || UpdateFocus())
        {
            RunUnpainted(Page);
            isRepeated = true;
        }

        IsOutdated = false;
        return isRepeated;
    }

    /// <summary>Takes the focus and the mouse from removed, disabled and hidden controls. Only after a build without input.</summary>
    /// <returns>Whether the content has to be built again, after a last result of a control or a closed menu.</returns>
    private bool UpdateFocus()
    {
        var closesMenu = Ui.Layers.Menu is { } menu && (menu.IsTargetGone || !Ui.CanTakeInput(menu.Opener));

        if (closesMenu)
        {
            Ui.Layers.Close();
        }

        if (Focus.Update(Ui.Layers.Opener) is { } control)
        {
            ReturnResult(control);
            return true;
        }

        // Last, because a drag ends when the control loses the focus
        if (Input.Update() is { } released)
        {
            ReturnResult(released);
            return true;
        }

        return closesMenu;
    }

    /// <summary>Builds the content with the result of a control.</summary>
    private void ReturnResult(Control control)
    {
        if (control is PressableControl { Role: Role.MenuItem, IsClicked: true })
        {
            // The command runs for the control that had the focus before the menu
            Ui.ChosenMenu = Ui.Layers.Menu;
            Ui.Layers.Close();
        }

        try
        {
            if (Ui.IsBuilt(control.Page!.Root))
            {
                RunUnpainted(Page);
            }
            else
            {
                // Build a page that is gone alone and out of sight
                RunUnpainted(control.Page, control.Dialog);
            }
        }
        finally
        {
            // Automation continues after an error in the view. The next build must not return the result again.
            control.Call(static (control, _) => control.ClearResult(), Ui);

            // The item can have changed the text of the field that has opened the menu
            Ui.ChosenMenu?.Opener.Call(static (control, _) => control.ClearResult(), Ui);
            Ui.ChosenMenu = null;
            IsOutdated = true;
        }
    }

    /// <summary>Builds the content with the pressed shortcut.</summary>
    private void ReturnShortcut()
    {
        try
        {
            RunUnpainted(Page);
        }
        finally
        {
            // The next build must not run the command again after an error
            Ui.PressedShortcut = null;
            IsOutdated = true;
        }
    }

    private void RunUnpainted(Page page, Dialog? dialog = null) => Ui.Run(page, Fonts.BeginUnpaintedBuild(), isPainted: false, dialog);

    private void Paint(Size size, bool isUrgent)
    {
        Painter.Begin(size, Ui.Scale, isUrgent);
        Painter.Box(new Rectangle(Point.Empty, size), Theme.Current.AppMiddle);

        // A control can also show the look of the controls inside
        foreach (var node in Ui.Nodes)
        {
            if (node is Control control)
            {
                control.Look = control.FixedLook ?? new ControlLook(Input.GetState(control), Focus.HasRing(control));
            }
        }

        foreach (var node in Ui.Nodes)
        {
            if (node is Control control && (!control.IsHidden || control.IsPictureOnly))
            {
                control.Call(static (control, ui) => control.Animate(ui), Ui);
            }
        }

        var hasMoved = Layout.CalculatePicture(size);
        PaintLayer(dialog: null, isPopup: false);

        foreach (var dialog in Ui.Layers.Dialogs)
        {
            PaintLayer(dialog, isPopup: false);
        }

        if (Ui.Layers.Opener is { } opener)
        {
            PaintMenu();
            opener.Call(static (control, painter) => control.DrawAboveMenu(painter), Painter);
        }

        if (hasMoved)
        {
            // Input goes by the final places
            Layout.Calculate(size);
        }

        PaintTooltip(size);
#if DEBUG
        Inspector.Paint(Painter);
#endif
    }

    /// <summary>Paints the open menu, scaled as one picture while it grows. Input goes by the final places.</summary>
    private void PaintMenu()
    {
        var first = DrawList.Rects.Length;
        PaintLayer(Ui.Layers.TopDialog, isPopup: true);

        var scale = Ui.Layers.UpdateMenuScale(Ui);

        if (scale < 1)
        {
            DrawList.Scale(first, PopupLayout.PopupOrigin, scale);
        }
    }

    /// <summary>Lays out and paints the tooltip above everything else, if one shows now.</summary>
    private void PaintTooltip(Size size)
    {
        var tooltip = Ui.Layers.Tooltip;
        Input.UpdateTooltip();

        if (tooltip.Update(Ui) is { } anchor)
        {
            TooltipLayout.Begin(Ui.Scale);
            TooltipLayout.Add(Tooltip.Style, tooltip);
            TooltipLayout.CalculatePopup(size, anchor);
            Painter.Draw(tooltip);
        }
    }

    private void PaintLayer(Dialog? dialog, bool isPopup)
    {
        PaintControls(dialog, isPopup, isRaised: false);
        PaintControls(dialog, isPopup, isRaised: true);
        Painter.EndLayer();
    }

    private void PaintControls(Dialog? dialog, bool isPopup, bool isRaised)
    {
        foreach (var node in Ui.Nodes)
        {
            if (node is not Control control || control.Dialog != dialog || control.IsInPopup != isPopup || control.IsRaised != isRaised)
            {
                continue;
            }

            if (!control.IsBehind)
            {
                Painter.Draw(control);
            }
            else if (control is ViewportControl.State { Viewport: { } viewport, IsHidden: false })
            {
                // Only tells the viewer the size of the picture
                DrawList.AddViewport(viewport, control.PointerPlace);
            }
        }
    }
}
