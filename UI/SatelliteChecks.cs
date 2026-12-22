using System.Windows.Controls;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Core;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    // Drive the same drag and drop code using screen coordinates on the hidden
    // test surface. Never move the system cursor or capture another application.
    async Task SatelliteChecks(Action<bool,string> check,string dir)
    {
        var saved=S.Satellites;
        S.Satellites=new();
        Page(0);UpdateLayout();
        check(!ValidPart(null) && !ValidPart([1,0]) && !ValidPart([0,double.NaN,0]) && !ValidPart([0,2,1]),
            "Invalid mini-capsule positions ignored");
        PartDock.Verify(check);
        var magnetic=S.Magnetic;var vertical=S.VerticalDock;S.Magnetic=S.VerticalDock=true;
        var start=idleMixer.PointToScreen(new Point(idleMixer.ActualWidth/2,idleMixer.ActualHeight/2));
        var zero=Crop.PointToScreen(new Point());
        var dpi=VisualTreeHelper.GetDpi(Crop);
        Point Local(Point p)=>new((p.X-zero.X)/dpi.DpiScaleX,(p.Y-zero.Y)/dpi.DpiScaleY);
        Point At(double x,double y)=>Crop.PointToScreen(new Point(x,y));
        var bottomRight=At(670,386);
        proofArea=System.Drawing.Rectangle.FromLTRB((int)zero.X-500,(int)zero.Y-500,
            (int)Math.Round(bottomRight.X),(int)Math.Round(bottomRight.Y));
        check(zero.X<0 && IslandGap(start)<=0 && IslandGap(At(-65,-65))>12,"Merge area uses the visible island");
        var round=new CornerRadius(29);
        var bounds=new Rect(0,0,424,352);
        foreach(var p in new Point[]{new(460,180),new(-36,180),new(205,-36),new(205,388),new(444,372)})
        {
            var neck=DropBridge.Between(bounds,round,p,17,out double t);
            check(neck!=null && neck.GetArea()>0 && t is >0 and <1,"Liquid joins a curved edge at "+p);
        }
        check(DropBridge.Between(bounds,round,new(510,170),17,out double tension)==null && tension==1,
            "Bridge breaks after a finite pull");
        var startAt=Local(start);
        var frames=new List<(BitmapSource frame,int at)>();
        var timer=System.Diagnostics.Stopwatch.StartNew();
        var bg=new LinearGradientBrush(Color.FromRgb(38,51,73),Color.FromRgb(14,22,36),35);
        var pointer=Geometry.Parse("M0,0 L1,17 L5.4,12.8 L9,20 L12.5,18.3 L9,11.4 L15,11 Z");
        var stroke=new Pen(Brushes.Black,1.15);
        void Draw(Point cursor,MiniShell? part)
        {
            UpdateLayout();
            part?.UpdateLayout();
            var img=new RenderTargetBitmap(1050,630,144,144,PixelFormats.Pbgra32);
            var view=new DrawingVisual();
            using(var dc=view.RenderOpen())
            {
                dc.DrawRectangle(bg,null,new Rect(0,0,700,420));
                dc.PushTransform(new TranslateTransform(30,34));
                dc.DrawRectangle(new VisualBrush(Stage){ViewboxUnits=BrushMappingMode.Absolute,
                    Viewbox=new Rect(Crop.TranslatePoint(new Point(),Stage),Crop.RenderSize)},null,new Rect(Crop.RenderSize));
                if(part is {IsVisible:true})
                {
                    var v=part.Visual;
                    var size=v.RenderSize;
                    var center=Local(v.PointToScreen(new Point(size.Width/2,size.Height/2)));
                    dc.PushOpacity(part.Opacity);
                    dc.DrawRectangle(new VisualBrush(v){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(size)},
                        null,new Rect(center.X-size.Width/2,center.Y-size.Height/2,size.Width,size.Height));
                    dc.Pop();
                }
                var tip=Local(cursor);
                dc.PushTransform(new TranslateTransform(tip.X,tip.Y));
                dc.DrawGeometry(Brushes.White,stroke,pointer);dc.Pop();dc.Pop();
            }
            img.Render(view);img.Freeze();frames.Add((img,(int)timer.ElapsedMilliseconds));
        }

        pull=new(idleMixer,AudioPart,start,null);
        check(!MovePart(start+new Vector(2,1)) && pull.Preview==null,"Click jitter does not begin a pull");
        var original=idleMixer.Opacity;
        MovePart(At(238,199));EndPart(At(238,199));
        await Task.Delay(210);
        check(idleMixer.Opacity==original && !Detached(AudioPart) && satellites.Count==0 && tab==0,
            "An internal drag leaves the source in place and never opens a tool");
        pull=new(idleMixer,AudioPart,start,null);
        bool cue=false, neckShown=false, split=false, rounding=false;
        var end=At(553,197);
        Point Along(double r)=>At(startAt.X+(553-startAt.X)*r,startAt.Y+(197-startAt.Y)*r);
        Draw(start,null);
        for(int i=1;i<=38;i++)
        {
            var p=Along(i/38d);
            MovePart(p);
            var mini=pull.Preview!;
            if(IslandGap(p)<=0 && mini.Visual.Opacity==1 && mini.IsBead && idleMixer.Opacity<original)cue=true;
            if(Local(p).X>430 && mini.HasNeck && mini.IsBead)neckShown=true;
            if(IslandGap(p)>112 && !mini.IsBead && !mini.HasNeck)split=true;
            if(mini.Surface.ActualWidth is >35 and <100)rounding=true;
            Draw(p,mini);
            await Task.Delay(18);
        }
        check(cue && neckShown && split && rounding,"A small cue travels inside, then stretches and separates at the rim");
        check(tab==0 && !Detached(AudioPart) && form==Form.Open,"Pull neither opens the mixer nor persists before release");
        EndPart(end);
        var shell=satellites[AudioPart];
        await Task.Delay(220);Draw(end,shell);
        check(Detached(AudioPart) && Gather.IsVisible && shell.IsVisible && shell.Surface.ActualWidth>95 && shell.Left<0,
            "One working off-screen volume capsule after release");
        Point VisibleCenter()=>shell.Visual.PointToScreen(new Point(shell.Visual.Width/2,shell.Visual.Height/2));
        var before=VisibleCenter();
        var grip=before+new Vector(30*dpi.DpiScaleX,0);
        pull=new(shell.Surface,AudioPart,grip,shell);
        var corner=At(654,377);
        for(int i=1;i<=28;i++)
        {
            var p=grip+(corner-grip)*(i/28d);
            MovePart(p);Draw(p,shell);
            if(i==2)check((VisibleCenter()-before-(p-grip)).Length<1.6,"Picking up the right end preserves the grab point");
            await Task.Delay(18);
        }
        var docked=VisibleCenter();
        EndPart(corner);
        shell.Sync(S.Satellites[AudioPart]);Draw(corner,shell);
        check(shell.CornerProgress==1 && shell.Surface.ActualWidth==64 && shell.Surface.ActualHeight==64 &&
            shell.Cell(AudioPart).ActualWidth>=46,"Single volume capsule folds into a square at the corner");
        check((VisibleCenter()-docked).Length<1 && shell.Surface.CornerRadius is {TopLeft:>25,TopRight:0,BottomRight:0,BottomLeft:0}
            && S.Satellites[AudioPart] is [0,1,1],"Corner hugs both edges and stays put on the next refresh");
        pull=new(shell.Surface,AudioPart,corner,shell);
        var back=end-shell.Grip(corner);
        for(int i=1;i<=28;i++)
        {
            var p=corner+(back-corner)*(i/28d);
            MovePart(p);Draw(p,shell);
            await Task.Delay(18);
        }
        EndPart(back);
        shell.Sync(S.Satellites[AudioPart]);
        check((VisibleCenter()-end).Length<1.6 && shell.Surface.CornerRadius==new CornerRadius(17),
            "Leaving the edge restores a round capsule without an offset");
        pull=new(shell.Surface,AudioPart,end,shell);
        for(int i=1;i<=31;i++)
        {
            var p=Along(1-.63*i/31d);
            MovePart(p);Draw(p,shell);
            await Task.Delay(18);
        }
        var merge=Along(.37);
        check(!shell.HasNeck && shell.Visual.Opacity==0,"Returning droplet disappears at the rim before release");
        EndPart(merge);
        for(int i=0;i<10;i++){await Task.Delay(22);Draw(merge,shell);}
        check(!shell.IsVisible && !Detached(AudioPart) && !Gather.IsVisible && satellites.Count==0,"Drag back merges and clears the saved position");
        SaveFrames(Directory.CreateDirectory(Path.Combine(dir,"pull")).FullName,frames);
        frames.Clear();
        // A very fast swipe can deliver the final point with the button up.
        pull=new(idleMixer,AudioPart,start,null);
        EndPart(end);
        shell=satellites[AudioPart];
        shell.UpdateLayout();
        check((VisibleCenter()-end).Length<1.6,"Fast release includes the final cursor position");
        pull=new(shell.Surface,AudioPart,end,shell);
        MovePart(merge);CancelPull();
        check(shell.Visual.Opacity==1 && (VisibleCenter()-end).Length<1.6 && Detached(AudioPart),
            "Losing capture on the way back restores the original position");
        pull=new(idleMixer,AudioPart,start,null);
        MovePart(end);MovePart(merge);EndPart(merge);
        check(satellites.Count==1 && satellites[AudioPart]==shell && shell.Opacity==1,
            "A reversed second pull keeps the original capsule");
        ReturnPart(AudioPart);
        foreach(var id in Parts)
        {
            pull=new(idleMixer,id,start,null);
            MovePart(end);
            var preview=pull.Preview!;
            check(preview.IsVisible && preview.Left<0,"Off-screen preview · "+id);
            CancelPull();
            check(!Detached(id) && pull==null,"Capture loss cancels without persisting · "+id);
        }
        S.Animate=false;
        foreach(var id in new[]{AudioPart,WeatherPart})
        {
            pull=new(id==AudioPart?idleMixer:WeatherLink,id,start,null);
            MovePart(end);EndPart(end);
        }
        check(satellites.Count==1 && Gather.IsVisible && Detached(AudioPart) && Detached(WeatherPart),
            "Dropping two tools together makes one interactive capsule");
        Gather.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        check(!Parts.Any(Detached) && !Gather.IsVisible && satellites.Count==0,"Gather the parts on Home without a settings page");
        var originalArea=proofArea;
        var limit=At(1250,690);
        proofArea=System.Drawing.Rectangle.FromLTRB((int)zero.X-500,(int)zero.Y-200,(int)limit.X,(int)limit.Y);
        void Drop(FrameworkElement source,string id,Point target,MiniShell? parent=null)
        {
            source.UpdateLayout();
            var press=source.PointToScreen(new Point(source.ActualWidth/2,source.ActualHeight/2));
            pull=new(source,id,press,parent);
            MovePart(target);EndPart(target);
        }
        foreach(var (dx,dy,edge,key) in new (int,int,JoinEdge,string)[]{
            (0,-48,JoinEdge.Top,AudioPart+"~"+BellPart),(0,48,JoinEdge.Bottom,BellPart+"~"+AudioPart),
            (-142,0,JoinEdge.Left,AudioPart+"|"+BellPart),(142,0,JoinEdge.Right,BellPart+"|"+AudioPart)})
        {
            var box=new Rect(-70,-17,140,34);var mover=new Rect(dx-50,dy-17,100,34);
            var from=Approach(mover,box,new Point(),null);
            check(from==edge && JoinRows(BellPart,AudioPart,from,box,new Point(dx,dy))==key,"Approach and layout "+edge);
        }
        Drop(idleBell,BellPart,At(760,150));
        Drop(idleMixer,AudioPart,At(760,290));
        check(satellites.Count==2 && satellites[BellPart].Has(BellPart),"Bell and mixer can float independently");
        var mixer=satellites[AudioPart];
        Drop(mixer.Surface,AudioPart,At(760,195),mixer);
        var pair=satellites.Values.Single();
        pair.UpdateLayout();
        check(pair.Id==BellPart+"~"+AudioPart && Canvas.GetTop(pair.Cell(AudioPart))>Canvas.GetTop(pair.Cell(BellPart)) && pair.Cell(AudioPart).ActualWidth>70 && pair.Cell(BellPart).ActualWidth>100,
            "Nearby tools share a single window with two hit targets");
        var position=pair.Dock.Center;
        satellites.Clear();pair.Close();SyncSatellites();
        pair=satellites.Values.Single();pair.UpdateLayout();
        check((pair.Dock.Center-position).Length<1 && pair.Has(BellPart) && pair.Has(AudioPart) && Canvas.GetTop(pair.Cell(AudioPart))>0,
            "Saved group restores membership and center");
        Drop(pair.Cell(BellPart),BellPart,At(810,380),pair);
        check(satellites.Count==2 && satellites.ContainsKey(BellPart) && satellites.ContainsKey(AudioPart),
            "A single member can be peeled off while the other stays put");
        var levelSnapshot=deviceReadings;
        bool powerBefore=S.PeripheralPower;S.PeripheralPower=true;
        deviceReadings=[new("phones","Наушники","Bluetooth",PeripheralKind.Headphones,84),
            new("mouse","Мышь","USB",PeripheralKind.Mouse,90)];
        var power=PowerParts();
        var sink=satellites[AudioPart];
        S.Animate=true;
        var pos=Power.PointToScreen(new Point(Power.ActualWidth/2,Power.ActualHeight/2));
        pull=new(Power,GroupKey(power),pos,null);
        MovePart(sink.Dock.Center-new Vector(0,49*dpi.DpiScaleY));
        check(pull.Preview!.HasNeck && pull.Approach==JoinEdge.Top,"Upper edge stretches towards an incoming pair");
        MovePart(sink.Dock.Center);
        check(pull.Approach==JoinEdge.Top,"Overlapping the target preserves the approach direction");
        EndPart(sink.Dock.Center);
        await Task.Delay(235);
        S.Animate=false;
        var combo=satellites.Values.Single(x=>x.Has(AudioPart));
        combo.UpdateLayout();
        check(combo.Id==GroupKey(power)+"~"+AudioPart && Canvas.GetTop(combo.Cell(power[0]))<Canvas.GetTop(combo.Cell(AudioPart)),
            "A pair arriving from above keeps the upper row");
        check(combo.Reading(power[0])=="84%" && combo.Reading(power[1])=="90%" &&
            combo.Cell(power[0]).ActualWidth>60 && combo.Cell(power[1]).ActualWidth>60,
            "Both peripheral levels survive a merge with a third tool");
        Drop(combo.Handle,combo.Id,At(1240,682),combo);
        check(combo.Dock.X==1 && combo.Dock.Y==1 && S.Satellites[combo.Id] is [0,1,1],
            "A group docks and stays pinned in the bottom right corner");
        combo.UpdateLayout();
        var initial=combo.BoundsPx;
        var member=combo.Cell(power[1]);
        var handle=combo.Handle;
        double CellY(string id)=>combo.Cell(id).TranslatePoint(new Point(),combo.Surface).Y;
        check(combo.Surface.ActualWidth==combo.Surface.ActualHeight && combo.CornerProgress==1 &&
            CellY(power[1])==CellY(power[0]) && CellY(power[0])<CellY(AudioPart) && member.ActualHeight>=44,
            "The square corner grid keeps a wide lower cell and two upper cells");
        SyncSatellites();combo.UpdateLayout();
        check(combo.BoundsPx==initial && combo.Contains(combo.Dock.Center),"Square group uses the true bounds after refresh");
        Drop(handle,combo.Id,At(-492,360),combo);combo.UpdateLayout();
        check(combo.Dock.X==-1 && combo.Surface.ActualWidth==50 && combo.Dock.Y==0 &&
            handle==combo.Handle && member==combo.Cell(power[1]) && CellY(AudioPart)>CellY(power[1]) && CellY(power[1])>CellY(power[0]),"Left edge uses the same grip and buttons as the right edge");
        Drop(handle,combo.Id,At(500,-196),combo);combo.UpdateLayout();
        check(combo.Dock.X==0 && combo.Dock.Y==-1 && combo.Surface.Height<84 &&
            combo.Surface.Width>combo.Surface.Height,"Top dock shrinks both rows");
        Drop(handle,combo.Id,At(550,684),combo);combo.UpdateLayout();
        check(combo.Dock.Y==1 && combo.Surface.Height<84,"Bottom edge shrinks too");
        Drop(handle,combo.Id,At(1242,460),combo);combo.UpdateLayout();
        S.VerticalDock=false;SyncSatellites();combo.UpdateLayout();
        check(combo.Surface.Width>combo.Surface.Height && combo.SideProgress==0,
            "The main vertical dock switch applies to detached groups");
        S.VerticalDock=true;S.Magnetic=false;SyncSatellites();combo.UpdateLayout();
        check(combo.SideProgress==0 && combo.Dock.X==0 && combo.Surface.Height==84,"A free placement ignores magnets");
        S.Magnetic=true;SyncSatellites();combo.UpdateLayout();
        check(combo.SideProgress==1 && combo.Dock.X==1 && combo.Reading(power[1])=="90%",
            "Turning magnets back on restores the side and battery reading");
        ReturnPart(power[0]);
        check(!Detached(power[0]) && Detached(power[1]) && Detached(AudioPart) && satellites.Count==2,
            "Return one device without losing its neighbors");
        Gather.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        deviceReadings=levelSnapshot;S.PeripheralPower=powerBefore;proofArea=originalArea;
        pull=new(icons[1],TimerPart,start,null);MovePart(At(455,194));
        check(pull.Preview is {HasNeck:false},"Reduced motion disables the elastic bridge");
        CancelPull();
        S.Animate=true;
        await Task.Delay(215);
        S.Satellites=saved;
        S.Magnetic=magnetic;S.VerticalDock=vertical;proofArea=null;
        Page(0);
    }
}
