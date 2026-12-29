using DynamicIsland.Core;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using static System.Windows.Visibility;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    Window? pickPing;
    uint hudPid;
    int? hudPing;
    bool hudBusy;
    long nextHud;
    int hudGeneration;
    int? GameMilliseconds => !S.ShowGamePing || status.GamePid==0 ? null :
        status.ReportedPing ?? (status.GamePid==hudPid ? hudPing : null);

    void ClearHud()
    {
        hudPid=0;hudPing=null;nextHud=0;hudGeneration++;
    }

    async void ReadHud(Readout sample)
    {
        if(hudPid!=0 && (hudPid!=sample.GamePid || !S.ShowGamePing || sample.ReportedPing.HasValue || sample.Program=="Перерыв"))ClearHud();
        if(!S.ShowGamePing || closed || App.Checking || sample.GamePid==0 || sample.ReportedPing.HasValue ||
           hudBusy || pickPing!=null || Environment.TickCount64<nextHud ||
           !S.PingAreas.TryGetValue(sample.Program,out var area) || !GamePing.Valid(area))return;
        hudPid=sample.GamePid;
        int generation=hudGeneration;
        hudBusy=true;
        nextHud=Environment.TickCount64+1100;
        int? result=null;
        try {result=await Task.Run(()=>GameHud.Sample(sample.GamePid,area));}
        catch(Exception) { /* A protected or resizing surface can be unreadable. */ }
        finally {hudBusy=false;}
        if(closed || generation!=hudGeneration || !S.ShowGamePing || status.GamePid!=sample.GamePid)return;
        hudPing=LiveStatus.ForegroundPid()==hudPid?result:null;
        Compact();
    }

    bool PaintPing(bool visible,bool fps)
    {
        int ms=GameMilliseconds??0;
        bool show=visible && ms>0;
        PingLabel.Visibility=SidePing.Visibility=show?Visible:Collapsed;
        if(!show)return false;
        PingLabel.Margin=new(fps?7:0,1,0,0);
        PingLabel.Foreground=SidePing.Foreground=!S.Tint?Brushes.White:ms<=50?Mint:ms<=100?Gold:Paint("#FF676E");
        PingLabel.Text=SidePing.Text=ms+" мс";
        PingLabel.ToolTip=SidePing.ToolTip=status.ReportedPing!=null?"Пинг из заголовка игры":"Пинг с экрана игры";
        return true;
    }

    void PingPage(StackPanel panel)
    {
        var c=panel.Children;
        c.Add(Pair(T("Пинг игры",17,true),B("←  К игре",()=>Page(6),98)));
        c.Add(Switch("Показывать пинг",S.ShowGamePing,v=>{S.ShowGamePing=v;ClearHud();Compact();}));
        c.Add(Row(T("до 50 мс",12,true,Mint),T("     51–100 мс",12,true,Gold),T("     более 100 мс",12,true,Paint("#FF676E"))));
        var instructions=T("Если в заголовке игры есть пинг, он появится сам. Иначе включи сетевую статистику в игре, нажми Ctrl + Alt + P и обведи только цифры пинга.",12);
        instructions.TextWrapping=TextWrapping.Wrap;
        c.Add(Box(instructions,72));
        var hint=T(!App.Checking && !keys.ContainsKey('P')?"Ctrl + Alt + P занято другим приложением.":
            "Windows читает выделенный участок только в активной игре. Снимки не сохраняются. Чтобы сменить область, выдели её заново.",11.5,false,Gray);
        hint.Margin=new(5,4,5,5);hint.TextWrapping=TextWrapping.Wrap;c.Add(hint);
        foreach(string game in S.PingAreas.Keys.ToArray())
            c.Add(Box(Pair(T(game,13,true),B("Убрать область",()=>{
                S.PingAreas.Remove(game);ClearHud();Change();Page(31);
            },119)),36));
    }

    [DllImport("user32.dll",EntryPoint="SetWindowPos")]
    static extern bool PositionWindow(nint window,nint above,int x,int y,int width,int height,uint flags);

    void SelectPing()
    {
        if(closed || pickPing!=null || App.Checking)return;
        uint pid=status.GamePid;
        var game=status.Program;
        var bounds=GameHud.Client(pid);
        if(pid==0 || bounds.IsEmpty || game is "" or "Перерыв")
        {
            Toast("Пинг","Сначала открой игру","Если игра не распознана, нажми Ctrl + Alt + F",important:true);
            return;
        }
        if(!GameHud.Available)
        {
            Toast("Пинг","Распознавание Windows недоступно","Проверь языковые компоненты Windows",important:true);
            return;
        }
        ClearHud();
        var layer=new Canvas{Background=Paint("#36000000"),Cursor=Cursors.Cross};
        var guide=Box(T("Обведи только цифры пинга   ·   Esc — отмена",14,true),38,15);
        var shape=new Border{BorderBrush=Mint,BorderThickness=new(2),CornerRadius=new(4),Background=Paint("#243BEA98"),Visibility=Collapsed};
        layer.Children.Add(guide);layer.Children.Add(shape);
        var picker=pickPing=new Window{Topmost=true,ShowInTaskbar=false,AllowsTransparency=true,Background=Brushes.Transparent,
            ResizeMode=ResizeMode.NoResize,WindowStyle=WindowStyle.None,WindowStartupLocation=WindowStartupLocation.Manual,
            Width=1,Height=1,Content=layer,Title="Прилив · область пинга"};
        void Position()
        {
            PositionWindow(new WindowInteropHelper(picker).Handle,-1,bounds.Left,bounds.Top,bounds.Width,bounds.Height,0x0040);
            Canvas.SetLeft(guide,Math.Max(0,layer.ActualWidth/2-170));Canvas.SetTop(guide,layer.ActualHeight*.45);
        }
        picker.Loaded+=(_,_)=>{Position();picker.Dispatcher.BeginInvoke(()=>{if(picker.IsVisible)Position();});};
        picker.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)picker.Close();};
        picker.Closed+=(_,_)=>pickPing=null;
        picker.Deactivated+=(_,_)=>{if(picker.IsVisible)picker.Close();};
        layer.MouseRightButtonUp+=(_,_)=>picker.Close();
        Point start=default;
        layer.MouseLeftButtonDown+=(_,e)=>{
            start=e.GetPosition(layer);layer.CaptureMouse();guide.Visibility=Collapsed;
        };
        Rect Selection(MouseEventArgs e)
        {
            var p=e.GetPosition(layer);
            return new(start,new Point(Math.Clamp(p.X,0,layer.ActualWidth),Math.Clamp(p.Y,0,layer.ActualHeight)));
        }
        layer.MouseMove+=(_,e)=>{
            if(!layer.IsMouseCaptured)return;
            var box=Selection(e);
            shape.Visibility=Visible;shape.Width=box.Width;shape.Height=box.Height;
            Canvas.SetLeft(shape,box.Left);Canvas.SetTop(shape,box.Top);
        };
        layer.MouseLeftButtonUp+=(_,e)=>{
            if(!layer.IsMouseCaptured)return;
            var box=Selection(e);
            double w=layer.ActualWidth,h=layer.ActualHeight;
            double[] area=[box.Left/w,box.Top/h,box.Width/w,box.Height/h];
            layer.ReleaseMouseCapture();picker.Close();
            if(GameHud.Region(bounds,area).IsEmpty)
            {
                Toast("Пинг","Выдели небольшую область с цифрами","Повтори Ctrl + Alt + P",important:true);return;
            }
            S.PingAreas[game]=area;S.ShowGamePing=true;ClearHud();Change();
            Toast("Пинг","Область сохранена",game+"   ·   изменить в разделе «Игра»",important:true);
        };
        picker.Show();picker.Activate();
    }
}
