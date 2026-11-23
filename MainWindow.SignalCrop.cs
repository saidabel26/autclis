using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Autclis;

/// <summary>
/// The signal crop panel: an overlay inside the main window. While it is open the window grows (with a
/// short animation) so the capture can be cropped precisely, then returns to its previous size,
/// position and mode.
/// </summary>
public partial class MainWindow
{
    private const double CropAnimationMs = 200;

    private sealed record WindowGeometry(double Left, double Top, double Width, double Height, double MinWidth, double MinHeight);

    private WindowGeometry? _cropRestoreGeometry;
    private TaskCompletionSource<bool>? _cropDecision;
    private double _cropScale = 1;
    private int _cropPixelWidth;
    private int _cropPixelHeight;
    private Point? _cropDragStart;
    private Rect _cropDragRect = Rect.Empty;

    private bool IsCropSessionOpen => _cropRestoreGeometry is not null;

    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    /// <summary>
    /// Shows a capture in the crop panel and waits for Save or Cancel. Opens the panel (growing the
    /// window) if it is not open yet; call <see cref="EndCropSessionAsync"/> when all crops are done.
    /// Returns the wait point, or null if cancelled or unusable.
    /// </summary>
    private async Task<WaitPoint?> AskForWaitPointAsync(ScreenDetector.Frame frame, ScreenDetector.ClientArea client, long timestampMs, string header, WaitMode suggestedMode)
    {
        var image = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgr32, null, frame.Bgra, frame.Width * 4);
        image.Freeze();

        _cropPixelWidth = frame.Width;
        _cropPixelHeight = frame.Height;
        var workArea = SystemParameters.WorkArea;
        var maxImageWidth = Math.Min(900, workArea.Width * 0.92 - 70);
        var maxImageHeight = Math.Min(560, workArea.Height * 0.92 - 250);
        _cropScale = Math.Min(1.0, Math.Min(maxImageWidth / frame.Width, maxImageHeight / frame.Height));

        SignalCropCanvas.Width = frame.Width * _cropScale;
        SignalCropCanvas.Height = frame.Height * _cropScale;
        SignalCropCanvas.Background = new ImageBrush(image) { Stretch = Stretch.Fill };
        SignalCropSelection.Visibility = Visibility.Collapsed;
        _cropDragRect = Rect.Empty;
        _cropDragStart = null;
        SignalCropTitle.Text = header;
        SignalCropHint.Text = T("Drag a rectangle over the prompt text, then save.");
        SignalModeBox.SelectedIndex = suggestedMode == WaitMode.ClickWhileVisible ? 1 : 0;

        // Window size that fits the image plus the panel: width from the image and the panel margins,
        // height measured from the panel's real layout (title bar 36 + outer border 2).
        var targetWidth = Math.Max(440, SignalCropCanvas.Width + 2 + 2 * (12 + 1 + 14) + 2);
        SignalCropOverlay.Visibility = Visibility.Visible;
        SignalCropOverlay.Measure(new Size(targetWidth - 2, double.PositiveInfinity));
        // +12: controls that were never shown measure slightly short before their first layout pass.
        var targetHeight = Math.Max(420, SignalCropOverlay.DesiredSize.Height + 36 + 2 + 12);
        await BeginCropSessionAsync(targetWidth, targetHeight);

        _cropDecision = new TaskCompletionSource<bool>();
        var saved = await _cropDecision.Task;
        _cropDecision = null;
        if (!saved || CropSelectionInPixels() is not { } area) return null;

