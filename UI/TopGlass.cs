using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static System.Windows.Visibility;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    readonly Border shade=new(){Background=Brushes.Black,IsHitTestVisible=false};
    readonly LensFace lens=new();
    internal bool GameGlass=>status.GamePid!=0 && S.GlassInGames;
    internal bool GlassEnabled=>status.GamePid==0?S.Glass:S.GlassInGames;
    internal int GlassLevel=>Math.Clamp(S.GlassLevel,0,2);
    (bool enabled,bool game,int level)? material;
    int glassReturn=7;

    void UpdateGlass()
    {
        var next=(enabled:GlassEnabled,game:GameGlass,level:GlassLevel);
        if(material is {} old && old==next)return;
        bool wasGame=material?.game??false;
        material=next;
        Crop.Background=next.enabled?GlassSurface.Base(next.level):Brushes.Black;
        Strip.Effect=SideStrip.Effect=next.enabled?GlassSurface.Ink:null;
        SetBackdrop(form==Form.Compact?0:1);
        RefreshMiniGlass();
        if(wasGame!=next.game)SyncMusicFrames();
    }

    // Keep the entire panel solid before the first row starts fading in.
    // This veil is behind both weather and controls, inside the existing clip.
    bool foldingShade;
    void SetBackdrop(double cover,bool fold=false)
    {
        double weather=GlassEnabled?GlassSurface.Weather(GlassLevel):1;
        double depth=GlassEnabled?cover:0;
        double sky=weather+(1-weather)*cover;
        double surface=GlassEnabled?1-cover:0;
        AlbumWash.Visibility=GameGlass || GlassEnabled && cover<1?Collapsed:Visible;
        if(fold && Motion)
        {
            foldingShade=true;
            Tween(shade,OpacityProperty,depth,FoldMs);
            Tween(snow,OpacityProperty,sky,FoldMs);
            Tween(lens,OpacityProperty,surface,FoldMs);
            return;
        }
        if(foldingShade)
        {
            foldingShade=false;
            shade.BeginAnimation(OpacityProperty,null);
            snow.BeginAnimation(OpacityProperty,null);
            lens.BeginAnimation(OpacityProperty,null);
        }
        shade.Opacity=depth;
        snow.Opacity=sky;
        lens.Opacity=surface;
    }

    void SetGameGlass(bool value)
    {
        S.GlassInGames=value;
        DisplaySnow();
        Compact();
    }

    Button GlassButton(int origin)
    {
        var b=B("Стекло  ›",()=>{glassReturn=origin;Page(33);},origin==6?73:104,"Настроить плотность стекла");
        b.Foreground=S.Tint?Mint:Brushes.White;
        b.Height=26;
        return b;
    }

    static ImageBrush GlassBackdrop()
    {
        var photo=new BitmapImage();
        photo.BeginInit();
        photo.CacheOption=BitmapCacheOption.OnLoad;
        photo.DecodePixelWidth=780;
        photo.UriSource=new Uri("pack://application:,,,/assets/coast.png");
        photo.EndInit();photo.Freeze();
        var backdrop=new ImageBrush(photo){Stretch=Stretch.UniformToFill};
        backdrop.Freeze();
        return backdrop;
    }

    void GlassPage(StackPanel panel)
    {
        var c=panel.Children;
        c.Add(Pair(T("Стекло",17,true),B("‹  Назад",()=>Page(glassReturn),88)));
        var sample=new Grid{Width=218,Height=36,Clip=new RectangleGeometry(new Rect(0,0,218,36),18,18),
            VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
        var face=new LensFace();
        sample.Children.Add(face);
        var digits=Row(T("15:39",14,true),T("    │    ",11,false,Gray),T("144 FPS",14,true,Mint),T("    37 мс",11,true,Mint));
        sample.Children.Add(digits);
        c.Add(new Border{Background=GlassBackdrop(),Height=72,CornerRadius=new(15),Margin=new(0,3,0,4),
            Child=sample,ToolTip="Пример островка поверх игры"});
        var choices=Row();
        var selected=Paint("#15403D");
        void Preview()
        {
            bool preview=S.GlassInGames || S.Glass;
            sample.Background=preview?GlassSurface.Base(GlassLevel):Brushes.Black;
            digits.Effect=preview?GlassSurface.Ink:null;
            face.Visibility=preview?Visible:Collapsed;
            for(int i=0;i<choices.Children.Count;i++)
            {
                var button=(Button)choices.Children[i];
                if(i==GlassLevel)
                {
                    button.Background=S.Tint?selected:Brushes.White;
                    button.Foreground=S.Tint?Mint:Brushes.Black;
                }
                else
                {
                    button.ClearValue(BackgroundProperty);
                    button.ClearValue(ForegroundProperty);
                }
            }
        }
        foreach(var (label,index) in new[]{("Лёгкое",0),("Среднее",1),("Тёмное",2)})
            choices.Children.Add(B(label,()=>{S.GlassLevel=index;UpdateGlass();Preview();Change();},119));
        c.Add(choices);
        c.Add(Switch("Стекло на рабочем столе",S.Glass,v=>{S.Glass=v;DisplaySnow();Preview();}));
        c.Add(Switch("Стекло в играх",S.GlassInGames,v=>{SetGameGlass(v);Preview();}));
        var hint=T("Прозрачность действует только на свёрнутый островок. В играх анимации погоды и музыки приостанавливаются.",11.5,false,Gray);
        hint.TextWrapping=TextWrapping.Wrap;
        hint.Margin=new(5,3,5,0);
        c.Add(hint);
        Preview();
    }
}
