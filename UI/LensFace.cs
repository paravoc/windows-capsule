using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland.UI;

// A curved, transparent surface over the scenery and under the glyphs. The
// lighting table is generated once. Resize only stretches the flat sections.
internal sealed class LensFace : FrameworkElement
{
    const int Radius=64;
    static readonly ImageSource[][] Tiles=[Bake(0),Bake(.5),Bake(1)];
    static readonly Brush Sky=Glow(223,241,255,24);
    static readonly Brush Bounce=Glow(200,242,255,30);
    static readonly Brush Shade=Glow(14,24,40,19);
    CornerRadius corners=new(17);
    double scale=1,split;

    internal LensFace()
    {
        IsHitTestVisible=false;
        RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.Linear);
        // The parent owns the antialiased silhouette. Adjacent image cells
        // must not blend twice with the backdrop at fractional DPI.
        RenderOptions.SetEdgeMode(this,EdgeMode.Aliased);
    }

    static Brush Glow(byte red,byte green,byte blue,byte alpha)
    {
        var b=new RadialGradientBrush(Color.FromArgb(alpha,red,green,blue),Color.FromArgb(0,red,green,blue));
        b.Freeze();
        return b;
    }

    // Sample a spherical edge profile. Darkening increases at grazing angles.
    // Two small reflected light sources and a wider patch of light on the
    // opposite slope give the ends volume without drawing a contour line.
    static uint Light(double x,double y,double radius)
    {
        double a=Math.Abs(x),b=Math.Abs(y);
        double u=Math.Max(0,a+radius-1),v=Math.Max(0,b+radius-1);
        double r=Math.Sqrt(u*u+v*v);
        double d=r>0?radius-r:1-Math.Max(a,b);
        if(d<-.025)return 0;
        d=Math.Max(0,d);
        double nx=(r>0?u/r:a>b?1:0)*Math.Sign(x);
        double ny=(r>0?v/r:a>b?0:1)*Math.Sign(y);
        if(radius==0)
        {
            double blend=Math.Clamp((a-b)*3.2+.5,0,1);
            nx=blend*Math.Sign(x);ny=(1-blend)*Math.Sign(y);
        }
        double tilt=1-d;
        double z=Math.Sqrt(Math.Max(0,1-tilt*tilt));
        double key=-.61*nx-.792*ny;
        double back=.54*nx+.842*ny;
        static double Lobe(double x,double width)=>Math.Exp(-(x*x)/(width*width));
        double fresnel=Math.Pow(1-z,3);
        double shadow=(.113+.043*ny+.03*nx)*Lobe(d-.046,.127)+.067*fresnel+.047*Lobe(d,.28);
        double reflection=(.015+.31*Math.Pow(Math.Max(0,key),13))*Lobe(z-.455,.074)
            +.094*Math.Max(0,key)*Lobe(z-.55,.21);
        double caustic=(.014+.205*Math.Pow(Math.Max(0,back),9))*Lobe(z-.555,.086);
        double cool=.067*Math.Max(0,back)*Lobe(z-.69,.21);
        double lit=reflection+caustic+cool;
        double alpha=lit+shadow*(1-lit);
        if(alpha<1d/510)return 0;
        static uint Byte(double f)=>(uint)Math.Clamp((int)(255*f+.5),0,255);
        double tint=shadow*(1-lit);
        return (Byte(alpha)<<24)|(Byte(.94*reflection+.76*caustic+.36*cool+.045*tint)<<16)|
            (Byte(.98*reflection+.94*caustic+.72*cool+.076*tint)<<8)|Byte(lit+.113*tint);
    }

    static ImageSource[] Bake(double radius)
    {
        var cells=new ImageSource[9];
        for(int i=0;i<9;i++)
        {
            if(i==4)continue;
            int col=i%3,row=i/3;
            int w=col==1?1:Radius,h=row==1?1:Radius;
            var pixels=new uint[w*h];
            static double Coord(int slice,int p)=>slice==1?0:(slice==0?-1:0)+(p+.5)/Radius;
            for(int y=0;y<h;y++)
            for(int x=0;x<w;x++)pixels[y*w+x]=Light(Coord(col,x),Coord(row,y),radius);
            var image=BitmapSource.Create(w,h,96,96,PixelFormats.Pbgra32,null,pixels,w*4);
            image.Freeze();cells[i]=image;
        }
        return cells;
    }

    internal void Contour(CornerRadius c,double units,double separation=0)
    {
        if(c==corners && scale==units && split==separation)return;
        corners=c;scale=units;split=separation;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w=ActualWidth,h=ActualHeight;
        if(w<6 || h<6)return;
        if(split>=.7 && w>110*scale && h<39*scale)
        {
            double x=w-69*scale,gap=3*scale*((split-.7)/.3),r=h*.5;
            Draw(dc,0,x-gap,h,new(corners.TopLeft,r,r,corners.BottomLeft));
            Draw(dc,x+gap,w-x-gap,h,new(r,corners.TopRight,corners.BottomRight,r));
        }
        else Draw(dc,0,w,h,corners);
    }

    void Draw(DrawingContext dc,double left,double width,double height,CornerRadius c)
    {
        double right=left+width;
        double radius=Math.Min(29*scale,Math.Min(width,height)*.5);
        double innerWidth=width-2*radius, innerHeight=height-2*radius;
        void Cell(int index,double corner,double x,double y,double w,double h)
        {
            if(w<.01 || h<.01)return;
            int variant=corner<radius*.22?0:corner<radius*.76?1:2;
            dc.DrawImage(Tiles[variant][index],new Rect(x,y,w,h));
        }
        Cell(0,c.TopLeft,left,0,radius,radius);
        Cell(1,radius,left+radius,0,innerWidth,radius);
        Cell(2,c.TopRight,right-radius,0,radius,radius);
        Cell(3,radius,left,radius,radius,innerHeight);
        Cell(5,radius,right-radius,radius,radius,innerHeight);
        Cell(6,c.BottomLeft,left,height-radius,radius,radius);
        Cell(7,radius,left+radius,height-radius,innerWidth,radius);
        Cell(8,c.BottomRight,right-radius,height-radius,radius,radius);
        double len=width-2*radius;
        dc.DrawEllipse(Sky,null,new(left+radius+.23*len,radius*.226),radius*.84+.28*len,radius*.204);
        dc.DrawEllipse(Shade,null,new(left+radius+.27*len,height-radius*.23),radius*.84+.26*len,radius*.20);
        dc.DrawEllipse(Bounce,null,new(right-radius-.24*len,height-radius*.19),radius*.84+.29*len,radius*.125);
    }
}
