using System;
using System.Drawing;
using System.Windows.Forms;

namespace UserTeamRoleInspector
{
    /// <summary>
    /// One half of a Users|Teams or Grid|Cards toggle. Looks like a flat button, but is a radio button:
    /// a screen reader says which one is on, Tab stops at the pair once, and the arrow keys switch.
    /// </summary>
    internal sealed class PillButton : RadioButton
    {
        public PillButton()
        {
            Appearance = Appearance.Button;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnCheckedChanged(EventArgs e)
        {
            base.OnCheckedChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var highContrast = SystemInformation.HighContrast;
            var back = !Checked ? SystemColors.Control : highContrast ? SystemColors.Highlight : Color.FromArgb(0, 110, 190);
            var ink = !Enabled ? SystemColors.GrayText
                : !Checked ? SystemColors.ControlText
                : highContrast ? SystemColors.HighlightText : Color.White;
            if (!Enabled) back = Checked ? SystemColors.ControlLight : SystemColors.Control;

            using (var brush = new SolidBrush(back))
                e.Graphics.FillRectangle(brush, ClientRectangle);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -3, -3), ink, back);
        }
    }
}
