using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DynamicIsland.UI;

// A single foreground drawing stays pinned to the live island outline during resize.
internal sealed class ActivityRim : FrameworkElement
{
    static DependencyProperty Property(string name, double value) => DependencyProperty.Register(name,typeof(double),
        typeof(ActivityRim),new FrameworkPropertyMetadata(value,FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly DependencyProperty ProgressProperty=Property("Progress",0);
    static readonly DependencyProperty PulseProperty=Property("Pulse",1);
    static readonly DependencyProperty ChargeProperty=Property("Charge",1);
    internal double Progress => (double)GetValue(ProgressProperty);
    internal double Pulse => (double)GetValue(PulseProperty);
    internal double Charge => (double)GetValue(ChargeProperty);
    bool chargeColor;
    double target, level;
    bool downloading;
    double scale=1;
    CornerRadius corners;
    double separation;
    internal void Outline(CornerRadius c,double units,double split)
    {
        if(c==corners && units==scale && separation==split)return;
        (corners,scale,separation)=(c,units,split);
        InvalidateVisual();
    }

    internal void Transfer(double? fraction,bool animate,bool reset=false)
    {
        var next=Math.Clamp(fraction??0,0,1);
        if(!reset && downloading==fraction.HasValue && target==next)return;
        var previous=Progress;
        bool glide=animate && downloading && fraction.HasValue && !reset && next>=target;
        downloading=fraction.HasValue;
        SetValue(ProgressProperty,target=next);
        BeginAnimation(ProgressProperty,glide ? new DoubleAnimation(previous,next,TimeSpan.FromMilliseconds(440))
            {FillBehavior=FillBehavior.Stop,EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}} : null);
        InvalidateVisual();
    }

    internal void Wave(double volume,bool animate)
    {
        level=Math.Clamp(volume,0,1);
        BeginAnimation(PulseProperty,animate?new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(820))
            {FillBehavior=FillBehavior.Stop}:null);
    }

