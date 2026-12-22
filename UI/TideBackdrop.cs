using System.Windows;
using System.Windows.Media;

namespace DynamicIsland.UI;

// Off-screen, time-addressable background. Every frame is independent of
// the rendering cadence and each layer closes on the same breathing cycle.
internal static class TideBackdrop
{
    const double Period = 20;
    const double Start = -160, Step = 200;
    static readonly Rect Canvas = new(0, 0, 1280, 720);

    static Color Ink(uint c) => Color.FromArgb((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c);

    static LinearGradientBrush Wash(Point from, Point to, params (double at, uint color)[] stops)
    {
        var brush = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute, StartPoint = from, EndPoint = to
        };
        foreach (var (at, color) in stops) brush.GradientStops.Add(new GradientStop(Ink(color), at));
        brush.Freeze();
        return brush;
    }

    static RadialGradientBrush Light(uint rgb, double opacity)
    {
        var brush = new RadialGradientBrush { Opacity = opacity };
        foreach (var (at, alpha) in new (double, uint)[] { (0, 255), (.24, 202), (.55, 84), (.82, 16), (1, 0) })
            brush.GradientStops.Add(new GradientStop(Ink((alpha << 24) | rgb), at));
        brush.Freeze();
        return brush;
    }

    static readonly Brush Night = Wash(new(50, 0), new(290, 760),
        (0, 0xff090c19), (.43, 0xff09152a), (.77, 0xff0a2139), (1, 0xff040b18));
    static readonly Brush Violet = Light(0x7363d7, .55), Marine = Light(0x097ebb, .52),
        Lagoon = Light(0x00c3cb, .27), Pearl = Light(0xafeaff, .72);
    static readonly Brush Dusk = Wash(new(0, 215), new(0, 675),
        (0, 0x166244b8), (.62, 0x743459ba), (1, 0xe5091735));
    static readonly Brush Deep = Wash(new(0, 395), new(0, 735),
        (0, 0x4d00b7c3), (.42, 0xa4046b99), (.77, 0xcd0b3364), (1, 0xf3061228));
    static readonly Brush Shade = Wash(new(40, 710), new(1280, 555),
        (0, 0xf105162b), (.35, 0xed061225), (.72, 0xc1072a46), (1, 0x9e151337));
    static readonly Brush Mist = Wash(new(0, 0), new(1280, 0),
        (0, 0x0511d2db), (.32, 0x123cadff), (.63, 0x227eaeff), (.84, 0x40b8a4ff), (1, 0x289680ff));
    static readonly Brush Tide = Wash(new(0, 0), new(1280, 0),
        (0, 0x2301c0ee), (.18, 0x320ceadd), (.34, 0x120699e7), (.52, 0x2800ceff),
        (.73, 0x3916f2e7), (.91, 0x20809cff), (1, 0x39c09dff));
    static readonly Brush Glass = Wash(new(0, 0), new(1280, 0),
        (0, 0x146ebeff), (.24, 0x0c01a5fe), (.44, 0x1e69dbff), (.73, 0x1d009ffa), (1, 0x36b2afff));
    static readonly Brush Crystal = Wash(new(0, 0), new(1280, 0),
        (0, 0x4954ebff), (.16, 0xc5cafffb), (.29, 0x383dceff), (.44, 0x7044ddff),
        (.63, 0xd192ffff), (.78, 0x416fdcfe), (.92, 0x9ad9d5ff), (1, 0xbaf1eaff));

    // Knots lie outside both sides of the frame. Shared tangents give
    // continuous glass silhouettes even where two surfaces cross.
    static StreamGeometry Path(double[] knots, double[]? back = null, bool fill = false)
    {
        var path = new StreamGeometry();
        using (var ctx = path.Open())
        {
            int last = knots.Length - 1;
            static double X(int i) => Start + Step * i;
            static double Handle(double[] y, int i) =>
                (y[Math.Min(i + 1, y.Length - 1)] - y[Math.Max(i - 1, 0)]) / 6;
            void Arc(double[] y, int i, int direction)
            {
                int j = i + direction;
                ctx.BezierTo(new(X(i) + direction * Step / 3, y[i] + direction * Handle(y, i)),
                    new(X(j) - direction * Step / 3, y[j] - direction * Handle(y, j)),
                    new(X(j), y[j]), true, true);
            }
            ctx.BeginFigure(new(X(0), knots[0]), fill, fill);
            for (int i = 0; i < last; i++) Arc(knots, i, 1);
            if (back != null)
            {
                ctx.LineTo(new(X(last), back[last]), true, true);
                for (int i = last; i > 0; i--) Arc(back, i, -1);
            }
            else if (fill)
            {
                ctx.LineTo(new(X(last), 800), true, false);
                ctx.LineTo(new(X(0), 800), true, false);
            }
        }
        path.Freeze();
        return path;
    }

