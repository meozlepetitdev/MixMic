using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;

namespace MixMic;

// Apple-style TTML. Local imports and community sources are untrusted.
// Bound markup, depth, text and total timed segments separately.
internal static class TimedText
{
    internal const int Limit=256*1024;
    internal static double Seconds(string value)
    {
        if(string.IsNullOrWhiteSpace(value))return -1;
        string s=value.Trim();
        bool ms=s.EndsWith("ms",StringComparison.Ordinal);
        if(ms || s.EndsWith("s",StringComparison.Ordinal))s=s.Substring(0,s.Length-(ms?2:1));
        string[] fields=s.Split(':');
        if(fields.Length>3 || ms && fields.Length!=1)return -1;
        double result=0;
        for(int i=0;i<fields.Length;i++)
        {
            if(!double.TryParse(fields[i],NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double t) ||
               !(t>=0) || i>0 && t>=60 || i<fields.Length-1 && t%1!=0)return -1;
            result=result*60+t;
        }
        if(ms)result/=1000;
        return result<=86400?result:-1;
    }

    sealed class Caption
    {
        internal readonly StringBuilder Text=new();
        internal readonly List<LyricWord> Words=new();
        bool space;
        internal void Add(XmlNode node)
        {
            if(node.NodeType==XmlNodeType.Text || node.NodeType==XmlNodeType.CDATA ||
               node.NodeType==XmlNodeType.Whitespace || node.NodeType==XmlNodeType.SignificantWhitespace)
            {
                foreach(char c in node.Value)
                {
                    if(char.IsWhiteSpace(c)){space=Text.Length>0;continue;}
                    if(space)Text.Append(' ');
                    space=false;
                    Text.Append(c);
                }
                return;
            }
            if(node is not XmlElement e)return;
            if(e.LocalName=="br"){space=true;return;}
            foreach(XmlAttribute a in e.Attributes)
                if(a.LocalName=="role" && (a.Value=="x-bg" || a.Value=="x-translation" || a.Value=="x-roman"))return;
            int start=Text.Length, before=Words.Count;
            foreach(XmlNode child in e.ChildNodes)Add(child);
            if(e.LocalName!="span" || before!=Words.Count || Text.Length==start)return;
            double begin=Seconds(e.GetAttribute("begin")), end=Seconds(e.GetAttribute("end"));
            if(begin<0)return;
            if(Words.Count>=512 || Words.Count>0 && Words[Words.Count-1].Time>begin)throw new InvalidDataException();
            if(Text[start]==' ')start++;
            Words.Add(new LyricWord{Time=begin,End=end,Start=start,Length=Text.Length-start});
        }
    }

    internal static LyricsSet Parse(string xml,string key,string source)
    {
        if(string.IsNullOrEmpty(xml) || xml.Length>Limit)throw new InvalidDataException();
        var options=new XmlReaderSettings {DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,
            MaxCharactersInDocument=Limit, IgnoreComments=true,IgnoreProcessingInstructions=true};
        // Check depth before building a DOM to protect the recursive span walk.
        using(var check=XmlReader.Create(new StringReader(xml),options))
            while(check.Read())if(check.Depth>32)throw new InvalidDataException();
        using var reader=XmlReader.Create(new StringReader(xml),options);
        var doc=new XmlDocument{PreserveWhitespace=true,XmlResolver=null};
        doc.Load(reader);
        if(doc.DocumentElement?.LocalName!="tt")throw new InvalidDataException();
        var lines=new List<LyricLine>();
        int budget=16384;
        string lead=null;
        foreach(XmlElement p in doc.GetElementsByTagName("p","*"))
        {
            var c=new Caption();
            c.Add(p);
            if(c.Text.Length==0)continue;
            double begin=Seconds(p.GetAttribute("begin"));
            if(begin<0 && c.Words.Count>0)begin=c.Words[0].Time;
            if(begin<0)continue;
            if(c.Text.Length>2048 || lines.Count>=2048 || (budget-=c.Words.Count)<0)throw new InvalidDataException();
            string agent=null;
            for(XmlElement parent=p;parent!=null && agent==null;parent=parent.ParentNode as XmlElement)
                foreach(XmlAttribute attr in parent.Attributes)
                    if(attr.LocalName=="agent" && !string.IsNullOrWhiteSpace(attr.Value))agent=attr.Value.Trim();
            lead??=agent;
            lines.Add(new LyricLine{Time=begin,End=Seconds(p.GetAttribute("end")),Text=c.Text.ToString(),
                SecondVoice=agent!=null && agent!=lead,Words=c.Words.ToArray()});
        }
        if(lines.Count==0)throw new InvalidDataException();
        lines.Sort((a,b)=>a.Time.CompareTo(b.Time));
        return new LyricsSet{Key=key,Source=source,State=LyricsSet.Synced,Lines=LyricTiming.Prepare(lines.ToArray())};
    }
    internal static LyricsSet Community(string id,string key)
    {
        if(id==null || !System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[a-zA-Z0-9]{22}\z"))return null;
        try
        {
            var req=Net.Open("https://raw.githubusercontent.com/amll-dev/amll-ttml-db/refs/heads/main/spotify-lyrics/"+id+".ttml",2600);
            req.AllowAutoRedirect=false;
            req.ReadWriteTimeout=2600;
            using var response=(System.Net.HttpWebResponse)req.GetResponse();
            if((int)response.StatusCode!=200 || response.ContentLength>Limit)return null;
            using var stream=response.GetResponseStream();
            using var buffer=new MemoryStream();
            var chunk=new byte[8192];
            int count;
            while((count=stream.Read(chunk,0,chunk.Length))>0)
            {
                if(buffer.Length+count>Limit)return null;
                buffer.Write(chunk,0,count);
            }
            return Parse(new UTF8Encoding(false,true).GetString(buffer.GetBuffer(),0,(int)buffer.Length).TrimStart('\uFEFF'),key,"AMLL TTML");
        }
        catch(System.Net.WebException ex){ex.Response?.Dispose();return null;}
        catch(Exception e) when(e is IOException || e is XmlException || e is InvalidDataException || e is ArgumentException){return null;}
    }
}
