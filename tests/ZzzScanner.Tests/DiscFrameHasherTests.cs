using System.Drawing;
using System.Drawing.Imaging;
using Xunit;
using ZzzScanner.Vision;

namespace ZzzScanner.Tests;

public sealed class DiscFrameHasherTests
{
    [Fact]
    public void HasFadeCompleted_ReturnsTrueOnlyWhenPerfectWhiteInTopSixth()
    {
        using var darkBmp = new Bitmap(60, 120, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(darkBmp))
        {
            g.Clear(Color.FromArgb(255, 20, 20, 20));
        }

        Assert.False(DiscFrameHasher.HasFadeCompleted(darkBmp));

        // White pixel below top 1/6 (y = 80 >= 20) should still be false
        darkBmp.SetPixel(10, 80, Color.White);
        Assert.False(DiscFrameHasher.HasFadeCompleted(darkBmp));

        // White pixel inside top 1/6 (y = 5 < 20) should be true
        darkBmp.SetPixel(10, 5, Color.White);
        Assert.True(DiscFrameHasher.HasFadeCompleted(darkBmp));
    }

    [Fact]
    public void ComputeNormalizedHash_IgnoresLowBitFlickerInTopQuarterButDetectsBodyChanges()
    {
        using var bmpA = new Bitmap(40, 80, PixelFormat.Format32bppArgb);
        using var bmpB = new Bitmap(40, 80, PixelFormat.Format32bppArgb);
        using (var gA = Graphics.FromImage(bmpA))
        using (var gB = Graphics.FromImage(bmpB))
        {
            gA.Clear(Color.FromArgb(255, 192, 192, 192));
            gB.Clear(Color.FromArgb(255, 192, 192, 192));
        }

        // Low-bit flicker in top 1/4 (y = 5 < 20): 192 (0b1100_0000) vs 197 (0b1100_0101)
        bmpB.SetPixel(10, 5, Color.FromArgb(255, 197, 195, 193));

        string hashA = DiscFrameHasher.ComputeNormalizedHash(bmpA);
        string hashB = DiscFrameHasher.ComputeNormalizedHash(bmpB);
        Assert.Equal(hashA, hashB);

        // Change in lower body (y = 50 >= 20) must produce a different hash
        bmpB.SetPixel(10, 50, Color.FromArgb(255, 193, 192, 192));
        string hashC = DiscFrameHasher.ComputeNormalizedHash(bmpB);
        Assert.NotEqual(hashA, hashC);
    }
}
