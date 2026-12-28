using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Rendering.Gdi;

internal partial class GdiDrawingSession
{
    private static readonly ConditionalWeakTable<TextLayout, TextMaskCache> TextMasks = new();
    private sealed class TextMaskCache { internal TextMaskKey Key; internal byte[]? Alpha; }
    private readonly record struct TextMaskKey(DrawingTransform Matrix, Point Origin, int Width, int Height);
    public DrawingPaintMask PushTextMask(TextLayout layout, Point origin, Rect bounds)
    {
        CheckAccess(); _ = ConvertBounds(bounds); _ = Finite(origin.X); _ = Finite(origin.Y);
        if (layout is null) throw new ArgumentNullException(nameof(layout));
        if (layout is GdiTextLayout native) native.ValidateContext(_layoutOwner,_generation);
        else if (layout is AdvancedTextLayout advanced) _ = advanced.GetCaretBounds(this,new TextCaretPosition(0));
        else throw new ArgumentException("The text layout was created by a different rendering backend.",nameof(layout));
        using var matrix = _graphics.Transform; var m=matrix.Elements;
        var area=DrawingEffectLayerBounds.Map(bounds,m[0],m[1],m[2],m[3],m[4],m[5],_targetWidth,_targetHeight);
        if (area.Width<=0||area.Height<=0) return new(this,SaveEmptyTextMask());
        if ((long)area.Width*area.Height>4*1024*1024) throw new InvalidOperationException("Text paint mask exceeds its 4-megapixel budget.");
        var key=new TextMaskKey(new(m[0],m[1],m[2],m[3],m[4]-area.X,m[5]-area.Y),origin,area.Width,area.Height);
        var cache=TextMasks.GetValue(layout,static _=>new()); byte[]? alpha;
        lock(cache) alpha=cache.Key==key?cache.Alpha:null;
        if(alpha is null)
        {
            using var timing=RenderPerformanceDiagnostics.Begin("Brush.TextMask.Rasterize",nameof(GdiDrawingSession));
            using var mask=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppPArgb);
            using var graphics=CreateTextLayerGraphics(mask,key.Matrix);
            var parent=_graphics;
            try { _graphics=graphics; DrawingTextCoverage.Draw(this,layout,origin); }
            finally { _graphics=parent; }
            graphics.Flush(); alpha=ReadTextAlpha(mask);
            lock(cache) { cache.Key=key; cache.Alpha=alpha; }
        }
        var coverage=alpha;
        var scope=_states.Save(()=>
        {
            var parent=_graphics; var oldWidth=_targetWidth; var oldHeight=_targetHeight;
            var bitmap=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppPArgb);
            Graphics layer;
            try { layer=CreateTextLayerGraphics(bitmap,key.Matrix); }
            catch { bitmap.Dispose(); throw; }
            _graphics=layer; _targetWidth=area.Width; _targetHeight=area.Height;
            return ()=>
            {
                _graphics=parent; _targetWidth=oldWidth; _targetHeight=oldHeight; layer.Dispose();
                try
                {
                    ApplyTextAlpha(bitmap,coverage);
                    var state=parent.Save();
                    try { parent.ResetTransform(); parent.DrawImageUnscaled(bitmap,area.X,area.Y); }
                    finally { parent.Restore(state); }
                }
                finally { bitmap.Dispose(); }
            };
        });
        return new(this,scope);
    }
    private IDrawingState SaveEmptyTextMask()
    { var state=Save(); ClipRectangle(new Rect(0,0,0,0)); return state; }
    private Graphics CreateTextLayerGraphics(Bitmap bitmap,DrawingTransform transform)
    {
        bitmap.SetResolution(_graphics.DpiX,_graphics.DpiY);
        var result=Graphics.FromImage(bitmap);
        try
        {
            result.PageUnit=GraphicsUnit.Pixel; result.PageScale=1;
            using var matrix=new Matrix((float)transform.M11,(float)transform.M12,(float)transform.M21,(float)transform.M22,(float)transform.OffsetX,(float)transform.OffsetY);
            result.Transform=matrix; result.CompositingMode=CompositingMode.SourceOver;
            result.SmoothingMode=_graphics.SmoothingMode; result.InterpolationMode=_graphics.InterpolationMode;
            result.PixelOffsetMode=_graphics.PixelOffsetMode;
            result.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            return result;
        }
        catch { result.Dispose(); throw; }
    }
    private static byte[] ReadTextAlpha(Bitmap bitmap)
    {
        var alpha=new byte[checked(bitmap.Width*bitmap.Height)]; var row=new byte[bitmap.Width*4];
        var data=bitmap.LockBits(new Rectangle(0,0,bitmap.Width,bitmap.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        try { for(var y=0;y<bitmap.Height;y++){Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,row.Length);for(var x=0;x<bitmap.Width;x++)alpha[y*bitmap.Width+x]=row[x*4+3];} }
        finally { bitmap.UnlockBits(data); }
        return alpha;
    }
    private static void ApplyTextAlpha(Bitmap bitmap,byte[] alpha)
    {
        var row=new byte[bitmap.Width*4]; var data=bitmap.LockBits(new Rectangle(0,0,bitmap.Width,bitmap.Height),ImageLockMode.ReadWrite,PixelFormat.Format32bppPArgb);
        try
        {
            for(var y=0;y<bitmap.Height;y++)
            {
                var address=IntPtr.Add(data.Scan0,y*data.Stride); Marshal.Copy(address,row,0,row.Length);
                for(var x=0;x<bitmap.Width;x++) for(var channel=0;channel<4;channel++)row[x*4+channel]=(byte)((row[x*4+channel]*alpha[y*bitmap.Width+x]+127)/255);
                Marshal.Copy(row,0,address,row.Length);
            }
        }
        finally { bitmap.UnlockBits(data); }
    }
}
