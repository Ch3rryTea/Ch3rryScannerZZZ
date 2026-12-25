using System.Drawing;
using ZzzScanner.Core;

namespace ZzzScanner.Vision;

public sealed record DiscScanResult(
    bool IsSuccess,
    Disc? Disc,
    DiscValidationResult Validation,
    string? UsedPass,
    IReadOnlyList<string> Diagnostics);

public sealed class DiscOcrPipeline
{
    private readonly TesseractDiscOcr _ocr;

    public DiscOcrPipeline(TesseractDiscOcr ocr)
    {
        ArgumentNullException.ThrowIfNull(ocr);
        _ocr = ocr;
    }

    public DiscScanResult ScanDiscCard(
        Bitmap cardImage,
        bool preferUpscale = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cardImage);
        cancellationToken.ThrowIfCancellationRequested();

        var diagnostics = new List<string>();
        CardDimensionValidation dimensionCheck = DiscRegionDetector.ValidateCardDimensions(
            cardImage.Width,
            cardImage.Height);

        if (!dimensionCheck.IsValid)
        {
            string message = dimensionCheck.ErrorMessage ?? "Invalid disc card dimensions.";
            diagnostics.Add(message);
            return new DiscScanResult(
                IsSuccess: false,
                Disc: null,
                Validation: DiscValidationResult.Invalid(DiscValidationError.MissingSetAndSlot, message),
                UsedPass: null,
                Diagnostics: diagnostics);
        }

        var fullRect = new Rectangle(0, 0, cardImage.Width, cardImage.Height);
        var trimmedRect = new Rectangle(
            2,
            2,
            Math.Max(1, cardImage.Width - 4),
            Math.Max(1, cardImage.Height - 4));

        (Rectangle Rect, bool Upscale, string Label)[] passes =
        [
            (fullRect, preferUpscale, "primary"),
            (fullRect, !preferUpscale, "alternate upscale"),
            (trimmedRect, preferUpscale, "trimmed crop"),
            (trimmedRect, !preferUpscale, "trimmed crop + alternate upscale"),
        ];

        Disc? lastDisc = null;
        DiscValidationResult lastValidation = DiscValidationResult.Invalid(
            DiscValidationError.MissingSetAndSlot,
            "No OCR pass succeeded.");

        foreach ((Rectangle rect, bool upscale, string label) in passes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using FilteredDiscImage filtered = DiscImagePreprocessor.FilterDiscCard(cardImage, rect, upscale);
            Disc candidate = _ocr.ReadDisc(filtered, cancellationToken);
            DiscValidationResult validation = DiscValidator.Validate(candidate);

            if (validation.IsValid)
            {
                return new DiscScanResult(
                    IsSuccess: true,
                    Disc: candidate,
                    Validation: validation,
                    UsedPass: label,
                    Diagnostics: diagnostics);
            }

            diagnostics.Add($"Pass '{label}' failed ({validation.Error}): {validation.Message}");
            lastDisc = candidate;
            lastValidation = validation;
        }

        return new DiscScanResult(
            IsSuccess: false,
            Disc: lastDisc,
            Validation: lastValidation,
            UsedPass: null,
            Diagnostics: diagnostics);
    }
}
