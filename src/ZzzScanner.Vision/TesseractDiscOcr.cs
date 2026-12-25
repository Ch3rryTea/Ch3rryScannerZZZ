using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using Tesseract;
using ZzzScanner.Core;

namespace ZzzScanner.Vision;

public sealed class TesseractDiscOcr : IDisposable
{
    private const string WhitelistVariable = "tessedit_char_whitelist";
    private const string SlotWhitelist = "[]123456";
    private const string SubstatValueWhitelist = "9876543210.%";

    private readonly TesseractEngine _engine;
    private readonly DiscCatalog _catalog;
    private bool _disposed;

    public TesseractDiscOcr(string tessdataDirectory, DiscCatalog catalog, string language = "genshin")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tessdataDirectory);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentException.ThrowIfNullOrWhiteSpace(language);

        string modelFile = Path.Combine(tessdataDirectory, $"{language}.traineddata");
        if (!File.Exists(modelFile))
        {
            throw new FileNotFoundException(
                $"Tesseract language model '{language}.traineddata' was not found in '{tessdataDirectory}'.",
                modelFile);
        }

        _catalog = catalog;
        _engine = new TesseractEngine(tessdataDirectory, language)
        {
            DefaultPageSegMode = PageSegMode.SingleLine,
        };
    }

    public Disc ReadDisc(FilteredDiscImage filtered, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(filtered);
        cancellationToken.ThrowIfCancellationRequested();

        Bitmap img = filtered.Image;
        List<(int Top, int Bottom)> textRows = SegmentTextRows(filtered.RowInkCounts, img.Height);
        if (textRows.Count == 0)
        {
            return new Disc(null, null, null, Array.Empty<DiscSubStat>());
        }

        double avgHeight = textRows.Average(r => r.Bottom - r.Top);
        List<(int Top, int Bottom)> expandedRows = ExpandTextRows(textRows, img.Height, avgHeight);

        DiscSetAndSlot? detectedSlot = null;
        DiscLevelAndRarity? detectedLevel = null;
        DiscMainStat? detectedMain = null;
        var detectedSubs = new List<DiscSubStat>(4);

        string prevRowText = string.Empty;
        int rowIndex = 0;

        // 1. Set and slot
        for (; rowIndex < expandedRows.Count; rowIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (int top, int bottom) = expandedRows[rowIndex];
            string currentText = OcrRowText(img, top, bottom, 0, img.Width, string.Empty);
            string combinedText = prevRowText.Length > 0 ? prevRowText + currentText : currentText;

            FuzzyMatchResult<DiscSetAndSlot> singleMatch = FuzzyMatcher.FindClosestMatch(currentText, _catalog.DiscSets);
            FuzzyMatchResult<DiscSetAndSlot> combinedMatch = prevRowText.Length > 0
                ? FuzzyMatcher.FindClosestMatch(combinedText, _catalog.DiscSets)
                : singleMatch;

            (FuzzyMatchResult<DiscSetAndSlot> match, string rawText) =
                singleMatch.Distance <= combinedMatch.Distance
                    ? (singleMatch, currentText)
                    : (combinedMatch, combinedText);

            bool hasBracket = rawText.Contains('[') || rawText.Contains(']');

            int originalRowHeight = textRows[rowIndex].Bottom - textRows[rowIndex].Top;
            if (!hasBracket && originalRowHeight > avgHeight * 1.4)
            {
                char slotDigit = ReadWrappedSlotDigit(img, top, bottom);
                if (slotDigit != '\0')
                {
                    string singleWithSlot = $"{currentText}[{slotDigit}]";
                    FuzzyMatchResult<DiscSetAndSlot> singleSlotMatch = FuzzyMatcher.FindClosestMatch(singleWithSlot, _catalog.DiscSets);
                    string combinedWithSlot = prevRowText.Length > 0 ? $"{combinedText}[{slotDigit}]" : singleWithSlot;
                    FuzzyMatchResult<DiscSetAndSlot> combinedSlotMatch = prevRowText.Length > 0
                        ? FuzzyMatcher.FindClosestMatch(combinedWithSlot, _catalog.DiscSets)
                        : singleSlotMatch;

                    (match, rawText) = singleSlotMatch.Distance <= combinedSlotMatch.Distance
                        ? (singleSlotMatch, singleWithSlot)
                        : (combinedSlotMatch, combinedWithSlot);
                    hasBracket = true;
                }
            }

            prevRowText = currentText;
            if (match.Found && match.Distance < 3 && hasBracket)
            {
                detectedSlot = match.Match;
                rowIndex++;
                break;
            }
        }

        // 2. Level and rarity
        for (; rowIndex < expandedRows.Count; rowIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (int top, int bottom) = expandedRows[rowIndex];
            (FuzzyMatchResult<DiscLevelAndRarity> match, _) = OcrRow(
                img,
                top,
                bottom,
                0,
                img.Width,
                _catalog.DiscLevels,
                string.Empty);

            if (match.Found && match.Distance < 2)
            {
                detectedLevel = match.Match;
                rowIndex++;
                break;
            }
        }

        if (!detectedSlot.HasValue || !detectedLevel.HasValue)
        {
            return new Disc(detectedSlot, detectedLevel, null, detectedSubs);
        }

        int splitX = Math.Clamp((int)(img.Width * 0.75), 1, Math.Max(1, img.Width - 1));
        int rightWidth = Math.Max(1, img.Width - splitX);

        // 3. Main stat
        if (_catalog.MainStatsBySlot.TryGetValue(detectedSlot.Value.Slot, out IReadOnlyList<NormalizedCandidate<DiscMainStat>>? mainCandidates))
        {
            for (; rowIndex < expandedRows.Count; rowIndex++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                (int top, int bottom) = expandedRows[rowIndex];
                (FuzzyMatchResult<DiscMainStat> match, string rawText) = OcrRow(
                    img,
                    top,
                    bottom,
                    0,
                    splitX,
                    mainCandidates,
                    string.Empty);

                if (IsAcceptableMainStatMatch(match, rawText))
                {
                    detectedMain = match.Match;
                    rowIndex++;
                    break;
                }
            }
        }

        // 4. Substats (up to 4)
        for (; rowIndex < expandedRows.Count; rowIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (int top, int bottom) = expandedRows[rowIndex];
            string statNameRaw = OcrRowText(img, top, bottom, 0, splitX, string.Empty);
            if (IsSubstatSectionBoundary(statNameRaw))
            {
                break;
            }

            string valueRaw = OcrRowTextWithWhitelist(img, top, bottom, splitX, rightWidth, SubstatValueWhitelist);
            if (_catalog.TryMatchSubstat(detectedLevel.Value.Tier, statNameRaw, valueRaw, out DiscSubStat matchedSub))
            {
                detectedSubs.Add(matchedSub);
                if (detectedSubs.Count >= 4)
                {
                    break;
                }
            }
        }

        return new Disc(detectedSlot, detectedLevel, detectedMain, detectedSubs);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _engine.Dispose();
        _disposed = true;
    }

    internal static bool IsAcceptableMainStatMatch(FuzzyMatchResult<DiscMainStat> match, string rawText)
    {
        if (!match.Found || string.IsNullOrEmpty(rawText))
        {
            return false;
        }

        string normalizedRaw = FuzzyMatcher.Normalize(rawText);
        if (normalizedRaw.Length == 0)
        {
            return false;
        }

        string normalizedMatched = FuzzyMatcher.Normalize(match.MatchedText);
        int maxAllowedDistance = Math.Min(4, Math.Max(1, normalizedMatched.Length / 3));
        return match.Distance <= maxAllowedDistance;
    }

    internal static bool IsSubstatSectionBoundary(string statNameRaw)
    {
        if (string.IsNullOrWhiteSpace(statNameRaw))
        {
            return false;
        }

        string normalized = FuzzyMatcher.Normalize(statNameRaw);
        if (normalized.Length == 0)
        {
            return false;
        }

        return normalized.Contains("seteffect", StringComparison.Ordinal) ||
            FuzzyMatcher.LevenshteinDistanceNormalized(normalized.AsSpan(), "seteffect".AsSpan()) <= 2 ||
            FuzzyMatcher.LevenshteinDistanceNormalized(normalized.AsSpan(), "view".AsSpan()) <= 1;
    }

    internal static List<(int Top, int Bottom)> SegmentTextRows(IReadOnlyList<int> rowInkCounts, int height)
    {
        var textRows = new List<(int Top, int Bottom)>();
        int limit = Math.Min(height, rowInkCounts.Count);
        int i = 0;

        while (i < limit)
        {
            while (i < limit && rowInkCounts[i] == 0)
            {
                i++;
            }

            if (i >= limit)
            {
                break;
            }

            int rowTop = i;
            while (i + 1 < limit && rowInkCounts[i] != 0)
            {
                i++;
            }

            textRows.Add((Math.Max(0, rowTop), Math.Min(limit - 1, i)));
            i++;
        }

        return textRows;
    }

    internal static List<(int Top, int Bottom)> ExpandTextRows(
        IReadOnlyList<(int Top, int Bottom)> originalRows,
        int imageHeight,
        double avgHeight)
    {
        var expanded = new List<(int Top, int Bottom)>(originalRows.Count);
        for (int j = 0; j < originalRows.Count; j++)
        {
            int prevBottom = j == 0 ? 0 : originalRows[j - 1].Bottom;
            int nextTop = j == originalRows.Count - 1 ? imageHeight - 1 : originalRows[j + 1].Top;

            int expandedTop = Math.Max(prevBottom, (int)Math.Round(originalRows[j].Top - (avgHeight * 0.5)));
            int expandedBottom = Math.Min(nextTop, (int)Math.Round(originalRows[j].Bottom + (avgHeight * 0.5)));
            expanded.Add((expandedTop, expandedBottom));
        }

        return expanded;
    }

    internal char ReadWrappedSlotDigit(Bitmap image, int rowTop, int rowBottom)
    {
        int rowHeight = rowBottom - rowTop;
        int slotTop = rowTop + (rowHeight / 2);
        int slotHeight = Math.Max(1, rowBottom - slotTop);

        using var slotArea = new Bitmap(image.Width, slotHeight, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(slotArea))
        {
            graphics.Clear(Color.White);
            graphics.DrawImage(image, 0, 0, new Rectangle(0, slotTop, image.Width, slotHeight), GraphicsUnit.Pixel);
        }

        slotArea.SetResolution(96, 96);

        string slotText;
        _engine.SetVariable(WhitelistVariable, SlotWhitelist);
        try
        {
            using Page page = _engine.Process(slotArea, PageSegMode.SingleLine);
            slotText = StripWhitespace(page.GetText() ?? string.Empty);
        }
        finally
        {
            _engine.SetVariable(WhitelistVariable, string.Empty);
        }

        foreach (char c in slotText)
        {
            if (c is >= '1' and <= '6')
            {
                return c;
            }
        }

        return '\0';
    }

    private (FuzzyMatchResult<T> Match, string RawText) OcrRow<T>(
        Bitmap image,
        int start,
        int stop,
        int xStart,
        int cropWidth,
        IReadOnlyList<NormalizedCandidate<T>> candidates,
        string previousRaw)
        where T : struct, IParsableData
    {
        string cleaned = OcrRowText(image, start, stop, xStart, cropWidth, previousRaw);
        FuzzyMatchResult<T> match = FuzzyMatcher.FindClosestMatch(cleaned, candidates);
        return (match, cleaned);
    }

    private string OcrRowTextWithWhitelist(
        Bitmap image,
        int start,
        int stop,
        int xStart,
        int cropWidth,
        string whitelist)
    {
        _engine.SetVariable(WhitelistVariable, whitelist);
        try
        {
            return OcrRowText(image, start, stop, xStart, cropWidth, string.Empty);
        }
        finally
        {
            _engine.SetVariable(WhitelistVariable, string.Empty);
        }
    }

    private string OcrRowText(
        Bitmap image,
        int start,
        int stop,
        int xStart,
        int cropWidth,
        string previousRaw)
    {
        int rowHeight = Math.Max(1, stop - start);
        int safeX = Math.Clamp(xStart, 0, Math.Max(0, image.Width - 1));
        int safeWidth = Math.Clamp(cropWidth, 1, Math.Max(1, image.Width - safeX));

        using var scanArea = new Bitmap(safeWidth, rowHeight, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(scanArea))
        {
            graphics.Clear(Color.White);
            var sourceRect = new Rectangle(safeX, start, safeWidth, rowHeight);
            graphics.DrawImage(image, 0, 0, sourceRect, GraphicsUnit.Pixel);
        }

        scanArea.SetResolution(96, 96);

        var rawBuilder = new StringBuilder(previousRaw);
        using (Page page = _engine.Process(scanArea, PageSegMode.SingleBlock))
        using (ResultIterator iterator = page.GetIterator())
        {
            iterator.Begin();
            do
            {
                string? lineText = iterator.GetText(PageIteratorLevel.TextLine);
                if (!string.IsNullOrEmpty(lineText))
                {
                    rawBuilder.Append(lineText);
                }
            }
            while (iterator.Next(PageIteratorLevel.TextLine));
        }

        return StripWhitespace(rawBuilder.ToString());
    }

    private static string StripWhitespace(string input)
    {
        if (input.Length == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder(input.Length);
        foreach (char c in input)
        {
            if (!char.IsWhiteSpace(c))
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }
}
