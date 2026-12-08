namespace Server.MirForms.VisualMapInfo.Control
{
    internal sealed class MapRegionHighlight : System.Windows.Forms.Control
    {
        internal MapRegionHighlight()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            ForeColor = Color.Lime;
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ControlPaint.DrawBorder(e.Graphics, ClientRectangle,
                ForeColor, 2, ButtonBorderStyle.Solid, ForeColor, 2, ButtonBorderStyle.Solid,
                ForeColor, 2, ButtonBorderStyle.Solid, ForeColor, 2, ButtonBorderStyle.Solid);
        }
    }
}
