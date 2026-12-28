from pathlib import Path
import re, sys
if len(sys.argv) != 3:
    raise SystemExit('Usage: python generate-data.py <directory-with-Unicode-17-data> <UnicodeClasses.cs>')
src=Path(sys.argv[1]); dst=Path(sys.argv[2]).parent
def write(path, text):
    path.write_bytes(text.replace('\r\n','\n').replace('\n','\r\n').encode('utf-8'))
names=['L','R','AL','EN','ES','ET','AN','CS','NSM','BN','B','S','WS','ON','LRE','LRO','RLE','RLO','PDF','LRI','RLI','FSI','PDI']
aliases={'Left_To_Right':'L','Right_To_Left':'R','Arabic_Letter':'AL','European_Terminator':'ET'}
data=[0]*0x110000
source=(src/'DerivedBidiClass.txt').read_text(encoding='utf-8-sig')
if 'DerivedBidiClass-17.0.0.txt' not in source:
    raise SystemExit('Expected Unicode 17.0.0 DerivedBidiClass.txt; update the versioned generator when upgrading.')
def bounds(value):
    a,*b=value.strip().split('..'); return int(a,16),int(b[0],16) if b else int(a,16)
for value,kind in re.findall(r'@missing:\s*([0-9A-F.]+);\s*(\w+)',source):
    a,b=bounds(value); data[a:b+1]=[names.index(aliases.get(kind,kind))]*(b-a+1)
for line in source.splitlines():
    line=line.split('#')[0].strip()
    if not line: continue
    value,kind=map(str.strip,line.split(';')); a,b=bounds(value)
    data[a:b+1]=[names.index(kind)]*(b-a+1)
ranges=[]
for i in range(len(data)):
    if i==0 or data[i]!=data[i-1]: ranges.append((i,data[i]))
brackets=[]
for line in (src/'BidiBrackets.txt').read_text(encoding='utf-8-sig').splitlines():
    line=line.split('#')[0].strip()
    if not line: continue
    cp,pair,kind=map(str.strip,line.split(';')); brackets.append((int(cp,16),(1 if kind=='o' else 2)<<16 | int(pair,16)))
text='''// Generated from Unicode 17.0.0 DerivedBidiClass.txt and BidiBrackets.txt.
// Includes @missing defaults for unassigned RTL code points. See UNICODE-LICENSE.txt.
namespace MicroSugar.Mxui.Rendering.UnicodeBidi;
internal static class UnicodeClasses
{
    internal static uint BidiData(int codePoint)
    {
        if ((uint)codePoint > 0x10FFFF) return 0;
        var lo = 0; var hi = Starts.Length - 1;
        while (lo <= hi) { var mid = (lo + hi) / 2; if (Starts[mid] <= codePoint) lo = mid + 1; else hi = mid - 1; }
        var result = (uint)Classes[hi] << 24;
        lo = 0; hi = Brackets.Length / 2 - 1;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2; var candidate = Brackets[mid * 2];
            if (candidate == codePoint) return result | (uint)Brackets[mid * 2 + 1];
            if (candidate < codePoint) lo = mid + 1; else hi = mid - 1;
        }
        return result;
    }
'''
for typ,name,values in [('int','Starts',[hex(a) for a,b in ranges]),('byte','Classes',[str(b) for a,b in ranges]),('int','Brackets',[hex(x) for a,b in brackets for x in (a,b)])]:
    text+=f'    private static readonly {typ}[] {name} = [\n'
    for i in range(0,len(values),16): text+='        '+', '.join(values[i:i+16])+',\n'
    text+='    ];\n'
write(Path(sys.argv[2]),text+'}\n')
