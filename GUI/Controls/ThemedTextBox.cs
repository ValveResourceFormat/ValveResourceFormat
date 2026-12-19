using System.ComponentModel;
using System.Windows.Forms;
using GUI.Utils;

namespace GUI.Controls
{
    public class ThemedTextBox : TextBox
    {
        protected override bool DoubleBuffered { get; set; } = true;

        public ThemedTextBox() : base()
        {
            Margin = new Padding(0, 3, 0, 3);
        }
        protected override void OnCreateControl()
        {
            base.OnCreateControl();

            var colors = Themer.CurrentThemeColors;

            // A borderless box takes the color of the bar around it
            BackColor = BorderStyle == BorderStyle.None ? colors.AppMiddle : colors.AppSoft;
            ForeColor = colors.Contrast;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            // A single-line edit control beeps when Enter reaches it
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
            }
        }

        public event EventHandler? CustomTextChanged;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        private bool FireCustomTextChanged = true;

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);

            if (FireCustomTextChanged && CustomTextChanged != null)
            {
                CustomTextChanged(this, e);
            }
        }

        public void SetTextWithoutCustomEvent(string text)
        {
            FireCustomTextChanged = false;
            Text = text;
            FireCustomTextChanged = true;
        }
    }
}
