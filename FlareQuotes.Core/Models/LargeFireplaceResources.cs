using System.Text.RegularExpressions;
using FlareQuotes.Core.Parsing;

namespace FlareQuotes.Core.Models;

/// <summary>Published Large design files. The quote's R suffix is not part of most file names.</summary>
public static class LargeFireplaceResources
{
    private const string Root = "https://flarefireplaces.com/wp-content/uploads/Data/";
    private static readonly Regex Code = new(
        @"^(?:FLARE)?(?:LARGE|LONG)?(?:LDV|DV)?(?<style>FF|LC|RC|DC|FRONTFACING|LEFTCORNER|RIGHTCORNER|DOUBLECORNER)(?:(?<width>\d{3})(?<glass>R|H)?)?$",
        RegexOptions.CultureInvariant);

    public static bool TryResolve(string model, string size, string glassHeight, out ResourceLinkSet result)
    {
        result = new ResourceLinkSet();
        var code = Code.Match(Regex.Replace((model ?? "").ToUpperInvariant(), @"[\s\p{Pd}_]", ""));
        if (!code.Success)
            return false;
        var style = code.Groups["style"].Value switch
        {
            "FRONTFACING" => "FF",
            "LEFTCORNER" => "LC",
            "RIGHTCORNER" => "RC",
            "DOUBLECORNER" => "DC",
            var key => key
        };

        var encodedWidth = code.Groups["width"].Value;
        var width = string.IsNullOrWhiteSpace(size) ? encodedWidth : size.Trim().TrimEnd('"', '″', '”');
        if (encodedWidth.Length > 0 && encodedWidth != width)
            return false;
        var twoVents = width is "120" or "140" or "160" or "200";
        if (!twoVents && width is not ("180" or "210" or "240" or "280" or "300" or "320" or "340" or "400"))
            return false;

        var suffix = code.Groups["glass"].Value;
        var height = DefaultQuoteRequestParser.NormalizeGlassHeight(glassHeight);
        if (height.Length == 0)
            height = suffix == "H" ? "24" : "16";
        if (height is not ("16" or "24"))
            return false;
        var glass = height == "24" ? "H" : "R";
        if (suffix.Length > 0 && suffix != glass)
            return false;

        // All 96 models on the four Large product pages use these case-sensitive names.
        var fileSuffix = glass == "H" ? "H" : "";
        var id = style + width + fileSuffix;
        var folder = Root + style + "/";
        result.ModelNumber = style + width + glass;
        var links = result.Links;
        links["3-Part Spec"] = $"{folder}ThreePartSpec{id}.docx";
        links["Product Sheet"] = $"{folder}specs-{id}.pdf";
        links["Dimensions"] = $"{folder}dimensions-{id}.pdf";
        links["CAD"] = $"{folder}CAD-{id}.DWG";
        if (twoVents)
        {
            // Other widths require different framing. Never substitute a two-vent guide.
            var framing = $"{folder}framing-{style}{fileSuffix}-Large-2-";
            links["Wood Framing"] = framing + "wood.pdf";
            links["Metal Framing"] = framing + "metal.pdf";
            if (style == "FF")
                links["SketchUp"] = $"{folder}FF-{width}-{glass}.skp";
        }
        links["Installation Manual"] = Root + "Install/Install-Manual-Large.pdf";
        foreach (var label in links.Keys)
            result.Sources[label] = "specific";
        return true;
    }
}
