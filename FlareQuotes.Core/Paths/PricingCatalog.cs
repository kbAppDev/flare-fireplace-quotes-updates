namespace FlareQuotes.Core.Paths;

public static class PricingCatalog
{
    private const string Workbook2026 = "pricing.xlsx";
    private const string Workbook2027 = "pricing-2027.xlsx";

    public static string Resolve(string? configuredPath = null)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
            return Path.GetFullPath(configuredPath);

        return BundledPath(Workbook2027);
    }

    public static string Label(string path) => BundledYear(path) is { } year ? $"{year} MSRP" : "Custom MSRP";

    public static int? BundledYear(string path)
    {
        if (string.Equals(path, BundledPath(Workbook2027), StringComparison.OrdinalIgnoreCase))
            return 2027;

        return string.Equals(path, BundledPath(Workbook2026), StringComparison.OrdinalIgnoreCase) ? 2026 : null;
    }

    private static string BundledPath(string name) => Path.Combine(AppContext.BaseDirectory, "LocalData", name);
}
