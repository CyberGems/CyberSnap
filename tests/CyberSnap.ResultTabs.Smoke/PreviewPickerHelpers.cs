using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using CyberSnap.Native;
using CyberSnap.UI;

internal static partial class Program
{
    // WPF only hands out keyboard focus while the owning window is active, and a live desktop can
    // give the foreground to another app at any moment, so activate the picker's owner and retry a
    // bounded number of times before requiring focus.
    private static void FocusWithOwnerActive(FrameworkElement picker, UIElement field, string description)
        => FocusWithOwnerActive(Window.GetWindow(picker), field, description);

    // A field whose popup closed is detached from the presentation source and can never take
    // focus. Report that separately so callers can reopen the picker and re-read the field
    // instead of asserting against a stale TextBox.
    private static bool TryFocusWithOwnerActive(UIElement field)
    {
        bool focused = field.Focus();
        for (int attempt = 0; attempt < 5 && !focused; attempt++)
        {
            // Popup fields live in their own top-level window. Activating the preview owner here
            // would steal the foreground from that popup and keep WPF from focusing its fields.
            if (PresentationSource.FromVisual(field) is not HwndSource source) return false;
            User32.SetForegroundWindow(source.Handle);
            Pump();
            Thread.Sleep(20);
            focused = field.Focus();
        }
        return focused;
    }

    // Popup content does not resolve through Window.GetWindow, so the owner is kept only for the
    // diagnostic state in the assertion; activation uses the field's own top-level window.
    private static void FocusWithOwnerActive(Window owner, UIElement field, string description)
        => Assert(TryFocusWithOwnerActive(field), description + $" (ownerActive={owner?.IsActive})");

    // Clicking a preview color button creates the picker, but the preview closes it again as soon
    // as it loses focus (CapturePreviewDialog.Background closes on Deactivated and LocationChanged
    // and nulls both fields). A live desktop can hand focus to another app at any moment, so
    // re-activate and click a bounded number of times instead of dereferencing the null it leaves.
    // Returns the picker the preview currently hosts, reopening it only when it is closed.
    private static FrameworkElement OpenPreviewColorPicker(CapturePreviewDialog preview, Button button)
    {
        Popup? popup = null;
        FrameworkElement? picker = null;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            popup = Field(preview, "_previewBackgroundColorPopup") as Popup;
            picker = Field(preview, "_previewBackgroundColorPicker") as FrameworkElement;
            if (popup is { IsOpen: true } && picker is not null) break;
            preview.Activate();
            Pump();
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump();
        }
        Assert(popup is { IsOpen: true } && picker is not null,
            $"the preview color picker opens from {button.Name} (active={preview.IsActive})");
        return picker!;
    }
}
