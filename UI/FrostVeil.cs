using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland.UI;

// Coordinates in the artwork run inwards from a lower corner. The island's
// own clip cuts the lace to its current shape, including docked corners.
internal sealed class FrostVeil
{
    const double Width=86,Height=68;
    static readonly Lazy<BitmapSource> Left=new(()=>Bake(false)),Right=new(()=>Bake(true));
    static readonly DrawingImage Star=Glint();

    // Cache the intricate branches at twice the maximum display size.
    // A slowly growing corner should not retessellate thousands of line joins.
    static BitmapSource Bake(bool right)
    {
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen())dc.DrawImage(Spray(right),new Rect(0,0,Width,Height));
        var image=new RenderTargetBitmap((int)Width*3,(int)Height*3,288,288,PixelFormats.Pbgra32);
        image.Render(visual);image.Freeze();return image;
    }

    static DrawingImage Picture(DrawingGroup drawing)
    {
        drawing.Freeze();
        var image=new DrawingImage(drawing);
        image.Freeze();
        return image;
    }

    static DrawingImage Spray(bool right)
    {
        const double turn=Math.PI/3;
        var stems=new StreamGeometry();
        var veins=new StreamGeometry();
        using(var roots=stems.Open())
        using(var tips=veins.Open())
        {
            static Vector Ray(double a)=>new(Math.Cos(a),Math.Sin(a));
            static void Line(StreamGeometryContext path,Point start,Point end)
            {
                path.BeginFigure(start,false,false);
                path.LineTo(end,true,false);
            }
            void Fern(Point origin,double angle,double length,int nodes)
            {
                var axis=Ray(angle);
                Line(roots,origin,origin+axis*length);
                for(int n=0;n<nodes;n++)
                {
                    var joint=origin+axis*(length*(.23+.6*n/nodes));
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        var branch=Ray(angle+turn*sign)*(length*(.3-.18*n/nodes));
                        Line(tips,joint,joint+branch);
                        if(branch.LengthSquared<17)continue;
                        var fork=joint+branch*.55;
                        Line(tips,fork,fork+axis*(length*.1));
                        Line(tips,fork,fork+Ray(angle+2*turn*sign)*(length*.08));
                    }
                }
            }
            void Flake(double x,double y,double radius,double angle)
            {
                for(int i=0;i<6;i++)Fern(new(x,y),angle+i*turn,radius,radius>10?3:1);
            }
            // Stagger the tall and low fronds so the two corners are related
            // without reflecting an identical silhouette.
            Fern(new(7,3),right?.29:.16,right?57:68,7);
            Fern(new(3,8),right?1.31:1.42,right?55:44,6);
            Flake(19,15,right?16:13,right?.41:.1);
            Flake(43,9,7,.2);
            Flake(7,36,6,.45);
            Flake(68,6,4,.21);
        }
        var ink=new RadialGradientBrush
        {
            MappingMode=BrushMappingMode.Absolute,Center=new(12,10),GradientOrigin=new(12,10),
            RadiusX=73,RadiusY=60
        };
        ink.GradientStops.Add(new(Color.FromArgb(245,249,255,255),0));
        ink.GradientStops.Add(new(Color.FromArgb(188,183,229,255),.38));
        ink.GradientStops.Add(new(Color.FromArgb(104,135,202,255),.74));
        ink.GradientStops.Add(new(Color.FromArgb(0,126,185,255),1));
        var group=new DrawingGroup
        {
            Transform=new MatrixTransform(right?-1:1,0,0,-1,right?Width:0,Height),
            ClipGeometry=new RectangleGeometry(new Rect(0,0,Width,Height))
        };
        using(var dc=group.Open())
        {
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,Width,Height));
            dc.DrawGeometry(null,new Pen(new SolidColorBrush(Color.FromArgb(30,93,193,255)),2.5),stems);
            dc.DrawGeometry(null,new Pen(ink,.85),veins);
            dc.DrawGeometry(null,new Pen(ink,1.15),stems);
        }
        return Picture(group);
    }

    static DrawingImage Glint()
    {
        var group=new DrawingGroup();
        using(var dc=group.Open())
        {
            var halo=new RadialGradientBrush(Color.FromArgb(147,171,231,255),Color.FromArgb(0,101,186,255));
            dc.DrawEllipse(halo,null,new(10,10),10,10);
            dc.DrawGeometry(Brushes.White,null,Geometry.Parse("M10,1 Q10.6,9.3 17,10 Q10.6,10.7 10,19 Q9.4,10.7 3,10 Q9.4,9.3 10,1 Z"));
        }
        return Picture(group);
    }

    internal void Draw(DrawingContext dc,double w,double h,double seconds,double opacity)
    {
        if(opacity<=0 || w<4 || h<4)return;
        double scale=Math.Min(1.47,Math.Min(w/155,h/82));
        // A narrow, vertical island has more room along its sides than across.
        double reach=Math.Min(1.5,Math.Min(h/82,scale*1.65));
        for(int i=0;i<2;i++)
        {
            double phase=seconds*.32+i*2.7;
            double growth=(i==0?.83:.97)+.045*Math.Sin(phase);
            double sx=scale*growth,sy=reach*growth;
            double x=i==0?0:w-Width*sx;
            // Keep each opacity layer confined to a corner.
            dc.PushOpacity(Math.Clamp(opacity*(.93+.07*Math.Cos(phase)),0,1));
            dc.DrawImage((i==0?Left:Right).Value,new Rect(x,h-Height*sy,Width*sx,Height*sy));
            for(int j=0;j<3;j++)
            {
                double light=Math.Cos(seconds*(1.08+.17*j)+i*2.9+j*2.15);
                if(light<.62)continue;
                var (px,py)=j switch{0=>(19,15),1=>(43,9),_=>(7,36)};
                double r=(2.6+3.4*sx)*Math.Pow(light,11);
                double center=i==0?px*sx:w-px*sx;
                dc.DrawImage(Star,new Rect(center-r,h-py*sy-r,2*r,2*r));
            }
            dc.Pop();
        }
    }
}
