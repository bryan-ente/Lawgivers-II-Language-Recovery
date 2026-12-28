// SPDX-License-Identifier: MIT
using System;
using System.IO;
using System.Xml;
using System.Text.Json;
using System.Collections.Generic;

namespace Community.LG2;

internal sealed class ScenarioCompatibility
{
    internal enum Match { None, Exact, Compatible }
    internal readonly string Name, Author, Version;
    internal readonly int Build, Format;
    internal readonly Dictionary<string,HashSet<int>> Groups = new();
    internal static readonly JsonDocumentOptions Options = new() {
        AllowTrailingCommas=true, CommentHandling=JsonCommentHandling.Skip
    };
    internal ScenarioCompatibility(string name,string author,string version,int build,int format)
    {
        Name=name; Author=author; Version=version; Build=build; Format=format;
    }
    internal void Add(string group,int id)
    {
        if(!Groups.TryGetValue(group,out var ids)) Groups[group]=ids=new();
        ids.Add(id);
    }
    // A changed nonnumeric label cannot be ordered reliably.
    static int[] Parts(string v)
    {
        if(string.IsNullOrWhiteSpace(v)||v.Length>80)return null;
        var parts=v.Trim().TrimStart('v','V').Split('.');
        var numbers=new int[parts.Length];
        for(int i=0;i<parts.Length;i++) {
            foreach(char c in parts[i])if(c<'0'||c>'9')return null;
            if(!int.TryParse(parts[i],out numbers[i]))return null;
        }
        return numbers;
    }
    static bool NotOlder(string installed,string saved)
    {
        if(installed==saved)return true;
        var a=Parts(installed);var b=Parts(saved);
        if(a==null||b==null)return false;
        for(int i=0;i<Math.Max(a.Length,b.Length);i++){
            int x=i<a.Length?a[i]:0,y=i<b.Length?b[i]:0;
            if(x!=y)return x>y;
        }
        return true;
    }
    internal Match Check(JsonElement scenario,out string reason)
    {
        var info=scenario.GetProperty("info");
        reason=null;
        if(string.IsNullOrWhiteSpace(Name)||info.GetProperty("name").GetString()!=Name||
           info.GetProperty("author").GetString()!=Author)return Match.None;
        var version=info.GetProperty("version").GetString();
        int build=info.GetProperty("build").GetInt32();
        if(info.GetProperty("fileVersion").GetInt32()!=Format){
            reason="different scenario file format";return Match.None;
        }
        if(build<Build||!NotOlder(version,Version)){
            reason="older or unrecognized scenario version/build";return Match.None;
        }
        if(!Groups.TryGetValue("Laws",out var saved)||saved.Count==0){
            reason="no saved law IDs";return Match.None;
        }
        bool exact=version==Version&&build==Build;
        foreach(var group in Groups){
            string key=char.ToLowerInvariant(group.Key[0])+group.Key.Substring(1);
            if(!scenario.TryGetProperty(key,out var rows)||rows.ValueKind!=JsonValueKind.Array){
                reason="missing "+key;return Match.None;
            }
            var found=new HashSet<int>();
            foreach(var row in rows.EnumerateArray()){
                if(!found.Add(row.GetProperty("id").GetInt32())){
                    reason="duplicate ID in "+key;return Match.None;
                }
            }
            // Use exact priority for the same revision and law set. Check the remaining IDs too.
            if(key=="laws"&&!found.SetEquals(saved))exact=false;
            foreach(int id in group.Value)if(!found.Contains(id)){
                reason="missing "+key+" ID "+id;return Match.None;
            }
        }
        return exact?Match.Exact:Match.Compatible;
    }

