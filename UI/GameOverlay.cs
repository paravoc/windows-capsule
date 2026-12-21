using System.Runtime.InteropServices;
using DynamicIsland.Core;

namespace DynamicIsland.UI;

// A borderless game may put several windows, including its black bars, in the
// topmost band ahead of the island. Only change our own position in that band.
internal static class GameOverlay
{
    delegate bool VisitWindow(nint hwnd,nint param);
    [DllImport("user32")] static extern bool EnumWindows(VisitWindow visit,nint param);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint hwnd,out uint pid);
    [DllImport("user32")] static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32")] static extern bool SetWindowPos(nint hwnd,nint after,int x,int y,int w,int h,uint flags);

    internal static bool CoveredBy(nint island,uint game)
    {
        bool above=false;
        EnumWindows((window,_)=>{
            if(window==island)return false;
            GetWindowThreadProcessId(window,out uint pid);
            if(pid!=game || !IsWindowVisible(window))return true;
            above=true;
            return false;
        },0);
        return above;
    }

    internal static void EnsureAbove(nint island,uint game)
    {
        if(island==0 || game==0 || !CoveredBy(island,game) || LiveStatus.ForegroundPid()!=game)return;
        const uint noSize=1,noMove=2,noActivate=0x10,noOwnerZOrder=0x200;
        SetWindowPos(island,-1,0,0,0,0,noSize|noMove|noActivate|noOwnerZOrder);
    }
}
