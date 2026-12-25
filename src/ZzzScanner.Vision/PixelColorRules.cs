namespace ZzzScanner.Vision;

public static class PixelColorRules
{
    public static bool IsPerfectBlack(ReadOnlySpan<byte> bgra) =>
        bgra[0] == 0 && bgra[1] == 0 && bgra[2] == 0 && bgra[3] > 0;

    public static bool IsPerfectWhite(ReadOnlySpan<byte> bgra) =>
        bgra[0] == 255 && bgra[1] == 255 && bgra[2] == 255;

    public static bool IsVeryWhite(ReadOnlySpan<byte> bgra) =>
        bgra[0] == bgra[1] && bgra[1] == bgra[2] && bgra[2] > 230;

    public static bool IsAnyGray(ReadOnlySpan<byte> bgra) =>
        bgra[0] == bgra[1] && bgra[1] == bgra[2];

    public static bool IsRarityLabelB(ReadOnlySpan<byte> bgra) =>
        bgra[0] == 255 && bgra[1] == 169 && bgra[2] == 0;

    public static bool IsRarityLabelA(ReadOnlySpan<byte> bgra) =>
        bgra[0] == 255 && bgra[1] == 0 && bgra[2] == 233;

    public static bool IsRarityLabelS(ReadOnlySpan<byte> bgra) =>
        bgra[0] == 0 && bgra[1] == 181 && bgra[2] == 255;

    public static bool IsAnyRarityLabel(ReadOnlySpan<byte> bgra) =>
        IsRarityLabelB(bgra) || IsRarityLabelA(bgra) || IsRarityLabelS(bgra);
}
