using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.VisualBasic.FileIO;

namespace MixMic;

internal static class FriendExport
{
    const int Limit=4*1024*1024;
    internal static HashSet<string> Read(string path)
    {
        if(new FileInfo(path).Length>Limit)throw new InvalidDataException();
        return Parse(File.ReadAllText(path,new UTF8Encoding(false,true)),
            string.Equals(Path.GetExtension(path),".txt",StringComparison.OrdinalIgnoreCase));
    }

    // VRCX exports either { "friends": [ids] } or UserID,DisplayName,Memo.
    // Never use display names as a fallback for an ID, or persist notes.
    internal static HashSet<string> Parse(string text,bool allowNames=false)
    {
        if(string.IsNullOrWhiteSpace(text) || text.Length>Limit || text.IndexOf('\0')>=0)throw new InvalidDataException();
        text=text.TrimStart('\uFEFF').Trim();
        var result=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void AddId(string id)
        {
            if(id==null || !id.StartsWith("usr_",StringComparison.OrdinalIgnoreCase) ||
               !Guid.TryParseExact(id.Substring(4),"D",out var guid) || guid==Guid.Empty)
                throw new InvalidDataException();
            result.Add("usr_"+guid.ToString("D"));
        }
        if(text.StartsWith("{",StringComparison.Ordinal))
        {
            var json=new JavaScriptSerializer{MaxJsonLength=Limit,RecursionLimit=4};
            if(json.DeserializeObject(text) is not Dictionary<string,object> obj ||
               !obj.TryGetValue("friends",out var list) || list is not object[] ids)throw new InvalidDataException();
            foreach(var value in ids)AddId(value as string);
        }
        else if(text.StartsWith("UserID,",StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("\"UserID\",",StringComparison.OrdinalIgnoreCase))
        {
            using var csv=new TextFieldParser(new StringReader(text)){HasFieldsEnclosedInQuotes=true};
            csv.SetDelimiters(",");
            var headers=csv.ReadFields();
            if(headers==null || headers.Length<2 || !headers[1].Equals("DisplayName",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();
            while(!csv.EndOfData)
            {
                var row=csv.ReadFields();
                if(row==null || row.Length!=headers.Length)throw new InvalidDataException();
                AddId(row[0]);
            }
        }
        else if(allowNames && !text.StartsWith("[",StringComparison.Ordinal))
        {
            using var lines=new StringReader(text);
            while(lines.ReadLine() is string line)
            {
                string entry=line.Trim();
                if(entry.Length>100 || entry.StartsWith("usr_",StringComparison.OrdinalIgnoreCase) && entry.IndexOf(',')>=0)
                    throw new InvalidDataException();
                if(entry.Length!=0)result.Add(entry);
            }
        }
        if(result.Count==0)throw new InvalidDataException();
        return result;
    }
}
