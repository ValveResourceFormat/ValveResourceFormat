using System.Drawing;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Core;

/// <summary>Handles the input of a window, and builds, lays out and paints the content, without a native window or GPU. UI thread only.</summary>
public sealed class UiWindow
{
    private readonly Fonts Fonts;
    private readonly Action? RunPosted;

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
    public float Scale { get; private set; }

    /// <summary>Whether an icon was still missing in the last call of <see cref="Build"/>, because icons are rasterized in the background.</summary>
    public bool LacksIcons => Painter.LacksIcons;

    /// <summary>Time of the next build when nothing else happens until then, or null.</summary>
    public TimeSpan? WakeTime => Ui.WakeTime;

    /// <summary>Shape of the pointer over the content of the last call of <see cref="Build"/>.</summary>
    public PointerShape PointerShape => Input.PointerShape;

    /// <summary>Place of the caret in the last call of <see cref="Build"/>. Null when the focused control takes no text, or while a menu is open.</summary>
    public Rectangle? CaretPlace => Ui.Layers.Menu == null ? Focus.Control?.CaretPlace : null;

    /// <summary>Settings of the system for mouse, keyboard and transitions.</summary>
    public InputSettings InputSettings
    {
        get => Ui.InputSettings;
        set => Ui.InputSettings = value;
    }

    /// <summary>Whether the clipboard has a text to paste.</summary>
    public bool CanPaste
    {
        get => Ui.CanPaste;
        set => Ui.CanPaste = value;
    }

    /// <summary>Whether the window takes no input of the mouse and keyboard, because a native dialog is open.</summary>
    public bool IsBlocked
    {
        get => Input.IsBlocked;
        set
        {
            Input.IsBlocked = value;
            IsOutdated = true;
        }
    }

    /// <param name="fonts">Fonts of all windows.</param>
    /// <param name="buildContent">Callback that builds the content. Can run several times per frame, and must change state only for the result of a control.</param>
    /// <param name="runPosted">Callback that runs the work that the content has posted, after each build with the result of a control.</param>
    public UiWindow(Fonts fonts, Action<Ui> buildContent, Action? runPosted = null)
    {
        Fonts = fonts;
        RunPosted = runPosted;
        Page = new Page(buildContent);
        Ui = new Ui(Layout, PopupLayout, fonts);
        Focus = Ui.Focus;
        Input = new InputRouter(Ui, Focus, Ui.Layers);
        Painter = new Painter(DrawList, fonts);
#if DEBUG
        Inspector = new LayoutInspector(Ui, Layout, PopupLayout);
#endif
    }

    /// <summary>Makes the next input or frame build the content. Call after other code has run, which may have changed the content.</summary>
    public void SetOutdated() => IsOutdated = true;

    /// <summary>
    /// Passes an input to a control. When the control uses the input, builds the content once to return the result to the view.
    /// Call <see cref="Build"/> after the last input of a frame.
    /// </summary>
    /// <param name="input">Input to handle.</param>
    /// <param name="time">Time of the frame.</param>
    public void HandleInput(in InputEvent input, TimeSpan time)
    {
#if DEBUG
        if (Inspector.Handle(input))
        {
            IsOutdated = true;
            return;
        }
#endif

        Ui.Time = time;
        bool isHandled;

        do
        {
            if (IsOutdated)
            {
                // Let the input reach a control that has just opened, and none that was removed, disabled or hidden
                BuildUnpainted(time);
            }

            var menu = Ui.Layers.Menu;
            isHandled = Input.Handle(input, out var control);

            IsOutdated |= HasFailedPage() || Ui.Layers.Menu != menu;

            if (control != null)
            {
                // Before the input is handled, the control has only lost the focus
                Ui.UsedControl = isHandled ? control : null;
                ReturnResult(control, time);
            }
            else if (Ui.PressedShortcut != null)
            {
                ReturnShortcut(time);
            }
        }
        while (!isHandled);
    }

    /// <summary>Takes the text that a control has copied since the last call, or null.</summary>
    public string? TakeCopiedText()
    {
        var text = Ui.CopiedText;
        Ui.CopiedText = null;
        return text;
    }

    /// <summary>Whether a control has called <see cref="Ui.Paste"/> since the last call.</summary>
    public bool TakeRequestedPaste()
    {
        var hasRequested = Ui.HasRequestedPaste;
        Ui.HasRequestedPaste = false;
        return hasRequested;
    }

