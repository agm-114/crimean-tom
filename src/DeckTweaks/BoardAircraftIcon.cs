using System.Globalization;
using System.Xml.Linq;
using Noesis;

namespace DeckTweaks;

internal class BoardAircraftIcon
{
    internal static readonly BoardAircraftIcon Fighter = new("fighter");
    internal static readonly BoardAircraftIcon Helicopter = new("helicopter");
    internal static readonly BoardAircraftIcon FoldedHelicopter = new("helicopter-folded");

    private readonly Geometry geometry;
    private readonly float w, h;

    private BoardAircraftIcon(string file)
    {
        using var stream = typeof(BoardAircraftIcon).Assembly.GetManifestResourceStream($"DeckTweaks.Icons.{file}.svg")
            ?? throw new InvalidOperationException($"Missing board icon {file}");
        var svg = XElement.Load(stream);
        geometry = Geometry.Parse((string)svg.Element(svg.Name.Namespace + "path")!.Attribute("d")!);
        var box = ((string)svg.Attribute("viewBox")!).Split(' ');
        w = float.Parse(box[2], CultureInfo.InvariantCulture);
        h = float.Parse(box[3], CultureInfo.InvariantCulture);
    }

    internal Noesis.Path Draw(Point center, float width, float length, float heading, Brush fill, string tip)
    {
        // SVG points face up. On the board, the bow points right and starboard points down.
        float theta = (heading + 90) * MathF.PI / 180;
        float cos = MathF.Cos(theta), sin = MathF.Sin(theta);
        float sx = width / w, sy = length / h;
        // Stretching the rotor to fill an asymmetric clearance box changes the angle between blades.
        if (this == Helicopter) sx = sy = MathF.Min(sx, sy);
        float a = sx * cos, b = sx * sin, c = -sy * sin, d = sy * cos;
        return new Noesis.Path
        {
            Data = geometry, Width = w, Height = h, Stretch = Stretch.None, Fill = fill, ToolTip = tip, IsHitTestVisible = false,
            RenderTransform = new MatrixTransform(new Matrix(a, b, c, d,
                center.X - (a * w + c * h) / 2, center.Y - (b * w + d * h) / 2))
        };
    }
}
