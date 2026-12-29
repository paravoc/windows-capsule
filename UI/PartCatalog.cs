using DynamicIsland.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    const string HomePart="home", ClockPart="clock", CalendarPart="calendar", QuietPart="quiet",
        TotalsPart="totals", UsagePart="usage", ShelfPart="shelf", NotesPart="notes", NewNotePart="new-note",
        GamePart="game", PingPart="ping", DesignPart="design", SettingsPart="settings", BellPart="bell",
        TelegramPart="telegram", ToolsPart="tools", SnipPart="snip", CalculatorPart="calculator",
        ReminderPart="reminder", MicPart="mic", CameraPart="camera", SensorPart="sensors", PinPart="pin",
        NetworkPart="network", RamPart="ram", CpuPart="cpu", VpnPart="vpn", UpdatesPart="updates",
        LikesPart="likes", LikePart="like", ShufflePart="shuffle", PreviousPart="previous", NextPart="next",
        RepeatPart="repeat", PositionPart="position", ClipboardPart="clipboard", LayoutPart="layout",
        KeysPart="keys", AboutPart="about", NotePrefix="note.";

    // Keep saved keys independent of translated labels, button order and tab captions.
    // The catalog has its own initializer because Parts is built in a different partial file.
    static class PartCatalog
    {
        internal static readonly Dictionary<string,(string glyph,string title,double width,int page)> Items=new()
        {
            [HomePart]       = ("\uE80F","Главная",108,0),
            [ClockPart]      = ("\uE917","Часы",105,0),
            [CalendarPart]   = ("\uE787","Календарь",130,17),
            [QuietPart]      = ("\uE708","Не беспокоить",139,2),
            [TotalsPart]     = ("\uE9D9","Итоги дня",142,3),
            [UsagePart]      = ("\uE7F4","Текущее приложение",168,3),
            [ShelfPart]      = ("\uECA5","Полка",124,4),
            [NotesPart]      = ("\uE8A5","Заметки",131,5),
            [NewNotePart]    = ("\uE710","Новая заметка",146,5),
            [GamePart]       = ("\uE7FC","Игры и загрузки",158,6),
            [PingPart]       = ("\uE968","Пинг игры",118,31),
            [DesignPart]     = ("\uE912","Вид и движение",148,7),
            [SettingsPart]   = ("\uE713","Настройки",128,8),
            [BellPart]       = ("\uEA8F","Уведомления Windows",148,9),
            [TelegramPart]   = ("\uE724","Telegram",135,23),
            [ToolsPart]      = ("\uE8EF","Инструменты",136,12),
            [SnipPart]       = ("\uE7A8","Снимок области",149,0),
            [CalculatorPart] = ("\uE8EF","Калькулятор",135,0),
            [ReminderPart]   = ("\uE823","Напоминание",139,13),
            [MicPart]        = ("\uE720","Микрофон",157,10),
            [CameraPart]     = ("\uE722","Камера",151,10),
            [SensorPart]     = ("\uE720","Микрофон и камера",164,10),
            [PinPart]        = ("\uE718","Закрепить",133,0),
            [NetworkPart]    = ("\uE896","Скорость сети",148,6),
            [RamPart]        = ("\uE9D9","Оперативная память",120,6),
            [CpuPart]        = ("\uE950","Процессор",116,6),
            [VpnPart]        = ("\uE72E","Параметры VPN",124,0),
            [UpdatesPart]    = ("\uE72C","Обновления",137,22),
            [LikesPart]      = ("\uEB51","Избранное",149,11),
            [LikePart]       = ("\uEB51","В избранное",145,11),
            [ShufflePart]    = ("\uE8B1","Перемешать",139,0),
            [PreviousPart]   = ("\uE892","Предыдущий",138,0),
            [NextPart]       = ("\uE893","Следующий",132,0),
            [RepeatPart]     = ("\uE8EE","Повтор трека",139,0),
            [PositionPart]   = ("\uE8D6","Время трека",153,0),
            [ClipboardPart]  = ("\uE77F","Буфер обмена",144,21),
            [LayoutPart]     = ("\uE7F4","Экран и запуск",143,15),
            [KeysPart]       = ("\uE765","Горячие клавиши",156,16),
            [AboutPart]      = ("\uE946","О программе",135,19)
        };
        internal static readonly string[] Ids=[.. Items.Keys];
    }

    static string[] ExtraParts=>PartCatalog.Ids;
    static string ExtraTitle(string id)=>PartCatalog.Items.TryGetValue(id,out var part)?part.title:"Заметка";
    static double ExtraWidth(string id)=>PartCatalog.Items.TryGetValue(id,out var part)?part.width:168;

    static string NotePart(IslandNote note)=>NotePrefix+note.Id;
    static IslandNote? PartNote(string id)
    {
        if(!id.StartsWith(NotePrefix,StringComparison.Ordinal) || IsGroup(id))return null;
        var key=id[NotePrefix.Length..];
        return S.Notes.FirstOrDefault(note=>note.Id==key && !note.Archived);
    }
    static bool IsNotePart(string id)=>PartNote(id)!=null;

    // Use this at creation only. Rebuilding content or refreshing a label must
    // not attach another set of capture handlers to the same control.
    Button PullButton(Button button,string id)
    {
        PullFrom(button,id);
        return button;
    }

    void InitExtraPulls()
    {
        string[] tabs=[HomePart,TimerPart,QuietPart,TotalsPart,ShelfPart,NotesPart,GamePart,WeatherPart,SettingsPart];
        for(int i=0;i<tabs.Length;i++)
            if(tabs[i]!=TimerPart)PullFrom(icons[i],tabs[i]);

        PullFrom(idleBell,BellPart);
        PullFrom(idleTelegram,TelegramPart);
        PullFrom(BigTime,ClockPart);
        PullFrom(DateLine,CalendarPart);
        PullFrom(DownloadRate,NetworkPart);
        PullFrom(Ram,RamPart);
        PullFrom(VpnHome,VpnPart);
        PullFrom(UsageCard,UsagePart);
        PullFrom(SensorCard,SensorPart);
        PullFrom(micBtn,MicPart);
        PullFrom(camBtn,CameraPart);
        PullFrom(pinBtn,PinPart);
        PullFrom(AllNotes,NotesPart);
        PullFrom(AddHomeNote,NewNotePart);
        PullFrom(MediaNote,NotesPart);
        PullFrom(Elapsed,PositionPart);
        PullFrom(LengthText,PositionPart);
        PullFrom(likeBtn,LikePart);
    }

    (string glyph,string label,SolidColorBrush ink) ReadExtraPart(string id)
    {
        if(!PartCatalog.Items.TryGetValue(id,out var part))
        {
            var note=PartNote(id);
            return (note?.Pinned==true?"\uE718":"\uE8A5",note?.Title??"Заметки",Gold);
        }
        var (glyph,title,_,page)=part;
        string Owner(string[] apps,string fallback)=>S.ShowNames && apps.Length>0?ShortOwner(apps):fallback;
        switch(id)
        {
            case ClockPart:return(glyph,DateTime.Now.ToString("HH:mm:ss"),Blue);
            case CalendarPart:return(glyph,DateTime.Today.ToString("ddd, d MMM"),Pink);
            case QuietPart:return(glyph,Quiet?"До "+S.QuietUntil.ToString("HH:mm"):title,Quiet?Violet:Gray);
            case TotalsPart:return(glyph,S.TrackUsage?Short(S.Usage.Values.Sum()):title,Mint);
            case UsagePart:return(glyph,S.ShowNames?ProgramName.Text+" · "+ProgramTime.Text:ProgramTime.Text,Blue);
            case ShelfPart:return(glyph,$"{title} · {S.Programs.Count+App.FileTray.Items.Count}",Blue);
            case NotesPart:return(glyph,$"{title} · {S.Notes.Count(n=>!n.Archived && !string.IsNullOrWhiteSpace(n.Text))}",Gold);
            case GamePart:
                var fps=S.ShowGameFps && gameFps.HasValue?gameFps+" FPS":"";
                if(GameMilliseconds is int ms)return(glyph,(fps==""?"":fps+" · ")+ms+" мс",PingInk(ms));
                return(glyph,fps==""?title:fps,Mint);
            case PingPart:return GameMilliseconds is int ping?(glyph,ping+" мс",PingInk(ping)):(glyph,title,Gray);
            case BellPart:
                if(Quiet)return(glyph,"Тихо до "+S.QuietUntil.ToString("HH:mm"),Violet);
                if(!S.ShowNotifications)return(glyph,"Отключены",Gray);
                return App.Notifications.Available?(glyph,"Уведомления",Amber):(glyph,"Нет доступа",Gray);
            case TelegramPart:
                return(glyph,TelegramEnabled && telegram.Unseen>0?$"Telegram · {telegram.Unseen}":title,TelegramEnabled?TelegramBlue:Gray);
            case ReminderPart:return(glyph,S.Reminder is DateTime due?DueTime(due):title,Amber);
            case SensorPart when !status.Mic && !status.Camera:return(glyph,"Свободны",Gray);
            case SensorPart when !status.Mic:
            case CameraPart:return("\uE722",status.Camera?Owner(status.Capture.Cameras,"Камера активна"):"Свободна",status.Camera?Green:Gray);
            case SensorPart:
            case MicPart:
                bool muted=status.Mic?status.Capture.ActiveMuted==true:status.Muted;
                return(muted?"\uEC54":glyph,status.Mic?Owner(status.Capture.Microphones,"Используется"):
                    muted?"Заглушён":"Свободен",muted?Pink:status.Mic?MicTint:Gray);
            case PinPart:return(pinned?"\uE77A":glyph,pinned?"Открепить":title,pinned?Gold:Gray);
            case NetworkPart:return(glyph,$"{status.Download:F1} МБ/с",Mint);
            case RamPart:return(glyph,$"ОЗУ {status.Ram}%",Violet);
            case CpuPart:return(glyph,status.Cpu<0?"ЦП …":$"ЦП {status.Cpu}%",Blue);
            case VpnPart:return(glyph,status.Vpn?"VPN вкл.":"VPN выкл.",status.Vpn?Mint:Gray);
            case UpdatesPart:return(glyph,updater.Prepared?"Обновить":updater.Busy?"Проверяю…":title,updater.Prepared?Mint:Blue);
            case LikesPart:return(glyph,$"{title} · {S.Likes.Count}",Pink);
            case LikePart:
                var liked=media.Active && S.Likes.Contains(media.Title+" · "+media.Artist);
                return(glyph,!media.Active?"Избранное":liked?"Убрать трек":title,liked?Pink:Gray);
            case PositionPart:return(glyph,media.Active?Elapsed.Text+" / "+LengthText.Text:title,Pink);
            case PreviousPart or NextPart or ShufflePart or RepeatPart:return(glyph,title,media.Active?Pink:Gray);
            default:return(glyph,title,page<TabColors.Length?TabColors[page]:Blue);
        }
    }

    static SolidColorBrush PingInk(int ms)=>ms<=50?Mint:ms<=100?Gold:Pink;

    void UseExtraPart(string id)
    {
        if(!PartCatalog.Items.TryGetValue(id,out var part))
        {
            if(PartNote(id) is {} note)OpenNote(note);
            return;
        }
        switch(id)
        {
            case NewNotePart:OpenNote(new IslandNote());return;
            case CalendarPart:calendarDate=DateTime.Today;break;
            case TelegramPart:OpenTelegram();return;
            case PinPart:if(form==Form.Open)Pin(!pinned);else Expand(true);return;
            case SnipPart:Snip();return;
            case CalculatorPart:Launch("calculator:");return;
            case VpnPart:Launch("ms-settings:network-vpn");return;
            case LikePart when media.Active:Like();return;
            case ShufflePart when media.Active:Send("shuffle");return;
            case PreviousPart when media.Active:Send("back");return;
            case NextPart when media.Active:Send("next");return;
            case RepeatPart when media.Active:Send("repeat");return;
        }
        Expand(true,part.page);
    }
}
