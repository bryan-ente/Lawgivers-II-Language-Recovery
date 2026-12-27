// SPDX-License-Identifier: MIT
using System;
using System.IO;
using System.Collections.Generic;
using System.Text.Json;
using System.Xml;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Lawgivers;
using UnityEngine;

namespace Community.LG2;

[BepInPlugin("community.lg2.language-recovery","Language Recovery","0.1.1")]
[BepInProcess("Lawgivers II.exe")]
public sealed class LanguageRecovery : BasePlugin
{
    internal static ManualLogSource log;
    static readonly JsonDocumentOptions Options = new() { AllowTrailingCommas=true };
    public override void Load()
    {
        log=Log;
        try {
            string marker=Path.Combine(Paths.GameRootPath,"Build 8768.json");
            if (!File.Exists(marker) || !Supported(marker)) {
                log.LogWarning("Inactive: expected Windows build 8768 / 0.17.12."); return;
            }
            new Harmony("community.lg2.language-recovery").Patch(
                AccessTools.Method(typeof(Scenario),"LoadLocalizations",Type.EmptyTypes),
                prefix:new HarmonyMethod(typeof(LanguageRecovery),nameof(Recover)));
            try { AddComponent<RecoveryNotice>(); } catch(Exception e){log.LogWarning("Notice unavailable: "+e.Message);}
            log.LogInfo("Ready for build 8768. Missing scenario language records only.");
        } catch(Exception e) { log.LogError("Inactive: "+e.GetType().Name); }
    }

    static bool Supported(string marker)
    {
        using var doc=JsonDocument.Parse(File.ReadAllBytes(marker),Options);
        var j=doc.RootElement;
        return j.GetProperty("build").ToString()=="8768" && j.GetProperty("version").GetString()=="0.17.12";
    }

    static bool Plain(string p) => (File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    static IEnumerable<string> Dirs(string p)
    {
        if(!Directory.Exists(p)||!Plain(p))yield break;
        yield return p;
        foreach(var dir in Directory.EnumerateDirectories(p))
            if(Plain(dir))yield return dir;
    }
    static IEnumerable<string> Roots()
    {
        string game=Paths.GameRootPath;
        foreach(var p in Dirs(Path.Combine(game,"Scenarios")))yield return p;
        var common=Directory.GetParent(game);
        if(!string.Equals(common?.Name,"common",StringComparison.OrdinalIgnoreCase)||common.Parent==null)yield break;
        string workshop=Path.Combine(common.Parent.FullName,"workshop","content","1407180");
        if(!Directory.Exists(workshop)||!Plain(workshop))yield break;
        foreach(var dir in Directory.EnumerateDirectories(workshop))
            if(ulong.TryParse(Path.GetFileName(dir),out _))
                foreach(var p in Dirs(dir))yield return p;
    }

    static bool Matches(string path,Scenario s,HashSet<int> ids)
    {
        if(!Plain(path)||new FileInfo(path).Length>64*1024*1024)return false;
        using var doc=JsonDocument.Parse(File.ReadAllBytes(path),Options);
        var j=doc.RootElement;
        var info=j.GetProperty("info");
        if(info.GetProperty("name").GetString()!=s.info.name ||
           info.GetProperty("version").GetString()!=s.info.version ||
           info.GetProperty("author").GetString()!=s.info.author ||
           info.GetProperty("build").GetInt32()!=s.info.build ||
           info.GetProperty("fileVersion").GetInt32()!=s.info.fileVersion)return false;
        var laws=j.GetProperty("laws");
        if(laws.GetArrayLength()!=ids.Count)return false;
        var missing=new HashSet<int>(ids);
        foreach(var law in laws.EnumerateArray())
            if(!missing.Remove(law.GetProperty("id").GetInt32()))return false;
        return missing.Count==0;
    }

    static string ReadLanguage(List<string> dirs,string name,int maxId)
    {
        if(string.IsNullOrEmpty(name)||name.Length>60)return null;
        foreach(char c in name)if(!char.IsLetterOrDigit(c)&&c!='-'&&c!='_'&&c!=' ')return null;
        string xml=null;
        foreach(string dir in dirs){
            var file=Path.Combine(dir,name+".xml");
            if(!File.Exists(file)||!Plain(file)||new FileInfo(file).Length>16*1024*1024)continue;
            var text=File.ReadAllText(file);
            if(xml!=null && xml!=text){log.LogWarning("Different matching "+name+" files. Skipping ambiguous language.");return null;}
            xml=text;
        }
        if(xml==null)return null;
        var settings=new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit, XmlResolver=null, MaxCharactersInDocument=16777216 };
        using var reader=XmlReader.Create(new StringReader(xml),settings);
        if(reader.MoveToContent()!=XmlNodeType.Element||reader.LocalName!="Data")return null;
        bool system=false,laws=false;int count=0;
        while(reader.Read()){
            if(reader.Depth>48)return null;
            if(reader.Depth==1&&reader.NodeType==XmlNodeType.Element){
                system|=reader.LocalName=="System"&&!reader.IsEmptyElement;
                laws=reader.LocalName=="Laws";
            }
            if(laws&&reader.Depth==2&&reader.NodeType==XmlNodeType.Element&&reader.LocalName=="Item")count++;
        }
        return system&&count>maxId?xml:null;
    }

