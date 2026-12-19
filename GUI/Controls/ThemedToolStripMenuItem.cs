using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using GUI.Utils;
using Windows.Win32.Graphics.Dwm;

namespace GUI.Controls;

public class ThemedToolStripMenuItem : ToolStripMenuItem
{
    public ThemedToolStripMenuItem()
    {
        DropDown.HandleCreated += OnDropDownHandleCreated;
    }

    private static void OnDropDownHandleCreated(object? sender, EventArgs e)
    {
        if (sender is not ToolStripDropDown dropDown || dropDown.Handle == IntPtr.Zero)
        {
            return;
        }

        unsafe
        {
            var cornerPreference = DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUND;
            Windows.Win32.PInvoke.DwmSetWindowAttribute(
                (Windows.Win32.Foundation.HWND)dropDown.Handle,
                DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE,
                &cornerPreference,
                sizeof(DWM_WINDOW_CORNER_PREFERENCE));
        }
    }

    /// <summary>Renders the item on the theme's attention background.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Highlighted
    {
        get;
        set
        {
            field = value;
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override Image? Image
    {
        get => base.Image;
        set => base.Image = value;
    }

#if DEBUG
    [TypeConverter(typeof(SvgResourceNameConverter))]
#endif
    [Description("Will override the image from the designer"), Category("Appearance")]
    public string SVGImageResourceName
    {
        get;
        set
        {
            field = value;

            if (string.IsNullOrEmpty(value))
            {
                return;
            }

            LoadSvgImage();
        }
    } = string.Empty;

    protected override void OnOwnerChanged(EventArgs e)
    {
        base.OnOwnerChanged(e);

        LoadSvgImage();
    }

    private void LoadSvgImage()
    {
        if (string.IsNullOrEmpty(SVGImageResourceName))
        {
            return;
        }

        if (Owner is null)
        {
            return;
        }

        // Skip svg icons in design mode, AppIcons is not loaded
        if (DesignMode)
        {
            return;
        }

        var iconName = Path.GetFileNameWithoutExtension(SVGImageResourceName.AsSpan("GUI.Icons.".Length)).ToString();
        Image = Themer.SvgToBitmap(AppIcons.ExtensionSVGS[iconName], Owner.ImageScalingSize.Width, Owner.ImageScalingSize.Height);
    }
}
