namespace ZzzScanner.Core;

public readonly record struct NormalizedCandidate<T>(T Item, string NormalizedText)
    where T : struct, IParsableData;

public readonly record struct FuzzyMatchResult<T>(T? Match, string MatchedText, int Distance)
    where T : struct, IParsableData
{
    public bool Found => Match.HasValue;
}

public static class FuzzyMatcher
{
    public static string Normalize(string input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return NormalizeCore(input);
    }

    private static string NormalizeCore(string input)
    {
        int count = 0;
        foreach (char c in input)
        {
            if (!IsIgnoredChar(c))
            {
                count++;
            }
        }

        if (count == 0)
        {
            return string.Empty;
        }

        return string.Create(count, input, static (destination, source) =>
        {
            int index = 0;
            foreach (char c in source)
            {
                if (!IsIgnoredChar(c))
                {
                    destination[index++] = char.ToLowerInvariant(c);
                }
            }
        });
    }

    public static int LevenshteinDistance(string source, string target)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);

        string normalizedSource = NormalizeCore(source);
        string normalizedTarget = NormalizeCore(target);
        return LevenshteinDistanceNormalized(normalizedSource.AsSpan(), normalizedTarget.AsSpan());
    }

    public static int LevenshteinDistanceNormalized(
        ReadOnlySpan<char> normalizedSource,
        ReadOnlySpan<char> normalizedTarget)
    {
        int n = normalizedSource.Length;
        int m = normalizedTarget.Length;

        if (n == 0 || m == 0)
        {
            return n + m;
        }

        // Ensure the DP row uses the shorter string to minimize memory.
        if (m > n)
        {
            ReadOnlySpan<char> temp = normalizedSource;
            normalizedSource = normalizedTarget;
            normalizedTarget = temp;
            (n, m) = (m, n);
        }

        int[]? rented = m > 128 ? new int[m + 1] : null;
        Span<int> row = rented is not null ? rented : stackalloc int[m + 1];

        for (int j = 0; j <= m; j++)
        {
            row[j] = j;
        }

        for (int i = 1; i <= n; i++)
        {
            int prevDiagonal = row[0];
            row[0] = i;
            char sourceChar = normalizedSource[i - 1];

            for (int j = 1; j <= m; j++)
            {
                int prevAbove = row[j];
                int cost = sourceChar == normalizedTarget[j - 1] ? 0 : 1;

                int deletion = prevAbove + 1;
                int insertion = row[j - 1] + 1;
                int substitution = prevDiagonal + cost;

                row[j] = Math.Min(Math.Min(deletion, insertion), substitution);
                prevDiagonal = prevAbove;
            }
        }

        return row[m];
    }

    public static FuzzyMatchResult<T> FindClosestMatch<T>(
        string rawText,
        IReadOnlyList<NormalizedCandidate<T>> candidates)
        where T : struct, IParsableData
    {
        ArgumentNullException.ThrowIfNull(rawText);
        ArgumentNullException.ThrowIfNull(candidates);

        string normalizedInput = NormalizeCore(rawText);
        ReadOnlySpan<char> inputSpan = normalizedInput.AsSpan();

        int bestDistance = int.MaxValue;
        T? bestMatch = null;
        string bestText = string.Empty;

        for (int i = 0; i < candidates.Count; i++)
        {
            NormalizedCandidate<T> candidate = candidates[i];
            int distance = LevenshteinDistanceNormalized(candidate.NormalizedText.AsSpan(), inputSpan);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestMatch = candidate.Item;
                bestText = candidate.Item.PlainText;
                if (distance == 0)
                {
                    break;
                }
            }
        }

        return new FuzzyMatchResult<T>(bestMatch, bestText, bestDistance);
    }

    public static FuzzyMatchResult<T> FindClosestMatch<T>(string rawText, IReadOnlyList<T> candidates)
        where T : struct, IParsableData
    {
        ArgumentNullException.ThrowIfNull(rawText);
        ArgumentNullException.ThrowIfNull(candidates);

        var normalized = new List<NormalizedCandidate<T>>(candidates.Count);
        for (int i = 0; i < candidates.Count; i++)
        {
            T item = candidates[i];
            normalized.Add(new NormalizedCandidate<T>(item, NormalizeCore(item.PlainText)));
        }

        return FindClosestMatch(rawText, normalized);
    }

    private static bool IsIgnoredChar(char c)
    {
        return c is '+' or ',' or '.' or ':' or ' ';
    }
}
