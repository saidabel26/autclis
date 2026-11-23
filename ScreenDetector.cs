using System.Runtime.InteropServices;
using System.Windows;

namespace Autclis;

/// <summary>
/// Captures small screen regions with GDI and decides whether a <see cref="DetectionSignal"/> is visible,
/// using normalized cross-correlation on grayscale pixels (tolerant to brightness and contrast changes).
/// </summary>
internal static class ScreenDetector
{
    /// <summary>Minimum correlation (0..1) to consider the signal visible.</summary>
    internal const double MatchThreshold = 0.8;

    /// <summary>Pixels searched around the stored position, to tolerate small shifts.</summary>
    internal const int SearchMargin = 8;

    /// <summary>Minimum grayscale standard deviation for a usable signal (a flat area cannot be matched).</summary>
    internal const double MinimumContrast = 8;

    internal readonly record struct Frame(byte[] Bgra, int Width, int Height);
    internal readonly record struct ClientArea(IntPtr Window, int X, int Y, int Width, int Height);

    private const uint SrcCopy = 0x00CC0020;
    private const uint DibRgbColors = 0;

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size; public int Width; public int Height; public ushort Planes; public ushort BitCount;
        public uint Compression; public uint SizeImage; public int XPelsPerMeter; public int YPelsPerMeter;
        public uint ClrUsed; public uint ClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo { public BitmapInfoHeader Header; public uint Color0, Color1, Color2; }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hWnd, ref NativeAutomation.Point point);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int width, int height);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dest, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, uint rop);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr hdc, IntPtr bitmap, uint start, uint lines, byte[] bits, ref BitmapInfo info, uint usage);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);

    /// <summary>
    /// Client area (in physical screen pixels) of the window in front, unless that window is autclis itself.
    /// </summary>
    internal static bool TryGetTargetClient(out ClientArea area)
    {
        area = default;
        var window = GetForegroundWindow();
        if (window == IntPtr.Zero) return false;
        GetWindowThreadProcessId(window, out var processId);
        if (processId == (uint)Environment.ProcessId) return false;
        if (!GetClientRect(window, out var rect) || rect.Right <= 0 || rect.Bottom <= 0) return false;
        var origin = new NativeAutomation.Point();
        if (!ClientToScreen(window, ref origin)) return false;
        area = new ClientArea(window, origin.X, origin.Y, rect.Right, rect.Bottom);
        return true;
    }

    /// <summary>Copies a screen rectangle (physical pixels) as top-down BGRA.</summary>
    internal static Frame Capture(int x, int y, int width, int height)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        var screen = GetDC(IntPtr.Zero);
        var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, width, height);
        try
        {
            var previous = SelectObject(memory, bitmap);
            BitBlt(memory, 0, 0, width, height, screen, x, y, SrcCopy);
            SelectObject(memory, previous); // GetDIBits requires the bitmap not to be selected
            var info = new BitmapInfo
            {
                Header = new BitmapInfoHeader
                {
                    Size = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
                    Width = width,
                    Height = -height, // negative = top-down rows
                    Planes = 1,
                    BitCount = 32
                }
            };
            var pixels = new byte[width * height * 4];
            GetDIBits(memory, bitmap, 0, (uint)height, pixels, ref info, DibRgbColors);
            return new Frame(pixels, width, height);
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    internal static byte[] ToGray(Frame frame) => ExtractGray(frame, new Int32Rect(0, 0, frame.Width, frame.Height));

    /// <summary>Grayscale copy of a rectangle inside a frame (ITU-R BT.601 luma, integer math).</summary>
    internal static byte[] ExtractGray(Frame frame, Int32Rect area)
    {
        var gray = new byte[area.Width * area.Height];
        for (var row = 0; row < area.Height; row++)
        {
            var source = ((area.Y + row) * frame.Width + area.X) * 4;
            var target = row * area.Width;
            for (var column = 0; column < area.Width; column++, source += 4)
                gray[target + column] = (byte)((frame.Bgra[source] * 29 + frame.Bgra[source + 1] * 150 + frame.Bgra[source + 2] * 77) >> 8);
        }
        return gray;
    }

    internal static double Contrast(byte[] gray)
    {
        if (gray.Length == 0) return 0;
        double sum = 0, squares = 0;
        foreach (var value in gray) { sum += value; squares += value * value; }
        var mean = sum / gray.Length;
        return Math.Sqrt(Math.Max(0, squares / gray.Length - mean * mean));
    }

    /// <summary>Captures the signal's area (plus a search margin) and returns the best correlation found.</summary>
    internal static double MatchScore(DetectionSignal signal)
    {
        int x, y;
        if (TryGetTargetClient(out var client)) { x = client.X + signal.ClientX; y = client.Y + signal.ClientY; }
        else { x = signal.ScreenX; y = signal.ScreenY; }
        var frame = Capture(x - SearchMargin, y - SearchMargin, signal.Width + SearchMargin * 2, signal.Height + SearchMargin * 2);
        return BestMatch(signal.Pixels, signal.Width, signal.Height, ToGray(frame), frame.Width, frame.Height);
    }

    internal static bool IsVisible(DetectionSignal signal) => MatchScore(signal) >= MatchThreshold;

    /// <summary>
    /// Best normalized cross-correlation (-1..1) of the template at every position inside the image.
    /// Coarse-to-fine: every position is scored on a sparse sample of pixels, then the best spot is
    /// refined on a denser sample. This keeps each check to a few milliseconds.
    /// </summary>
    internal static double BestMatch(byte[] template, int templateWidth, int templateHeight, byte[] image, int imageWidth, int imageHeight)
    {
        if (templateWidth <= 0 || templateHeight <= 0 || templateWidth > imageWidth || templateHeight > imageHeight) return 0;
        var fineStep = templateWidth * templateHeight > 4000 ? 2 : 1;
        var fine = Sample(template, templateWidth, templateHeight, imageWidth, fineStep);
        if (fine is null) return 0;
        var coarse = Sample(template, templateWidth, templateHeight, imageWidth, fineStep * 2) ?? fine;

        var maxLeft = imageWidth - templateWidth;
        var maxTop = imageHeight - templateHeight;
        double bestCoarse = double.NegativeInfinity;
        int bestLeft = 0, bestTop = 0;
        for (var top = 0; top <= maxTop; top++)
            for (var left = 0; left <= maxLeft; left++)
            {
                var score = Correlate(coarse.Value, image, top * imageWidth + left);
                if (score > bestCoarse) { bestCoarse = score; bestLeft = left; bestTop = top; }
            }

        var best = -1.0;
        for (var top = Math.Max(0, bestTop - 2); top <= Math.Min(maxTop, bestTop + 2); top++)
            for (var left = Math.Max(0, bestLeft - 2); left <= Math.Min(maxLeft, bestLeft + 2); left++)
                best = Math.Max(best, Correlate(fine.Value, image, top * imageWidth + left));
        return best;
    }

    private readonly record struct TemplateSample(int[] Offsets, double[] Centered, double Variance);

    private static TemplateSample? Sample(byte[] template, int templateWidth, int templateHeight, int imageWidth, int step)
    {
        var offsets = new List<int>();
        var values = new List<double>();
        for (var row = 0; row < templateHeight; row += step)
            for (var column = 0; column < templateWidth; column += step)
            {
                offsets.Add(row * imageWidth + column);
                values.Add(template[row * templateWidth + column]);
            }
        if (values.Count < 16) return null;
        var mean = values.Average();
        var variance = values.Sum(value => value * value) / values.Count - mean * mean;
        if (variance < 1) return null;
        return new TemplateSample(offsets.ToArray(), values.Select(value => value - mean).ToArray(), variance);
    }

    private static double Correlate(TemplateSample sample, byte[] image, int origin)
    {
        var offsets = sample.Offsets;
        var centered = sample.Centered;
        var count = offsets.Length;
        double sum = 0, squares = 0, cross = 0;
        for (var index = 0; index < count; index++)
        {
            double value = image[origin + offsets[index]];
            sum += value;
            squares += value * value;
            cross += value * centered[index];
        }
        var mean = sum / count;
        var variance = squares / count - mean * mean;
        if (variance < 1) return -1;
        return cross / count / Math.Sqrt(sample.Variance * variance);
    }
}
