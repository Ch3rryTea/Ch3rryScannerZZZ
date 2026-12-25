using System.Drawing.Imaging;

namespace ZzzScanner.Platform.Windows;

public static class Win32ScreenCapture
{
    public static Rectangle GetPrimaryScreenBounds()
    {
        Screen primary = Screen.PrimaryScreen
            ?? throw new InvalidOperationException("No primary display was detected.");
        return primary.Bounds;
    }

    public static Bitmap CapturePrimaryScreen(string? debugOutputPath = null) =>
        CaptureRegion(GetPrimaryScreenBounds(), debugOutputPath);

    public static Bitmap CaptureRegion(Rectangle area, string? debugOutputPath = null)
    {
        if (area.Width <= 0 || area.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(area), "Capture area must have positive dimensions.");
        }

        Bitmap? bitmap = null;
        try
        {
            bitmap = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.CopyFromScreen(area.X, area.Y, 0, 0, new Size(area.Width, area.Height));
            }

            if (!string.IsNullOrWhiteSpace(debugOutputPath))
            {
                string? directory = Path.GetDirectoryName(debugOutputPath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                bitmap.Save(debugOutputPath, ImageFormat.Png);
            }

            Bitmap result = bitmap;
            bitmap = null;
            return result;
        }
        finally
        {
            bitmap?.Dispose();
        }
    }
}
