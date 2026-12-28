using System.Runtime.InteropServices;
using MicroSugar.Mxui.Typography;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using MicroSugar.Mxui.Rendering.Direct3D11;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

namespace MicroSugar.Mxui.Rendering.Direct2D;

internal sealed unsafe class DirectWriteFormat : IDisposable
{
    internal IDWriteTextFormat* Native;
    internal FontAssetFile? FontFile;
    /// <summary>The font request whose letter spacing and features each layout applies.</summary>
    internal readonly FontDescriptor Style;
    internal DirectWriteFormat(D2DDevice device, TextLayoutRequest request, bool rtl, TextLayoutWrapping wrapping)
    {
        var selected = DirectWriteFonts.Select(device, request.Style);
        FontFile = selected.File; Style = request.Style;
        IDWriteTextFormat* format = null;
        fixed(char* family = selected.Family)
        fixed(char* language = request.Language ?? WindowsTextLocale.Default)
            HR(device.TextFactory->CreateTextFormat(family, selected.Collection,
                (DWRITE_FONT_WEIGHT)Math.Min(999, request.Style.Weight.ToOpenTypeWeight()),
                request.Style.Style == FontStyle.Italic ? DWRITE_FONT_STYLE.DWRITE_FONT_STYLE_ITALIC : DWRITE_FONT_STYLE.DWRITE_FONT_STYLE_NORMAL,
                (DWRITE_FONT_STRETCH)(int)request.Style.Stretch, (float)request.Style.FontSize, language, &format));
        Native = format;
        try
        {
            if (device.Fonts.Fallback is var fallback && fallback != null)
            {
                var format1 = QI((nint)format, IID.IID_IDWriteTextFormat1);
                try { HR(((IDWriteTextFormat1*)format1)->SetFontFallback(fallback)); }
                finally { Release(ref format1); }
            }
            HR(format->SetReadingDirection(rtl ? DWRITE_READING_DIRECTION.DWRITE_READING_DIRECTION_RIGHT_TO_LEFT : DWRITE_READING_DIRECTION.DWRITE_READING_DIRECTION_LEFT_TO_RIGHT));
            HR(format->SetTextAlignment(request.Alignment switch { TextLayoutAlignment.Center => DWRITE_TEXT_ALIGNMENT.DWRITE_TEXT_ALIGNMENT_CENTER, TextLayoutAlignment.End => DWRITE_TEXT_ALIGNMENT.DWRITE_TEXT_ALIGNMENT_TRAILING, _ => DWRITE_TEXT_ALIGNMENT.DWRITE_TEXT_ALIGNMENT_LEADING }));
            HR(format->SetWordWrapping(wrapping == TextLayoutWrapping.Wrap ? DWRITE_WORD_WRAPPING.DWRITE_WORD_WRAPPING_WRAP : DWRITE_WORD_WRAPPING.DWRITE_WORD_WRAPPING_NO_WRAP));
        }
        catch { Dispose(); throw; }
    }
    internal void SetLineHeight(float height, float baseline) => HR(Native->SetLineSpacing(DWRITE_LINE_SPACING_METHOD.DWRITE_LINE_SPACING_METHOD_UNIFORM, height, baseline));
    public void Dispose() { if(Native != null) { Native->Release(); Native = null; } GC.KeepAlive(FontFile); FontFile = null; }
}

