using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

namespace DynamicIsland.Core;

// Only the Basilisk V3 X HyperSpeed receiver, only its battery GET feature.
// The first byte is the report ID required by the Windows HID API.
internal static class BasiliskPower
{
    const ushort Vendor=0x1532,Product=0x00B9;
    const int Length=91;
    static readonly Guid Hid=new("4D1E55B2-F16F-11CF-88CB-001111000030");

    [DllImport("cfgmgr32",CharSet=CharSet.Unicode)]
    static extern uint CM_Get_Device_Interface_List_SizeW(out int length,in Guid type,string? deviceId,uint flags);
    [DllImport("cfgmgr32",CharSet=CharSet.Unicode)]
    static extern uint CM_Get_Device_Interface_ListW(in Guid type,string? deviceId,[Out] char[] paths,int length,uint flags);
    [DllImport("kernel32",CharSet=CharSet.Unicode)]
    static extern SafeFileHandle CreateFileW(string path,int access,int share,nint security,int mode,int flags,nint template);
    [StructLayout(LayoutKind.Sequential)] struct Attributes{internal int Size;internal ushort Vid,Pid,Version;}
    [DllImport("hid.dll")] static extern bool HidD_GetAttributes(SafeFileHandle h,ref Attributes attributes);
    [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h,out nint data);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(nint data);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(nint data,[Out] ushort[] caps);
    [DllImport("hid.dll")] static extern bool HidD_SetFeature(SafeFileHandle h,byte[] buffer,int length);
    [DllImport("hid.dll")] static extern bool HidD_GetFeature(SafeFileHandle h,[In,Out] byte[] buffer,int length);

    static IEnumerable<string> Paths()
    {
        if(CM_Get_Device_Interface_List_SizeW(out int n,in Hid,null,0)!=0 || n<2)yield break;
        var list=new char[n];
        if(CM_Get_Device_Interface_ListW(in Hid,null,list,n,0)!=0)yield break;
        foreach(var path in new string(list).Split('\0',StringSplitOptions.RemoveEmptyEntries))
            if(path.StartsWith(@"\\?\HID#VID_1532&PID_00B9&MI_00#",StringComparison.OrdinalIgnoreCase))yield return path;
    }

    static SafeFileHandle Open(string path)=>CreateFileW(path,0,3,0,3,0,0);
    static ushort[]? Features(SafeFileHandle h)
    {
        if(h.IsInvalid)return null;
        var a=new Attributes{Size=Marshal.SizeOf<Attributes>()};
        if(!HidD_GetAttributes(h,ref a) || a.Vid!=Vendor || a.Pid!=Product || !HidD_GetPreparsedData(h,out nint data))
            return null;
        try
        {
            var caps=new ushort[32];
            return HidP_GetCaps(data,caps)==0x110000?caps:null;
        }
        finally {HidD_FreePreparsedData(data);}
    }

    static async Task<byte[]?> BatteryResponse(SafeFileHandle h,CancellationToken token)
    {
        if(Features(h) is not [2,1,_,_,Length,..])return null;
        var buffer=new byte[Length];
        buffer[2]=0x1F;
        buffer[6]=2;
        buffer[7]=7;
        buffer[8]=0x80;
        buffer[89]=2^7^0x80;
        token.ThrowIfCancellationRequested();
        if(!HidD_SetFeature(h,buffer,Length))return null;
        for(int i=0;i<2;i++)
        {
            await Task.Delay(32,token);
            Array.Clear(buffer);
            if(!HidD_GetFeature(h,buffer,Length))return null;
            if(buffer[1] is not (1 or 4))break;
        }
        return buffer;
    }

    internal static int? Decode(byte[]? report)
    {
        if(report is not {Length:Length} || report is not [0,2,0x1F,0,0,0,2,7,0x80,0,..])return null;
        byte checksum=0;
        foreach(byte b in report.AsSpan(3,86))checksum^=b;
        if(report[89]!=checksum || report[90]!=0)return null;
        return (int)Math.Round(report[10]*100d/255);
    }

    internal static async Task<int?> Read(CancellationToken token)
    {
        foreach(string path in Paths())
        {
            using var h=Open(path);
            if(Decode(await BatteryResponse(h,token)) is int level)return level;
        }
        return null;
    }
}
