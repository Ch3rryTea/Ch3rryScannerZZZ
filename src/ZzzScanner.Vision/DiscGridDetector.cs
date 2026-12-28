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
        int colTolerance,
        bool trimTrailingEmptyBottomRow = false)
    {
        ArgumentNullException.ThrowIfNull(rawPoints);

        if (rawPoints.Count == 0)
        {
            return [];
        }

        int effectiveRowTolerance = Math.Max(1, rowTolerance);
        int effectiveColTolerance = Math.Max(1, colTolerance);

        var rowGroups = new List<List<Point>>();
        foreach (Point pt in rawPoints)
        {
            AddPointToRowGroup(rowGroups, pt, effectiveRowTolerance);
        }

        rowGroups.Sort((a, b) => a.Average(p => p.Y).CompareTo(b.Average(p => p.Y)));
        TrimLeadingClippedOrIncompleteRows(rowGroups);

        var colClusters = new List<List<int>>();
        foreach (List<Point> rowGroup in rowGroups)
        {
            foreach (Point pt in rowGroup)
            {
                AddToCluster(colClusters, pt.X, effectiveColTolerance);
            }
        }

        if (rowGroups.Count >= 3 && colClusters.Any(c => c.Count >= 2))
        {
            colClusters.RemoveAll(c => c.Count < 2);
        }

        List<(int AvgY, List<Point> Points)> orderedRows = rowGroups
            .Select(g => (AvgY: (int)Math.Round(g.Average(p => p.Y)), Points: g))
            .OrderBy(r => r.AvgY)
            .ToList();

        List<int> avgCols = colClusters
            .Select(c => (int)Math.Round(c.Average()))
            .OrderBy(x => x)
            .ToList();

        var grid = new List<List<Point>>(orderedRows.Count);
        for (int rowIndex = 0; rowIndex < orderedRows.Count; rowIndex++)
        {
            int y = orderedRows[rowIndex].AvgY;
            int colLimit = avgCols.Count;

            if (trimTrailingEmptyBottomRow &&
                rowIndex == orderedRows.Count - 1 &&
                orderedRows.Count >= 2 &&
                avgCols.Count >= 2)
            {
                int rightmostDetectedCol = FindRightmostDetectedColumnIndex(
                    orderedRows[rowIndex].Points,
                    avgCols,
                    effectiveColTolerance);
                if (rightmostDetectedCol >= 0)
                {
                    colLimit = rightmostDetectedCol + 1;
                }
            }

            var row = new List<Point>(colLimit);
            for (int colIndex = 0; colIndex < colLimit; colIndex++)
            {
                row.Add(new Point(avgCols[colIndex], y));
            }

            grid.Add(row);
        }

        return grid;
    }

    private static int FindRightmostDetectedColumnIndex(
        IReadOnlyList<Point> rowPoints,
        IReadOnlyList<int> avgCols,
        int colTolerance)
    {
        int rightmost = -1;
        foreach (Point pt in rowPoints)
        {
            int bestCol = -1;
            int bestDistance = int.MaxValue;
            for (int c = 0; c < avgCols.Count; c++)
            {
                int distance = Math.Abs(pt.X - avgCols[c]);
                if (distance <= colTolerance && distance < bestDistance)
                {
                    bestDistance = distance;
                    bestCol = c;
                }
            }

            if (bestCol > rightmost)
            {
                rightmost = bestCol;
            }
        }

        return rightmost;
    }

    private static void AddPointToRowGroup(List<List<Point>> rowGroups, Point pt, int tolerance)
    {
        foreach (List<Point> group in rowGroups)
        {
            if (Math.Abs(pt.Y - group.Average(p => p.Y)) <= tolerance)
            {
                group.Add(pt);
                return;
            }
        }

        rowGroups.Add([pt]);
    }

    private static void TrimLeadingClippedOrIncompleteRows(List<List<Point>> rowGroups)
    {
        while (rowGroups.Count >= 3)
        {
            int fullRowCount = 0;
            for (int i = 1; i < rowGroups.Count; i++)
            {
                if (rowGroups[i].Count > fullRowCount)
                {
                    fullRowCount = rowGroups[i].Count;
                }
            }

            int leadingCount = rowGroups[0].Count;
            bool isIncompleteLeadingRow =
                fullRowCount >= 3 &&
                (leadingCount <= fullRowCount - 2 || leadingCount * 2 <= fullRowCount);

            if (isIncompleteLeadingRow)
            {
                rowGroups.RemoveAt(0);
                continue;
            }

            int[] avgYs = rowGroups.Select(g => (int)Math.Round(g.Average(p => p.Y))).ToArray();
            var lowerGaps = new List<int>(avgYs.Length - 2);
            for (int i = 1; i < avgYs.Length - 1; i++)
            {
                int gap = avgYs[i + 1] - avgYs[i];
                if (gap > 0)
                {
                    lowerGaps.Add(gap);
                }
            }

            if (lowerGaps.Count > 0)
            {
                lowerGaps.Sort();
                int typicalRowPitch = lowerGaps[lowerGaps.Count / 2];
                int topGap = avgYs[1] - avgYs[0];
                if (topGap < (typicalRowPitch * 0.85))
                {
                    rowGroups.RemoveAt(0);
                    continue;
                }
            }

            break;
        }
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
