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
            // Preserve the original exact match rule for the same revision and law set.
            if(key=="laws"&&exact&&found.SetEquals(saved))return Match.Exact;
            exact=false;
            foreach(int id in group.Value)if(!found.Contains(id)){
                reason="missing "+key+" ID "+id;return Match.None;
            }
        }
        return Match.Compatible;
    }

    internal bool Complete(string text,bool compatible,out string reason)
    {
        reason="invalid language XML";
        var settings=new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,
            MaxCharactersInDocument=16777216,IgnoreComments=true,IgnoreWhitespace=true };
        using var r=XmlReader.Create(new StringReader(text),settings);
        if(r.MoveToContent()!=XmlNodeType.Element||r.LocalName!="Data")return false;
        bool system=false;
        var checkedGroups=new HashSet<string>();
        string group=null;int index=-1;bool needed=false,hasText=false;
        while(r.Read()){
            if(r.Depth>48)return false;
            if(r.Depth==1&&r.NodeType==XmlNodeType.Element){
                group=null;
                if(r.LocalName=="System")system=!r.IsEmptyElement;
                if((compatible||r.LocalName=="Laws")&&Groups.ContainsKey(r.LocalName)){
                    group=r.LocalName;index=-1;
                    if(!checkedGroups.Add(group)||r.IsEmptyElement)return false;
                }
            }
            if(group==null)continue;
            if(r.Depth==2&&r.NodeType==XmlNodeType.Element){
                if(r.LocalName!=(group=="Laws"||group=="Events"||group=="Nations"||group=="Parameters"?"Item":"string"))return false;
                index++;
                needed=compatible&&Groups[group].Contains(index);
                hasText=false;
                if(needed&&r.IsEmptyElement){reason="empty "+group+" #"+index;return false;}
            }
            if(needed&&(r.NodeType==XmlNodeType.Text||r.NodeType==XmlNodeType.CDATA)&&!string.IsNullOrWhiteSpace(r.Value))hasText=true;
            if(r.Depth==2&&r.NodeType==XmlNodeType.EndElement&&needed&&!hasText){
                reason="blank "+group+" #"+index;return false;
            }
            if(r.Depth==1&&r.NodeType==XmlNodeType.EndElement){
                foreach(int id in Groups[group])if(id<0||id>index){reason="missing "+group+" #"+id;return false;}
                group=null;
            }
        }
        foreach(string name in Groups.Keys)if((compatible||name=="Laws")&&!checkedGroups.Contains(name)){
            reason="missing XML section "+name;return false;
        }
        reason=system?null:"missing System texts";
        return system;
    }
}
