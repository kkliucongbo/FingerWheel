using System.Drawing.Drawing2D;

namespace WheelMenu;

internal sealed class SettingsToggle : CheckBox
{
    public SettingsToggle(string caption)
    {
        AutoSize = false;
        Size = new Size(48, 28);
        Text = caption;
        AccessibleName = Text;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics graphics = e.Graphics;
        graphics.Clear(BackColor);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var track = RectangleF.Inflate(ClientRectangle, -3, -4);
        using var shape = new GraphicsPath();
        shape.AddArc(track.Left, track.Top, track.Height, track.Height, 90, 180);
        shape.AddArc(track.Right - track.Height, track.Top, track.Height, track.Height, 270, 180);
        shape.CloseFigure();

        var trackColor = Checked ? Color.FromArgb(9, 104, 94) : Color.FromArgb(129, 153, 151);
        using var trackBrush = new SolidBrush(Enabled ? trackColor : Color.FromArgb(173, 185, 183));
        graphics.FillPath(trackBrush, shape);
        float inset = track.Height * .17f;
        float diameter = track.Height - 2 * inset;
        var thumb = new RectangleF(Checked ? track.Right - inset - diameter : track.Left + inset,
            track.Top + inset, diameter, diameter);
        using var thumbBrush = new SolidBrush(Color.White);
        graphics.FillEllipse(thumbBrush, thumb);
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(graphics, ClientRectangle);
    }

    protected override void OnCheckedChanged(EventArgs e)
    {
        base.OnCheckedChanged(e);
        Invalidate();
    }
}