    /// <summary>Whether a control has called <see cref="Ui.EndComposition"/> since the last call.</summary>
    public bool TakeEndedComposition()
    {
        var hasEnded = Ui.HasEndedComposition;
        Ui.HasEndedComposition = false;
        return hasEnded;
    }

    /// <summary>Describes all controls of the last call of <see cref="Build"/> in reading order, hidden ones included.</summary>
    public List<ControlEntry> Describe()
    {
        var entries = new List<ControlEntry>();

        foreach (var node in Ui.Nodes)
        {
            if (node is not Control control)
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

    /// <summary>Gets the place of a control at the end of the transitions of all areas around.</summary>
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
#endif

    /// <summary>
    /// Performs an action on a control, and builds the content once to return the result to the view.
    /// Call between two frames, and only for a control that a user can reach. The next frame shows the change.
    /// </summary>
    /// <param name="entry">Entry of the control from <see cref="Describe"/> after the last frame.</param>
    /// <param name="action">Action to perform.</param>
    /// <param name="value">New value for <see cref="ControlAction.Set"/>, or null.</param>
    /// <returns>False when the control does not support the action, or was removed, disabled or hidden before taking the focus.</returns>
    public bool Act(ControlEntry entry, ControlAction action, string? value = null)
    {
        var control = entry.Control;

        var isDone = action switch
        {
            ControlAction.Focus => TryFocus(control),
            ControlAction.ScrollIntoView => TryScrollTo(control),
            _ => control.OnAction(Ui, action, value),
        };

        if (isDone)
        {
            Ui.UsedControl = control;
            ReturnResult(control, Ui.Time);
        }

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
                // Show the last change, which was built without painting
                IsOutdated = true;
                return false;
            }

            if (Focus.Lose() is { } previous)
            {
                ReturnResult(previous, Ui.Time);
                BuildUnpainted(Ui.Time);
                continue;
            }

            Focus.Set(control);
            Ui.ScrollIntoView(control, isSmooth: true);
            control.Send(Ui, new InputEvent { Kind = InputKind.FocusGained });
        }

        return true;
    }

    /// <summary>Scrolls to a control with the next build.</summary>
    /// <returns>False when no area around the control scrolls.</returns>
    private bool TryScrollTo(Control control)
    {
        if (Ui.FindArea(control) == null)
        {
            return false;
        }

        Ui.ScrollIntoView(control, isSmooth: true);
        return true;
    }