    static double[] Between(double[] a, double[] b, double depth)
    {
        var result = new double[a.Length];
        for (int i = 0; i < a.Length; i++) result[i] = a[i] + (b[i] - a[i]) * depth;
        return result;
    }

    // Narrow nested layers simulate refraction through the curved lip. No
    // bitmap filters, intermediate opacity surfaces or per-pixel animation.
    static void Sheet(DrawingContext dc, double[] lip, double[] fold, Brush body, Brush light,
        double phase, double strength)
    {
        dc.DrawGeometry(body, null, Path(lip, fill: true));
        for (int i = 11; i > 0; i--)
        {
            double d = i / 11d;
            dc.DrawGeometry(light, null, Path(lip, Between(lip, fold, d * d), true));
        }
        var surface = Path(lip);
        dc.DrawGeometry(null, new Pen(light, 9), surface);
        dc.DrawGeometry(null, new Pen(light, 3.2), surface);
        dc.DrawGeometry(null, new Pen(Crystal, strength), surface);
        double x = 660 + 510 * Math.Sin(phase);
        var flash = Wash(new(x - 180, 0), new(x + 180, 0),
            (0, 0x00b2ffff), (.5, 0xebf1ffff), (1, 0x00ddedff));
        dc.DrawGeometry(null, new Pen(flash, strength * 1.6), surface);
        var thread = new Pen(light, .82);
        for (int i = 1; i <= 14; i++)
        {
            double d = i / 14d;
            double twist = .15 * Math.Sin(phase + .16 * i);
            var strand = Between(lip, fold, d * d + twist - .12);
            dc.DrawGeometry(null, thread, Path(strand));
        }
    }

    static void Spray(DrawingContext dc, double t)
    {
        var random = new Random(10457);
        for (int i = 0; i < 80; i++)
        {
            double phase = random.NextDouble() * Math.Tau;
            double x = random.NextDouble() * 1340 - 30;
            double y = 110 + 510 * Math.Sqrt(random.NextDouble());
            if (x < 620 && y < 395) y += 300;
            x += 18 * Math.Cos(t + phase);
            y += 13 * Math.Sin(t * 2 + phase);
            double radius = .32 + .85 * random.NextDouble();
            double k = .50 + .39 * Math.Sin(3 * t + phase);
            var p = new Point(x, y);
            if (i % 9 == 0) dc.DrawEllipse(Pearl, null, p, 5 * k, 5 * k);
            dc.DrawEllipse(Pearl, null, p, radius * (1 + k), radius * (1 + k));
        }
    }

    internal static void Draw(DrawingContext dc, double seconds)
    {
        double t = Math.Tau * seconds / Period;
        double a = Math.Sin(t), b = Math.Cos(t), c = Math.Sin(2 * t + .8);
        dc.PushClip(new RectangleGeometry(Canvas));
        dc.DrawRectangle(Night, null, Canvas);
        dc.DrawEllipse(Marine, null, new(880 + 65 * a, 390 + 40 * b), 710, 510);
        dc.DrawEllipse(Violet, null, new(1210 + 55 * b, 275 + 31 * a), 550, 465);
        dc.DrawEllipse(Lagoon, null, new(330 + 105 * b, 620 + 18 * c), 620, 265);

        double[] far = [495, 467 + 14*b, 488 + 18*a, 534 + 10*c, 503 - 21*b,
            443 - 24*a, 398 + 18*c, 261 + 35*b, 170 + 30*a];
        double[] haze = [520, 576 + 21*a, 524 - 18*b, 517 + 17*c, 564 + 16*b,
            577 + 23*a, 445 - 22*b, 305 - 16*c, 350];
        Sheet(dc, far, haze, Dusk, Mist, t - 1.7, .63);

        double[] swell = [595, 518 - 23*a, 539 - 24*b, 592 + 18*a, 555 + 25*b,
            468 + 24*c, 451 - 18*a, 495 - 33*b, 455];
        double[] curl = [715, 643 + 14*c, 594 + 24*a, 578 + 19*b, 637 - 27*a,
            588 - 24*b, 506 + 16*c, 432 + 30*a, 375];
        Sheet(dc, swell, curl, Deep, Tide, 2 * t + .5, 1.12);

        double[] near = [552, 595 + 13*b, 652 + 17*a, 667 + 13*c, 621 - 22*b,
            581 - 10*a, 579 + 23*b, 514 + 33*a, 361];
        double[] undertow = [542, 623 - 18*b, 740 + 28*c, 700 + 31*a, 602 - 19*c,
            616 + 22*b, 713 + 16*a, 595 - 21*b, 432];
        Sheet(dc, near, undertow, Shade, Glass, t + 2.4, .75);
        Spray(dc, t);
        dc.Pop();
    }
}
