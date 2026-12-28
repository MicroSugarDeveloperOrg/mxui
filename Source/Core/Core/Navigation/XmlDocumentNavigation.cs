using System.IO;
using System.Xml;
using MicroSugar.Mxui.Input;
namespace MicroSugar.Mxui;
/// <summary>Maps UTF-16 source ranges to direct child entities without searching strings for XML tags.
/// Callers supply a canonical, already validated model encoding; DTD/external entities remain disabled.</summary>
public static class XmlDocumentNavigation
{
    public static DocumentNavigationTarget? Locate(string source,TextSelection range,string kind,params string[] elementNames)
    {
        if(source is null||source.Length>8*1024*1024||range.End>source.Length)throw new ArgumentException(nameof(source));
        if(elementNames is null||elementNames.Length is <1 or >16)throw new ArgumentException(nameof(elementNames));
        var lines=new List<int>{0};for(var i=0;i<source.Length;i++)if(source[i]=='\r'){if(i+1<source.Length&&source[i+1]=='\n')i++;lines.Add(i+1);}else if(source[i]=='\n')lines.Add(i+1);
        using var reader=XmlReader.Create(new StringReader(source),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=8*1024*1024});
        var info=(IXmlLineInfo)reader;var ids=new List<string>();string? id=null;var start=0;var count=0;
        int Offset()=>lines[info.LineNumber-1]+info.LinePosition-2;
        int TagEnd(int offset){char quote='\0';for(var i=Math.Max(0,offset);i<source.Length;i++){var c=source[i];if(quote!='\0'){if(c==quote)quote='\0';}else if(c is '\'' or '"')quote=c;else if(c=='>')return i+1;}throw new FormatException("Unterminated XML tag.");}
        void Finish(int end){if(id is not null&&(range.Length==0?range.Start>=start&&range.Start<end:range.Start<end&&range.End>start))ids.Add(id);id=null;}
        while(reader.Read())
        {
            if(reader.NodeType==XmlNodeType.Element&&reader.Depth==1&&reader.NamespaceURI.Length==0&&elementNames.Contains(reader.LocalName))
            {if(++count>60000)throw new FormatException("Navigation entity budget exceeded.");start=Offset();id=reader.GetAttribute("id");if(reader.IsEmptyElement)Finish(TagEnd(start));}
            else if(reader.NodeType==XmlNodeType.EndElement&&reader.Depth==1&&id is not null)Finish(TagEnd(Offset()));
        }
        return ids.Count==0?null:new DocumentNavigationTarget(range,kind,ids);
    }
}
