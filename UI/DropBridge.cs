using System.Windows;
using System.Windows.Media;

namespace DynamicIsland.UI;

// Coordinates belong to the moving window. The filled neck sits behind the
// circular face. Both Béziers meet at the waist with the same tangent.
internal static class DropBridge
{
    static Vector Across(Vector v) => new(-v.Y, v.X);

    // Signed distance to a rounded rectangle. The four corners can have
    // different radii when the island touches a desktop edge.
    internal static double Distance(Rect box, CornerRadius corners, Point p, out Vector normal)
    {
        double halfW = box.Width * .5, halfH = box.Height * .5;
        var mid = box.TopLeft + new Vector(halfW, halfH);
        bool left = p.X < mid.X, top = p.Y < mid.Y;
        double r = top ? (left ? corners.TopLeft : corners.TopRight)
                       : (left ? corners.BottomLeft : corners.BottomRight);
        r = Math.Min(r, Math.Min(halfW, halfH));
        var q = mid + new Vector(Math.Clamp(p.X - mid.X, r - halfW, halfW - r),
                                 Math.Clamp(p.Y - mid.Y, r - halfH, halfH - r));
        normal = p - q;
        double length = normal.Length;
        if (length > 0) normal /= length;
        return length - r;
    }

    internal static Geometry? Between(Rect island, CornerRadius corners, Point center, double radius, out double tension)
    {
        tension = 1;
        if (island.IsEmpty || radius <= 0) return null;
        double gap = Distance(island, corners, center, out var axis);
        tension = Math.Clamp(gap / 65, 0, 1);
        if (gap <= 0 || tension >= 1) return null;

        var basePoint = center - axis * gap;
        var side = Across(axis);
        double spread = 1.65 * radius * Math.Pow(1 - tension, .65);
        Contact Root(int sign)
        {
            // Project each shoulder separately so the attachment follows the
            // corner arc instead of floating above it on the tangent line.
            var p = basePoint + side * (sign * spread);
            double d = Distance(island, corners, p, out var n);
            if (n.LengthSquared == 0) n = axis;
            return new(p - n * (d + .45), Across(n) * -sign);
        }

        double cos = Math.Min(.55 * gap / radius, 1 - .72 * Math.Pow(1 - tension, 1.3));
        double sin = Math.Sqrt(1 - cos * cos);
        double stretch = Math.Clamp((gap - .65 * radius) / (65 - .65 * radius), 0, 1);
        double waist = radius * sin * Math.Pow(1 - stretch * stretch * (3 - 2 * stretch), 1.5);
        var middle = basePoint + axis * ((gap - radius * cos) * .5);
        return Draw(axis, middle, waist, Root(1), Root(-1), center, radius, cos, sin);
    }

    readonly record struct Contact(Point Point, Vector Inward);

    static Geometry Draw(Vector axis, Point middle, double waist, Contact a, Contact b,
                         Point center, double radius, double cos, double sin)
    {
        var side = Across(axis);
        var tip = center - axis * (radius * cos);
        var g = new StreamGeometry();
        using (var path = g.Open())
        {
            void Half(Contact start, int sign)
            {
                var lateral = side * sign;
                var end = tip + lateral * (radius * sin);
                var pinch = middle + lateral * waist;
                double run = (tip - middle).Length;
                // A long thin neck must not pull the shoulder's control point
                // across the axis just before the two surfaces separate.
                double lead = Math.Min((start.Point - pinch).Length * .54,
                                       Math.Abs((start.Point - middle) * lateral) * .78);
                double tail = Math.Min(run * .65, radius * sin * .7);
                var h = axis * (run * .48);
                var shoulder = start.Point + start.Inward * lead;
                var lip = end - (axis * sin + lateral * cos) * tail;
                if (sign > 0)
                {
                    path.BeginFigure(start.Point, true, true);
                    path.BezierTo(shoulder, pinch - h, pinch, false, true);
                    path.BezierTo(pinch + h, lip, end, false, true);
                }
                else
                {
                    path.LineTo(end, false, false);
                    path.BezierTo(lip, pinch + h, pinch, false, true);
                    path.BezierTo(pinch - h, shoulder, start.Point, false, true);
                }
            }
            Half(a, 1);
            Half(b, -1);
        }
        g.Freeze();
        return g;
    }
}
