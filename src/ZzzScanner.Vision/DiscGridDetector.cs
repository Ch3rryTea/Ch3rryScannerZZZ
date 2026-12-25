using System.Buffers;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace ZzzScanner.Vision;

public static class DiscGridDetector
{
    private const int GapMargin = 3;
    private const int MinStreakLength = 6;
    private const int ExpandYOffset = 10;

    public static List<Point> DetectGridPoints(Bitmap gridAreaImage, Point coordOffset)
    {
        ArgumentNullException.ThrowIfNull(gridAreaImage);

        int width = gridAreaImage.Width;
        int height = gridAreaImage.Height;
        if (width <= 0 || height <= 0)
        {
            return [];
        }

        byte[]? pixels = null;
        int stride;
        var rect = new Rectangle(0, 0, width, height);
        BitmapData data = gridAreaImage.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            stride = Math.Abs(data.Stride);
            int byteCount = stride * height;
            pixels = ArrayPool<byte>.Shared.Rent(byteCount);
            if (data.Stride >= 0)
            {
                Marshal.Copy(data.Scan0, pixels, 0, byteCount);
            }
            else
            {
                for (int y = 0; y < height; y++)
                {
                    IntPtr rowPtr = IntPtr.Add(data.Scan0, y * data.Stride);
                    Marshal.Copy(rowPtr, pixels, y * stride, stride);
                }
            }
        }
        catch
        {
            if (pixels is not null)
            {
                ArrayPool<byte>.Shared.Return(pixels);
            }

            throw;
        }
        finally
        {
            gridAreaImage.UnlockBits(data);
        }

        var segments = new List<HorizontalSegment>();
        try
        {
            int minSegmentWidth = width / 24;
            double mergeYThreshold = width * 0.07;

            for (int y = 0; y < height; y++)
            {
                int rowOffset = y * stride;
                int currStreak = 0;
                int currMargin = 0;

                for (int x = 0; x <= width; x++)
                {
                    bool isMatch = false;
                    if (x < width)
                    {
                        ReadOnlySpan<byte> px = pixels.AsSpan(rowOffset + (x * 4), 4);
                        isMatch = PixelColorRules.IsAnyRarityLabel(px);
                    }

                    if (isMatch)
                    {
                        currStreak++;
                        currMargin = 0;
                        continue;
                    }

                    if (x < width && currStreak > 0 && currMargin < GapMargin)
                    {
                        currMargin++;
                        continue;
                    }

                    if (currStreak >= MinStreakLength)
                    {
                        int rawEndX = x - 1 - currMargin;
                        int rawStartX = Math.Max(0, rawEndX - currStreak + 1);
                        TryRecordExpandedSegment(
                            pixels,
                            stride,
                            width,
                            height,
                            y,
                            rawStartX,
                            rawEndX,
                            minSegmentWidth,
                            mergeYThreshold,
                            segments);
                    }

                    currStreak = 0;
                    currMargin = 0;
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(pixels);
        }

        var points = new List<Point>(segments.Count);
        foreach (HorizontalSegment seg in segments)
        {
            int centerX = (seg.StartX + seg.EndX) / 2;
            points.Add(new Point(coordOffset.X + centerX, coordOffset.Y + seg.Y));
        }

        return points;
    }

    public static List<List<Point>> EqualizeGrid(
        IReadOnlyList<Point> rawPoints,
        int rowTolerance,
        int colTolerance)
    {
        ArgumentNullException.ThrowIfNull(rawPoints);

        if (rawPoints.Count == 0)
        {
            return [];
        }

        int effectiveRowTolerance = Math.Max(1, rowTolerance);
        int effectiveColTolerance = Math.Max(1, colTolerance);

        var rowClusters = new List<List<int>>();
        var colClusters = new List<List<int>>();

        foreach (Point pt in rawPoints)
        {
            AddToCluster(rowClusters, pt.Y, effectiveRowTolerance);
            AddToCluster(colClusters, pt.X, effectiveColTolerance);
        }

        List<int> avgRows = rowClusters
            .Select(c => (int)Math.Round(c.Average()))
            .OrderBy(y => y)
            .ToList();

        List<int> avgCols = colClusters
            .Select(c => (int)Math.Round(c.Average()))
            .OrderBy(x => x)
            .ToList();

        var grid = new List<List<Point>>(avgRows.Count);
        foreach (int y in avgRows)
        {
            var row = new List<Point>(avgCols.Count);
            foreach (int x in avgCols)
            {
                row.Add(new Point(x, y));
            }

            grid.Add(row);
        }

        return grid;
    }

    private static void TryRecordExpandedSegment(
        byte[] pixels,
        int stride,
        int width,
        int height,
        int y,
        int rawStartX,
        int rawEndX,
        int minSegmentWidth,
        double mergeYThreshold,
        List<HorizontalSegment> segments)
    {
        int yLow = Math.Min(y + ExpandYOffset, height - 1);
        int lowRowOffset = yLow * stride;

        int lastMatchLeft = rawStartX;
        int leftGap = 0;
        for (int lx = rawStartX; lx >= 0; lx--)
        {
            ReadOnlySpan<byte> px = pixels.AsSpan(lowRowOffset + (lx * 4), 4);
            if (PixelColorRules.IsAnyRarityLabel(px))
            {
                lastMatchLeft = lx;
                leftGap = 0;
            }
            else if (leftGap < GapMargin)
            {
                leftGap++;
            }
            else
            {
                break;
            }
        }

        int left = lastMatchLeft;

        int lastMatchRight = rawEndX;
        int rightGap = 0;
        for (int rx = rawEndX; rx < width; rx++)
        {
            ReadOnlySpan<byte> px = pixels.AsSpan(lowRowOffset + (rx * 4), 4);
            if (PixelColorRules.IsAnyRarityLabel(px))
            {
                lastMatchRight = rx;
                rightGap = 0;
            }
            else if (rightGap < GapMargin)
            {
                rightGap++;
            }
            else
            {
                break;
            }
        }

        int right = lastMatchRight;
        if (right - left <= minSegmentWidth)
        {
            return;
        }

        for (int i = 0; i < segments.Count; i++)
        {
            HorizontalSegment existing = segments[i];
            bool overlapsX = !(right < existing.StartX || left > existing.EndX);
            if (overlapsX && Math.Abs(existing.Y - y) < mergeYThreshold)
            {
                segments[i] = new HorizontalSegment(
                    Math.Min(existing.StartX, left),
                    Math.Max(existing.EndX, right),
                    existing.Y);
                return;
            }
        }

        segments.Add(new HorizontalSegment(left, right, y));
    }

    private static void AddToCluster(List<List<int>> clusters, int value, int tolerance)
    {
        foreach (List<int> cluster in clusters)
        {
            if (Math.Abs(value - cluster.Average()) <= tolerance)
            {
                cluster.Add(value);
                return;
            }
        }

        clusters.Add([value]);
    }

    private readonly record struct HorizontalSegment(int StartX, int EndX, int Y);
}
