using System.Text.Json.Nodes;
using System.Xml;
namespace MicroSugar.Mxui.LanguageServer;

/// <summary>Whitespace edits only. Literal values, mixed content and xml:space are never rewritten.</summary>
internal static class LanguageFormatting
{
    private sealed class Frame(Frame? parent,int depth,bool preserve)
    {internal readonly Frame? Parent=parent;internal readonly int Depth=depth;internal readonly bool Preserve=preserve;internal bool Mixed,Children;internal bool Verbatim=>Preserve||Mixed||Parent?.Verbatim==true;}
    private sealed record Part(int Start,int End,string Kind,int Depth,Frame? Inside,Frame? After,int Parens=0);
    internal static JsonArray Format(TextDocument document,JsonObject options,TextRange? range=null)
    {
        var size=options["tabSize"]?.GetValue<int>()??4;if(size is <1 or >16)throw new ArgumentException("tabSize must be between 1 and 16.");
        var unit=options["insertSpaces"]?.GetValue<bool>()==false?"\t":new string(' ',size);var newline=document.Text.Contains("\r\n",StringComparison.Ordinal)?"\r\n":document.Text.Contains('\r')&&!document.Text.Contains('\n')?"\r":"\n";
        var first=range is { } selected?document.Offset(selected.Start):0;var last=range is { } selectedEnd?document.Offset(selectedEnd.End):document.Text.Length;
        if(last<first)throw new ArgumentException("Invalid format range.");var edits=new SortedDictionary<int,(int End,string Text)>();var source=document.Text;
        string Indent(int depth)=>string.Concat(Enumerable.Repeat(unit,Math.Clamp(depth,0,128)));
        void Gap(int start,int end,string value)
        {
            if(start<first||end>last||end<start||!source.AsSpan(start,end-start).Trim().IsEmpty||source.AsSpan(start,end-start).SequenceEqual(value))return;
            edits[start]=(end,value);
        }
        var parts=document.Language=="mxui-css"?Css(source):Xml(source);
        for(var i=0;i<parts.Count;i++)
        {
            var next=parts[i];var previous=i>0?parts[i-1]:null;var start=previous?.End??0;
            if(document.Language!="mxui-css")
            {
                var owner=previous?.After;
                if(owner?.Verbatim==true||owner is {Children:false})continue;
                Gap(start,next.Start,i==0?"":newline+Indent(next.Depth));
                if(next.Kind=="open")Attributes(next);
            }
            else
            {
                if(previous is null){Gap(0,next.Start,"");continue;}
                if(next.Parens>0||previous.Parens>0)continue;
                if(next.Kind=="}")Gap(start,next.Start,previous.Kind=="{"?"":newline+Indent(next.Depth));
                else if(previous.Kind is "{" or ";" or "}")Gap(start,next.Start,next.Kind is ";" or ","?"":newline+Indent(next.Depth));
                else if(next.Kind=="{")Gap(start,next.Start," ");
                else if(next.Kind is ";" or "property-colon")Gap(start,next.Start,"");
                else if(previous.Kind=="property-colon")Gap(start,next.Start," ");
                else if(source.AsSpan(start,next.Start-start).Contains('\n'))Gap(start,next.Start,newline+Indent(next.Depth));
            }
        }
        if(parts.Count>0&&range is null)
        {
            var end=parts[^1].End;var tail=source[end..];
            if(options["insertFinalNewline"]?.GetValue<bool>()==true||options["trimFinalNewlines"]?.GetValue<bool>()==true&&tail.Contains('\n'))Gap(end,source.Length,newline);
        }
        return Json.Array(edits.Select(pair=>(JsonNode)Json.Object("range",document.Range(pair.Key,pair.Value.End-pair.Key).ToJson(),"newText",pair.Value.Text)));
        void Attributes(Part tag)
        {
            var text=source[tag.Start..tag.End];var at=1;while(at<text.Length&&Analysis.NameChar(text[at]))at++;
            var multiline=false;char quote='\0';foreach(var ch in text){if(quote!='\0'){if(ch==quote)quote='\0';}else if(ch is '\'' or '"')quote=ch;else if(ch=='\n')multiline=true;}
            while(at<text.Length)
            {
                var white=at;while(at<text.Length&&char.IsWhiteSpace(text[at]))at++;if(at>=text.Length||text[at] is '/' or '>')break;
                Gap(tag.Start+white,tag.Start+at,multiline?newline+Indent(tag.Depth+1):" ");
                while(at<text.Length&&Analysis.NameChar(text[at]))at++;var before=at;while(at<text.Length&&char.IsWhiteSpace(text[at]))at++;if(at>=text.Length||text[at]!='=')break;
                Gap(tag.Start+before,tag.Start+at,"");at++;before=at;while(at<text.Length&&char.IsWhiteSpace(text[at]))at++;Gap(tag.Start+before,tag.Start+at,"");
                if(at>=text.Length||text[at] is not ('\'' or '"'))break;var q=text[at++];while(at<text.Length&&text[at]!=q)at++;if(at<text.Length)at++;
            }
        }
    }
    private static List<Part> Xml(string text)
    {
        try{using var reader=XmlReader.Create(new StringReader(text),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=TextDocument.MaximumLength});while(reader.Read()){} }
        catch(XmlException){return [];}
        var result=new List<Part>();Frame? frame=null;var position=0;
        while(position<text.Length)
        {
            var start=text.IndexOf('<',position);if(start<0)break;
            if(frame is not null&&!text.AsSpan(position,start-position).Trim().IsEmpty)frame.Mixed=true;
            string? terminator=text.AsSpan(start).StartsWith("<!--")?"-->":text.AsSpan(start).StartsWith("<![CDATA[")?"]]>":text.AsSpan(start).StartsWith("<?")?"?>":null;
            if(terminator is not null)
            {
                var end=text.IndexOf(terminator,start+2,StringComparison.Ordinal)+terminator.Length;
                if(terminator=="]]>"&&frame is not null)frame.Mixed=true;
                result.Add(new(start,end,"literal",frame?.Depth+1??0,frame,frame));position=end;continue;
            }
            var cursor=start+1;var close=text[cursor]=='/';char quote='\0';while(cursor<text.Length){var c=text[cursor++];if(quote!='\0'){if(c==quote)quote='\0';}else if(c is '\'' or '"')quote=c;else if(c=='>')break;}
            var depth=frame?.Depth+1??0;var parent=frame;
            if(close){depth=frame!.Depth;frame=frame.Parent;result.Add(new(start,cursor,"close",depth,parent,frame));}
            else
            {
                if(frame is not null)frame.Children=true;
                var raw=text[start..cursor];var preserve=frame?.Preserve==true;
                var match=System.Text.RegularExpressions.Regex.Match(raw,"\\bxml:space\\s*=\\s*(['\"])(preserve|default)\\1",System.Text.RegularExpressions.RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50));if(match.Success)preserve=match.Groups[2].Value=="preserve";
                var child=new Frame(frame,depth,preserve);var self=raw.EndsWith("/>",StringComparison.Ordinal);
                result.Add(new(start,cursor,"open",depth,parent,self?parent:child));if(!self)frame=child;
            }
            position=cursor;
        }
        return result;
    }
    private static List<Part> Css(string text)
    {
        var result=new List<Part>();var depth=0;var parens=0;var brackets=0;var statement=0;
        for(var i=0;i<text.Length;)
        {
            if(char.IsWhiteSpace(text[i])){i++;continue;}var start=i;var c=text[i++];var kind="word";
            if(c=='/'&&i<text.Length&&text[i]=='*'){var stop=text.IndexOf("*/",i+1,StringComparison.Ordinal);if(stop<0)return [];i=stop+2;kind="comment";}
            else if(c is '\'' or '"'){var closed=false;while(i<text.Length){var ch=text[i++];if(ch=='\\'&&i<text.Length)i++;else if(ch==c){closed=true;break;}}if(!closed)return [];kind="literal";}
            else if("{};:()[]".Contains(c))
            {
                kind=c.ToString();if(c=='(')parens++;else if(c==')'){if(--parens<0)return [];}else if(c=='[')brackets++;else if(c==']'){if(--brackets<0)return [];}
                if(parens==0&&brackets==0)
                {
                    if(c=='{')depth++;else if(c=='}'){if(--depth<0)return [];}
                    else if(c==':'&&depth>0)
                    {
                        var name=text[statement..start].Trim();var plain=name.Length>0&&name.All(ch=>char.IsLetterOrDigit(ch)||ch is '-' or '_');
                        var next=i;char quote='\0';var nested=0;for(;next<text.Length;next++){var ch=text[next];if(quote!='\0'){if(ch=='\\')next++;else if(ch==quote)quote='\0';}else if(ch is '\'' or '"')quote=ch;else if(ch=='(')nested++;else if(ch==')')nested--;else if(nested==0&&ch is '{' or ';' or '}')break;}
                        if(plain&&next<text.Length&&text[next]!='{')kind="property-colon";
                    }
                    if(c is '{' or '}' or ';')statement=i;
                }
            }
            else{while(i<text.Length&&!char.IsWhiteSpace(text[i])&&!"{};:()[]\"'".Contains(text[i])&&!(text[i]=='/'&&i+1<text.Length&&text[i+1]=='*'))i++;}
            result.Add(new(start,i,kind,kind=="{"?depth-1:depth,null,null,parens+brackets));
        }
        return depth==0&&parens==0&&brackets==0?result:[];
    }
}
