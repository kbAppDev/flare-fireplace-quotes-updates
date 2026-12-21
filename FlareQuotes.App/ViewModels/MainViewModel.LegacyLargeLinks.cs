using FlareQuotes.Core.Models;

namespace FlareQuotes.App.ViewModels;

public sealed partial class MainViewModel
{
    private const string RetiredLargeResource = "retired-large-resource";

    // History and unfinished quotes share this path. Work on copies only, and patch
    // existing rows rather than rebuilding the list and undoing the user's deletions.
    private SpecLinkDraft? RestoreReviewedLinks(UnfinishedQuoteState state)
    {
        _specLinkGroupMetadata.Clear();
        _specLinkGroupMetadata.AddRange(state.SpecGroupMetadata.Select(CloneSpecLinkForAutosave));
        var links = state.SpecLinks.Select(CloneSpecLinkForAutosave).ToList();
        var pending = state.PendingSpecEdit is { LinkIndex: >= 0 } edit && edit.LinkIndex < links.Count
            ? links[edit.LinkIndex] : null;
        if (state.SpecLinksReviewed && _specLinkGroupMetadata.Count == Math.Max(1, state.Fireplaces.Count))
        {
            for (var i = 0; i < _specLinkGroupMetadata.Count; i++)
            {
                var group = _specLinkGroupMetadata[i];
                var fireplace = state.Fireplaces.ElementAtOrDefault(i);
                if (group.FireplaceGroupId != $"{i + 1:D3}:{group.FireplaceCode}" ||
                    group.FireplaceLocation != (fireplace?.Location ?? state.FireplaceLocation).Trim())
                    continue;
                if (LargeFireplaceResources.TryResolve(fireplace?.Model ?? state.Model, fireplace?.Size ?? state.Size,
                    fireplace?.GlassHeight ?? state.GlassHeight, out var current))
                    UpdateLegacyLargeGroup(group, links, current);
            }
        }
        var directories = new HashSet<(string Group, string Url)>();
        SpecLinks.Clear();
        foreach (var link in links)
        {
            if (state.SpecLinksReviewed && link.Status is "specific" or "fallback")
            {
                var url = PublishedResourceLinks.Correct(link.FireplaceCode, link.Label, link.Url);
                if (url != link.Url)
                {
                    link.Url = url;
                    link.Status = "specific";
                }
                if (link.Status == "fallback" && PublishedResourceLinks.IsDirectory(link.Url))
                {
                    link.Label = PublishedResourceLinks.CenterLabel;
                    if (!directories.Add((link.FireplaceGroupId, link.Url)) && !ReferenceEquals(link, pending))
                        continue;
                }
            }
            if (link.Status != RetiredLargeResource || ReferenceEquals(link, pending))
                SpecLinks.Add(link);
        }
        return pending;
    }

    private static void UpdateLegacyLargeGroup(SpecLinkDraft group, List<SpecLinkDraft> links, ResourceLinkSet current)
    {
        var prior = group.FireplaceCode;
        var normalized = prior.Length == 5 ? prior + "R" : prior;
        // The old formatter treated LDV-prefixed corner codes as Front Facing.
        // Accept that mismatch only for a matched quote instance with identical dimensions.
        if (current.ModelNumber.Length != 6 ||
            (normalized != current.ModelNumber && normalized != "FF" + current.ModelNumber[2..]))
            return;

        foreach (var row in links.Where(row => row.FireplaceGroupId == group.FireplaceGroupId &&
                                               row.FireplaceCode == prior && row.Status == "specific"))
        {
            if (!WasGeneratedLargeUrl(row))
                continue;

            group.FireplaceCode = row.FireplaceCode = current.ModelNumber;
            if (current.Links.TryGetValue(row.Label, out var url))
                row.Url = url;
            else
            {
                // A pending edit must remain editable even if its old guide has disappeared.
                row.Url = string.Empty;
                row.Status = RetiredLargeResource;
            }
        }
    }

    private static bool WasGeneratedLargeUrl(SpecLinkDraft row)
    {
        var code = row.FireplaceCode;
        var style = code[..2];
        var vents = code[2..5] switch
        {
            "180" or "210" or "240" or "300" => 3,
            "280" or "320" or "400" => 4,
            "340" => 5,
            _ => 2
        };
        var file = row.Label switch
        {
            "3-Part Spec" => $"ThreePartSpec{code}.docx",
            "Product Sheet" => $"specs-{code}.pdf",
            "Dimensions" => $"dimensions-{code}.pdf",
            "Wood Framing" => $"framing-{style}{code[5..]}-Large-{vents}-wood.pdf",
            "Metal Framing" => $"framing-{style}{code[5..]}-Large-{vents}-metal.pdf",
            _ => null
        };
        return file is not null && row.Url == $"https://flarefireplaces.com/wp-content/uploads/Data/{style}/{file}";
    }
}
