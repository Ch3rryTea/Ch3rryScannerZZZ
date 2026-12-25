using System.Buffers;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace ZzzScanner.Vision;

public sealed class FilteredDiscImage : IDisposable
{
    private readonly int[] _rowInkCounts;
    private bool _disposed;

    public FilteredDiscImage(Bitmap image, int[] rowInkCounts)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(rowInkCounts);

        Image = image;
        _rowInkCounts = rowInkCounts;
    }

    public Bitmap Image { get; }

    public IReadOnlyList<int> RowInkCounts => _rowInkCounts;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Image.Dispose();
        _disposed = true;
    }
}

public static class DiscImagePreprocessor
{
    private const double UpscaleFactor = 1.75d;

    public static FilteredDiscImage FilterDiscCard(
        Bitmap sourceImage,
        Rectangle area,
        bool upscale,
        string? debugOutputPath = null)
    {
        ArgumentNullException.ThrowIfNull(sourceImage);

        Rectangle clampedArea = Rectangle.Intersect(
            area,
            new Rectangle(0, 0, sourceImage.Width, sourceImage.Height));
        if (clampedArea.Width <= 0 || clampedArea.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(area),
                "Crop area must intersect image bounds with positive dimensions.");
        }

        double multiplier = upscale ? UpscaleFactor : 1.0d;
        int width = Math.Max(1, (int)(clampedArea.Width * multiplier));
        int height = Math.Max(1, (int)(clampedArea.Height * multiplier));
        int[] rowInkCounts = new int[height];

        Bitmap? areaImage = null;
        try
        {
            areaImage = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(areaImage))
            {
                graphics.InterpolationMode = InterpolationMode.High;
                graphics.DrawImage(sourceImage, new Rectangle(0, 0, width, height), clampedArea, GraphicsUnit.Pixel);
            }

            BinarizeWithSlopedMask(areaImage, rowInkCounts);

            if (!string.IsNullOrWhiteSpace(debugOutputPath))
            {
                string? directory = Path.GetDirectoryName(debugOutputPath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                areaImage.Save(debugOutputPath, ImageFormat.Png);
            }

            Bitmap resultImage = areaImage;
            areaImage = null;
            return new FilteredDiscImage(resultImage, rowInkCounts);
        }
        finally
        {
            areaImage?.Dispose();
        }
    }

    private static void BinarizeWithSlopedMask(Bitmap areaImage, int[] rowInkCounts)
    {
        int width = areaImage.Width;
        int height = areaImage.Height;
        const int pixelSize = 4;

        bool fullBlackRow = false;
        bool hasSeenWhite = false;
        bool hasSeenAllBlackAfterWhite = false;

        BitmapData imgData = areaImage.LockBits(
            new Rectangle(0, 0, width, height),
            ImageLockMode.ReadWrite,
            PixelFormat.Format32bppArgb);
        try
        {
            int stride = Math.Abs(imgData.Stride);
            int byteCount = stride * height;
            byte[] imgBytes = ArrayPool<byte>.Shared.Rent(byteCount);
            try
            {
                if (imgData.Stride >= 0)
                {
                    Marshal.Copy(imgData.Scan0, imgBytes, 0, byteCount);
                }
                else
                {
                    for (int y = 0; y < height; y++)
                    {
                        IntPtr rowPtr = IntPtr.Add(imgData.Scan0, y * imgData.Stride);
                        Marshal.Copy(rowPtr, imgBytes, y * stride, stride);
                    }
                }

                for (int y = 0; y < height; y++)
                {
                    int rowOffset = y * stride;
                    for (int x = 0; x < width; x++)
                    {
                        int idx = rowOffset + (x * pixelSize);
                        ReadOnlySpan<byte> pixel = imgBytes.AsSpan(idx, pixelSize);

                        bool keepAsInk = EvaluateSlopedThreshold(
                            x,
                            y,
                            width,
                            pixel,
                            ref fullBlackRow,
                            ref hasSeenWhite,
                            ref hasSeenAllBlackAfterWhite);

                        if (keepAsInk)
                        {
                            rowInkCounts[y]++;
                            imgBytes[idx] = 0;
                            imgBytes[idx + 1] = 0;
                            imgBytes[idx + 2] = 0;
                            imgBytes[idx + 3] = 255;
                        }
                        else
                        {
                            imgBytes[idx] = 255;
                            imgBytes[idx + 1] = 255;
                            imgBytes[idx + 2] = 255;
                            imgBytes[idx + 3] = 255;
                        }
                    }
                }

                if (imgData.Stride >= 0)
                {
                    Marshal.Copy(imgBytes, 0, imgData.Scan0, byteCount);
                }
                else
                {
                    for (int y = 0; y < height; y++)
                    {
                        IntPtr rowPtr = IntPtr.Add(imgData.Scan0, y * imgData.Stride);
                        Marshal.Copy(imgBytes, y * stride, rowPtr, stride);
                    }
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(imgBytes);
            }
        }
        finally
        {
            areaImage.UnlockBits(imgData);
        }
    }

    private static bool EvaluateSlopedThreshold(
        int x,
        int y,
        int width,
        ReadOnlySpan<byte> pixel,
        ref bool fullBlackRow,
        ref bool hasSeenWhite,
        ref bool hasSeenAllBlackAfterWhite)
    {
        bool pixelIsWhite = PixelColorRules.IsVeryWhite(pixel);

        if (!hasSeenWhite)
        {
            hasSeenWhite = pixelIsWhite;
        }
        else if (!hasSeenAllBlackAfterWhite)
        {
            int marginLeft = (int)(width * 0.03);
            int marginRight = (int)(width * 0.97);

            if (x <= marginLeft)
            {
                fullBlackRow = true;
            }

            if (x >= marginLeft && x <= marginRight)
            {
                fullBlackRow &= PixelColorRules.IsPerfectBlack(pixel);
            }

            if (x == marginRight && fullBlackRow)
            {
                hasSeenAllBlackAfterWhite = true;
            }

            double discBorderLine = (width * 0.7) - (0.5 * y);
            if (x > discBorderLine)
            {
                return false;
            }
        }

        return pixelIsWhite;
    }
}