internal sealed unsafe class DirectWriteNativeLayout : IDisposable
{
    internal IDWriteTextLayout* Native;
    private readonly FontAssetFile? _file;
    internal DirectWriteNativeLayout(D2DDevice device, string text, DirectWriteFormat format, float width, float height)
    {
        IDWriteTextLayout* layout = null;
        fixed(char* value = text) HR(device.TextFactory->CreateTextLayout(value, (uint)text.Length, format.Native, width, height, &layout));
        Native = layout; _file = format.FontFile;
        try { ApplyTypography(device, format.Style, (uint)text.Length); } catch { Dispose(); throw; }
    }
    // Letter spacing (IDWriteTextLayout1) and OpenType features cover the whole layout text.
    private void ApplyTypography(D2DDevice device, FontDescriptor style, uint length)
    {
        if (length == 0 || style.LetterSpacing == 0 && style.Features.Count == 0) return;
        var range = new DWRITE_TEXT_RANGE { startPosition = 0, length = length };
        if (style.LetterSpacing != 0)
        {
            var spacing = QI((nint)Native, IID.IID_IDWriteTextLayout1);
            try { HR(((IDWriteTextLayout1*)spacing)->SetCharacterSpacing(0, (float)style.LetterSpacing, 0, range)); }
            finally { Release(ref spacing); }
        }
        if (style.Features.Count == 0) return;
        IDWriteTypography* typography = null;
        HR(device.TextFactory->CreateTypography(&typography));
        try
        {
            foreach (var feature in style.Features)
                HR(typography->AddFontFeature(new DWRITE_FONT_FEATURE { nameTag = (DWRITE_FONT_FEATURE_TAG)OpenTypeTag(feature.Tag), parameter = (uint)feature.Value }));
            HR(Native->SetTypography(typography, range));
        }
        finally { typography->Release(); }
    }
    internal static uint OpenTypeTag(string tag) => tag[0] | (uint)tag[1] << 8 | (uint)tag[2] << 16 | (uint)tag[3] << 24;
    internal readonly record struct LineMetric(float Height, float Baseline, int CharacterCount, bool IsTrimmed);
    internal LineMetric[] LineMetrics
    {
        get
        {
            uint count = 0; Native->GetLineMetrics(null,0,&count);
            var values = new DWRITE_LINE_METRICS[count];
            fixed(DWRITE_LINE_METRICS* data = values) HR(Native->GetLineMetrics(data,count,&count));
            return values.Select(v => new LineMetric(v.height,v.baseline,(int)v.length,v.isTrimmed)).ToArray();
        }
    }
    internal readonly record struct ClusterMetric(float Width);
    internal ClusterMetric[] ClusterMetrics
    {
        get
        {
            uint count = 0; Native->GetClusterMetrics(null,0,&count);
            var values = new DWRITE_CLUSTER_METRICS[count];
            fixed(DWRITE_CLUSTER_METRICS* data = values) HR(Native->GetClusterMetrics(data,count,&count));
            return values.Select(v => new ClusterMetric(v.width)).ToArray();
        }
    }
    internal readonly record struct Region(int CharacterIndex,int CharacterCount,Rect LayoutBounds);
    internal Point GetCaretPosition(int position, bool trailing)
    {
        float x = 0,y = 0; DWRITE_HIT_TEST_METRICS metrics;
        HR(Native->HitTestTextPosition((uint)position,trailing,&x,&y,&metrics)); return new(x,y);
    }
    internal void HitTest(float x,float y,out Region region,out bool trailing)
    {
        BOOL t, inside; DWRITE_HIT_TEST_METRICS metrics;
        HR(Native->HitTestPoint(x,y,&t,&inside,&metrics));
        trailing = t; region = Map(metrics);
    }
    internal Region[] GetCharacterRegions(int start,int length)
    {
        uint count = 0; Native->HitTestTextRange((uint)start,(uint)length,0,0,null,0,&count);
        var values = new DWRITE_HIT_TEST_METRICS[count];
        fixed(DWRITE_HIT_TEST_METRICS* data = values) HR(Native->HitTestTextRange((uint)start,(uint)length,0,0,data,count,&count));
        return values.Select(Map).ToArray();
    }
    private static Region Map(DWRITE_HIT_TEST_METRICS m) => new((int)m.textPosition,(int)m.length,new Rect(m.left,m.top,m.width,m.height));
    public void Dispose() { if(Native != null) { Native->Release(); Native = null; } GC.KeepAlive(_file); }
}

