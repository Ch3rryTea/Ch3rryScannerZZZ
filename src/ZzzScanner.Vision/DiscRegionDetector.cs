using System.Buffers;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;

namespace ZzzScanner.Vision;

public readonly record struct CardDimensionValidation(bool IsValid, string? ErrorMessage)
{
    public static CardDimensionValidation Valid() => new(true, null);

    public static CardDimensionValidation Invalid(string message) => new(false, message);
}

public static class DiscRegionDetector
{
    private const double MinAspectRatioHeightToWidth = 0.8;
    private const double MinPanelHeightFraction = 0.35;
    private const int MinCardSidePixels = 64;

    public static CardDimensionValidation ValidateCardDimensions(int width, int height, int? panelHeight = null)
    {
        if (width < MinCardSidePixels || height < MinCardSidePixels)
        {
            return CardDimensionValidation.Invalid(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Card dimensions {width}x{height}px are too small (minimum {MinCardSidePixels}px per side)."));
        }

        if (height < width * MinAspectRatioHeightToWidth)
        {
            return CardDimensionValidation.Invalid(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Card dimensions {width}x{height}px are too flat (expected height >= 80% of width)."));
        }

        if (panelHeight.HasValue && height < panelHeight.Value * MinPanelHeightFraction)
        {
            return CardDimensionValidation.Invalid(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Card height {height}px is too short for {panelHeight.Value}px panel."));
        }

        return CardDimensionValidation.Valid();
    }

    public static Rectangle FindDiscArea(Bitmap fullImage, Rectangle gameArea)
    {
        ArgumentNullException.ThrowIfNull(fullImage);

        Rectangle imageBounds = new(0, 0, fullImage.Width, fullImage.Height);
        Rectangle clampedGameArea = Rectangle.Intersect(gameArea, imageBounds);
        if (clampedGameArea.Width <= 1 || clampedGameArea.Height <= 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(gameArea),
                "Game area must intersect image bounds with positive dimensions.");
        }

        Rectangle searchArea = new(
            clampedGameArea.X + (clampedGameArea.Width / 2),
            clampedGameArea.Y,
            clampedGameArea.Width / 2,
            clampedGameArea.Height);

        using var panelImage = new Bitmap(searchArea.Width, searchArea.Height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(panelImage))
        {
            graphics.DrawImage(fullImage, 0, 0, searchArea, GraphicsUnit.Pixel);
        }

        int panelWidth = panelImage.Width;
        int panelHeight = panelImage.Height;

        byte[]? imgBytes = null;
        int stride;
        BitmapData imgData = panelImage.LockBits(
            new Rectangle(0, 0, panelWidth, panelHeight),
            ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb);
        try
        {
            stride = Math.Abs(imgData.Stride);
            int byteCount = stride * panelHeight;
            imgBytes = ArrayPool<byte>.Shared.Rent(byteCount);
            if (imgData.Stride >= 0)
            {
                Marshal.Copy(imgData.Scan0, imgBytes, 0, byteCount);
            }
            else
            {
                for (int y = 0; y < panelHeight; y++)
                {
                    IntPtr rowPtr = IntPtr.Add(imgData.Scan0, y * imgData.Stride);
                    Marshal.Copy(rowPtr, imgBytes, y * stride, stride);
                }
            }
        }
        catch
        {
            if (imgBytes is not null)
            {
                ArrayPool<byte>.Shared.Return(imgBytes);
            }

            throw;
        }
        finally
        {
            panelImage.UnlockBits(imgData);
        }

        try
        {
            return FindDiscAreaFromPixels(imgBytes, stride, panelWidth, panelHeight, searchArea);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(imgBytes);
        }
    }

    private static Rectangle FindDiscAreaFromPixels(
        byte[] imgBytes,
        int stride,
        int panelWidth,
        int panelHeight,
        Rectangle searchArea)
    {
        const int pixelSize = 4;
        int[] cols = new int[panelWidth];
        int topEntirelyGrayRow = 0;

        for (int y = 0; y < panelHeight; y++)
        {
            bool rowIsEntirelyGray = true;
            int rowOffset = y * stride;

            for (int x = 0; x < panelWidth; x++)
            {
                ReadOnlySpan<byte> pixel = imgBytes.AsSpan(rowOffset + (x * pixelSize), pixelSize);
                if (PixelColorRules.IsPerfectBlack(pixel) || PixelColorRules.IsVeryWhite(pixel))
                {
                    cols[x]++;
                }

                if (rowIsEntirelyGray && !PixelColorRules.IsAnyGray(pixel))
                {
                    rowIsEntirelyGray = false;
                }
            }

            if (rowIsEntirelyGray && topEntirelyGrayRow == 0)
            {
                topEntirelyGrayRow = y;
            }
        }

        int width = 0;
        int streakLocation = cols.Length - 1;
        bool isInStreak = false;

        for (int x = cols.Length - 1; x >= 0; x--)
        {
            if (cols[x] > panelHeight * 0.125)
            {
                if (isInStreak)
                {
                    width++;
                }
                else
                {
                    width = 1;
                    streakLocation = x;
                    isInStreak = true;
                }
            }
            else if (isInStreak && width > panelHeight / 3)
            {
                break;
            }
            else
            {
                isInStreak = false;
            }
        }

        if (!isInStreak || streakLocation - width <= 0)
        {
            throw new InvalidOperationException("No valid Drive Disc card column streak was detected.");
        }

        int rightmost = streakLocation;
        int leftmost = streakLocation - width;
        int discWidth = rightmost - leftmost;

        int initialTop = topEntirelyGrayRow > panelHeight / 2 ? 0 : topEntirelyGrayRow;
        int topBlackHeightRequirement = Math.Max(5, width / 40);

        ReadOnlySpan<int> candidateOffsets = [1, 2, 3, 4, 6];
        CardDimensionValidation firstValidation = default;
        bool hasFirstValidation = false;

        foreach (int offset in candidateOffsets)
        {
            int sampleX = leftmost + offset;
            if (sampleX >= rightmost)
            {
                break;
            }

            if (TryMeasureVerticalBounds(
                    imgBytes,
                    stride,
                    panelHeight,
                    leftmost,
                    rightmost,
                    sampleX,
                    initialTop,
                    topBlackHeightRequirement,
                    out int top,
                    out int bottom,
                    out CardDimensionValidation validation))
            {
                return new Rectangle(searchArea.Left + leftmost, searchArea.Top + top, discWidth, bottom - top);
            }

            if (!hasFirstValidation)
            {
                firstValidation = validation;
                hasFirstValidation = true;
            }
        }

        throw new InvalidOperationException(
            hasFirstValidation && !string.IsNullOrWhiteSpace(firstValidation.ErrorMessage)
                ? firstValidation.ErrorMessage
                : "No valid Drive Disc card vertical bounds were detected.");
    }

    private static bool TryMeasureVerticalBounds(
        byte[] imgBytes,
        int stride,
        int panelHeight,
        int leftmost,
        int rightmost,
        int sampleX,
        int initialTop,
        int topBlackHeightRequirement,
        out int top,
        out int bottom,
        out CardDimensionValidation validation)
    {
        const int pixelSize = 4;
        top = initialTop;
        int verticalBlackStreak = 0;

        for (int y = top; y < panelHeight - 1; y++)
        {
            ReadOnlySpan<byte> pixel = imgBytes.AsSpan((y * stride) + (sampleX * pixelSize), pixelSize);
            if (PixelColorRules.IsPerfectBlack(pixel))
            {
                verticalBlackStreak++;
                if (verticalBlackStreak > topBlackHeightRequirement)
                {
                    top = y - verticalBlackStreak;
                    break;
                }
            }
            else
            {
                verticalBlackStreak = 0;
            }
        }

        int verticalGrayStreak = 0;
        int bestGrayStreak = 0;
        int prelimBottom = top;

        for (int y = top; y < panelHeight; y++)
        {
            ReadOnlySpan<byte> pixel = imgBytes.AsSpan((y * stride) + (sampleX * pixelSize), pixelSize);
            if (PixelColorRules.IsAnyGray(pixel))
            {
                verticalGrayStreak++;
                if (verticalGrayStreak > bestGrayStreak)
                {
                    bestGrayStreak = verticalGrayStreak;
                    prelimBottom = y;
                }
            }
            else
            {
                verticalGrayStreak = 0;
            }
        }

        bottom = prelimBottom;
        for (int y = prelimBottom; y > top; y--)
        {
            bool found = false;
            int rowOffset = y * stride;
            for (int x = leftmost; x < rightmost; x++)
            {
                ReadOnlySpan<byte> pixel = imgBytes.AsSpan(rowOffset + (x * pixelSize), pixelSize);
                if (PixelColorRules.IsVeryWhite(pixel))
                {
                    bottom = y;
                    found = true;
                    break;
                }
            }

            if (found)
            {
                break;
            }
        }

        int height = bottom - top;
        int discWidth = rightmost - leftmost;
        validation = ValidateCardDimensions(discWidth, height, panelHeight);
        return validation.IsValid;
    }
}
