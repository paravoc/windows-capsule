using System.Windows;
using System.Windows.Media;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    // Virtual desktops can deliver WPF frames at irregular intervals. The
    // transition limits its step after a missed frame, so a wall-clock delay
    // is not a reliable way to sample a given phase or the settled layout.
    async Task WaitForReveal(double fraction=1)
    {
        while(revealing && revealTime<revealDuration*fraction)
        {
            Island.InvalidateVisual();
            await Task.Delay(12);
        }
        UpdateLayout();
    }

    async Task RevealProof(Action<bool,string> check, Action<string> snap)
    {
        // All coordinates are on a virtual work area outside the user's desktop.
        var area=new System.Drawing.Rectangle(-24000,-24000,2400,1440);
        S.AnchorX=S.AnchorY=.5;S.Animate=true;
        PlaceIn(area,false);
        Compact(true);UpdateLayout();
        Point Center()=>Island.PointToScreen(new Point(Island.ActualWidth/2,Island.ActualHeight/2));
        var center=Center();
        var initialSnow=snow.SnowTime;
        HoverAt(true,false);
        check(form==Form.Open && revealing && !pinned && gripArea.Contains(center),
            "Hover begins immediately and retains the original grip");
        check(PanelView.RenderTransformOrigin==new Point(.5,.5) && Capsule.RenderTransformOrigin==new Point(.5,.5),
            "Panel and clock scale around the same center");
        var sizes=new List<double>();
        var widths=new List<double>();
        bool snowContinuous=true;
        double drift=0;
        void Observe(object? sender,EventArgs e)
        {
            sizes.Add(Island.Height);
            widths.Add(Island.Width);
            snowContinuous&=snow.Playing && snow.SnowTime>=initialSnow;
            drift=Math.Max(drift,(Center()-center).Length);
        }
        async Task Record()
        {
            sizes.Clear();widths.Clear();
            CompositionTarget.Rendering+=Observe;
            try {await WaitForReveal();}finally{CompositionTarget.Rendering-=Observe;}
            Observe(null,EventArgs.Empty);
        }
        static bool SinglePeak(List<double> values)
        {
            int peak=values.IndexOf(values.Max());
            return values.Take(peak+1).SequenceEqual(values.Take(peak+1).Order()) &&
                values.Skip(peak).SequenceEqual(values.Skip(peak).OrderDescending());
        }
        static bool Settles(List<double> values,double target)
        {
            int peak=values.IndexOf(values.Max());
            int dip=values.IndexOf(values.Skip(peak).Min(),peak);
            return values[peak]/target is >1.019 and <1.031 &&
                values[dip]/target is >.989 and <.996 &&
                values.Skip(dip).Max()/target is >1.0003 and <1.003 &&
                values[^1]==target;
        }
        await Record();
        check(sizes.Any(h=>h>34 && h<352) && Settles(sizes,352) &&
            Settles(widths,424) && drift<3,
            $"Opening springs about its center and settles, peak {widths.Max():F1} x {sizes.Max():F1}");
        check(SpringMs<=330 && SpringSize(34,352,true,1d/320)>34 &&
            SpringSize(352,352,true,.3)==352 &&
            Enumerable.Range(0,321).All(ms=>Math.Abs(SpringSize(350,352,true,ms/320d)-351)<=1.09),
            "Immediate opening and proportionate rebound on short reversals");
        check(!revealing && PanelView.IsVisible && PanelView.Opacity==1 && PanelView.CacheMode==null &&
            !Capsule.IsVisible && Island.Height==352,"Settled panel releases its temporary cache");
        check(snowContinuous && snow.SnowTime>initialSnow && snow.RenderSize==Crop.RenderSize &&
            !snow.IsHitTestVisible && Crop.Children[0]==shade && Crop.Children[1]==snow &&
            shade.Opacity==1 && snow.Opacity==1,"Snow keeps falling above the opaque backdrop and below the panel");
        Pin(true);LeaveIsland();
        check(form==Form.Open && !revealing,"Pinned panel stays open on pointer exit");
        Pin(false);LeaveIsland();
        check(form==Form.Compact && revealing && !PanelView.IsHitTestVisible,"Pointer exit starts closing immediately");
        await Record();
        check(sizes.Min() is >33 and <33.9 && widths.Min() is >116 and <119 &&
            SinglePeak(sizes.Select(v=>-v).ToList()) && SinglePeak(widths.Select(v=>-v).ToList()) &&
            Island.Height==34 && Island.Width==120 && snowContinuous && drift<3,
            "Single gentle compression on close, snow and center remain stable");
        HoverAt(true,false);await WaitForReveal();LeaveIsland();
        await WaitForReveal(.35);
        var height=Island.Height;
        var width=Island.Width;
        var zoom=PanelView.RenderTransform.Value.M11;
        var opacity=PanelView.Opacity;
        HoverAt(true,false);
        check(height>34 && height<352 && form==Form.Open && height==Island.Height && width==Island.Width &&
            zoom==PanelView.RenderTransform.Value.M11 && opacity==PanelView.Opacity,
            "Reversal preserves size, scale and opacity");
        await WaitForReveal(.25);LeaveIsland();
        await WaitForReveal();
        check(!revealing && !PanelView.IsVisible && Capsule.IsVisible && Capsule.Opacity==1 &&
            Island.Height==34 && (Center()-center).Length<3,"Rapid reversal returns to the original center");
        blockHover=true;HoverAt(true,false);
        check(form==Form.Compact,"Manual collapse suppresses accidental re-entry");
        blockHover=false;HoverAt(false,true);
        check(form==Form.Compact,"Watch reading remains directly clickable");
        S.AnchorY=0;S.Magnetic=true;PlaceIn(area,false);UpdateLayout();
        // Layout rounding can put two centred sizes on opposite sides of a
        // half-pixel. Check each screen coordinate against the actual edge.
        bool AtTop(Point p)=>Math.Abs(p.Y-area.Top)<=1;
        var top=Island.PointToScreen(new Point());
        var seamCursor=new Point(top.X+3,area.Top+1);
        HoverAt(true,false);await WaitForReveal(.36);
        check(AtTop(top) && AtTop(Island.PointToScreen(new Point())) && Math.Abs(Center().X-center.X)<2,
            "Docked island expands symmetrically along the top edge");
        CheckHoverExit(seamCursor);
        await WaitForReveal();
        CheckHoverExit(seamCursor);
        check(form==Form.Open && !revealing && AtTop(Island.PointToScreen(new Point())) &&
            Island.CornerRadius.TopLeft==0 && Island.CornerRadius.TopRight==0 && Island.CornerRadius.BottomLeft>0,
            "The flat top grip stays hovered throughout expansion and preserves the rounded bottom");
        CheckHoverExit(new Point(area.Left+3,area.Top+1));
        check(form==Form.Compact && revealing,"Leaving the top grip still closes the unpinned panel");
        await WaitForReveal();
        foreach(int size in new[]{0,2})
        {
            S.Scale=size;Compact(true);UpdateLayout();
            var before=Island.PointToScreen(new Point());
            HoverAt(true,false);await Record();
            var after=Island.PointToScreen(new Point());
            check(sizes.Max()/Scale is >359 and <363 && !revealing &&
                AtTop(before) && AtTop(after) && snow.RenderSize==Crop.RenderSize,
                $"Scaled opening stays at the top edge with snow, scale {size}, peak {sizes.Max()/Scale:F2}, offsets {before.Y-area.Top:F1} and {after.Y-area.Top:F1}");
            LeaveIsland();await Record();
            check(sizes.Min()/Scale is >33 and <33.9 && !revealing && snowContinuous &&
                Math.Abs(Island.ActualHeight-34*Scale)<1 && Math.Abs(Island.ActualWidth-120*Scale)<1,
                "Scaled rebound settles on the original strip, scale "+size);
        }
        S.Scale=1;Compact(true);
        S.AnchorY=-1;S.Bottom=false;PlaceIn(area,false);UpdateLayout();
        check(sideY==-1 && AtTop(Island.PointToScreen(new Point())) && Island.CornerRadius.TopLeft==0,
            "Legacy upper placement uses the same flush top edge");
        S.Animate=false;
        HoverAt(true,false);LeaveIsland();
        check(form==Form.Compact && !revealing && Island.Height==34 && Capsule.Opacity==1 && !snow.Playing,
            "Reduced motion opens and closes synchronously");
        S.Animate=true;
        await VerifySideDock(area, check, snap);
    }

    async Task VerifySideDock(System.Drawing.Rectangle area, Action<bool,string> check, Action<string> snap)
    {
        S.VerticalDock = true;
        foreach (var edge in new[] { (X: 0d, Y: .5d), (X: 1d, Y: .5d), (X: 0d, Y: 0d), (X: 1d, Y: 1d) })
        {
            S.AnchorX = edge.X;
            S.AnchorY = edge.Y;
            PlaceIn(area, false);
            Compact(true);
            UpdateLayout();
            bool anchored = OnEdge();
            check(anchored && SideCapsule.IsVisible && Island.ActualHeight > Island.ActualWidth && !Capsule.IsVisible,
                $"Vertical capsule at ({edge.X}, {edge.Y})");
            if (edge.X==1 && edge.Y==.5) snap("vertical-edge");
            HoverAt(true, false);
            await WaitForReveal(.48);
            anchored &= OnEdge();
            await WaitForReveal(.7);
            anchored &= OnEdge();
            await WaitForReveal();
            check(anchored && OnEdge() && PanelView.IsVisible && Island.ActualWidth > Island.ActualHeight,
                $"Expanded panel grows inward from ({edge.X}, {edge.Y})");
            LeaveIsland();
            await WaitForReveal();
            check(SideCapsule.IsVisible && OnEdge() && !PanelView.IsVisible, $"Returns to vertical at ({edge.X}, {edge.Y})");
            Toast("Windows", "Системное уведомление", "Баннер остаётся читаемым", "\uEA8F");
            await Task.Delay(390);
            check(Notice.IsVisible && OnEdge() && Island.ActualWidth > Island.ActualHeight,
                $"Incoming toast stays horizontal at ({edge.X}, {edge.Y})");
            if (edge.X==1 && edge.Y==.5) snap("vertical-edge-toast");
            ClearToast();
            await Task.Delay(390);
            check(SideCapsule.IsVisible && OnEdge(), $"Returning from a toast preserves the dock at ({edge.X}, {edge.Y})");

            bool OnEdge()
            {
                var location=Island.PointToScreen(new Point(edge.X==0?0:Island.ActualWidth, Island.ActualHeight*edge.Y));
                double target=edge.X==0?area.Left:area.Right;
                bool vertical=edge.Y==.5 || Math.Abs(location.Y-(edge.Y==0?area.Top:area.Bottom))<=2;
                return Math.Abs(location.X-target)<=2 && vertical;
            }
        }
        S.AnchorY=.5;S.AnchorX=1;PlaceIn(area,false);
        S.TelegramAlerts=true;
        ApplyCapture(DynamicIsland.Core.CaptureStatus.Empty with{Mic=true,Microphones=["Тест микрофона"]});
        ReceiveNotification(new DynamicIsland.Core.ToastInfo
        {
            App="Telegram", Telegram=true, Redacted=true, NotificationId=42, Created=DateTimeOffset.Now
        });
        await Task.Delay(390);
        check(Notice.IsVisible && NoticeMic.IsVisible,"A Telegram banner preserves the microphone indicator on the side");
        ClearToast();
        await Task.Delay(390);
        check(SideCapsule.IsVisible && SideMic.IsVisible && SideTelegram.IsVisible && TelegramCount.Text=="1",
            "The side capsule keeps both the microphone and the Telegram unread count");
        snap("vertical-edge-active");
        S.TelegramAlerts=false;ForgetTelegram();ApplyCapture(DynamicIsland.Core.CaptureStatus.Empty);
        S.AnchorY=.5;S.AnchorX=.5;PlaceIn(area,false);Compact(true);
    }
}