    internal void Spark(bool animate,bool color)
    {
        chargeColor=color;
        if(App.Checking)ClearValue(ChargeProperty);
        if(!animate){ BeginAnimation(ChargeProperty,null);return; }
        var pass=new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(920)){FillBehavior=FillBehavior.Stop};
        Timeline.SetDesiredFrameRate(pass,45);
        BeginAnimation(ChargeProperty,pass);
    }

    internal void SampleSpark(double phase,bool color)
    {
        if(!App.Checking)return;
        chargeColor=color;
        BeginAnimation(ChargeProperty,null);
        SetValue(ChargeProperty,Math.Clamp(phase,0,1));
    }

    // Two tapered strokes travel from the bottom seam, meet at the top
    // and melt away. Dash lengths are in pen units, so the travelling tips
    // stay on the changing toast outline without flattening it every frame.
    void DrawSpark(DrawingContext dc,Geometry path,double perimeter)
    {
        double t=Charge;
        double front=.64*t*(1.55-.55*t);
        void Band(double trail,double width,Brush ink,double opacity)
        {
            double a=.5-Math.Min(.5,front),b=.5-Math.Max(0,front-trail);
            if(b<=a)return;
            double step=perimeter/(width*scale);
            var pen=new Pen(ink,width*scale)
            {
                DashCap=PenLineCap.Round, LineJoin=PenLineJoin.Round,
                DashStyle=new DashStyle([(b-a)*step,(1-2*b)*step,(b-a)*step,2*a*step],-a*step)
            };
            pen.Freeze();
            dc.PushOpacity(opacity);
            dc.DrawGeometry(null,pen,path);
            dc.Pop();
        }
        dc.PushOpacity(Math.Clamp(Math.Min(t/.055,(1-t)/.37),0,1));
        Brush trail=chargeColor?Brushes.MediumSpringGreen:Brushes.White;
        Band(.14,6,trail,.18);
        Band(.113,2.1,trail,.53);
        Band(.068,2,chargeColor?Brushes.Aquamarine:Brushes.White,.9);
        Band(.026,1.35,Brushes.White,1);
        dc.Pop();
    }

    // Pinch from both sides before separating into two individually rounded ends.
    internal static Geometry Cut(Geometry outline,double w,double h,double scale,double progress)
    {
        if(progress<=0 || h>39*scale || w<110*scale)return outline;
        double x=w-69*scale, r=Math.Min(h/2,17*scale), g=3*scale;
        var mask=new StreamGeometry();
        using(var path=mask.Open())
        {
            double depth=Math.Min(1,progress/.70);
            var extent=(r+g)*Math.Min(1,progress*2.5);
            path.BeginFigure(new(0,0),true,true);
            if(depth<1)
            {
                double d=depth*h/2;
                path.LineTo(new(x-extent,0),false,false);
                path.BezierTo(new(x-g,0),new(x-g,d),new(x,d),false,true);
                path.BezierTo(new(x+g,d),new(x+g,0),new(x+extent,0),false,true);
                path.LineTo(new(w,0),false,false);path.LineTo(new(w,h),false,false);
                path.LineTo(new(x+extent,h),false,false);
                path.BezierTo(new(x+g,h),new(x+g,h-d),new(x,h-d),false,true);
                path.BezierTo(new(x-g,h-d),new(x-g,h),new(x-extent,h),false,true);
                path.LineTo(new(0,h),false,false);
            }
            else
            {
                double gap=g*(progress-.70)/.30;
                double left=x-gap,right=x+gap;
                path.LineTo(new(left-r,0),false,false);
                path.BezierTo(new(left-.44*r,0),new(left,.22*h),new(left,h/2),false,true);
                path.BezierTo(new(left,.78*h),new(left-.44*r,h),new(left-r,h),false,true);
                path.LineTo(new(0,h),false,false);
                path.BeginFigure(new(right+r,0),true,true);
                path.LineTo(new(w,0),false,false);path.LineTo(new(w,h),false,false);
                path.LineTo(new(right+r,h),false,false);
                path.BezierTo(new(right+.44*r,h),new(right,.78*h),new(right,h/2),false,true);
                path.BezierTo(new(right,.22*h),new(right+.44*r,0),new(right+r,0),false,true);
            }
        }
        mask.Freeze();
        var result=new CombinedGeometry(GeometryCombineMode.Intersect,outline,mask);
        result.Freeze();return result;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if(!downloading && Pulse>=1 && Charge>=1)return;
        double pad=1.5*scale;
        double w=ActualWidth-2*pad,h=ActualHeight-2*pad;
        if(w<6 || h<6)return;
        bool split=separation>0 && h<39*scale;
        if(split)w-=72*scale*Math.Min(1,separation/.70);
        if(w<6)return;
        double Radius(double a)=>Math.Clamp(a-pad,0,Math.Min(w,h)/2);
        double tl=Radius(corners.TopLeft), bl=Radius(corners.BottomLeft);
        double tr=split?h/2:Radius(corners.TopRight),br=split?h/2:Radius(corners.BottomRight);
        var path=new StreamGeometry();
        using(var p=path.Open())
        {
            p.BeginFigure(new(w/2,0),true,true);
            void Corner(Point a,Point b,double r)
            {
                p.LineTo(a,true,false);
                if(r>0)p.ArcTo(b,new(r,r),0,false,SweepDirection.Clockwise,true,true);
            }
            Corner(new(w-tr,0),new(w,tr),tr);
            Corner(new(w,h-br),new(w-br,h),br);
            Corner(new(bl,h),new(0,h-bl),bl);
            Corner(new(0,tl),new(tl,0),tl);
            p.LineTo(new(w/2,0),true,false);
        }
        if(Charge<1)
        {
            dc.PushTransform(new TranslateTransform(pad,pad));
            DrawSpark(dc,path,2*(w+h)+(Math.PI/2-2)*(tl+tr+bl+br));
            dc.Pop();
            if(!downloading && Pulse>=1)return;
        }
        var figures=path.GetFlattenedPathGeometry(.22,ToleranceType.Absolute).Figures;
        if(figures.Count==0)return;
        var line=figures[0];
        var points=new List<Point>{line.StartPoint};
        foreach(var segment in line.Segments)
            if(segment is PolyLineSegment group)points.AddRange(group.Points);
            else if(segment is LineSegment one)points.Add(one.Point);
        double length=0;
        for(int i=1;i<points.Count;i++)length+=(points[i]-points[i-1]).Length;
        if(length<=0)return;
        dc.PushTransform(new TranslateTransform(pad,pad));
        void Track(double fraction, Brush brush, double width, bool wave)
        {
            var stroke=new StreamGeometry();
            using(var g=stroke.Open())
            {
                g.BeginFigure(points[0],false,false);
                double at=0;
                for(int i=1;i<points.Count && at<length*fraction;i++)
                {
                    var v=points[i]-points[i-1];
                    double size=v.Length;
                    if(size<.01)continue;
                    var tangent=v/size;
                    var normal=new Vector(-tangent.Y,tangent.X);
                    double run=Math.Min(size,length*fraction-at);
                    int n=wave?(int)Math.Ceiling(run/2):1;
                    for(int j=1;j<=n;j++)
                    {
                        double u=j*run/n, s=(at+u)/length;
                        double y=wave?scale*2.6*(1-Pulse)*Math.Pow(Math.Sin(Math.PI*(6*s-2.2*Pulse)),2):0;
                        g.LineTo(points[i-1]+tangent*u+normal*y,true,true);
                    }
                    at+=run;
                }
            }
            dc.DrawGeometry(null,new Pen(brush,width*scale){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,
                LineJoin=PenLineJoin.Round},stroke);
        }
        if(downloading)
        {
            Track(1,new SolidColorBrush(Color.FromArgb(63,80,177,223)),1.4,false);
            Track(Progress,new LinearGradientBrush(Color.FromRgb(71,154,255),Color.FromRgb(82,237,210),0),2,false);
        }
        if(Pulse<1)
        {
            dc.PushOpacity(Math.Min(1,(1-Pulse)*2));
            Track(1,new SolidColorBrush(Color.FromArgb(52,255,255,255)),1.35,false);
            Track(Math.Max(.008,level),new LinearGradientBrush(Colors.Aquamarine,Colors.DeepSkyBlue,0),2.2,true);
            dc.Pop();
        }
        dc.Pop();
    }
}
