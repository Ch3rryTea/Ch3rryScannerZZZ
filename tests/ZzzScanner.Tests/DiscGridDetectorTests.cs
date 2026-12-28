using System.Drawing;
using System.Drawing.Imaging;
using Xunit;
using ZzzScanner.Platform.Windows;
using ZzzScanner.Vision;

namespace ZzzScanner.Tests;

public sealed class DiscGridDetectorTests
{
    [Fact]
    public void DetectGridPoints_FindsBASRarityLabelsAndAppliesOffset()
    {
        using var bmp = new Bitmap(300, 200, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Black);
            // S rarity: R=255, G=181, B=0
            using var brushS = new SolidBrush(Color.FromArgb(255, 255, 181, 0));
            // A rarity: R=233, G=0, B=255
            using var brushA = new SolidBrush(Color.FromArgb(255, 233, 0, 255));
            // B rarity: R=0, G=169, B=255
            using var brushB = new SolidBrush(Color.FromArgb(255, 0, 169, 255));

            g.FillRectangle(brushS, 20, 30, 40, 20);
            g.FillRectangle(brushA, 120, 30, 40, 20);
            g.FillRectangle(brushB, 20, 110, 40, 20);
        }

        List<Point> points = DiscGridDetector.DetectGridPoints(bmp, new Point(100, 50));

