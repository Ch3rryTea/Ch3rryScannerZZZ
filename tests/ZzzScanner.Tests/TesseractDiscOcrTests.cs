using System.Drawing;
using System.Drawing.Imaging;
using Xunit;
using ZzzScanner.Core;
using ZzzScanner.Vision;

namespace ZzzScanner.Tests;

public sealed class TesseractDiscOcrTests
{
    private static string GoldenPath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Golden", fileName);

    private static string TessdataPath =>
        Path.Combine(AppContext.BaseDirectory, "assets", "tessdata");

    [Fact]
    public void SegmentTextRows_BlankImage_ReturnsEmptyList()
    {
        int[] ink = new int[20];
        List<(int Top, int Bottom)> rows = TesseractDiscOcr.SegmentTextRows(ink, ink.Length);

        Assert.Empty(rows);
    }

    [Fact]
    public void SegmentTextRows_TrailingWhitespace_DoesNotEmitBogusTrailingRow()
    {
        int[] ink = [0, 0, 4, 8, 6, 0, 0, 0, 0, 0];
        List<(int Top, int Bottom)> rows = TesseractDiscOcr.SegmentTextRows(ink, ink.Length);

        Assert.Single(rows);
        Assert.Equal((2, 5), rows[0]);
    }

    [Fact]
    public void SegmentTextRows_MultipleRowsIncludingFinalRow_SegmentsAllRows()
    {
        int[] ink = [0, 5, 5, 0, 3, 3, 3];
        List<(int Top, int Bottom)> rows = TesseractDiscOcr.SegmentTextRows(ink, ink.Length);

        Assert.Equal(2, rows.Count);
        Assert.Equal((1, 3), rows[0]);
        Assert.Equal((4, 6), rows[1]);
    }

    [Fact]
    public void ReadWrappedSlotDigit_BlankImage_ReturnsNullChar()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
        using var ocr = new TesseractDiscOcr(TessdataPath, catalog);
        using var blank = new Bitmap(200, 80, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(blank))
        {
            graphics.Clear(Color.White);
        }

        char digit = ocr.ReadWrappedSlotDigit(blank, 0, blank.Height);
        Assert.Equal('\0', digit);
    }

    [Fact]
    public void ReadWrappedSlotDigit_RenderedBottomHalfSlot_ExtractsDigit()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
        using var ocr = new TesseractDiscOcr(TessdataPath, catalog);
        using var img = new Bitmap(240, 120, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(img))
        {
            graphics.Clear(Color.White);
            using var font = new Font("Arial", 28f, FontStyle.Bold, GraphicsUnit.Pixel);
            graphics.DrawString("[4]", font, Brushes.Black, new PointF(20f, 65f));
        }

        char digit = ocr.ReadWrappedSlotDigit(img, 0, img.Height);
        Assert.Equal('4', digit);
    }
}