    // Prefix only populates missing in-memory fields. Original game code always runs.
    static void Recover(Scenario __instance)
    {
        try {
            var s=__instance;
            if(s==null||s.localizations==null||s.info==null||s.laws==null||Language.localizations==null)return;
            var pending=new List<int>();
            foreach(var pair in s.localizations){
                var record=pair.Value;
                if(record!=null && record.languageData==null && (record.data==null||record.data.Length==0))
                    pending.Add(pair.Key);
            }
            if(pending.Count==0)return;
            var ids=new HashSet<int>();int maxId=0;
            foreach(var law in s.laws){ids.Add(law.id);maxId=Math.Max(maxId,law.id);}
            var dirs=new List<string>();
            foreach(string dir in Roots()){
                foreach(string file in Directory.EnumerateFiles(dir,"*.scenario")){
                    try{if(Matches(file,s,ids)){dirs.Add(dir);break;}}
                    catch(Exception){continue;}
                }
            }
            if(dirs.Count==0){log.LogWarning("No matching installed scenario. Check name, author, version, build and law IDs.");return;}
            int restored=0;
            foreach(int key in pending){
                try{
                    if(key<1||key>Language.localizations.Count)continue;
                    var loc=Language.localizations[key-1];
                    string name=loc.NameEnglish;
                    var xml=ReadLanguage(dirs,name,maxId);
                    if(xml==null){log.LogWarning("No unique complete XML for language #"+key);continue;}
                    var data=Language.Deserialize(xml)?.Cast<Language.Data>();
                    if(data?.System==null||data.Laws==null||data.Laws.Length<=maxId)continue;
                    s.localizations[key].languageData=data;
                    restored++;
                    log.LogInfo("Recovered "+name+" from scenario XML (in memory).");
                }catch(Exception e){log.LogWarning("Skipped language #"+key+": "+e.GetType().Name);}
            }
            if(restored>0)RecoveryNotice.Schedule(restored);
        } catch(Exception e){log.LogWarning("Recovery skipped: "+e.GetType().Name);}
    }
}


public sealed class RecoveryNotice : MonoBehaviour
{
    public RecoveryNotice(IntPtr ptr) : base(ptr) {}
    static int count;
    static long due, shown;
    static GUIStyle title, detail;

    internal static void Schedule(int restored)
    {
        count=restored;
        due=Environment.TickCount64+1000;
        shown=0;
    }

    void OnGUI()
    {
        if(count==0 || Environment.TickCount64<due)return;
        try {
            if(UnityEngine.Event.current.type!=EventType.Repaint)return;
            long now=Environment.TickCount64;
            if(shown==0)shown=now;
            long elapsed=now-shown;
            if(elapsed>=9000){count=0;return;}
            float alpha=Math.Min(1f,(9000-elapsed)/700f);
            float scale=Math.Clamp(Screen.width/1600f,0.8f,1.8f);
            float w=Math.Min(Screen.width-12,420*scale), h=72*scale;
            float x=(Screen.width-w)/2, y=18*scale;
            var old=GUI.color;
            int depth=GUI.depth;
            try {
                GUI.depth=-10000;
                title??=new GUIStyle(){alignment=TextAnchor.MiddleCenter};
                detail??=new GUIStyle(){alignment=TextAnchor.MiddleCenter};
                title.normal.textColor=detail.normal.textColor=Color.white;
                title.fontSize=(int)(20*scale);
                detail.fontSize=(int)(16*scale);
                GUI.color=new Color(.045f,.09f,.16f,.97f*alpha);
                GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);
                GUI.color=new Color(.35f,1f,.77f,alpha);
                GUI.DrawTexture(new Rect(x,y,5*scale,h),Texture2D.whiteTexture);
                GUI.Label(new Rect(x,y+5*scale,w,34*scale),"Language data restored",title);
                GUI.color=new Color(1,1,1,alpha);
                GUI.Label(new Rect(x,y+37*scale,w,26*scale),"Language Recovery  ·  "+count+
                    (count==1?" language":" languages"),detail);
                if(now==shown)LanguageRecovery.log.LogInfo("Recovery notice displayed.");
            } finally { GUI.color=old; GUI.depth=depth; }
        } catch(Exception e){
            count=0;
            LanguageRecovery.log.LogWarning("Notice unavailable: "+e.Message);
        }
    }
}

