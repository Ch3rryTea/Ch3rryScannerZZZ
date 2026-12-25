namespace ZzzScanner.Vision;

public static class PixelColorRules
{
    public static bool IsPerfectBlack(ReadOnlySpan<byte> bgra) =>
        bgra[0] == 0 && bgra[1] == 0 && bgra[2] == 0;

    public static bool IsVeryWhite(ReadOnlySpan<byte> bgra) =>
        bgra[0] == bgra[1] && bgra[1] == bgra[2] && bgra[2] > 230;

    public static bool IsAnyGray(ReadOnlySpan<byte> bgra) =>
        bgra[0] == bgra[1] && bgra[1] == bgra[2];
}
