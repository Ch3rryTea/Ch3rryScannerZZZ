using System.Drawing;
using System.Drawing.Imaging;
using Xunit;
using ZzzScanner.Vision;

namespace ZzzScanner.Tests;

public sealed class DiscRegionDetectorTests
{
    [Fact]
    public void FindDiscArea_SyntheticCardInRightHalf_DetectsExpectedBounds()
    {
        using var fullImage = new Bitmap(1000, 600, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(fullImage))
        {
            // Non-gray background so only the card region registers black/white/gray streaks.
            graphics.Clear(Color.FromArgb(20, 40, 80));

            // Card placed in the right half: x in [620..920] (width 300), y in [60..480] (height 420).
            using var cardBodyBrush = new SolidBrush(Color.FromArgb(40, 40, 40));
            graphics.FillRectangle(cardBodyBrush, 620, 60, 300, 420);

            // Top black header band (> 12.5% of panel height = 75px -> use 100px black header).
            graphics.FillRectangle(Brushes.Black, 620, 60, 300, 100);

            // White text/border band near the bottom of the card.
            graphics.FillRectangle(Brushes.White, 630, 440, 280, 20);
        }

        Rectangle detected = DiscRegionDetector.FindDiscArea(fullImage, new Rectangle(0, 0, 1000, 600));

        Assert.InRange(detected.Left, 615, 625);
        Assert.InRange(detected.Width, 290, 305);
        Assert.InRange(detected.Top, 55, 65);
        Assert.InRange(detected.Height, 390, 425);
    }

    [Fact]
    public void FindDiscArea_BlankImage_ThrowsInvalidOperationException()
    {
        using var blank = new Bitmap(800, 600, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(blank))
        {
            graphics.Clear(Color.FromArgb(20, 40, 80));
        }

        Assert.Throws<InvalidOperationException>(
            () => DiscRegionDetector.FindDiscArea(blank, new Rectangle(0, 0, 800, 600)));
    }

    [Fact]
    public void FindDiscArea_NonPositiveGameArea_ThrowsArgumentOutOfRangeException()
    {
        using var img = new Bitmap(100, 100, PixelFormat.Format32bppArgb);
        Assert.Throws<ArgumentOutOfRangeException>(
            () => DiscRegionDetector.FindDiscArea(img, new Rectangle(0, 0, 0, 100)));
    }

    [Fact]
    public void FindDiscArea_NearBlackBackgroundAroundCard_IsolatesCardWithoutOverrunningLeftEdge()
    {
        using var fullImage = new Bitmap(1000, 600, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(fullImage))
        {
            // Dark near-black UI background (R=6, G=8, B=10) must not match IsPerfectBlack
            // or widen the right-to-left card column streak past the left panel edge.
            using var nearBlackBg = new SolidBrush(Color.FromArgb(255, 6, 8, 10));
            graphics.FillRectangle(nearBlackBg, 0, 0, 1000, 600);

            // Card placed in the right half: x in [620..920] (width 300), y in [60..480] (height 420).
            using var cardBodyBrush = new SolidBrush(Color.FromArgb(255, 40, 40, 40));
            graphics.FillRectangle(cardBodyBrush, 620, 60, 300, 420);

            // Exact-black top header band (> 12.5% of panel height) and white bottom text band.
            graphics.FillRectangle(Brushes.Black, 620, 60, 300, 100);
            graphics.FillRectangle(Brushes.White, 630, 440, 280, 20);
        }

        Rectangle detected = DiscRegionDetector.FindDiscArea(fullImage, new Rectangle(0, 0, 1000, 600));

        Assert.InRange(detected.Left, 615, 625);
        Assert.InRange(detected.Width, 290, 305);
        Assert.InRange(detected.Top, 55, 65);
        Assert.InRange(detected.Height, 390, 425);
    }

    [Fact]
    public void FindDiscArea_NonGrayArtifactOnLeftmostEdgeColumn_FallsBackToInteriorColumn()
    {
        using var fullImage = new Bitmap(1000, 600, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(fullImage))
        {
            graphics.Clear(Color.FromArgb(20, 40, 80));

            // Card in right half: x in [620..920] (width 300), y in [60..480] (height 420).
            using var cardBodyBrush = new SolidBrush(Color.FromArgb(40, 40, 40));
            graphics.FillRectangle(cardBodyBrush, 620, 60, 300, 420);
            graphics.FillRectangle(Brushes.Black, 620, 60, 300, 100);
            graphics.FillRectangle(Brushes.White, 630, 440, 280, 20);

            // Simulate a 1px non-gray edge artifact right below the black header on the leftmost edge column
            // (matches the real-world 600x78px "too flat" failure when leftmost shifts 1px).
            using var tintedEdge = new SolidBrush(Color.FromArgb(245, 246, 247));
            graphics.FillRectangle(tintedEdge, 620, 140, 2, 340);
        }

        Rectangle detected = DiscRegionDetector.FindDiscArea(fullImage, new Rectangle(0, 0, 1000, 600));

        Assert.InRange(detected.Left, 615, 625);
        Assert.InRange(detected.Width, 290, 305);
        Assert.InRange(detected.Top, 55, 65);
        Assert.InRange(detected.Height, 390, 425);
    }
}
