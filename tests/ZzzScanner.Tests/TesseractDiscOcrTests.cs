using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using Xunit;
using ZzzScanner.Core;
using ZzzScanner.Vision;

namespace ZzzScanner.Tests;

public sealed class TesseractDiscOcrTests
{
    private static string GoldenPath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Golden", fileName);

    private static string ScreenshotPath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Golden", "screenshots", fileName);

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
    public void IsAcceptableMainStatMatch_RejectsGarbageAndAcceptsCloseMatches()
    {
        var hp = new DiscMainStat("HP", "hp");
        var critRate = new DiscMainStat("CRIT Rate", "crit_");

        Assert.True(TesseractDiscOcr.IsAcceptableMainStatMatch(new FuzzyMatchResult<DiscMainStat>(hp, hp.PlainText, 0), "HP"));
        Assert.True(TesseractDiscOcr.IsAcceptableMainStatMatch(new FuzzyMatchResult<DiscMainStat>(hp, hp.PlainText, 1), "RP"));
        Assert.False(TesseractDiscOcr.IsAcceptableMainStatMatch(new FuzzyMatchResult<DiscMainStat>(hp, hp.PlainText, 2), "ZZ"));
        Assert.False(TesseractDiscOcr.IsAcceptableMainStatMatch(new FuzzyMatchResult<DiscMainStat>(critRate, critRate.PlainText, 8), "XYZ123456"));
        Assert.True(TesseractDiscOcr.IsAcceptableMainStatMatch(new FuzzyMatchResult<DiscMainStat>(critRate, critRate.PlainText, 2), "CR1TRate"));
    }

    [Fact]
    public void ReadDisc_BlankImage_ReturnsEmptyDiscWithoutThrowing()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
        using var ocr = new TesseractDiscOcr(TessdataPath, catalog);
        using var blank = new Bitmap(200, 300, PixelFormat.Format32bppArgb);
        using var filtered = new FilteredDiscImage(blank, new int[blank.Height]);

        Disc disc = ocr.ReadDisc(filtered);