        Assert.Equal(3, points.Count);
        Assert.Contains(points, p => Math.Abs(p.X - 140) <= 2 && Math.Abs(p.Y - 80) <= 2);
        Assert.Contains(points, p => Math.Abs(p.X - 240) <= 2 && Math.Abs(p.Y - 80) <= 2);
        Assert.Contains(points, p => Math.Abs(p.X - 140) <= 2 && Math.Abs(p.Y - 160) <= 2);
    }

    [Fact]
    public void EqualizeGrid_ClustersAndSortsIntoCartesianRowsAndColumns()
    {
        var raw = new List<Point>
        {
            new(202, 152),
            new(98, 50),
            new(200, 48),
            new(102, 148),
        };

        List<List<Point>> grid = DiscGridDetector.EqualizeGrid(raw, rowTolerance: 10, colTolerance: 10);

        Assert.Equal(2, grid.Count);
        Assert.Equal(2, grid[0].Count);
        Assert.Equal(2, grid[1].Count);

        Assert.Equal(new Point(100, 49), grid[0][0]);
        Assert.Equal(new Point(201, 49), grid[0][1]);
        Assert.Equal(new Point(100, 150), grid[1][0]);
        Assert.Equal(new Point(201, 150), grid[1][1]);
    }

    [Fact]
    public void DetectGridPoints_SlightlyShiftedHdrOrIccColors_StillDetectsAllRarityLabels()
    {
        using var bmp = new Bitmap(300, 200, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(255, 8, 6, 4));
            // Shifted S/A/B rarity colors simulating Auto-HDR / ICC / Night Light drift (within +/-12)
            using var brushS = new SolidBrush(Color.FromArgb(255, 248, 175, 8));
            using var brushA = new SolidBrush(Color.FromArgb(255, 225, 8, 247));
            using var brushB = new SolidBrush(Color.FromArgb(255, 7, 162, 247));

            g.FillRectangle(brushS, 20, 30, 40, 20);
            g.FillRectangle(brushA, 120, 30, 40, 20);
            g.FillRectangle(brushB, 20, 110, 40, 20);
        }

        List<Point> points = DiscGridDetector.DetectGridPoints(bmp, new Point(0, 0));

        Assert.Equal(3, points.Count);
    }

    [Fact]
    public void PixelColorRules_StrictNeutralChecksAndRarityTolerance_BehaveAsExpected()
    {
        Assert.True(PixelColorRules.IsPerfectBlack([0, 0, 0, 255]));
        Assert.False(PixelColorRules.IsPerfectBlack([0, 0, 0, 0]));
        Assert.False(PixelColorRules.IsPerfectBlack([4, 6, 8, 255]));

        Assert.True(PixelColorRules.IsPerfectWhite([255, 255, 255, 255]));
        Assert.False(PixelColorRules.IsPerfectWhite([248, 250, 252, 255]));

        Assert.True(PixelColorRules.IsVeryWhite([231, 231, 231, 255]));
        Assert.False(PixelColorRules.IsVeryWhite([230, 230, 230, 255]));
        Assert.False(PixelColorRules.IsVeryWhite([232, 236, 240, 255]));

        Assert.True(PixelColorRules.IsAnyGray([120, 120, 120, 255]));
        Assert.False(PixelColorRules.IsAnyGray([120, 124, 126, 255]));

        Assert.True(PixelColorRules.IsRarityLabelS([8, 176, 248, 255]));
        Assert.False(PixelColorRules.IsRarityLabelS([40, 181, 255, 255]));
    }

    [Fact]
    public void EqualizeGrid_MidListWithPartialClippedTopRowAndChrome_ExcludesClippedRowAndStartsAtLeftmostFullColumn()
    {
        var raw = new List<Point>
        {
            // Stray UI chrome above the grid to the left of column 0.
            new(40, 40),
            // Partially clipped top row exposing only 3 of 9 rarity badges.
            new(200, 120),
            new(350, 121),
            new(450, 119),
        };

        // 4 complete 9-column rows below the clipped top row.
        for (int r = 0; r < 4; r++)
        {
            int y = 250 + (r * 140);
            for (int c = 0; c < 9; c++)
            {
                raw.Add(new Point(100 + (c * 50), y));
            }
        }

        List<List<Point>> grid = DiscGridDetector.EqualizeGrid(raw, rowTolerance: 20, colTolerance: 20);

        Assert.Equal(4, grid.Count);
        Assert.All(grid, row => Assert.Equal(9, row.Count));
        Assert.Equal(new Point(100, 250), grid[0][0]);
        Assert.Equal(new Point(500, 250), grid[0][8]);
        Assert.DoesNotContain(grid, row => row[0].Y < 250);
    }

    [Fact]
    public void EqualizeGrid_PartialBottomRowBelowFullRows_PreservesPartialBottomRowAndFullColumnWidth()
    {
        var raw = new List<Point>();
        for (int r = 0; r < 3; r++)
        {
            int y = 250 + (r * 140);
            for (int c = 0; c < 9; c++)
            {
                raw.Add(new Point(100 + (c * 50), y));
            }
        }

        // Partial bottom row with only 2 discs on the left.
        raw.Add(new Point(100, 670));
        raw.Add(new Point(150, 670));

        List<List<Point>> grid = DiscGridDetector.EqualizeGrid(raw, rowTolerance: 20, colTolerance: 20);

        Assert.Equal(4, grid.Count);
        Assert.All(grid, row => Assert.Equal(9, row.Count));
        Assert.Equal(new Point(100, 250), grid[0][0]);
        Assert.Equal(new Point(100, 670), grid[3][0]);
    }

    [Fact]
    public void EqualizeGrid_TrimTrailingEmptyBottomRow_TrimsEmptyTailWhileKeepingUpperRowsFullWidth()
    {
        var raw = new List<Point>();
        for (int r = 0; r < 3; r++)
        {
            int y = 250 + (r * 140);
            for (int c = 0; c < 9; c++)
            {
                raw.Add(new Point(100 + (c * 50), y));
            }
        }

        // Partial bottom row with only 2 discs on the left (cols 0 and 1).
        raw.Add(new Point(100, 670));
        raw.Add(new Point(150, 670));

        List<List<Point>> grid = DiscGridDetector.EqualizeGrid(
            raw,
            rowTolerance: 20,
            colTolerance: 20,
            trimTrailingEmptyBottomRow: true);

        Assert.Equal(4, grid.Count);
        Assert.Equal(9, grid[0].Count);
        Assert.Equal(9, grid[1].Count);
        Assert.Equal(9, grid[2].Count);
        Assert.Equal(2, grid[3].Count);
        Assert.Equal(new Point(100, 670), grid[3][0]);
        Assert.Equal(new Point(150, 670), grid[3][1]);
    }

    [Fact]
    public void EqualizeGrid_TrimTrailingEmptyBottomRow_PreservesInteriorGapUpToRightmostDetectedDisc()
    {
        var raw = new List<Point>();
        for (int r = 0; r < 2; r++)
        {
            int y = 250 + (r * 140);
            for (int c = 0; c < 6; c++)
            {
                raw.Add(new Point(100 + (c * 50), y));
            }
        }

        // Bottom row has col 0 missed, col 2 detected, cols 3..5 empty.
        raw.Add(new Point(200, 530));

        List<List<Point>> grid = DiscGridDetector.EqualizeGrid(
            raw,
            rowTolerance: 20,
            colTolerance: 20,
            trimTrailingEmptyBottomRow: true);

        Assert.Equal(3, grid.Count);
        Assert.Equal(6, grid[0].Count);
        Assert.Equal(6, grid[1].Count);
        Assert.Equal(3, grid[2].Count);
        Assert.Equal(new Point(100, 530), grid[2][0]);
        Assert.Equal(new Point(150, 530), grid[2][1]);
        Assert.Equal(new Point(200, 530), grid[2][2]);
    }

    [Fact]
    public void Win32NativeInputStructSize_MatchesArchitecture()
    {
        int expected = IntPtr.Size == 8 ? 40 : 28;
        Assert.Equal(expected, Win32InputController.GetNativeInputStructSize());
    }
}
