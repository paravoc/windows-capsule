using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace DynamicIsland.UI;

// A clean 1280 × 720 desktop for the minute-long demo. The shell is drawn
// once as vectors so the export never depends on the user's actual taskbar.
internal static class TideDesktop
{
    static readonly DrawingGroup Taskbar = CreateTaskbar();

    internal static void Draw(DrawingContext dc, double seconds)
    {
        TideBackdrop.Draw(dc, seconds / 3);
        dc.DrawDrawing(Taskbar);
    }

    static DrawingGroup CreateTaskbar()
    {
        var bar = new DrawingGroup();
        using (var dc = bar.Open())
        {
            var face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal,
                FontWeights.Normal, FontStretches.Normal);
            var ru = CultureInfo.GetCultureInfo("ru-RU");
            static Color Rgb(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            static Brush Solid(uint rgb) => new SolidColorBrush(Rgb(rgb));
            static Brush Fade(uint top, uint bottom, double angle = 90) =>
                new LinearGradientBrush(Rgb(top), Rgb(bottom), angle);
            static Pen Line(Brush ink, double width) => new(ink, width)
                { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            void Icon(Brush? fill, Pen? stroke, string path) => dc.DrawGeometry(fill, stroke, Geometry.Parse(path));
            void Box(Brush ink, double x, double y, double w, double h, double r) =>
                dc.DrawRoundedRectangle(ink, null, new Rect(x, y, w, h), r, r);
            void Label(string value, double x, double centerY, double size, Brush ink, bool right = false)
            {
                var text = new FormattedText(value, ru, FlowDirection.LeftToRight, face, size, ink, 1);
                dc.DrawText(text, new Point(right ? x - text.Width : x, centerY - text.Height / 2));
            }

            var white = Solid(0xf6f7fa);
            var rim = Line(white, 1.32);
            dc.PushTransform(new TranslateTransform(0, 672));
            var acrylic = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0), Opacity = .945 };
            acrylic.GradientStops.Add(new(Rgb(0x171f2a), 0));
            acrylic.GradientStops.Add(new(Rgb(0x18202b), .44));
            acrylic.GradientStops.Add(new(Rgb(0x182333), .74));
            acrylic.GradientStops.Add(new(Rgb(0x232337), 1));
            dc.DrawRectangle(acrylic, null, new Rect(0, 0, 1280, 48));
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(32, 219, 236, 255)), null, new Rect(0, 0, 1280, 1));

            // Pinned icons use a 44-DIP pitch. No selection, running marks or previews.
            Icon(Fade(0x39bdff, 0x006df0, 58), null,
                "M429,12 h11 v11 h-11 Z M442,12 h11 v11 h-11 Z M429,25 h11 v11 h-11 Z M442,25 h11 v11 h-11 Z");
            dc.DrawRoundedRectangle(Fade(0x383f4c, 0x333a45), Line(Solid(0x434a56), .7),
                new Rect(467, 8.5, 214, 31), 15.5, 15.5);
            dc.DrawEllipse(null, Line(white, 1.55), new(488, 22.5), 6.15, 6.15);
            dc.DrawLine(Line(white, 1.7), new(483.5, 27), new(479, 31.5));
            Label("Поиск", 505, 23.6, 14, Solid(0xe4e7ed));

            // Stacked windows.
            Box(Fade(0x999ca5, 0x5c5e65, 50), 702, 13, 17, 16, 2.4);
            Box(Fade(0xffffff, 0xcecfd5, 65), 695, 19, 17, 16, 2.4);
            Box(Solid(0xb9bac2), 695, 23, 17, 1, 0);

            // Folder with a paper insert, folded front and blue grip.
            Icon(Fade(0xffcf51, 0xf29219), null,
                "M739,16 Q739,14 741,14 H748 L751,16.5 H761 Q763,16.5 763,19 V32 H739 Z");
            Box(Solid(0xfff5df), 741, 18, 20, 7, 1.2);
            Box(Solid(0xf5a323), 739, 21, 24, 14, 2.3);
            Icon(Fade(0xffed91, 0xffc343, 78), null,
                "M739,21 H748 L751,19 H761 Q763,19 763,21 V31 Q763,33.5 760.5,33.5 H741.5 Q739,33.5 739,31 Z");
            Box(Fade(0x28b2fc, 0x006acb), 744, 30, 14, 5, 1.8);
            Box(Solid(0x98e7ff), 746, 30, 10, 1, .4);

            // Shopping bag.
            Icon(null, Line(Solid(0xe1e6ec), 1.6), "M790.5,18 V16.5 C790.5,10 799.5,10 799.5,16.5 V18");
            Box(Fade(0xffffff, 0xc6cbd6, 70), 784, 16, 22, 20, 2.7);
            Box(Solid(0xf25022), 789, 20, 5.5, 5.5, 0);
            Box(Solid(0x7fba00), 795.5, 20, 5.5, 5.5, 0);
            Box(Solid(0x00a4ef), 789, 26.5, 5.5, 5.5, 0);
            Box(Solid(0xffb900), 795.5, 26.5, 5.5, 5.5, 0);

            // Photos.
            Box(Fade(0x78deff, 0x1c78eb, 67), 827, 13, 24, 22, 3.2);
            dc.DrawEllipse(Solid(0xfff6b6), null, new(844.5, 19.5), 2.6, 2.6);
            Icon(Fade(0x26c0e0, 0x0866c4, 25), null,
                "M827,29 L833,22 Q834,21 835,22 L846,35 H830 Q827,35 827,32 Z");
            Icon(Fade(0x4030ad, 0x006ee6, 210), null,
                "M831,35 L843,24 Q844,23 845,24 L851,30 V32 Q851,35 848,35 Z");

            // System tray. Time and date line up with the app's sample data.
            Icon(null, rim, "M1022,26 L1027,21 L1032,26");
            Label("РУС", 1051, 24, 12, white);
            Icon(null, rim, "M1094,21 Q1101.5,14.4 1109,21 M1096.6,23.8 Q1101.5,19.5 1106.4,23.8 M1099,26.5 Q1101.5,24.3 1104,26.5");
            dc.DrawEllipse(white, null, new(1101.5, 29), 1.2, 1.2);
            Icon(white, null, "M1121,22 H1124 L1128.7,18 V30 L1124,26 H1121 Z");
            Icon(null, Line(white, 1.15), "M1131,21.5 Q1133.5,24 1131,26.5 M1133.5,19 Q1138,24 1133.5,29");
            dc.DrawRoundedRectangle(null, Line(white, 1.1), new Rect(1148, 19.5, 15, 9), 2, 2);
            Box(white, 1149.6, 21.1, 10.9, 5.8, .8);
            Box(white, 1164.3, 22.5, 1.4, 3, .7);
            Label("16:15", 1241, 16, 12, white, true);
            Label(DateTime.Today.ToString("dd.MM.yyyy"), 1241, 31.5, 12, white, true);
            Icon(null, Line(white, 1.15),
                "M1252,28 Q1254,26 1254,22 C1254,15.5 1263,15.5 1263,22 Q1263,26 1265,28 Z M1257,30 Q1258.5,32 1260,30");
            dc.Pop();
        }
        bar.Freeze();
        return bar;
    }
}