    /// <summary>
    /// Whether <see cref="DrawList"/> is outdated.
    /// A new picture in a viewport needs a build only when the size of the picture has changed.
    /// </summary>
    /// <param name="size">Size of the window in pixels.</param>
    /// <param name="scale">Scale of the window, 1 for 100%.</param>
    /// <param name="time">Time of the frame.</param>
    public bool NeedsBuild(Size size, float scale, TimeSpan time)
    {
        if (IsOutdated || size != DrawList.Size || scale != Scale || time >= WakeTime || AtlasVersion != Fonts.AtlasVersion)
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

    /// <summary>Builds the content without input, and paints into <see cref="DrawList"/>.</summary>
    /// <param name="size">Size of the window in pixels.</param>
    /// <param name="scale">Scale of the window, 1 for 100%.</param>
    /// <param name="time">Time of the frame.</param>
    public void Build(Size size, float scale, TimeSpan time)
    {
        Scale = scale;
        OpenRequestedMenu();

        do
        {
            do
            {
                LastPaintedBuild = Fonts.BeginBuild(LastPaintedBuild);
                Ui.Run(Page, new Scale(Scale), time, LastPaintedBuild);
            }
            while (HasFailedPage() || UpdateFocus(time));

            Ui.RemoveOldItems();
            IsOutdated = false;
            CalculateLayouts(size);

            if (Ui.ScrollToTarget())
            {
                CalculateLayouts(size);
            }

            if (Focus.HasNewTarget(Ui.Layers.Opener))
            {
                // Build again before the next input, and in the next frame
                IsOutdated = true;
                Ui.WakeAt(time);
            }

            Input.OnShown();
            UpdateTitleBar();
            Paint(size);

            if (Fonts.MakeRoom())
            {
                Paint(size);
            }
        }
        while (HasFailedPage());

        AtlasVersion = Fonts.AtlasVersion;
    }

    /// <summary>Lays out the content and the open popup.</summary>
    private void CalculateLayouts(Size size)
    {
        Layout.Calculate(size);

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
        foreach (var node in Ui.Nodes)
        {
            if (node is Control { Role: Role.TitleBar } bar)
            {
                titleBar.Height = bar.Place.Bottom;
                titleBar.SmallestWidth = Layout.GetSmallestWidth(bar.Element) / Scale;
            }
        }

        foreach (var node in Ui.Nodes)
        {
            if (node is Control { IsInteractive: true, IsHidden: false } control)
            {
                titleBar.Add(Rectangle.Intersect(control.PointerPlace, control.Clip), control.TitleBarPart);
            }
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
            if (page.HasFailed)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Builds the content without input and without painting.</summary>
    private void BuildUnpainted(TimeSpan time)
    {
        OpenRequestedMenu();

        do
        {
            RunUnpainted(Page, time);
        }
        while (HasFailedPage() || UpdateFocus(time));

        IsOutdated = false;
    }

    /// <summary>Takes the focus and the mouse from removed, disabled and hidden controls. Only after a build without input.</summary>
    /// <returns>Whether the content has to be built again, because a control has returned a result or a menu has closed.</returns>
    private bool UpdateFocus(TimeSpan time)
    {
        Input.Update();

        var closesMenu = Ui.Layers.Opener is { } opener && !Ui.CanTakeInput(opener);

        if (closesMenu)
        {
            Ui.Layers.Close();
        }

        if (Focus.Update(Ui.Layers.Opener) is not { } control)
        {
            return closesMenu;
        }

        ReturnResult(control, time);
        return true;
    }

    /// <summary>Builds the content with the result of a control, and runs the work that the view has posted.</summary>
    private void ReturnResult(Control control, TimeSpan time)
    {
        if (control is { Role: Role.MenuItem, IsClicked: true })
        {
            // The command runs for the control that had the focus before the menu
            Ui.ChosenMenu = Ui.Layers.Menu;
            Ui.Layers.Close();
        }

        // Build a page that is gone alone and out of sight
        var page = control.Page!;
        var builtPage = Ui.IsBuilt(page.Root) ? Page : page;

        try
        {
            RunUnpainted(builtPage, time);
        }
        finally
        {
            // Automation continues after an error in the view. The next build must not return the result again.
            control.ClearResult();
            Ui.UsedControl = null;

            // The item can have changed the text of the field that has opened the menu
            Ui.ChosenMenu?.Opener.ClearResult();
            Ui.ChosenMenu = null;
            IsOutdated = true;
        }

        RunPosted?.Invoke();
    }

    /// <summary>Builds the content with the pressed shortcut, and runs the work that the view has posted.</summary>
    private void ReturnShortcut(TimeSpan time)
    {
        RunUnpainted(Page, time);
        Ui.PressedShortcut = null;
        IsOutdated = true;

        RunPosted?.Invoke();
    }

    private void RunUnpainted(Page page, TimeSpan time) => Ui.Run(page, new Scale(Scale), time, Fonts.BeginUnpaintedBuild());

    private void Paint(Size size)
    {
        Painter.Begin(size, new Scale(Scale));
        Painter.Box(new Rectangle(Point.Empty, size), Theme.Current.AppMiddle);

        // A control can also show the look of the controls inside
        foreach (var node in Ui.Nodes)
        {
            if (node is Control control)
            {
                control.Look = control.FixedLook ?? new ControlLook(Input.GetState(control), Focus.HasRing(control));
            }
        }

        PaintLayer(isPopup: false);
        PaintLayer(isPopup: true);
        PaintTooltip(size);
#if DEBUG
        Inspector.Paint(Painter);
#endif
    }

    /// <summary>Lays out and paints the tooltip above everything else, if one shows now.</summary>
    private void PaintTooltip(Size size)
    {
        var tooltip = Ui.Layers.Tooltip;
        Input.UpdateTooltip();

        if (tooltip.Update(Ui) is { } anchor)
        {
            TooltipLayout.Begin(new Scale(Scale));
            TooltipLayout.Add(Tooltip.Style, tooltip);
            TooltipLayout.CalculatePopup(size, anchor);
            Painter.Draw(tooltip);
        }
    }

    private void PaintLayer(bool isPopup)
    {
        foreach (var node in Ui.Nodes)
        {
            if (node is Control control && control.IsInPopup == isPopup)
            {
                Painter.Draw(control);
            }
        }

        Painter.EndLayer();
    }
}
