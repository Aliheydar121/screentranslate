using System.Drawing.Drawing2D;
using ScreenTranslate.App.Interop;

namespace ScreenTranslate.App.Views;

/// <summary>
/// Dimmed, borderless, top-most overlay covering one monitor. The user drags a rectangle;
/// <see cref="RegionSelected"/> reports it in physical screen coordinates. Esc or right-click cancels.
/// Selection is confined to the monitor this overlay covers.
/// </summary>
internal sealed class SelectionOverlayForm : Form
{
    private const int MinimumSelectionPx = 8;

    private readonly Rectangle _screenBounds;
    private Point _dragStart;
    private Rectangle _selection;
    private bool _dragging;
    private bool _completed;

    public SelectionOverlayForm(Rectangle screenBounds)
    {
        _screenBounds = screenBounds;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Bounds = screenBounds;
        BackColor = Color.Black;
        Opacity = 0.35;
        Cursor = Cursors.Cross;
        DoubleBuffered = true;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;
        Text = "ScreenTranslate selection";
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
    }

    public event Action<Rectangle>? RegionSelected;

    public event Action? Cancelled;

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Activate();
        Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            Cancel();
            return;
        }

        base.OnKeyDown(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right)
        {
            Cancel();
            return;
        }

        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        _dragging = true;
        _dragStart = e.Location;
        _selection = new Rectangle(e.Location, Size.Empty);
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        var left = Math.Min(_dragStart.X, e.X);
        var top = Math.Min(_dragStart.Y, e.Y);
        var right = Math.Max(_dragStart.X, e.X);
        var bottom = Math.Max(_dragStart.Y, e.Y);
        _selection = new Rectangle(left, top, right - left, bottom - top);
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || !_dragging)
        {
            return;
        }

        _dragging = false;
        if (_selection.Width < MinimumSelectionPx || _selection.Height < MinimumSelectionPx)
        {
            Cancel();
            return;
        }

        _completed = true;
        var region = new Rectangle(
            _screenBounds.X + _selection.X,
            _screenBounds.Y + _selection.Y,
            _selection.Width,
            _selection.Height);
        RegionSelected?.Invoke(region);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_selection.Width <= 0 || _selection.Height <= 0)
        {
            return;
        }

        using var fill = new SolidBrush(Color.FromArgb(28, 255, 255, 255));
        e.Graphics.FillRectangle(fill, _selection);

        using var border = new Pen(Color.DeepSkyBlue, 2f) { Alignment = PenAlignment.Inset };
        e.Graphics.DrawRectangle(border, _selection);

        var label = $"{_selection.Width} × {_selection.Height}";
        using var font = new Font("Segoe UI", 9f);
        var textSize = e.Graphics.MeasureString(label, font);
        var labelX = _selection.X;
        var labelY = _selection.Y - textSize.Height - 6f;
        if (labelY < 0f)
        {
            labelY = _selection.Y + 6f;
        }

        e.Graphics.FillRectangle(Brushes.Black, labelX, labelY, textSize.Width, textSize.Height);
        e.Graphics.DrawString(label, font, Brushes.White, labelX, labelY);
    }

    private void Cancel()
    {
        if (_completed)
        {
            return;
        }

        _completed = true;
        Cancelled?.Invoke();
    }
}
