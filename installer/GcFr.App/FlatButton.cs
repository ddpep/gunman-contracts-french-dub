using System.Drawing.Drawing2D;

namespace GcFr.App;

/// <summary>
/// A button that paints itself. WinForms draws the text of a disabled flat button with a dark
/// shadow colour, which is unreadable on this dark theme ("Désinstaller" disappeared), so the
/// palette is chosen here for every state.
/// </summary>
sealed class FlatButton : Button
{
    public Color Hover = Color.Empty;
    public Color BorderColour = Color.Empty;
    public Color DisabledBack = Color.Empty;
    public Color DisabledText = Color.Empty;

    bool hot, down;

    public FlatButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                 | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e)
    {
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.None;
        var back = !Enabled ? (DisabledBack.IsEmpty ? Mix(BackColor, Color.Black, 0.35f) : DisabledBack)
                 : down ? Mix(BackColor, Color.Black, 0.18f)
                 : hot && !Hover.IsEmpty ? Hover
                 : BackColor;
        using (var brush = new SolidBrush(back))
            g.FillRectangle(brush, ClientRectangle);
        if (BorderColour != Color.Empty)
            using (var pen = new Pen(Enabled ? BorderColour : Mix(BorderColour, back, 0.45f)))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);

        var fore = Enabled ? ForeColor : (DisabledText.IsEmpty ? Mix(ForeColor, back, 0.45f) : DisabledText);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
            | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    static Color Mix(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t),
        (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
}
