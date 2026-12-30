using System.Text.RegularExpressions;

namespace CommuteGuardian.Api.Trips;

/// <summary>
/// An address as someone typed or pasted it, such as "100 Queen St W, Toronto, ON M5H 2N2".
/// Transitous finds few addresses with abbreviations, and hardly any with a province or postal code.
/// </summary>
/// <param name="Street">With words written out, such as "100 Queen Street West".</param>
/// <param name="City">Null if it wasn't given.</param>
public sealed partial record StreetAddress(string Street, string? City)
{
    private static readonly Dictionary<string, string> Words = new(StringComparer.OrdinalIgnoreCase)
    {
        ["st"] = "Street",
        ["ave"] = "Avenue",
        ["av"] = "Avenue",
        ["rd"] = "Road",
        ["dr"] = "Drive",
        ["blvd"] = "Boulevard",
        ["cres"] = "Crescent",
        ["crt"] = "Court",
        ["ct"] = "Court",
        ["pkwy"] = "Parkway",
        ["n"] = "North",
        ["s"] = "South",
        ["e"] = "East",
        ["w"] = "West",
    };

    public string SearchText => City is null ? Street : $"{Street}, {City}";

    /// <summary>Returns null if the text doesn't start with a street number, as an address does.</summary>
    public static StreetAddress? Parse(string text)
    {
        var parts = Ending().Replace(text, "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 && StreetNumber().IsMatch(parts[0])
            ? new StreetAddress(WriteOut(parts[0]), parts.Length > 1 ? parts[^1] : null)
            : null;
    }

    /// <summary>Ranks a place by how well it fits, lowest first.</summary>
    public int Compare(Place place)
    {
        var name = WriteOut(place.Name);
        var isInCity = City is null || place.Detail.Contains(City, StringComparison.OrdinalIgnoreCase);
        return !name.StartsWith(Street, StringComparison.OrdinalIgnoreCase) ? 3
            : name.Length > Street.Length ? 2
            : isInCity ? 0 : 1;
    }

    /// <summary>Writes out abbreviations after the street's name, so that "55 St Clair Ave" keeps its first "St".</summary>
    public static string WriteOut(string street) => string.Join(' ', street.Replace(".", "")
        .Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select((word, index) => index >= 2 && Words.TryGetValue(word, out var full) ? full : word));

    [GeneratedRegex(@"^\d+[a-z]?\s+\S", RegexOptions.IgnoreCase)]
    private static partial Regex StreetNumber();

    // A province, postal code or country, in the order that addresses give them.
    [GeneratedRegex(
        @"(?:[,\s]+(?:ON|Ontario))?(?:[,\s]+[A-Z]\d[A-Z]\s?\d[A-Z]\d)?(?:[,\s]+Canada)?[,\s]*$", RegexOptions.IgnoreCase)]
    private static partial Regex Ending();
}
