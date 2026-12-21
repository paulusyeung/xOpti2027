namespace xOpti.Application.Common;

/// <summary>
/// Normalizes a transaction number for lookup. Input that already carries
/// the two-character transaction prefix is used exactly as entered (no prefix
/// padding and no leading-zero padding); bare numeric input is padded to the
/// legacy eight-place form.
/// </summary>
public static class DocumentNumber
{
    public static string Normalize(string value, string prefix)
    {
        var normalizedPrefix = prefix.Trim().ToUpperInvariant();
        var trimmed = value.Trim().ToUpperInvariant();
        if (trimmed.StartsWith(normalizedPrefix, StringComparison.Ordinal))
        {
            return trimmed;
        }

        return int.TryParse(trimmed, out var number) && number > 0
            ? normalizedPrefix + number.ToString("D8")
            : normalizedPrefix + trimmed;
    }
}
