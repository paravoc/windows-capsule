using DynamicIsland.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    const int PinInterval=6000, ManualInterval=12000;
    readonly DispatcherTimer pinBeat=Every(PinInterval);
    IslandNote[] pins=[];
    int pinIndex,wheelRemainder;
    double pinTextWidth;
    IslandNote? compactNote=>pins.Length==0?null:pins[pinIndex];
    bool CanBrowsePins=>pins.Length>1 && lastMode=="note" && form==Form.Compact &&
        !Miniature && !hidden && !closed && !origin.HasValue;

    void RefreshPins(IslandNote[] visible)
    {
        var next=NoteBook.Pinned(S,visible);
        if(!next.SequenceEqual(pins))
        {
            // A new pin leads. When removing a different pin, keep the current title.
            int current=compactNote==null ? -1 : Array.IndexOf(next,compactNote);
            pinIndex=current>=0 && next.Length<=pins.Length && pins.Contains(next[0])?current:0;
            pins=next;
            wheelRemainder=0;
            pinBeat.Stop();
            pinBeat.Interval=TimeSpan.FromMilliseconds(PinInterval);
            EndPinSlide();
        }
        if(pins.Length==0)return;
        // Keep the clock and the pin still, even if one of the titles is very short.
        var measure=new TextBlock{FontFamily=FontFamily,FontSize=ActivityText.FontSize,FontWeight=ActivityText.FontWeight};
        pinTextWidth=55;
        foreach(var note in pins)
        {
            measure.Text=note.Title;
            measure.Measure(new Size(125,23));
            pinTextWidth=Math.Clamp(Math.Max(pinTextWidth,Math.Ceiling(measure.DesiredSize.Width)+2),55,125);
            if(pinTextWidth>=125)break;
        }
    }

    void InitPinCycle()
    {
        Island.PreviewMouseWheel+=BrowsePins;
        pinBeat.Tick+=(_,_)=>{
            pinBeat.Stop();
            pinBeat.Interval=TimeSpan.FromMilliseconds(PinInterval);
            if(CanBrowsePins && !Island.IsMouseOver)StepPin(1,false);
            SyncPinCycle();
        };
    }

    void SyncPinCycle()
    {
        if(!CanBrowsePins || Island.IsMouseOver)pinBeat.Stop();
        else if(!pinBeat.IsEnabled)pinBeat.Start();
    }

    void BrowsePins(object sender,MouseWheelEventArgs e)
    {
        if(!CanBrowsePins || e.Delta==0)return;
        e.Handled=true;
        pinBeat.Stop();
        pinBeat.Interval=TimeSpan.FromMilliseconds(ManualInterval);
        // Some touchpads send a single notch as a sequence of small wheel deltas.
        const int notch=120;
        wheelRemainder+=e.Delta;
        int steps=-wheelRemainder/notch;
        wheelRemainder%=notch;
        if(steps!=0)StepPin(steps,true);
        SyncPinCycle();
    }

    void StepPin(int steps,bool manual)
    {
        int next=((pinIndex+steps)%pins.Length+pins.Length)%pins.Length;
        if(next==pinIndex)return;
        pinIndex=next;
        var title=pins[next].Title;
        if(!Motion || title==ActivityText.Text)
        {
            EndPinSlide();
            ActivityText.Text=title;
            return;
        }

        // If a second notch interrupts the motion, start from the more visible line.
        var source=OutgoingTitle.Visibility==Visibility.Visible && OutgoingTitle.Opacity>ActivityText.Opacity
            ?OutgoingTitle:ActivityText;
        string previous=source.Text;
        double startY=source.RenderTransform.Value.OffsetY,opacity=source.Opacity;
        EndPinSlide();
        OutgoingTitle.Text=previous;
        OutgoingTitle.Visibility=Visibility.Visible;
        ActivityText.Text=title;
        double travel=Math.Sign(steps)*19;
        var span=TimeSpan.FromMilliseconds(manual?210:325);
        void Slide(TextBlock line,double from,double to,double alpha,double target)
        {
            var shift=new TranslateTransform();
            line.RenderTransform=shift;
            var ease=new CubicEase{EasingMode=EasingMode.EaseInOut};
            shift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(from,to,span){EasingFunction=ease});
            var fade=new DoubleAnimation(alpha,target,span){EasingFunction=ease};
            if(line==ActivityText)fade.Completed+=(_,_)=>EndPinSlide();
            line.BeginAnimation(OpacityProperty,fade);
        }
        Slide(OutgoingTitle,startY,-travel,opacity,0);
        Slide(ActivityText,travel,0,0,1);
    }

    void EndPinSlide()
    {
        if(OutgoingTitle.Visibility!=Visibility.Visible)return;
        OutgoingTitle.Visibility=Visibility.Collapsed;
        OutgoingTitle.Text="";
        foreach(var line in new[]{OutgoingTitle,ActivityText})
        {
            line.RenderTransform=Transform.Identity;
            line.BeginAnimation(OpacityProperty,null);
        }
    }
}
