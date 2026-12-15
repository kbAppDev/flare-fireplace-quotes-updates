using FlareQuotes.Core.Models;

namespace FlareQuotes.Core.Services;

public interface IFeatureSelectionService
{
    IReadOnlyList<FeatureOption> GetAvailableOptions(FireplaceType type);
    IReadOnlyList<FeatureOption> DetectFromText(string rawText, FireplaceType type);
    IReadOnlyList<FeatureOption> GetAvailableOptions(FireplaceType type, string? model) => GetAvailableOptions(type);
    IReadOnlyList<FeatureOption> DetectFromText(string rawText, FireplaceType type, string? model) =>
        DetectFromText(rawText, type);
}
