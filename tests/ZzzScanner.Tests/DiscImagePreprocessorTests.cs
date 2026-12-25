using System.Drawing;
using Xunit;
using ZzzScanner.Vision;

namespace ZzzScanner.Tests;

public sealed class DiscImagePreprocessorTests
{
    private static string ScreenshotPath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Golden", "screenshots", fileName);

    [Fact]
    public void FilterDiscCard_GoldenDiscCrop_ProducesInkRowsAndUpscaledDimensions()
    {
        using var source = new Bitmap(ScreenshotPath("bloodwing_nocturne_s15_slot1.png"));
        var fullRect = new Rectangle(0, 0, source.Width, source.Height);

        using FilteredDiscImage filtered = DiscImagePreprocessor.FilterDiscCard(source, fullRect, upscale: true);

        Assert.Equal((int)(source.Width * 1.75), filtered.Image.Width);
        Assert.Equal((int)(source.Height * 1.75), filtered.Image.Height);
        Assert.Equal(filtered.Image.Height, filtered.RowInkCounts.Count);
        Assert.Contains(filtered.RowInkCounts, count => count > 0);
    }

    [Fact]
    public void ValidateCardDimensions_RejectsNegativeDiscardBarCrop()
    {
        using var negative = new Bitmap(ScreenshotPath("negative_discard_bar.png"));

        CardDimensionValidation validation = DiscRegionDetector.ValidateCardDimensions(
            negative.Width,
            negative.Height);

        Assert.False(validation.IsValid);
        Assert.False(string.IsNullOrWhiteSpace(validation.ErrorMessage));
    }
}
