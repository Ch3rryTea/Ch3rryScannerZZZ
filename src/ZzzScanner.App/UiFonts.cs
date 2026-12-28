using System.Drawing.Text;

namespace ZzzScanner.App;

internal static class UiFonts
{
    private static readonly HashSet<string> InstalledFamilies = LoadInstalledFamilies();

    public static string UiFamilyName { get; } = ResolveFirstInstalled("Segoe UI Variable Text", "Segoe UI");

    public static string UiSemiboldFamilyName { get; } = ResolveFirstInstalled(
        "Segoe UI Variable Text Semibold",
        "Segoe UI Semibold",
        UiFamilyName);

    public static string MonoFamilyName { get; } = ResolveFirstInstalled("Cascadia Mono", "Consolas");

    public static Font CreateUiRegular(float size) => new(UiFamilyName, size, FontStyle.Regular);

    public static Font CreateUiBold(float size) => new(UiFamilyName, size, FontStyle.Bold);

    public static Font CreateUiSemibold(float size)
    {
        bool hasDedicatedSemibold = UiSemiboldFamilyName.Contains("Semibold", StringComparison.OrdinalIgnoreCase);
        return new Font(
            UiSemiboldFamilyName,
            size,
            hasDedicatedSemibold ? FontStyle.Regular : FontStyle.Bold);
    }

    public static Font CreateMonoRegular(float size) => new(MonoFamilyName, size, FontStyle.Regular);

    private static HashSet<string> LoadInstalledFamilies()
    {
        using var collection = new InstalledFontCollection();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (FontFamily family in collection.Families)
        {
            names.Add(family.Name);
        }

        return names;
    }

    private static string ResolveFirstInstalled(params string[] candidates)
    {
        foreach (string candidate in candidates)
        {
            if (InstalledFamilies.Contains(candidate))
            {
                return candidate;
            }
        }

        return candidates[^1];
    }
}
