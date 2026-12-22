using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    enum JoinEdge { Top, Bottom, Left, Right }

    // '|' separates cells, '~' rows. Old one-line groups are still valid.
    static string Without(string key,HashSet<string> remove)=>string.Join('~',
        key.Split('~').Select(row=>GroupKey(Members(row).Where(id=>!remove.Contains(id)))).Where(row=>row.Length>0));

    static JoinEdge Approach(Rect a,Rect b,Point previous,JoinEdge? edge)
    {
        var center=b.TopLeft+new Vector(b.Width,b.Height)*.5;
        var d=a.TopLeft+new Vector(a.Width,a.Height)*.5-center;
        double x=2*d.X/(a.Width+b.Width),y=2*d.Y/(a.Height+b.Height);
        // Keep the entry face when the pointer reaches the middle or crosses
        // a diagonal by a few pixels. A deliberate turn can still change it.
        if(Math.Max(Math.Abs(x),Math.Abs(y))<.64)
        {
            if(edge.HasValue)return edge.Value;
            if(Math.Max(Math.Abs(x),Math.Abs(y))<.12)
            {
                x=(previous.X-center.X)/(a.Width+b.Width);
                y=(previous.Y-center.Y)/(a.Height+b.Height);
            }
        }
        if(edge.HasValue && Math.Abs(Math.Abs(x)-Math.Abs(y))<.12 &&
            (edge==JoinEdge.Top && y<0 || edge==JoinEdge.Bottom && y>0 ||
             edge==JoinEdge.Left && x<0 || edge==JoinEdge.Right && x>0))return edge.Value;
        return Math.Abs(y)>=Math.Abs(x)?y<0?JoinEdge.Top:JoinEdge.Bottom:x<0?JoinEdge.Left:JoinEdge.Right;
    }

    static string JoinRows(string target,string incoming,JoinEdge edge,Rect bounds,Point point)
    {
        string remaining=Without(target,Members(incoming).ToHashSet());
        if(remaining.Length==0)return incoming;
        var rows=MiniShell.Rows(remaining).Select(GroupKey).ToList();
        var add=MiniShell.Rows(incoming).Select(GroupKey).ToArray();
        if(edge is JoinEdge.Top or JoinEdge.Bottom)
            rows.InsertRange(edge==JoinEdge.Top?0:rows.Count,add);
        else
        {
            int at=Math.Clamp((int)((point.Y-bounds.Top)*rows.Count/bounds.Height),0,rows.Count-1);
            for(int i=0;i<add.Length;i++)
            {
                int j=at+i;
                if(j==rows.Count)rows.Add(add[i]);
                else rows[j]=edge==JoinEdge.Left?add[i]+"|"+rows[j]:rows[j]+"|"+add[i];
            }
        }
        return string.Join('~',rows);
    }

    sealed partial class MiniShell
    {
        // Bound both dimensions, including restored groups with dozens of
        // notes. A short last row spans the available space.
        internal static string[][] Rows(string id)
        {
            var ids=Members(id);
            int cols=ids.Length>24?Math.Min(8,(int)Math.Ceiling(Math.Sqrt(ids.Length/2d))):ids.Length>6?3:2;
            var rows=id.Split('~').SelectMany(r=>Members(r).Chunk(cols)).ToArray();
            return rows.Length>Math.Max(12,(int)Math.Ceiling(ids.Length/(double)cols))?ids.Chunk(cols).ToArray():rows;
        }
        static (double[] widths,double width,double height) MeasureRows(string[][] rows)
        {
            var widths=Enumerable.Range(0,rows.Max(r=>r.Length))
                .Select(i=>rows.Where(r=>r.Length>i).Max(r=>LengthOf(r[i]))).ToArray();
            bool single=widths.Length==1 && rows.Length==1;
            return (widths,widths.Sum()+(single?0:20),rows.Length*(rows.Length is >1 and <=4?42:34));
        }

        // Grow into the incoming widget's space. A magnetic edge stays fixed.
        internal double[] JoinPosition(string id,JoinEdge edge,double[] at)
        {
            if(side>0 || corner>0)return at;
            var (_,w,h)=MeasureRows(Rows(id));
            var (sx,sy)=Units();
            double dx=(w-full)*(1-.18*flat)*sx/2,dy=(h-tall)*(1-.15*flat)*sy/2;
            var point=Anchor;
            if(Dock.X==0)point.X+=edge==JoinEdge.Left?-dx:edge==JoinEdge.Right?dx:0;
            if(Dock.Y==0)point.Y+=edge==JoinEdge.Top?-dy:edge==JoinEdge.Bottom?dy:0;
            return main.PartPosition(point,Dock);
        }

        // Change the layout of the existing hit targets. Replacing a button,
        // even for a single frame, would break capture mid-drag.
        void BuildCells(string[][] rows)
        {
            bool group=IsGroup(Id);
            if(group)
            {
                var dots=T("\u283F",13,false,Gray);
                dots.FontFamily=new("Segoe UI Symbol");
                dots.HorizontalAlignment=HorizontalAlignment.Center;
                groupGrip=new Border{Child=dots,Background=Brushes.Transparent};
                items.Children.Add(groupGrip);
                Bind(groupGrip,Id,true);
            }
            double height=(tall-2)/rows.Length;
            for(int r=0;r<rows.Length;r++)
            for(int c=0;c<rows[r].Length;c++)
            {
                string key=rows[r][c];
                double start=group?20:0;
                double x=start+columns.Take(c).Sum();
                double length=c==rows[r].Length-1?full-x-2:columns[c];
                var normal=new Rect(x,r*height,length,height);
                var glyph=T("",14);
                glyph.FontFamily=key==WeatherPart?new FontFamily("Segoe UI Symbol"):Symbols;
                var label=T("",12,true);
                label.TextAlignment=glyph.TextAlignment=TextAlignment.Center;
                if(key is WatchPart or TimerPart or AudioPart)label.FontFamily=new("Consolas");
                var row=new Canvas{ClipToBounds=true};
                row.Children.Add(glyph);row.Children.Add(label);
                var rule=new Border{Background=Seam,IsHitTestVisible=false};
                var pad=new Border{Child=row,Background=Brushes.Transparent,CornerRadius=new(14)};
                items.Children.Add(pad);items.Children.Add(rule);
                cells.Add(key,new Slot(pad,glyph,label,rule,normal));
                Bind(group?pad:face,key);
                if(group)
                {
                    pad.MouseEnter+=(_,_)=>pad.Background=Paint("#17FFFFFF");
                    pad.MouseLeave+=(_,_)=>pad.Background=Brushes.Transparent;
                }
            }
        }

    }
}
