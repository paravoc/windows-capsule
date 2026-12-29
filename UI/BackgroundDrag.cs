using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    void InitBackgroundDrag()
    {
        // Let controls and detachable parts claim the press first. A ScrollViewer
        // may mark a press handled even on empty space between its children.
        Island.AddHandler(Mouse.MouseDownEvent,new MouseButtonEventHandler((_,e)=>{
            if(e.ChangedButton!=MouseButton.Left || origin.HasValue || moving || pull!=null ||
                Mouse.Captured!=null || !BackgroundGrip(e.OriginalSource))return;
            StartDrag(Island,e);
        }),true);
        Island.QueryCursor+=(_,e)=>{
            if(!moving && !BackgroundGrip(e.OriginalSource))return;
            e.Cursor=Cursors.SizeAll;
            e.Handled=true;
        };
    }

    bool BackgroundGrip(object? hit)
    {
        if(form!=Form.Open || S.Locked || closed || hidden)return false;
        // Hit testing usually returns a glyph, border or template child rather
        // than the button, slider, text editor or widget which owns the gesture.
        for(var node=hit as DependencyObject;node!=null;node=node switch
        {
            Visual => VisualTreeHelper.GetParent(node),
            ContentElement c => ContentOperations.GetParent(c) ?? (c as FrameworkContentElement)?.Parent,
            _ => null
        })
        {
            if(node==Island)return true;
            if(node is ButtonBase or TextBoxBase or PasswordBox or RangeBase or Thumb or Selector
                or Hyperlink or MinuteDial or TimerDrum)return false;
            // PullFrom, file rows, links and the player timeline use a hand.
            if(node is FrameworkElement element && element.Cursor==Cursors.Hand)return false;
        }
        return false;
    }

    async Task BackgroundDragChecks(Action<bool,string> check)
    {
        Compact(true);
        check(!BackgroundGrip(Time),"Compact mode retains its own click and drag targets");
        Expand(true);await WaitForReveal();
        bool At(double x,double y)=>BackgroundGrip(Island.InputHitTest(new Point(x*Scale,y*Scale)));
        check(At(7,128) && At(416,200) && At(212,346) && BackgroundGrip(HeaderHandle) &&
            BackgroundGrip(ClockHandle) && BackgroundGrip(PlayerCard),"Both sides, bottom, header and bare card are grips");
        check(!BackgroundGrip(BigTime) && !BackgroundGrip(Temperature) && !BackgroundGrip(ProgramName)
            && !BackgroundGrip(NotesGlyph) && !BackgroundGrip(Fill) && !BackgroundGrip(Footer),
            "Nested widget labels, player timeline and footer keep their actions");
        S.Locked=true;
        check(!At(7,128) && !BackgroundGrip(HeaderHandle),"Position lock covers the whole panel");
        S.Locked=false;
        Page(7);UpdateLayout();
        var scroll=(ScrollViewer)Pages.Content;
        var title=(TextBlock)((Grid)((StackPanel)scroll.Content).Children[0]).Children[0];
        var cursor=new QueryCursorEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.QueryCursorEvent};
        title.RaiseEvent(cursor);
        check(BackgroundGrip(scroll) && BackgroundGrip(title) && cursor.Cursor==Cursors.SizeAll,
            "Scrolled page heading offers the same grip and move cursor");
        static IEnumerable<DependencyObject> Controls(DependencyObject parent)
        {
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
            {
                var child=VisualTreeHelper.GetChild(parent,i);
                yield return child;
                foreach(var nested in Controls(child))yield return nested;
            }
        }
        var nodes=Controls(scroll).ToArray();
        check(!BackgroundGrip(nodes.OfType<CheckBox>().First()) && !BackgroundGrip(nodes.OfType<ScrollBar>().First()),
            "Settings toggles and scroll bars keep their input");
        Page(10);UpdateLayout();
        check(!BackgroundGrip(Controls(Pages).OfType<Slider>().Single()),"Volume slider keeps its input");
        Page(1);UpdateLayout();
        check(!BackgroundGrip(timerDial) && !BackgroundGrip(minuteDrum) && !BackgroundGrip(secondDrum),
            "Timer dial and drums keep their input");
        Page(5);UpdateLayout();
        check(searchNotes!=null && !BackgroundGrip(searchNotes),"The note search field still selects text");
        Page(0);ClosePanel();await WaitForReveal();
    }
}