        Assert.Null(disc.SetAndSlot);
        Assert.Null(disc.LevelAndRarity);
        Assert.Null(disc.MainStat);
        Assert.Empty(disc.Substats);
    }

    [Fact]
    public void ReadDisc_AfterDispose_ThrowsObjectDisposedException()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
        var ocr = new TesseractDiscOcr(TessdataPath, catalog);
        ocr.Dispose();

        using var blank = new Bitmap(200, 300, PixelFormat.Format32bppArgb);
        using var filtered = new FilteredDiscImage(blank, new int[blank.Height]);

        Assert.Throws<ObjectDisposedException>(() => ocr.ReadDisc(filtered));
    }

    [Fact]
    public void ReadDisc_NonEnglishCultureDeDE_MatchesGoldenDisc()
    {
        CultureInfo originalCulture = CultureInfo.CurrentCulture;
        CultureInfo originalUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            var german = CultureInfo.GetCultureInfo("de-DE");
            CultureInfo.CurrentCulture = german;
            CultureInfo.CurrentUICulture = german;

            DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
            using var ocr = new TesseractDiscOcr(TessdataPath, catalog);
            var pipeline = new DiscOcrPipeline(ocr);

            using var bitmap = new Bitmap(ScreenshotPath("bloodwing_nocturne_s15_slot1.png"));
            DiscScanResult result = pipeline.ScanDiscCard(bitmap);

            Assert.True(result.IsSuccess, string.Join(" | ", result.Diagnostics));
            Assert.NotNull(result.Disc);
            Assert.Equal("BloodwingNocturne", result.Disc.SetAndSlot!.Value.Key);
            Assert.Equal("hp", result.Disc.MainStat!.Value.Key);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUiCulture;
        }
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

    [Fact]
    public void CatalogWide_AllSetNamesAndSlots_MatchExactWrappedAndNoisyInputs()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
        Assert.NotEmpty(catalog.DiscSets);

        foreach (NormalizedCandidate<DiscSetAndSlot> candidate in catalog.DiscSets)
        {
            string exact = candidate.Item.PlainText;
            FuzzyMatchResult<DiscSetAndSlot> exactMatch = FuzzyMatcher.FindClosestMatch(exact, catalog.DiscSets);
            Assert.True(exactMatch.Found);
            Assert.Equal(0, exactMatch.Distance);
            Assert.Equal(candidate.Item.Key, exactMatch.Match!.Value.Key);
            Assert.Equal(candidate.Item.Slot, exactMatch.Match.Value.Slot);

            // Simulate wrapped line where [slot] is concatenated without whitespace.
            string wrapped = exact.Replace(" [", "[", StringComparison.Ordinal);
            FuzzyMatchResult<DiscSetAndSlot> wrappedMatch = FuzzyMatcher.FindClosestMatch(wrapped, catalog.DiscSets);
            Assert.True(wrappedMatch.Found);
            Assert.Equal(0, wrappedMatch.Distance);
            Assert.Equal(candidate.Item.Key, wrappedMatch.Match!.Value.Key);
            Assert.Equal(candidate.Item.Slot, wrappedMatch.Match.Value.Slot);

            // Simulate 1-character OCR substitution in the set name.
            char replacement = exact[0] == 'Q' ? 'X' : 'Q';
            string noisy = $"{replacement}{exact[1..]}";
            FuzzyMatchResult<DiscSetAndSlot> noisyMatch = FuzzyMatcher.FindClosestMatch(noisy, catalog.DiscSets);
            Assert.True(noisyMatch.Found);
            Assert.True(noisyMatch.Distance < 3, $"Set '{exact}' failed noisy match '{noisy}' (distance {noisyMatch.Distance}).");
            Assert.Equal(candidate.Item.Key, noisyMatch.Match!.Value.Key);
            Assert.Equal(candidate.Item.Slot, noisyMatch.Match.Value.Slot);
        }

        string[] garbageSets = ["NotARealDiscSet [5]", "XYZ12345 [1]", "RandomGarbage [3]"];
        foreach (string garbage in garbageSets)
        {
            FuzzyMatchResult<DiscSetAndSlot> match = FuzzyMatcher.FindClosestMatch(garbage, catalog.DiscSets);
            Assert.True(match.Distance >= 3, $"Garbage set '{garbage}' unexpectedly matched '{match.MatchedText}' with distance {match.Distance}.");
        }
    }

    [Fact]
    public void CatalogWide_AllMainStatsAcrossAllSlots_AcceptedWithExactAndMinorNoiseWhileGarbageRejected()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
        string[] garbageInputs = ["MainStat", "Sub-Stats", "SetEffect", "View", "XYZ123456", "ZZ", "...", string.Empty];

        for (int slot = 1; slot <= 6; slot++)
        {
            Assert.True(catalog.MainStatsBySlot.TryGetValue(slot, out IReadOnlyList<NormalizedCandidate<DiscMainStat>>? candidates));
            Assert.NotNull(candidates);
            Assert.NotEmpty(candidates);

            foreach (NormalizedCandidate<DiscMainStat> candidate in candidates)
            {
                string exact = candidate.Item.PlainText;
                FuzzyMatchResult<DiscMainStat> exactMatch = FuzzyMatcher.FindClosestMatch(exact, candidates);
                Assert.True(
                    TesseractDiscOcr.IsAcceptableMainStatMatch(exactMatch, exact),
                    $"Slot {slot} exact main stat '{exact}' was rejected.");
                Assert.Equal(candidate.Item.Key, exactMatch.Match!.Value.Key);

                string noisy = IntroduceSingleCharNoise(exact);
                FuzzyMatchResult<DiscMainStat> noisyMatch = FuzzyMatcher.FindClosestMatch(noisy, candidates);
                Assert.True(
                    TesseractDiscOcr.IsAcceptableMainStatMatch(noisyMatch, noisy),
                    $"Slot {slot} noisy main stat '{noisy}' (from '{exact}') was rejected (dist={noisyMatch.Distance}).");
                Assert.Equal(candidate.Item.Key, noisyMatch.Match!.Value.Key);
            }

            foreach (string garbage in garbageInputs)
            {
                FuzzyMatchResult<DiscMainStat> match = FuzzyMatcher.FindClosestMatch(garbage, candidates);
                Assert.False(
                    TesseractDiscOcr.IsAcceptableMainStatMatch(match, garbage),
                    $"Slot {slot} accepted garbage '{garbage}' as '{match.MatchedText}' (dist={match.Distance}).");
            }
        }

        // Explicitly verify Slot 5 in-game "PEN Ratio" display string (exact + OCR noise).
        IReadOnlyList<NormalizedCandidate<DiscMainStat>> slot5Candidates = catalog.MainStatsBySlot[5];
        foreach (string penSample in new[] { "PENRatio", "PEN Ratio", "PENRat1o", "P3NRat1o" })
        {
            FuzzyMatchResult<DiscMainStat> penMatch = FuzzyMatcher.FindClosestMatch(penSample, slot5Candidates);
            Assert.True(
                TesseractDiscOcr.IsAcceptableMainStatMatch(penMatch, penSample),
                $"Slot 5 PEN Ratio sample '{penSample}' was rejected (dist={penMatch.Distance}).");
            Assert.Equal("pen_", penMatch.Match!.Value.Key);
        }
    }

    [Fact]
    public void CatalogWide_AllSubstatsAndUpgradeCounts_MatchExactAndMinorNoiseWhileGarbageRejected()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
        string[] garbageSubstats = ["NotAStat999%", "XYZ123456", "SetEffectView"];

        foreach (DiscRarity rarity in Enum.GetValues<DiscRarity>())
        {
            Assert.True(catalog.SubstatsByRarity.TryGetValue(rarity, out IReadOnlyList<NormalizedCandidate<DiscSubStat>>? candidates));
            Assert.NotNull(candidates);
            Assert.NotEmpty(candidates);

            foreach (NormalizedCandidate<DiscSubStat> candidate in candidates)
            {
                string exact = candidate.Item.PlainText;
                FuzzyMatchResult<DiscSubStat> exactMatch = FuzzyMatcher.FindClosestMatch(exact, candidates);
                Assert.True(exactMatch.Found);
                Assert.Equal(0, exactMatch.Distance);
                Assert.Equal(candidate.Item.Key, exactMatch.Match!.Value.Key);
                Assert.Equal(candidate.Item.Upgrades, exactMatch.Match.Value.Upgrades);

                if (exact.Length >= 8)
                {
                    string noisy = IntroduceSingleCharNoise(exact);
                    FuzzyMatchResult<DiscSubStat> noisyMatch = FuzzyMatcher.FindClosestMatch(noisy, candidates);
                    Assert.True(noisyMatch.Found);
                    Assert.True(
                        noisyMatch.Distance < 3,
                        $"Tier {rarity} noisy substat '{noisy}' (from '{exact}') exceeded distance threshold ({noisyMatch.Distance}).");
                    Assert.Equal(candidate.Item.Key, noisyMatch.Match!.Value.Key);
                    Assert.Equal(candidate.Item.Upgrades, noisyMatch.Match.Value.Upgrades);
                }
            }

            foreach (string garbage in garbageSubstats)
            {
                FuzzyMatchResult<DiscSubStat> match = FuzzyMatcher.FindClosestMatch(garbage, candidates);
                Assert.True(
                    match.Distance >= 3,
                    $"Tier {rarity} accepted garbage substat '{garbage}' as '{match.MatchedText}' (dist={match.Distance}).");
            }
        }
    }

    [Fact]
    public void TryMatchSubstat_RejectsOffByOneOrInvalidRollValues_PreventsSilentUpgradeCorruption()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));

        Assert.True(catalog.TryMatchSubstat(DiscRarity.S, "ATK", "3%", out DiscSubStat atk1));
        Assert.Equal("atk_", atk1.Key);
        Assert.Equal(1, atk1.Upgrades);

        Assert.True(catalog.TryMatchSubstat(DiscRarity.S, "ATK", "6%", out DiscSubStat atk2));
        Assert.Equal("atk_", atk2.Key);
        Assert.Equal(2, atk2.Upgrades);

        Assert.True(catalog.TryMatchSubstat(DiscRarity.S, "ATK+2", "9%", out DiscSubStat atk3));
        Assert.Equal("atk_", atk3.Key);
        Assert.Equal(3, atk3.Upgrades);

        // Invalid roll values must NOT silently map to adjacent upgrade tiers.
        Assert.False(catalog.TryMatchSubstat(DiscRarity.S, "ATK", "5%", out _));
        Assert.False(catalog.TryMatchSubstat(DiscRarity.S, "CRIT Rate", "24%", out _));
        Assert.False(catalog.TryMatchSubstat(DiscRarity.S, "PEN", "19", out _));
        Assert.False(catalog.TryMatchSubstat(DiscRarity.S, "CRIT DMG", "14.4", out _));

        // Valid flat vs percent disambiguation.
        Assert.True(catalog.TryMatchSubstat(DiscRarity.S, "PEN", "18", out DiscSubStat pen2));
        Assert.Equal("pen", pen2.Key);
        Assert.Equal(2, pen2.Upgrades);

        Assert.True(catalog.TryMatchSubstat(DiscRarity.S, "CRIT Rate", "7.2%", out DiscSubStat crit3));
        Assert.Equal("crit_", crit3.Key);
        Assert.Equal(3, crit3.Upgrades);
    }

    [Fact]
    public void IsSubstatSectionBoundary_DetectsSetEffectAndViewWhileSkippingNormalNoise()
    {
        Assert.True(TesseractDiscOcr.IsSubstatSectionBoundary("SetEffect"));
        Assert.True(TesseractDiscOcr.IsSubstatSectionBoundary("Set Effec1"));
        Assert.True(TesseractDiscOcr.IsSubstatSectionBoundary("View"));
        Assert.False(TesseractDiscOcr.IsSubstatSectionBoundary("ATK"));
        Assert.False(TesseractDiscOcr.IsSubstatSectionBoundary("NoisyRow123"));
        Assert.False(TesseractDiscOcr.IsSubstatSectionBoundary(string.Empty));
    }

    [Fact]
    public void ReadDisc_LeadingNoiseRowAboveSetName_DoesNotPoisonSetRecognition()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
        using var ocr = new TesseractDiscOcr(TessdataPath, catalog);
        var pipeline = new DiscOcrPipeline(ocr);

        using var original = new Bitmap(ScreenshotPath("bloodwing_nocturne_s15_slot1.png"));
        const int extraHeaderHeight = 48;
        using var padded = new Bitmap(original.Width, original.Height + extraHeaderHeight, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(padded))
        {
            g.Clear(Color.FromArgb(255, 24, 24, 24));
            using var font = new Font("Arial", 20f, FontStyle.Bold, GraphicsUnit.Pixel);
            g.DrawString("Equipped", font, Brushes.White, new PointF(16f, 8f));
            g.DrawImage(original, 0, extraHeaderHeight, original.Width, original.Height);
        }

        DiscScanResult result = pipeline.ScanDiscCard(padded);

        Assert.True(result.IsSuccess, string.Join(" | ", result.Diagnostics));
        Assert.NotNull(result.Disc);
        Assert.Equal("BloodwingNocturne", result.Disc.SetAndSlot!.Value.Key);
        Assert.Equal(1, result.Disc.SetAndSlot.Value.Slot);
    }

    [Fact]
    public void ScanDiscCard_PreCancelledToken_ThrowsOperationCanceledExceptionImmediately()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
        using var ocr = new TesseractDiscOcr(TessdataPath, catalog);
        var pipeline = new DiscOcrPipeline(ocr);
        using var bitmap = new Bitmap(ScreenshotPath("bloodwing_nocturne_s15_slot1.png"));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() => pipeline.ScanDiscCard(bitmap, cancellationToken: cts.Token));
    }

    [Fact]
    public void ScanDiscCard_InvalidDimensions_ReturnsFailureWithoutRunningOcr()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
        using var ocr = new TesseractDiscOcr(TessdataPath, catalog);
        var pipeline = new DiscOcrPipeline(ocr);
        using var tiny = new Bitmap(20, 20, PixelFormat.Format32bppArgb);

        DiscScanResult result = pipeline.ScanDiscCard(tiny);

        Assert.False(result.IsSuccess);
        Assert.Null(result.Disc);
        Assert.Null(result.UsedPass);
        Assert.Single(result.Diagnostics);
    }

    [Fact]
    public void ScanDiscCard_BlankValidSizeCard_ExhaustsAllFourPassesAndReportsFourDiagnostics()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
        using var ocr = new TesseractDiscOcr(TessdataPath, catalog);
        var pipeline = new DiscOcrPipeline(ocr);
        using var blank = new Bitmap(300, 500, PixelFormat.Format32bppArgb);

        DiscScanResult result = pipeline.ScanDiscCard(blank);

        Assert.False(result.IsSuccess);
        Assert.Null(result.UsedPass);
        Assert.Equal(4, result.Diagnostics.Count);
        Assert.Contains("primary", result.Diagnostics[0], StringComparison.Ordinal);
        Assert.Contains("alternate upscale", result.Diagnostics[1], StringComparison.Ordinal);
        Assert.Contains("trimmed crop", result.Diagnostics[2], StringComparison.Ordinal);
        Assert.Contains("trimmed crop + alternate upscale", result.Diagnostics[3], StringComparison.Ordinal);
    }

    [Fact]
    public void ScanDiscCard_PreferUpscaleFalse_SucceedsOnGoldenScreenshot()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
        using var ocr = new TesseractDiscOcr(TessdataPath, catalog);
        var pipeline = new DiscOcrPipeline(ocr);
        using var bitmap = new Bitmap(ScreenshotPath("bloodwing_nocturne_s15_slot1.png"));

        DiscScanResult result = pipeline.ScanDiscCard(bitmap, preferUpscale: false);

        Assert.True(result.IsSuccess, string.Join(" | ", result.Diagnostics));
        Assert.NotNull(result.Disc);
        Assert.NotNull(result.UsedPass);
        Assert.Equal("BloodwingNocturne", result.Disc.SetAndSlot!.Value.Key);
    }

    private static string IntroduceSingleCharNoise(string text)
    {
        char replacement = text[0] == 'Q' ? 'X' : 'Q';
        return $"{replacement}{text[1..]}";
    }
}
