using Avalonia;
using Avalonia.Input;

namespace ThixPdf.Editor;

/// <summary>The pointer on the pages: the panel finds the page and the point in points, the editor's tool decides (PdfEditor.Input).</summary>
public sealed partial class PagesPanel
{
    private bool _isPressed;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_pages.Count == 0)
        {
            return;
        }

        Focus();
        var position = e.GetPosition(this);
        var page = PageAt(position);
        if (page < 0)
        {
            return;
        }

        var point = e.GetCurrentPoint(this);
        if (point.Properties.IsRightButtonPressed)
        {
            _editor.ContextRequested(page, ToPage(page, position), position);
            return;
        }

        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        _isPressed = true;
        e.Pointer.Capture(this);
        _editor.PointerPressed(page, ToPage(page, position), position, e.ClickCount, e.KeyModifiers);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_pages.Count == 0)
        {
            return;
        }

        var position = e.GetPosition(this);
        var page = PageAt(position);
        if (page < 0)
        {
            return;
        }

        _editor.PointerMoved(page, ToPage(page, position), position, _isPressed, e.KeyModifiers);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_isPressed)
        {
            return;
        }

        _isPressed = false;
        e.Pointer.Capture(null);
        var position = e.GetPosition(this);
        var page = _pages.Count == 0 ? -1 : PageAt(position);
        if (page >= 0)
        {
            _editor.PointerReleased(page, ToPage(page, position), position, e.KeyModifiers);
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_isPressed)
        {
            _isPressed = false;
            _editor.CancelGesture();
        }
    }
}