internal sealed unsafe class DirectWriteFonts : IDisposable
{
    internal sealed class Selection(string family, nint collection, FontAssetFile? file)
    {
        internal readonly string Family = family;
        internal IDWriteFontCollection* Collection => (IDWriteFontCollection*)collection;
        internal readonly FontAssetFile? File = file;
    }
    private readonly D2DDevice _device;
    private IDWriteFontCollection* _system;
    private readonly Dictionary<FontAsset, Selection?> _assets = new();
    private IDWriteFontFallback* _fallback; private FontRegistry? _fallbackRegistry;
    /// <summary>Application fallbacks (standard FontFallbacks) ahead of the system fallback; null when none are declared.</summary>
    internal IDWriteFontFallback* Fallback
    {
        get
        {
            var registry = FontRegistry.Current;
            if (ReferenceEquals(_fallbackRegistry, registry)) return _fallback;
            if (_fallback != null) { _fallback->Release(); _fallback = null; }
            _fallbackRegistry = registry;
            return _fallback = DirectWriteFontFallback.Build((IDWriteFactory2*)_device.TextFactory, registry, family =>
                FontFamilyResolver.ResolveFirst(FontDescriptor.ForFamily(family), System, Asset) is { } selection ? (selection.Family, (nint)selection.Collection) : null);
        }
    }
    internal DirectWriteFonts(D2DDevice device)
    {
        using var timing=RenderPerformanceDiagnostics.Begin("D2D.Fonts.System",nameof(DirectWriteFonts));
        _device = device; IDWriteFontCollection* system = null; HR(device.TextFactory->GetSystemFontCollection(&system,false)); _system = system;
    }
    internal static Selection Select(D2DDevice device, FontDescriptor style)
        => FontFamilyResolver.ResolveFirst(style, name => device.Fonts.System(name), asset => device.Fonts.Asset(asset)) ?? new Selection("Segoe UI",0,null);
    private Selection? System(string family)
    {
        uint index = 0; BOOL exists;
        fixed(char* name = family) HR(_system->FindFamilyName(name,&index,&exists));
        return exists ? new(family,(nint)_system,null) : null;
    }
    private Selection? Asset(FontAsset asset)
    {
        if(_assets.TryGetValue(asset,out var cached))return cached;
        IDWriteFontFile* file = null; IDWriteFontSetBuilder* builder = null; IDWriteFontSet* set = null; IDWriteFontCollection1* collection = null;
        try
        {
            var source = FontAssetFile.For(asset);
            fixed(char* path = source.Path) HR(_device.TextFactory->CreateFontFileReference(path,null,&file));
            BOOL supported; DWRITE_FONT_FILE_TYPE fileType; DWRITE_FONT_FACE_TYPE faceType; uint faces;
            HR(file->Analyze(&supported,&fileType,&faceType,&faces));
            if(!supported)return Cache(null);
            HR(_device.TextFactory->CreateFontSetBuilder(&builder));
            for(uint i=0;i<faces;i++)
            {
                IDWriteFontFaceReference* face = null;
                HR(_device.TextFactory->CreateFontFaceReference(file,i,DWRITE_FONT_SIMULATIONS.DWRITE_FONT_SIMULATIONS_NONE,&face));
                try { HR(builder->AddFontFaceReference(face)); } finally {face->Release();}
            }
            HR(builder->CreateFontSet(&set)); HR(_device.TextFactory->CreateFontCollectionFromFontSet(set,&collection));
            for(uint i=0;i<collection->GetFontFamilyCount();i++)
            {
                IDWriteFontFamily* family = null; IDWriteLocalizedStrings* names = null;
                HR(collection->GetFontFamily(i,&family));
                try
                {
                    HR(family->GetFamilyNames(&names));
                    for(uint j=0;j<names->GetCount();j++)
                    {
                        uint length; HR(names->GetStringLength(j,&length)); var text = new char[length+1];
                        fixed(char* name = text) HR(names->GetString(j,name,length+1));
                        var value = new string(text,0,(int)length);
                        if(asset.MatchesFamilyName(value)) { var result = new Selection(value,(nint)collection,source); collection=null;return Cache(result); }
                    }
                }
                finally {if(names!=null)names->Release();family->Release();}
            }
            return Cache(null);
        }
        catch(COMException) {return Cache(null);}
        catch(IOException) {return Cache(null);}
        catch(ArgumentException) {return Cache(null);}
        catch(UnauthorizedAccessException) {return Cache(null);}
        finally {if(collection!=null)collection->Release();if(set!=null)set->Release();if(builder!=null)builder->Release();if(file!=null)file->Release();}
        Selection? Cache(Selection? selection)
        {
            // Text formats retain their own COM collection and backing file.
            // Retiring this lookup cache never invalidates a live text layout.
            if(_assets.Count>=64)
            {
                foreach(var old in _assets.Values)if(old is not null&&old.Collection!=null)old.Collection->Release();
                _assets.Clear();
            }
            _assets.Add(asset,selection);return selection;
        }
    }
    public void Dispose()
    {
        foreach(var s in _assets.Values)if(s is not null&&s.Collection!=null)s.Collection->Release();
        if(_fallback!=null){_fallback->Release();_fallback=null;}
        _assets.Clear(); if(_system!=null){_system->Release();_system=null;}
    }
}
