using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using GUI.Types.Exporter;
using GUI.Types.GLViewers;
using GUI.Utils;

namespace GUI.Controls;

internal class MainTabs : ThemedTabControl
{
    private int _closeButtonSize;
    private int CloseButtonSize
    {
        set { _closeButtonSize = value; RightSideTextPadding = _closeButtonSize + this.AdjustForDPI(10); }
        get { return _closeButtonSize; }
    }

    private int tabHeight;
    [Description("Height of tabs"), Category("Appearance")]
    public new int TabHeight
    {
        get { return tabHeight; }
        set { tabHeight = this.AdjustForDPI(value); SetCloseButtonSize(); }
    }

    private readonly ToolTip tabToolTip = new();
    private int lastHoveredTabIndex = -1;
    private readonly Timer tooltipTimer = new();
    private int pendingTooltipTabIndex = -1;

    public MainTabs()
    {
        SetCloseButtonSize();

        tabToolTip.ShowAlways = true;
        tabToolTip.Active = true;

        tooltipTimer.Interval = 1000; // 1 second delay
        tooltipTimer.Tick += TooltipTimer_Tick;
    }

    public bool OpenTab(string name)
    {
        foreach (TabPage tabPage in TabPages)
        {
            if (tabPage.Name == name)
            {
                SelectTab(tabPage);
                return true;
            }
        }

        return false;
    }

    private void TooltipTimer_Tick(object? sender, EventArgs e)
    {
        tooltipTimer.Stop();

        if (pendingTooltipTabIndex >= 0 && pendingTooltipTabIndex < TabPages.Count)
        {
            var tabText = TabPages[pendingTooltipTabIndex].Text;
            var mousePos = PointToClient(Cursor.Position);
            tabToolTip.Show(tabText, this, mousePos.X, mousePos.Y + 20, 3000);
        }
    }

    private void SetCloseButtonSize()
    {
        CloseButtonSize = TabHeight / 4;
    }

    protected int CloseButtonHoveredIndex { get; private set; } = -1;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        var hoveredTabIndex = -1;
        var oldCloseButtonHoveredIndex = CloseButtonHoveredIndex;
        CloseButtonHoveredIndex = -1;

        for (var i = 1; i < TabCount; i++)
        {
            var tabRect = GetDisplayTabRect(i);

            if (tabRect.Contains(e.Location))
            {
                hoveredTabIndex = i;

                if (GetCloseButtonRect(tabRect, this.AdjustForDPI(10)).Contains(PointToClient(Cursor.Position)))
                {
                    CloseButtonHoveredIndex = i;
                }

                break;
            }
        }

        // Update tooltip when hovering over a different tab
        if (hoveredTabIndex != lastHoveredTabIndex)
        {
            tooltipTimer.Stop();
            tabToolTip.Hide(this);

            if (hoveredTabIndex >= 0 && hoveredTabIndex < TabPages.Count)
            {
                pendingTooltipTabIndex = hoveredTabIndex;
                tooltipTimer.Start();
            }
            else
            {
                pendingTooltipTabIndex = -1;
            }

            lastHoveredTabIndex = hoveredTabIndex;
        }

        if (oldCloseButtonHoveredIndex != CloseButtonHoveredIndex)
        {
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        tooltipTimer.Stop();
        tabToolTip.Hide(this);
        lastHoveredTabIndex = -1;
        pendingTooltipTabIndex = -1;
    }

    public int GetTabIndex(TabPage tab)
    {
        for (var i = 0; i < TabPages.Count; i++)
        {
            if (TabPages[i] == tab)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Asked before a tab is closed, returns whether to close it.
    /// </summary>
    public Func<TabPage, bool>? ConfirmClose { get; set; }

    /// <returns><see langword="false"/> when closing the tab was cancelled.</returns>
    public bool CloseTab(TabPage tab, bool skipConfirmation = false)
    {
        var tabIndex = GetTabIndex(tab);

        //The console cannot be closed!
        if (tabIndex < 1)
        {
            return true;
        }

        if (!skipConfirmation && ConfirmClose?.Invoke(tab) == false)
        {
            return false;
        }

        tabIndex = GetTabIndex(tab);

        if (tabIndex < 1)
        {
            return true;
        }

        var isClosingCurrentTab = tabIndex == SelectedIndex;

        Log.Info(nameof(MainForm), $"Closing {tab.Text}");

        RenderLoopThread.UnsetIfInside(tab);

        // Release the viewer's GL objects while its window is intact, before the tab is hidden and removed
        (tab.Tag as ExportData)?.DisposeContents();

        if (isClosingCurrentTab && tabIndex > 0)
        {
            SelectedIndex = tabIndex - 1;
        }

        if (Program.MainForm?.explorerControl is { } explorerControl && tab.Contains(explorerControl))
        {
            explorerControl.Parent?.Controls.Remove(explorerControl);
        }

        TabPages.Remove(tab);
        tab.Dispose();

        return true;
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);

        if (e.Button == MouseButtons.Left && CloseButtonHoveredIndex > -1)
        {
            CloseTab(TabPages[CloseButtonHoveredIndex]);
        }
    }

    private Rectangle GetCloseButtonRect(Rectangle tabRect, int padding = 0)
    {
        var closeButtonSize = CloseButtonSize + padding;
        var closeButtonCenteringOffset = (tabRect.Top - closeButtonSize + TabHeight) / 2;
        return new Rectangle(tabRect.Right - closeButtonCenteringOffset - closeButtonSize, closeButtonCenteringOffset, closeButtonSize, closeButtonSize);
    }

    protected override void DrawStrip(Graphics g, int stripHeight)
    {
        base.DrawStrip(g, stripHeight);

        // skip first tab as it can never be closed
        for (var i = 1; i < TabCount; i++)
        {
            var isSelected = SelectedIndex == i;
            var isHovered = HoveredIndex == i;

            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var textColor = ForeColor;

            if (isSelected || isHovered)
            {
                textColor = SelectedForeColor;
            }

            using var closeButtonPen = new Pen(textColor);
            closeButtonPen.Width = this.AdjustForDPI(1);

            if (CloseButtonHoveredIndex == i)
            {
                var closeButtonRectCircle = GetCloseButtonRect(GetDisplayTabRect(i), this.AdjustForDPI(10));

                var closeButtonCircleColor = BackColor;

                if (isSelected)
                {
                    closeButtonCircleColor = SelectTabColor;
                }
                else if (isHovered)
                {
                    closeButtonCircleColor = HoverColor;
                }

                closeButtonCircleColor = Themer.CurrentThemeColors.ColorMode == SystemColorMode.Dark
                    ? ControlPaint.Light(closeButtonCircleColor, 0.4f)
                    : ControlPaint.Dark(closeButtonCircleColor, 0.01f);

                using Brush closeButtonCircleBrush = new SolidBrush(closeButtonCircleColor);
                g.FillEllipse(closeButtonCircleBrush, closeButtonRectCircle);
            }
            var closeButtonRectX = GetCloseButtonRect(GetDisplayTabRect(i));

            g.DrawLine(closeButtonPen, closeButtonRectX.X, closeButtonRectX.Y, closeButtonRectX.Right, closeButtonRectX.Bottom);
            g.DrawLine(closeButtonPen, closeButtonRectX.X, closeButtonRectX.Bottom, closeButtonRectX.Right, closeButtonRectX.Top);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            tooltipTimer?.Stop();
            tooltipTimer?.Dispose();
            tabToolTip?.Dispose();
        }
        base.Dispose(disposing);
    }
}
