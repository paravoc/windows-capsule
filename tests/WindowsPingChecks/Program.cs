using DynamicIsland.Core;

// Standalone Windows OCR fixture. Never capture the desktop or open a game.
if (!GameHud.Available)
{
    Console.Error.WriteLine("Windows OCR is unavailable.");
    return 2;
}
int missed=0, wrong=0;
const int samples=159;
for (int value=1; value<=samples; value++)
{
    var text=value.ToString();
    using var image=new Bitmap(text.Length*10+8,25);
    using (var gfx=Graphics.FromImage(image))
    {
        gfx.Clear(Color.FromArgb(21,27,41));
        using var font=new Font("Segoe UI",15,FontStyle.Bold,GraphicsUnit.Pixel);
        gfx.DrawString(text,font,Brushes.White,3,2);
    }
    int? read=await GameHud.Recognize(image);
    if (read==value) continue;
    if (read==null) missed++;
    else wrong++;
    Console.WriteLine($"Expected {value}, got {read?.ToString()??"no reading"}");
}
Console.WriteLine($"Windows OCR: {samples-wrong-missed}/{samples} correct, {wrong} wrong, {missed} missing.");
return wrong+missed==0?0:1;
