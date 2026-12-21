using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FlareQuotes.App.Views;

public sealed class StyleCardSource : IValueConverter
{
    private readonly Dictionary<string, ImageSource> _cards = new(StringComparer.Ordinal);

    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not string { Length: > 0 } path)
            return null;

        if (_cards.TryGetValue(path, out var source))
            return source;

        // Clip only the sightlines through the firebox in the original 640px artwork.
        // In particular, a corner model has a solid rear wall behind the front glass.
        var key = Path.GetFileNameWithoutExtension(path);
        var panes = key switch
        {
            "ST" => "M102,104 H532 V248 H102 Z",
            "LC" => "M20,84 L84,105 84,260 20,275 Z",
            "RC" => "M557,105 L620,84 620,275 557,260 Z",
            "DC" => "M71,86 L117,104 117,238 71,251 Z M544,104 L595,86 595,251 544,238 Z",
            "RD" => "M19,152 L161,163 480,149 480,321 160,295 24,311 Z",
            "FS" => "M20,77 L100,89 173,95 175,93 511,91 513,93 550,90 620,79 " +
                    "L620,231 570,252 570,227 100,222 20,242 Z",
            _ => null
        };
        if (panes is null)
            return path; // Keep WPF's normal image binding for every other style.

        source = CreateCard(new BitmapImage(new Uri(path, UriKind.Absolute)), key, panes);
        source.Freeze();
        _cards.Add(path, source);
        return source;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static DrawingImage CreateCard(BitmapImage artwork, string key, string panes)
    {

        var glass = Geometry.Parse(panes);
        var bounds = new Rect(0, 0, artwork.PixelWidth, artwork.PixelHeight);
        var frame = new DrawingGroup
        {
            ClipGeometry = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(bounds), glass)
        };
        frame.Children.Add(new ImageDrawing(artwork, bounds));

        // Let the card background show through, with a soft glint at the top right.
        var result = new DrawingGroup();
        using var drawing = result.Open();
        drawing.DrawDrawing(frame);
        var glint = new LinearGradientBrush(Colors.Transparent, Color.FromArgb(40, 255, 255, 255),
            new Point(0.83, 0.18), new Point(1, 0));
        drawing.DrawGeometry(glint, null, glass);

        // The open-ended models have no metal uprights delimiting the glass.
        var edges = key switch
        {
            "RD" => "M24,153 L27,310 M160,163 V295",
            "FS" => "M32,78 V240 M100,89 V223 M569,70 V250 M608,82 V231",
            _ => null
        };
        if (edges is not null)
        {
            var edge = new Pen(new SolidColorBrush(Color.FromArgb(135, 126, 140, 146)), 3);
            drawing.DrawGeometry(null, edge, Geometry.Parse(edges));
        }
        return new DrawingImage(result);
    }
}