    // XML positions are IDs. Never compact a sparse table or borrow a vanilla row.
    const int MaxCharacters=16*1024*1024, MaxExtraRows=65536;
    static XmlDocument Parse(string xml)
    {
        if(string.IsNullOrWhiteSpace(xml)||xml.Length>MaxCharacters)return null;
        var settings=new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,
            MaxCharactersInDocument=MaxCharacters,IgnoreComments=true,IgnoreWhitespace=true };
        using var r=XmlReader.Create(new StringReader(xml),settings);
        var doc=new XmlDocument { XmlResolver=null };
        doc.Load(r);
        var root=doc.DocumentElement;
        if(root?.Name!="Data"||root.NamespaceURI!="")return null;
        var names=new HashSet<string>();
        foreach(XmlNode child in root.ChildNodes)
            if(child is XmlElement && !names.Add(child.Name))return null;
        // Bound tree depth before any recursive operation such as InnerText.
        var queue=new Stack<(XmlNode node,int depth)>();
        queue.Push((root,0));
        while(queue.Count!=0){
            var (node,depth)=queue.Pop();
            if(depth>48)return null;
            foreach(XmlNode child in node.ChildNodes)
                if(child is XmlElement)queue.Push((child,depth+1));
        }
        return doc;
    }

    static bool Structured(string name)=>name=="Laws"||name=="Events"||name=="Nations"||name=="Parameters";
    static List<XmlElement> Rows(XmlElement group,bool structured)
    {
        var rows=new List<XmlElement>();
        if(group==null)return rows;
        foreach(XmlNode n in group.ChildNodes){
            if(n is not XmlElement e||e.Name!=(structured?"Item":"string"))return null;
            rows.Add(e);
        }
        return rows;
    }
    static string Label(string group)=>group switch {
        "LawArticles"=>"Law article","LawCommas"=>"Law paragraph","Media"=>"Media",
        "Cities"=>"City","Competences"=>"Ministry",_=>group.TrimEnd('s')
    };
    static XmlElement Append(XmlElement parent,string name)
    {
        var e=parent.OwnerDocument.CreateElement(name);
        parent.AppendChild(e);
        return e;
    }
    static XmlElement Placeholder(XmlDocument doc,string group,string value)
    {
        if(!Structured(group)){
            var row=doc.CreateElement("string");row.InnerText=value;return row;
        }
        var item=doc.CreateElement("Item");
        var text=Append(item,"text");
        Append(text,"string").InnerText=value;
        if(group!="Nations")Append(text,"string").InnerText=value;
        return item;
    }
    static bool HasText(XmlElement row,bool structured)
    {
        if(row==null)return false;
        if(!structured)return !string.IsNullOrWhiteSpace(row.InnerText);
        var text=row["text"];
        if(text==null)return false;
        foreach(XmlNode part in text.ChildNodes)
            if(part.Name=="string"&&!string.IsNullOrWhiteSpace(part.InnerText))return true;
        return false;
    }

    internal string Repair(string xml,string english,out int copied,out int placeholders,out string reason)
    {
        copied=placeholders=0;reason="invalid XML or missing System texts";
        var doc=Parse(xml);
        var root=doc?.DocumentElement;
        if(root==null||string.IsNullOrWhiteSpace(root["System"]?.InnerText))return null;
        XmlElement source=null;
        if(english!=null&&english!=xml){
            try { source=Parse(english)?.DocumentElement; }
            catch(XmlException){ /* A broken secondary file cannot invalidate usable primary texts. */ }
        }
        int remaining=MaxExtraRows;
        foreach(var pair in Groups){
            string group=pair.Key;
            bool structured=Structured(group);
            var section=root[group];
            var rows=Rows(section,structured);
            if(rows==null){reason="unexpected XML layout in "+group;return null;}
            var donor=Rows(source?[group],structured);
            int last=-1;
            foreach(int id in pair.Value){
                if(id<0||id>1000000){reason="invalid "+group+" ID "+id;return null;}
                last=Math.Max(last,id);
            }
            if(last<0)continue;
            remaining-=Math.Max(0,last+1-rows.Count);
            if(remaining<0){reason="excessive XML expansion";return null;}
            section??=Append(root,group);
            // XML index zero and unused gaps still need real array slots.
            while(rows.Count<=last){
                var empty=Placeholder(doc,group,"");
                section.AppendChild(empty);rows.Add(empty);
            }
            foreach(int id in pair.Value){
                if(HasText(rows[id],structured))continue;
                XmlElement replacement;
                if(donor!=null&&id<donor.Count&&HasText(donor[id],structured)){
                    replacement=(XmlElement)doc.ImportNode(donor[id],true);
                    copied++;
                }else{
                    replacement=Placeholder(doc,group,"Unknown "+Label(group)+" #"+id);
                    placeholders++;
                }
                section.ReplaceChild(replacement,rows[id]);
            }
        }
        reason=null;
        if(copied+placeholders==0)return xml;
        var result=root.OuterXml;
        if(result.Length>MaxCharacters){reason="repaired XML too large";return null;}
        return result;
    }
}
