using System.Text;
using System.Text.RegularExpressions;

namespace FlareQuotes.Core.Parsing;

// Preserve sentence boundaries until after intent has been determined. Both catalogs
// must interpret exclusions the same way, even when the customer uses two aliases.
internal sealed record RequestOptions(string Included, string Excluded, bool Uncertain)
{
    private const RegexOptions IgnoreCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    internal static readonly Regex ContactField = new(
        @"^\s*(?:project(?: name| address)?|address|client(?: name)?|customer(?: name)?|contact(?: name)?|name|e-?mail|telephone|phone|cell|mobile|postal(?: code)?|zip(?: code)?|(?:estimated )?install date)\s*:", IgnoreCase);
    private static readonly Regex Intent = new(
        @"(?<either>\bwith\s*(?:/|or|and|&)\s*without\b|\bw/\s*(?:or\s*)?w/o\b)" +
        @"|(?<exclude>\b(?:(?:do\s+not|don['’]?t|not|no\s+need\s+to)\s+(?:add|include|quote|want|need|use)|no|without|exclude|excluding|remove|omit|skip|delete|not|instead\s+of|w/o)\b)" +
        @"|\b(?:with|include|including|add|keep|plus|but|use)\b|\+|,(?=[^,;\n.]+:\s*(?:yes|no)\b)|[.;!?\r\n]", IgnoreCase);

    public static RequestOptions Parse(string? text)
    {
        var lines = (text ?? string.Empty).Split('\n').Where(line => !ContactField.IsMatch(line));
        var input = string.Join('\n', lines);
        // Forms also put the decision after the option, e.g. "Power Vent: No".
        input = Regex.Replace(input, @"(?im)(^|[,;])([^,;.!?\r\n]+?)(?:\s*[:=-]\s*no|\s+(?:is\s+)?not\s+(?:needed|required|wanted|included))(?=\s*(?:[,;.!?]|$))",
                              "$1 no $2");
        var included = new StringBuilder();
        var excluded = new StringBuilder();
        var current = included;
        var uncertain = false;
        var start = 0;
        foreach (Match marker in Intent.Matches(input))
        {
            current.Append(input, start, marker.Index - start);
            uncertain |= marker.Groups["either"].Success;
            current = marker.Groups["exclude"].Success || marker.Groups["either"].Success ? excluded : included;
            current.Append(' ').Append(marker.Value).Append(' ');
            start = marker.Index + marker.Length;
        }
        current.Append(input, start, input.Length - start);
        return new(included.ToString(), excluded.ToString(), uncertain);
    }

    public IReadOnlyList<T> Select<T>(Func<string, IReadOnlyList<T>> detect, Func<T, string> key,
        List<string>? warnings = null, Func<T, string>? label = null)
    {
        var requested = detect(Included);
        if (Excluded.Length == 0 || requested.Count == 0)
            return requested;
        var rejected = detect(Excluded).Select(key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var accepted = new List<T>();
        foreach (var item in requested)
        {
            if (!rejected.Contains(key(item)))
                accepted.Add(item);
            else
                warnings?.Add($"Both requested and excluded {label?.Invoke(item) ?? key(item)}. Confirm the selection.");
        }
        return accepted;
    }
}
