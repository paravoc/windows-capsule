using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    const string AudioPart="volume", MusicPart="music", TimerPart="timer", WatchPart="watch",
        WeatherPart="weather", ChargePart="charge", TransferPart="transfer";
    static readonly string[] Parts=[AudioPart, MusicPart, TimerPart, WatchPart, WeatherPart, ChargePart, TransferPart, ..ExtraParts];
    readonly Dictionary<string,MiniShell> satellites=new();
    PartGesture? pull;

    static bool ValidPart(double[]? at) => at is [>=0 and <256, >=0 and <=1, >=0 and <=1] && at[0]==Math.Truncate(at[0]);
    // One saved position per group. Existing single-item keys remain valid.
    static string[] Members(string key)=>key.Split('|','~');
    static bool IsGroup(string key)=>key.Contains('|') || key.Contains('~');
    static string GroupKey(IEnumerable<string> members)=>string.Join('|',members.Distinct());
    static bool KnownPart(string id)=>Parts.Contains(id) || IsPowerPart(id) || IsNotePart(id);
    static bool Detached(string id)=>S.Satellites.Any(item=>ValidPart(item.Value) &&
        (item.Key==id || IsGroup(item.Key) && Members(item.Key).Contains(id)));
    static bool ValidGroup(string key)
    {
        if(key.Length>8000)return false;
        var ids=Members(key);
        return ids.Length<=96 && ids.All(KnownPart) && ids.Distinct().Count()==ids.Length;
    }
    static Forms.Screen[] PartScreens()=>Forms.Screen.AllScreens.OrderByDescending(s=>s.Primary).ToArray();
    // Verification uses an isolated desktop in negative screen coordinates.
    System.Drawing.Rectangle? proofArea;
    System.Drawing.Rectangle PartArea(Point point) => proofArea ??
        Forms.Screen.FromPoint(new((int)point.X,(int)point.Y)).WorkingArea;
    double[] PartPosition(Point point,PartDock dock)
    {
        var work=PartArea(dock.Center);
        int i=proofArea.HasValue?0:Math.Max(0,Array.FindIndex(PartScreens(),s=>s.WorkingArea==work));
        // Store the input to the magnetic curve, never its output. Fully attached
        // sides remain pinned when resolution or the capsule size changes.
        static double Axis(double value,double strength)=>strength switch
        {
            -1=>0,1=>1,_=>Math.Clamp(value,0,1)
        };
        return [i,Axis((point.X-work.Left)/work.Width,dock.X),Axis((point.Y-work.Top)/work.Height,dock.Y)];
    }

    void SaveParts()
    {
        if(!App.Checking)Change();
        ShowNoteFooter();
        SyncSatellites();
        Compact();
        if(form==Form.Open)UpdatePage();
    }

    // Removing one item never loses the other members or their position.
    void RemoveMembers(string key,MiniShell? keep=null,bool fade=false)
    {
        var taking=Members(key).ToHashSet();
        foreach(var (group,at) in S.Satellites.ToArray())
        {
            var members=Members(group);
            if(!members.Any(taking.Contains))continue;
            var rest=Without(group,taking);
            S.Satellites.Remove(group);
            if(rest.Length!=0)S.Satellites[rest]=at;
            if(!satellites.Remove(group,out var old) || old==keep)continue;
            if(fade && rest.Length==0)old.Join();else old.Close();
        }
    }

    void ReturnPart(string key)
    {
        RemoveMembers(key,fade:true);
        SaveParts();
    }

    void InitPulls()
    {
        Gather.Click+=(_,_)=>{
            var old=satellites.Values.ToArray();
            satellites.Clear();
            S.Satellites.Clear();
            foreach(var shell in old)shell.Join();
            SaveParts();
        };
        foreach(var el in new FrameworkElement[]{idleMixer,playerMixer,Output})PullFrom(el,AudioPart);
        foreach(var el in new FrameworkElement[]{Cover,Song,Artist,playBtn})PullFrom(el,MusicPart);
        PullFrom(icons[1],TimerPart);
        PullFrom(WeatherLink,WeatherPart);
        PullFrom(ChargeLink,ChargePart);
        PullFrom(Power,ChargePart);
        PullFrom(SteamLink,TransferPart);
        InitExtraPulls();
    }

    void UsePart(string id)
    {
        if(IsPowerPart(id)){Expand(true,28);return;}
        switch(id)
        {
            case AudioPart:Expand(true,27);break;
            case MusicPart:if(media.Active)Send("play");else Expand(true);break;
            case TimerPart:if(Running || paused>0)ToggleTimer();else Expand(true,1);break;
            case WatchPart:ToggleWatch();break;
            case WeatherPart:Expand(true,29);break;
            case ChargePart:Expand(true,28);break;
            case TransferPart:Expand(true,6);break;
            default:UseExtraPart(id);break;
        }
    }

    sealed class PartGesture(FrameworkElement source,string id,Point start,MiniShell? origin)
    {
        internal readonly FrameworkElement Source=source;
        internal readonly string Id=id;
        internal readonly Point Start=start;
        internal readonly MiniShell? Origin=origin;
        internal MiniShell? Preview,Target;
        internal JoinEdge? Approach;
        internal readonly double OriginalOpacity=(double)source.GetAnimationBaseValue(OpacityProperty);
        internal readonly Vector Grip=origin?.Grip(start,source)??default;
        internal Point Last=start;
        internal bool Moved,Ending;
    }

    // Keep ordinary button clicks until the pointer crosses the drag threshold.
    void PullFrom(FrameworkElement source,string id,MiniShell? shell=null)
    {
        bool button=source is Button;
        source.Cursor=Cursors.Hand;
        if(shell==null)
        {
            var hint=source.ToolTip is string title?title+"\n":"";
            source.ToolTip=hint+"Потяни за край островка, чтобы отделить";
        }
        source.PreviewMouseLeftButtonDown+=(_,e)=>{
            if(e.Handled || closed || pull!=null || moving || origin.HasValue || (shell==null && form!=Form.Open))return;
            if(!source.CaptureMouse())return;
            string key=shell==null && id==ChargePart?GroupKey(PowerParts()):id;
            pull=new(source,key,CursorOnScreen(),shell);
            CompositionTarget.Rendering+=TrackPart;
            if(!button)e.Handled=true;
        };
        source.PreviewMouseMove+=(_,e)=>{
            if(pull?.Source!=source)return;
            if(e.LeftButton!=MouseButtonState.Pressed || !source.IsMouseCaptured){CancelPull();return;}
            if(MovePart(CursorOnScreen()))e.Handled=true;
        };
        source.PreviewMouseLeftButtonUp+=(_,e)=>{
            if(pull is not { } drag || drag.Source!=source)return;
            var cursor=CursorOnScreen();
            if(MovePart(cursor))
            {
                e.Handled=true;
                EndPart(cursor);
                return;
            }
            CompositionTarget.Rendering-=TrackPart;
            pull=null;
            if(!button)source.ReleaseMouseCapture();
            if(shell!=null){e.Handled=true;if(!IsGroup(id))UsePart(id);}
        };
        source.AddHandler(Mouse.LostMouseCaptureEvent,new MouseEventHandler((_,_)=>{
            if(pull?.Source==source && !source.IsMouseCaptured)CancelPull();
        }),true);
    }

    // Sample between routed mouse events as well. A captured button can
    // coalesce mouse moves while its parent is updating the layout.
    void TrackPart(object? sender,EventArgs args)
    {
        if(pull is {Ending:false} drag && drag.Source.IsMouseCaptured && Mouse.LeftButton==MouseButtonState.Pressed)
            MovePart(CursorOnScreen());
    }

    double IslandGap(Point point)
    {
        if(!IsVisible)return double.PositiveInfinity;
        return DropBridge.Distance(new Rect(Crop.RenderSize),Island.CornerRadius,
            Crop.PointFromScreen(point),out _)/Scale;
    }

    bool MovePart(Point cursor)
    {
        if(pull is not {Ending:false} drag)return false;
        if(cursor==drag.Last)return drag.Moved;
        var previous=drag.Last;
        drag.Last=cursor;
        if(!drag.Moved)
        {
            if((cursor-drag.Start).Length<6*VisualTreeHelper.GetDpi(drag.Source).DpiScaleX)return false;
            drag.Moved=true;
            hoverSeam.Stop();
            bool whole=drag.Origin?.Id==drag.Id;
            if(!whole)Tween(drag.Source,OpacityProperty,.55,85);
            drag.Preview=whole?drag.Origin:new MiniShell(this,drag.Id);
            if(!whole && drag.Origin!=null)drag.Preview!.StartCell(drag.Start);
            drag.Preview!.Lift();
        }
        var preview=drag.Preview!;
        double gap=IslandGap(cursor);
        preview.Follow(cursor,drag.Grip,gap,drag.Origin==null);
        if(drag.Origin==null && satellites.TryGetValue(drag.Id,out var prior))
            prior.Opacity=gap<=0?1:1-preview.Visual.Opacity;
        var target=gap>12?FindJoin(preview,drag):null;
        if(drag.Target!=target)
        {
            drag.Target?.Mark(false);
            drag.Target=target;
            drag.Approach=null;
            target?.Mark(true);
        }
        if(target!=null)
        {
            drag.Approach=Approach(preview.BoundsPx,target.BoundsPx,previous,drag.Approach);
            preview.Reach(target,drag.Approach.Value);
        }
        return true;
    }

    MiniShell? FindJoin(MiniShell preview,PartGesture drag)
    {
        var dpi=VisualTreeHelper.GetDpi(preview);
        double unit=dpi.DpiScaleX*Scale;
        double best=double.MaxValue;
        MiniShell? result=null;
        foreach(var candidate in satellites.Values)
        {
            if(candidate==preview || candidate.Id==drag.Id || !candidate.IsVisible || candidate.Opacity==0)continue;
            var distance=PartDock.JoinDistance(preview.BoundsPx,candidate.BoundsPx)/unit;
            if(distance>(candidate==drag.Target?38:30) || distance>=best)continue;
            // Do not immediately swallow a cell just pulled from this group.
            if(candidate==drag.Origin && !candidate.BoundsPx.Contains(drag.Last))continue;
            if(candidate!=drag.Target && candidate!=drag.Origin && !ValidGroup(JoinRows(candidate.Id,drag.Id,
                JoinEdge.Top,candidate.BoundsPx,preview.Dock.Center)))continue;
            best=distance;result=candidate;
        }
        return result;
    }

    void CancelPull()
    {
        if(pull!=null)EndPart(pull.Start,true);
    }

    void EndPart(Point cursor,bool cancel=false)
    {
        if(pull is not {} drag || drag.Ending)return;
        if(!cancel)MovePart(cursor);
        drag.Ending=true;
        CompositionTarget.Rendering-=TrackPart;
        bool returning=IslandGap(cursor)<=12;
        if(drag.Source.IsMouseCaptured)drag.Source.ReleaseMouseCapture();
        pull=null;
        if(drag.Preview is {} shell)
        {
            if(shell!=drag.Origin)Tween(drag.Source,OpacityProperty,drag.OriginalOpacity,110);
            drag.Target?.Mark(false);
            if(satellites.TryGetValue(drag.Id,out var prior))prior.Opacity=1;
            if(cancel || (returning && drag.Origin==null) || (drag.Target!=null && drag.Target==drag.Origin))
            {
                if(shell!=drag.Origin)shell.Join();
                else if(S.Satellites.TryGetValue(drag.Id,out var at))
                {
                    shell.Settle(true);shell.Sync(at);
                }
            }
            else if(returning)
            {
                if(shell!=drag.Origin)shell.Join();
                ReturnPart(drag.Id);
            }
            else if(drag.Target is {} target && S.Satellites.TryGetValue(target.Id,out var anchor))
            {
                var edge=drag.Approach!.Value;
                string key=JoinRows(target.Id,drag.Id,edge,target.BoundsPx,shell.Dock.Center);
                var old=target.BoundsPx;
                anchor=target.JoinPosition(key,edge,anchor);
                RemoveMembers(key,shell);
                shell.Close();
                S.Satellites[key]=anchor;
                SaveParts();
                if(satellites.TryGetValue(key,out var combined))combined.Fuse(old,edge);
            }
            else
            {
                RemoveMembers(drag.Id,shell);
                satellites[drag.Id]=shell;
                S.Satellites[drag.Id]=PartPosition(shell.Anchor,shell.Dock);
                shell.Settle();
                SaveParts();
            }
        }
        if(!App.Checking && !closed && !cancel && !Island.IsMouseOver)CheckHoverExit(cursor);
    }

    void RefreshPart(string key)
    {
        foreach(var shell in satellites.Values)if(shell.Has(key))shell.Render();
    }

    void SyncSatellites()
    {
        if(closed || App.Checking && !proofArea.HasValue || !IsLoaded)return;
        if(hidden && pull!=null)CancelPull();
        foreach(var (id,at) in S.Satellites)
        {
            if(!ValidPart(at) || !ValidGroup(id) || pull?.Id==id || pull?.Origin?.Id==id)continue;
            if(!satellites.TryGetValue(id,out var part))
            {
                if(hidden || !IsVisible)continue;
                satellites.Add(id,part=new MiniShell(this,id));
            }
            part.Sync(at);
        }
    }

    void StopSatellites()
    {
        CancelPull();
        foreach(var part in satellites.Values.ToArray())part.Close();
        satellites.Clear();
    }

    (string glyph,string label,SolidColorBrush ink) ReadPart(string id)
    {
        if(IsPowerPart(id))return ReadPowerPart(id);
        switch(id)
        {
            case AudioPart:return(status.Silent?"\uE74F":"\uE767",status.Silent?"Выкл":status.Volume<0?"Звук":status.Volume+"%",Blue);
            case MusicPart:return(media.Playing?"\uE769":"\uE768",media.Active && media.Title.Length>0?media.Title:"Плеер",Pink);
            case TimerPart:return(Running?"\uE769":paused>0?"\uE768":"\uE916",TimerText,Amber);
            case WatchPart:return(stopwatch.IsRunning?"\uE769":"\uE768",WatchText,Gold);
            case WeatherPart:return(SkyGlyph.Text,Temperature.Text,weatherNow?.Day==true?Gold:Blue);
            case ChargePart:return("\uEBA0",status.Battery<0?"От сети":status.Battery+"%",Mint);
            case TransferPart:return("\uE896",steamNow!=null?"Steam "+Percent(steamNow):torrentNow!=null?
                "µTorrent "+TorrentText(torrentNow):$"{status.Download:F1} МБ/с",torrentNow!=null && steamNow==null?Mint:Blue);
            default:return ReadExtraPart(id);
        }
    }
}
