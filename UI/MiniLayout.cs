using System.Windows;
using System.Windows.Controls;
using Rectangle=System.Drawing.Rectangle;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    sealed partial class MiniShell
    {
        const int PerColumn=7;
        readonly double[] columns;
        double wide,high,side,flat,corner,square,grabSide,grabCorner,grabFlat;
        Border? groupGrip;
        internal Border Handle=>groupGrip??face;
        internal double SideProgress=>side*(1-corner);
        internal double CornerProgress=>corner;

        sealed class Slot(Border pad,TextBlock glyph,TextBlock label,Border rule,Rect normal)
        {
            internal readonly Border pad=pad,rule=rule;
            internal readonly TextBlock glyph=glyph,label=label;
            internal readonly Rect normal=normal;
            internal string value="",title="";
        }

        static int SideRows(int count)=> (int)Math.Ceiling(count/Math.Ceiling(count/(double)PerColumn));
        static double SideWidth(int count)=>50*Math.Ceiling(count/(double)PerColumn);
        static double SideHeight(int count)=>count==1?58:24+SideRows(count)*46;

        static int CornerRows(int count)=>(int)Math.Ceiling(Math.Sqrt(count));
        internal static double CornerSize(int count)
        {
            if(count==1)return 64;
            if(count==2)return 108;
            int rows=CornerRows(count);
            return Math.Max(28+44*rows,8+54*Math.Ceiling(count/(double)rows));
        }

        // Use the target square, not the current animated bounds. This gives
        // equal reach from every corner and leaves the middle of an edge free.
        double Square(Rectangle work,double sx,double sy)=>
            Math.Min(CornerSize(cells.Count),Math.Min(work.Width/sx,work.Height/sy));
        static double CornerFold(double x,double y,double size)
        {
            double end=size*.5+32,span=Math.Clamp(size*.65,60,130);
            return Ease((end+span-x)/span)*Ease((end+span-y)/span);
        }

        // Determine the transition from the unmodified anchor and fixed
        // endpoints. Measuring the changing face here causes edge oscillation.
        double Fold(double distance)
        {
            double width=SideWidth(cells.Count),end=width*.5+32;
            double start=Math.Max(end+45,full*.5+Math.Max(56,(full-width)*.3));
            return Ease((start-distance)/(start-end));
        }

        void Adapt(Point p,Rectangle work,double sx,double sy)
        {
            double distX=Math.Min(p.X-work.Left,work.Right-p.X)/sx;
            double distY=Math.Min(p.Y-work.Top,work.Bottom-p.Y)/sy;
            double sideWidth=SideWidth(cells.Count),sideHeight=SideHeight(cells.Count);
            double size=Square(work,sx,sy);
            double nextCorner=S.Magnetic?CornerFold(distX,distY,size):0;
            double nextSide=S.Magnetic && S.VerticalDock?Fold(distX):0;
            double nextFlat=S.Magnetic?Ease((tall*.5+54-distY)/34):0;
            if(!Motion)
            {
                nextCorner=nextCorner>=.5?1:0;
                nextSide=nextSide>=.5?1:0;
                nextFlat=nextFlat>=.5?1:0;
            }
            if(side==nextSide && flat==nextFlat && corner==nextCorner && square==size)return;
            side=nextSide;flat=nextFlat;corner=nextCorner;square=size;
            wide=Mix(Mix(full*(1-.18*flat),sideWidth,side),square,corner);
            high=Mix(Mix(tall*(1-.15*flat),sideHeight,side),square,corner);
            face.Width=wide;face.Height=high;
            ArrangeCells();
        }

        Vector EdgeGrip(Point p,Vector grip,Rectangle work,double sx,double sy)
        {
            if(!S.Magnetic || main.pull is not {} drag)return grip;
            // A grip at the far end of a wide group must still be able to
            // reach the near side of the screen when the group folds.
            static double Weight(double d,double initial,double reach)
            {
                if(d>=initial || initial<=0)return 1;
                return Ease(d/Math.Min(initial,reach));
            }
            double X(Point a)=>Math.Min(a.X-work.Left,work.Right-a.X)/sx;
            double Y(Point a)=>Math.Min(a.Y-work.Top,work.Bottom-a.Y)/sy;
            if(groupGrip!=null && drag.Source==groupGrip)
            {
                // Start with the pointer's offset within the actual handle.
                // A corner handle is centred across the top on all four docks.
                double size=Square(work,sx,sy);
                double dx=(full*.5-11)*sx,dy=(SideHeight(cells.Count)*.5-11)*sy;
                double fromX=dx*(1-grabSide)*(1-grabCorner)*(1-.18*grabFlat);
                double fromY=Mix(dy*grabSide,(size*.5-11)*sy,grabCorner);
                var offset=grip-new Vector(fromX,fromY);
                // Grabbing the far end of a long handle must still let the
                // pointer bring the window all the way into either corner.
                offset.X*=Weight(X(p),X(drag.Start),size*.5+32);
                offset.Y*=Weight(Y(p),Y(drag.Start),size*.5+32);
                var origin=p+offset;
                var target=origin+new Vector(0,(size*.5-11)*sy);
                double fold=CornerFold(X(target),Y(target),size);
                if(!Motion)fold=fold>=.5?1:0;
                if(fold==1)return target-p;

                // Solve the right-hand fold at its new grip point. The left
                // edge smoothly centres the grip as the cursor reaches it.
                double x=origin.X;
                double flatten=Ease((tall*.5+54-Y(origin))/34);
                dx*=1-.18*flatten;
                if(x>work.Left+work.Width*.5 && S.VerticalDock)
                {
                    double lo=0,hi=1;
                    for(int i=0;i<16;i++)
                    {
                        double m=(lo+hi)*.5;
                        if(Fold((work.Right-x-dx*(1-m))/sx)>m)lo=m;else hi=m;
                    }
                    x+=dx*(1-hi);
                }
                else x+=dx*Ease((p.X-work.Left)/(sx*(full*.5+55)));
                double phase=S.VerticalDock?Fold(X(new Point(x,p.Y))):0;
                return new(Mix(x,target.X,fold)-p.X,Mix(origin.Y+dy*phase,target.Y,fold)-p.Y);
            }
            grip.X*=Weight(X(p),X(drag.Start),full*.5+55);
            grip.Y*=Weight(Y(p),Y(drag.Start),tall*.5+44);
            return grip;
        }
        static double Mix(double a,double b,double t)=>t==1?b:a+(b-a)*t;
        static void Put(FrameworkElement el,double x,double y,double w,double h)
        {
            Canvas.SetLeft(el,x);Canvas.SetTop(el,y);
            el.Width=Math.Max(0,w);el.Height=Math.Max(0,h);
        }

        // Balance the final row rather than leaving empty or unclickable
        // places. Each slot keeps its own pad and bindings throughout a drag.
        Rect Tile(int index,int rows)
        {
            if(cells.Count==1)return new(0,0,square-2,square-2);
            int perRow=cells.Count/rows,extra=cells.Count%rows,split=(perRow+1)*extra;
            int row=index<split?index/(perRow+1):extra+(index-split)/perRow;
            int col=index-row*perRow-Math.Min(row,extra);
            double w=(square-8)/(perRow+(row<extra?1:0)),h=(square-28)/rows;
            return new(3+col*w,22+row*h,w,h);
        }

        void ArrangeCells()
        {
            items.Width=wide-2;items.Height=high-2;
            double fx=(full*(1-.18*flat)-2)/(full-2),fy=(tall*(1-.15*flat)-2)/(tall-2);
            int i=0,rows=SideRows(cells.Count),gridRows=CornerRows(cells.Count);
            double stack=Mix(side,1,corner);
            if(groupGrip!=null)
            {
                Put(groupGrip,0,0,Mix(Mix(20*fx,SideWidth(cells.Count)-2,side),square-2,corner),
                    Mix((tall-2)*fy,20,stack));
                groupGrip.Child.RenderTransformOrigin=new(.5,.5);
                groupGrip.Child.RenderTransform=new System.Windows.Media.RotateTransform(90*stack);
            }
            foreach(var (key,slot) in cells)
            {
                var normal=slot.normal;
                var tile=corner==0?normal:Tile(i,gridRows);
                double x=Mix(Mix(normal.X*fx,i/rows*50,side),tile.X,corner);
                double y=Mix(Mix(normal.Y*fy,(groupGrip==null?0:20)+i%rows*46,side),tile.Y,corner);
                double w=Mix(Mix(normal.Width*fx,48,side),tile.Width,corner);
                double h=Mix(Mix(normal.Height*fy,groupGrip==null?56:46,side),tile.Height,corner);
                Put(slot.pad,x,y,w,h);
                double icon=Mix(32*fx,20,stack);
                double glyphY=Mix(Mix(h*.5,groupGrip==null?18:13,side),h*.5-10,corner);
                double labelY=Mix(Mix(h*.5,groupGrip==null?37:30,side),h*.5+10,corner);
                Put(slot.glyph,(w-icon)*.5*stack,glyphY-10,icon,20);
                double left=(1-stack)*icon+stack;
                Put(slot.label,left,labelY-9,w-left-Mix(10*fx,1,stack),18);
                slot.label.Opacity=1-.92*Ease(1-Math.Abs(2*stack-1));
                slot.glyph.FontSize=Mix(Mix(14-1.5*flat,15,side),cells.Count==1?18:15,corner);
                if(i==0)slot.rule.Opacity=0;
                else
                {
                    bool across=corner>.5?tile.X<=3:side>.5?i%rows!=0:normal.X<=20;
                    if(across)
                    {
                        double span=corner>.5?wide-2-2*x:side>.5?w:wide-2-x;
                        Put(slot.rule,x+7,y,span-14,1);
                    }
                    else Put(slot.rule,x,y+7,1,h-14);
                    slot.rule.Opacity=slot.label.Opacity;
                }
                UpdateLabel(key,slot);
                i++;
            }
        }

        void UpdateLabel(string key,Slot slot)
        {
            string value=slot.value;
            double stack=Mix(side,1,corner);
            if(stack>.5)
            {
                int space=value.LastIndexOf(' ');
                value=key switch
                {
                    ClockPart when value.Length>=5=>value[..5],
                    CalendarPart=>DateTime.Today.ToString("dd.MM"),
                    NetworkPart or TransferPart when value.EndsWith(" МБ/с")=>value.Replace(" МБ/с",""),
                    RamPart or CpuPart or TransferPart when space>=0=>value[(space+1)..],
                    BellPart when value=="Уведомления"=>"Опов.",
                    TelegramPart when value=="Telegram"=>"TG",
                    TelegramPart or NotesPart when value.Contains(" · ")=>"· "+value[(space+1)..],
                    NotesPart=>"Заметки",NewNotePart=>"Новая",SettingsPart=>"Опции",
                    VpnPart=>main.status.Vpn?"Вкл":"Выкл",
                    _=>value
                };
            }
            slot.label.Text=value;
            slot.label.FontSize=Mix(12-flat,value.Length>6?9:11,stack)+corner*(value.Length<=6?1:0);
            var pad=cells.Count==1?face:slot.pad;
            var hint=slot.title+(slot.title==slot.value || slot.value.Length==0?"":" · "+slot.value)+
                "\nПотяни, чтобы отделить · правая кнопка возвращает на панель";
            if(pad.ToolTip as string!=hint)pad.ToolTip=hint;
        }
    }
}
