namespace FlareQuotes.Core.Models;

/// <summary>Correct known publisher links even when an older resource workbook is installed.</summary>
public static class PublishedResourceLinks
{
    private const string Root = "https://flarefireplaces.com/wp-content/uploads/Data/";
    private const string Contact = "https://flarefireplaces.com/contact-flare/";
    public const string CenterLabel = "Download Center";

    public static bool IsDirectory(string url) => url is
        Contact + "architect-design-download/" or Contact + "architect-design-download-2/" or
        Contact + "outdoor-fireplace-spcification-center/" or "https://flarefireplaces.com/outdoor-fireplaces/specification-center/";

    // Match the exact model, label and retired address. Never replace a customized document.
    public static string Correct(string model, string label, string url) => (model, label, url) switch
    {
        ("RC-70-H", "CAD", Root + "LC/CAD-LC70H.DWG") => Root + "RC/CAD-RC70H.DWG",
        ("DC-30-H", "Revit", Root + "DC/RVT/FLARE-DC-30.rfa") => Root + "DC/RVT/FLARE-DC-30H.rfa",
        ("FFPASS", "SketchUp", Root + "Passage/SKP/FLARE-Passage-FF.skp") => Root + "Passage/SKP/Pass-FF.skp",
        ("FF-25-EH", "3-Part Spec", _) when string.IsNullOrWhiteSpace(url) || IsDirectory(url)
            => Root + "FF/ThreePartSpecFF25EH.docx",
        _ => url
    };
}
