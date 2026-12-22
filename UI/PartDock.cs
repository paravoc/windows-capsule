using System.Windows;
using Rectangle = System.Drawing.Rectangle;

namespace DynamicIsland.UI;

// Positions are in screen pixels. Dimensions and corner radii are in DIPs.
internal readonly record struct PartDock(Point Center, CornerRadius Corners, double X, double Y)
{
    const double EdgeRange = 56, CornerRange = 96;

    // Signed separation of two axis-aligned shells in the same DIP space.
    // Inside, return the shortest translation that would end their overlap.
    internal static double JoinDistance(Rect a, Rect b)
    {
        if (a.IsEmpty || b.IsEmpty) return double.PositiveInfinity;
        double x = Math.Max(a.Left - b.Right, b.Left - a.Right);
        double y = Math.Max(a.Top - b.Bottom, b.Top - a.Bottom);
        return x > 0 && y > 0 ? Math.Sqrt(x * x + y * y) : Math.Max(x, y);
    }

    internal static PartDock Fit(Point center, Rectangle work, double width, double height,
        double sx, double sy, bool magnetic)
    {
        double range = magnetic ? Reach(center, work, width, height, sx, sy, false) : 0;
        var (cx, x) = Axis(center.X, work.Left, work.Right, width, sx, range);
        var (cy, y) = Axis(center.Y, work.Top, work.Bottom, height, sy, range);
        double radius = Math.Min(17, Math.Min(width, height) * .5);
        double Corner(double a, double b) => radius * (1 - Math.Max(0, Math.Max(a, b)));
        return new(new(cx, cy), new(Corner(-x, -y), Corner(x, -y), Corner(x, y), Corner(-x, y)), x, y);
    }

    // At pickup, recover the pointer anchor that produced the visible center.
    // Never apply attraction repeatedly to the previous frame's result.
    internal static Point Unfit(Point center, Rectangle work, double width, double height,
        double sx, double sy, bool magnetic)
    {
        double range = magnetic ? Reach(center, work, width, height, sx, sy, true) : 0;
        return new(
            Axis(center.X, work.Left, work.Right, width, sx, range, true).position,
            Axis(center.Y, work.Top, work.Bottom, height, sy, range, true).position);
    }

    // Boost reach only when both sides approach a corner. Both axes use
    // the same increasing gap curve so the larger gap remains larger and
    // we can invert it at pickup.
    static double Reach(Point p, Rectangle work, double width, double height, double sx, double sy, bool inverse)
    {
        double available = Math.Min(work.Width / sx - width, work.Height / sy - height) * .5;
        if (available < CornerRange) return EdgeRange;
        double dx = Math.Min(p.X - work.Left, work.Right - p.X) / sx - width * .5;
        double dy = Math.Min(p.Y - work.Top, work.Bottom - p.Y) / sy - height * .5;
        double gap = Math.Max(dx, dy);
        if (gap <= 0) return CornerRange;
        if (gap >= CornerRange) return EdgeRange;
        static double Range(double d)
        {
            double t = Math.Clamp((CornerRange - d) / (CornerRange * 2 / 3), 0, 1);
            return EdgeRange + (CornerRange - EdgeRange) * t * t * (3 - 2 * t);
        }
        if (!inverse) return Range(gap);
        double lo = 0, hi = CornerRange;
        for (int i = 0; i < 32; i++)
        {
            double mid = (lo + hi) * .5;
            double range = Range(mid);
            double projected = mid >= range ? mid : range * Curve(Phase(mid, range));
            if (projected < gap) lo = mid;
            else hi = mid;
        }
        return Range(lo);
    }

    // The inner third sticks. The cubic meets the flat and free portions
    // with slopes 0 and 1 respectively, including on narrow desktops.
    static double Phase(double gap, double range) => Math.Clamp((3 * gap / range - 1) * .5, 0, 1);
    static double Curve(double t) => t * t * (7 - 4 * t) / 3;

    static (double position, double strength) Axis(double value, double start, double end,
        double length, double scale, double reach, bool inverse = false)
    {
        double low = start + length * scale * .5, high = end - length * scale * .5;
        if (high <= low) return ((start + end) * .5, 0);
        value = Math.Clamp(value, low, high);
        double range = Math.Min(reach * scale, (high - low) * .5);
        double gap = Math.Min(value - low, high - value);
        if (gap >= range) return (value, 0);
        double sign = value - low < high - value ? -1 : 1;
        double edge = sign < 0 ? low : high;

        if (inverse)
        {
            // A small movement parallel to a pinned side must not detach it.
            if (gap == 0) return (edge, 0);
            double a = 0, b = 1;
            for (int i = 0; i < 28; i++)
            {
                double mid = (a + b) * .5;
                if (Curve(mid) * range < gap) a = mid;
                else b = mid;
            }
            return (edge - sign * range * (1 + 2 * a) / 3, 0);
        }
        double t = Phase(gap, range);
        return (edge - sign * range * Curve(t), sign * (1 - t * t * (3 - 2 * t)));
    }

    internal static void Verify(Action<bool, string> check)
    {
        var work = new Rectangle(-1920, 10, 1920, 1000);
        PartDock At(double x, double y) => Fit(new(x, y), work, 100, 34, 1, 1, true);
        var tl = At(-1920, 0);
        check(tl.Center == new Point(-1870, 27) && tl.X == -1 && tl.Y == -1 &&
            tl.Corners == new CornerRadius(0, 0, 17, 0), "Dock at negative monitor origin");
        var br = Fit(new(10, 1010), work, 100, 34, 1.5, 2, true);
        check(br.Center == new Point(-75, 976) && br.X == 1 && br.Y == 1 &&
            br.Corners == new CornerRadius(17, 0, 0, 0), "Dock accounts for DPI and work area");
        var free = Fit(new(-1900, 30), work, 100, 34, 1, 1, false);
        check(free.Center == new Point(-1870, 30) && free.X == 0 && free.Y == 0 &&
            free.Corners == new CornerRadius(17), "No magnet still clamps to screen");
        var left = At(-1853, 250);
        check(left.Center == new Point(-1870, 250) && left.Corners == new CornerRadius(0, 17, 17, 0) &&
            At(-1841, 250).X > -1, "Edge holds the nearest 17 DIPs and releases farther out");
        var tr = At(-79, 56);
        var bl = At(-1841, 964);
        check(tr.Center == new Point(-50, 27) && tr.Corners == new CornerRadius(0, 0, 0, 17) &&
            bl.Center == new Point(-1870, 993) && bl.Corners == new CornerRadius(0, 17, 0, 0),
            "Corners attract both sides farther than an isolated edge");
        var held = Unfit(tr.Center, work, 100, 34, 1, 1, true);
        check(At(held.X - 8, held.Y + 6) == tr, "Small movement after pickup keeps a corner pinned");
        var group = Fit(new(-900, 600), work, 163, 204, 1, 1, true);
        var pinned = Fit(new(-110, 125), work, 163, 204, 1, 1, true);
        check(group.Corners == new CornerRadius(17) && pinned.Center == new Point(-81.5, 112) &&
            pinned.Corners == tr.Corners, "A six-row group preserves the free corner radius");
        bool smooth = true, stable = true;
        var last = At(-1870, 200);
        for (int i = 1; i <= 400; i++)
        {
            double x = -1870 + .25 * i;
            var next = At(x, 200);
            smooth &= next.Center.X - last.Center.X is >= 0 and < .52 && next.Center.X <= x &&
                next.X >= last.X && next.X <= 0 && next.Corners.TopRight == 17;
            var anchor = Unfit(next.Center, work, 100, 34, 1, 1, true);
            stable &= (At(anchor.X, anchor.Y).Center - next.Center).Length < .00001;
            var corner = At(x, 27 + .17 * i);
            var grip = Unfit(corner.Center, work, 100, 34, 1, 1, true);
            stable &= (At(grip.X, grip.Y).Center - corner.Center).Length < .00001;
            last = next;
        }
        check(smooth && last.X == 0, "Smooth magnetic pull and release");
        check(stable, "Picking up a docked capsule preserves its center");
        var box = new Rect(-200, 20, 163, 204);
        var diagonal = new Rect(-34, 228, 101, 34);
        check(JoinDistance(box, new Rect(-37, 170, 101, 34)) == 0 &&
            JoinDistance(box, new Rect(-37, 224, 101, 34)) == 0 &&
            JoinDistance(box, diagonal) == 5 && JoinDistance(diagonal, box) == 5 &&
            double.IsPositiveInfinity(JoinDistance(box, Rect.Empty)), "Join uses edge and corner distances");
        check(JoinDistance(box, new Rect(-45, 170, 101, 34)) == -8 &&
            JoinDistance(box, new Rect(-130, 218, 163, 34)) == -6 &&
            JoinDistance(box, new Rect(-190, 30, 101, 34)) == -44,
            "Join reports signed penetration, including containment");
    }
}