        var pixels = ScreenDetector.ExtractGray(frame, area);
        if (ScreenDetector.Contrast(pixels) < ScreenDetector.MinimumContrast)
        {
            ShowError("The selected area has no contrast. Select the prompt text.");
            return null;
        }
        return new WaitPoint
        {
            TimestampMs = timestampMs,
            Mode = SignalModeBox.SelectedIndex == 1 ? WaitMode.ClickWhileVisible : WaitMode.Continue,
            Signal = new DetectionSignal
            {
                Width = area.Width,
                Height = area.Height,
                Pixels = pixels,
                ClientX = area.X,
                ClientY = area.Y,
                ScreenX = client.X + area.X,
                ScreenY = client.Y + area.Y,
                ClientWidth = client.Width,
                ClientHeight = client.Height
            }
        };
    }

    private async Task BeginCropSessionAsync(double width, double height)
    {
        _cropRestoreGeometry ??= new WindowGeometry(Left, Top, Width, Height, MinWidth, MinHeight);
        SignalCropOverlay.Visibility = Visibility.Visible;

        // Grow around the current window's center, kept inside the work area.
        var workArea = SystemParameters.WorkArea;
        width = Math.Min(width, workArea.Width);
        height = Math.Min(height, workArea.Height);
        var left = Math.Clamp(Left + Width / 2 - width / 2, workArea.Left, workArea.Right - width);
        var top = Math.Clamp(Top + Height / 2 - height / 2, workArea.Top, workArea.Bottom - height);
        await AnimateWindowAsync(new Rect(left, top, width, height));
        Activate();
    }

    /// <summary>Closes the crop panel and smoothly returns the window to its previous size and position.</summary>
    private async Task EndCropSessionAsync()
    {
        if (_cropRestoreGeometry is not { } geometry) return;
        SignalCropCanvas.Background = null; // release the capture
        await AnimateWindowAsync(new Rect(geometry.Left, geometry.Top, geometry.Width, geometry.Height));
        SignalCropOverlay.Visibility = Visibility.Collapsed;
        // Restore the exact previous values (the animation works in whole pixels).
        Left = geometry.Left;
        Top = geometry.Top;
        Width = geometry.Width;
        Height = geometry.Height;
        MinWidth = geometry.MinWidth;
        MinHeight = geometry.MinHeight;
        _cropRestoreGeometry = null;
    }

    /// <summary>
    /// Animates the window bounds with an ease-out curve, one step per rendered frame. Position and size
    /// are applied together in a single native call per frame: setting Left/Top/Width/Height one by one
    /// makes WPF sync stale sizes back from Windows and the window stops short of the target.
    /// </summary>
    private Task AnimateWindowAsync(Rect target)
    {
        var start = new Rect(Left, Top, Width, Height);
        MinWidth = Math.Min(MinWidth, Math.Min(start.Width, target.Width));
        MinHeight = Math.Min(MinHeight, Math.Min(start.Height, target.Height));
        if (start == target) return Task.CompletedTask;

        var completion = new TaskCompletionSource();
        var clock = Stopwatch.StartNew();
        void Step(object? sender, EventArgs e)
        {
            var progress = Math.Min(1, clock.Elapsed.TotalMilliseconds / CropAnimationMs);
            var eased = 1 - Math.Pow(1 - progress, 3);
            SetBounds(new Rect(
                start.Left + (target.Left - start.Left) * eased,
                start.Top + (target.Top - start.Top) * eased,
                start.Width + (target.Width - start.Width) * eased,
                start.Height + (target.Height - start.Height) * eased));
            if (progress < 1) return;
            CompositionTarget.Rendering -= Step;
            completion.TrySetResult();
        }
        CompositionTarget.Rendering += Step;
        return completion.Task;
    }

    /// <summary>Moves and resizes the window in one call (bounds in device-independent units).</summary>
    private void SetBounds(Rect bounds)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero,
            (int)Math.Round(bounds.Left * dpi.DpiScaleX), (int)Math.Round(bounds.Top * dpi.DpiScaleY),
            (int)Math.Round(bounds.Width * dpi.DpiScaleX), (int)Math.Round(bounds.Height * dpi.DpiScaleY),
            SwpNoZOrder | SwpNoActivate);
    }

    private Int32Rect? CropSelectionInPixels()
    {
        if (_cropDragRect.IsEmpty) return null;
        var x = (int)Math.Round(_cropDragRect.X / _cropScale);
        var y = (int)Math.Round(_cropDragRect.Y / _cropScale);
        var width = Math.Min((int)Math.Round(_cropDragRect.Width / _cropScale), _cropPixelWidth - x);
        var height = Math.Min((int)Math.Round(_cropDragRect.Height / _cropScale), _cropPixelHeight - y);
        return width < 8 || height < 8 ? null : new Int32Rect(x, y, width, height);
    }

    private void SignalCropCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _cropDragStart = e.GetPosition(SignalCropCanvas);
        SignalCropCanvas.CaptureMouse();
        UpdateCropSelection(_cropDragStart.Value);
        SignalCropSelection.Visibility = Visibility.Visible;
    }

    private void SignalCropCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (_cropDragStart is not null && e.LeftButton == MouseButtonState.Pressed) UpdateCropSelection(e.GetPosition(SignalCropCanvas));
    }

    private void SignalCropCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _cropDragStart = null;
        SignalCropCanvas.ReleaseMouseCapture();
    }

    private void UpdateCropSelection(Point current)
    {
        var start = _cropDragStart ?? current;
        var x = Math.Clamp(Math.Min(start.X, current.X), 0, SignalCropCanvas.Width);
        var y = Math.Clamp(Math.Min(start.Y, current.Y), 0, SignalCropCanvas.Height);
        var right = Math.Clamp(Math.Max(start.X, current.X), 0, SignalCropCanvas.Width);
        var bottom = Math.Clamp(Math.Max(start.Y, current.Y), 0, SignalCropCanvas.Height);
        _cropDragRect = new Rect(x, y, right - x, bottom - y);
        Canvas.SetLeft(SignalCropSelection, x);
        Canvas.SetTop(SignalCropSelection, y);
        SignalCropSelection.Width = _cropDragRect.Width;
        SignalCropSelection.Height = _cropDragRect.Height;
    }

    private void SignalCropSave_Click(object sender, RoutedEventArgs e)
    {
        if (CropSelectionInPixels() is null)
        {
            SignalCropHint.Text = T("Select an area first.");
            return;
        }
        _cropDecision?.TrySetResult(true);
    }

    private void SignalCropCancel_Click(object sender, RoutedEventArgs e) => _cropDecision?.TrySetResult(false);
}
