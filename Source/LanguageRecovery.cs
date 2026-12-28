// SPDX-License-Identifier: MIT
using System;
using System.IO;
using System.Collections.Generic;
using System.Text.Json;
using Match = Community.LG2.ScenarioCompatibility.Match;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Lawgivers;
using UnityEngine;

namespace Community.LG2;

[BepInPlugin("community.lg2.language-recovery","Language Recovery","0.3.0")]
[BepInProcess("Lawgivers II.exe")]
public sealed class LanguageRecovery : BasePlugin
{
    internal static ManualLogSource log;
    static readonly JsonDocumentOptions Options = new() { AllowTrailingCommas=true };
    public override void Load()
    {
        log=Log;
        try {
            int? build=InstalledBuild();
            if (build.HasValue && build.Value < 8768) {
                log.LogInfo($"Ignore: build {build} is below 8768."); return;
            }
            if (!build.HasValue) log.LogWarning("Unknown game build. Attempting recovery hook.");
            new Harmony("community.lg2.language-recovery").Patch(
                AccessTools.Method(typeof(Scenario),"LoadLocalizations",Type.EmptyTypes),
                prefix:new HarmonyMethod(typeof(LanguageRecovery),nameof(Recover)));
            try { AddComponent<RecoveryNotice>(); } catch(Exception e){log.LogWarning("Notice unavailable: "+e.Message);}
            log.LogInfo($"Ready for build {build?.ToString() ?? "unknown"}. Missing scenario language records only.");
        } catch(Exception e) { log.LogError("Inactive: "+e.GetType().Name); }
    }

    static int? InstalledBuild()
    {
        int? newest=null;
        try {
            foreach (var path in Directory.EnumerateFiles(Paths.GameRootPath,"Build *.json")) {
                var name=Path.GetFileNameWithoutExtension(path);
                int.TryParse(name.Substring(6),out int build);
                try {
                    using var doc=JsonDocument.Parse(File.ReadAllBytes(path),Options);
                    if (doc.RootElement.TryGetProperty("build",out var field) &&
                        int.TryParse(field.ToString(),out int value) && value>0) build=value;
                } catch (Exception e) {
                    log.LogWarning("Cannot read "+name+": "+e.Message);
                }
                if (build>0 && (!newest.HasValue || build>newest.Value)) newest=build;
            }
        } catch (Exception e) { log.LogWarning("Build detection: "+e.Message); }
        return newest;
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

    static void Find(ScenarioCompatibility saved,List<string> exact,List<string> compatible)
    {
        foreach(string dir in Roots()){
            try{
                foreach(string file in Directory.EnumerateFiles(dir,"*.scenario")){
                    try{
                        if(!Plain(file)||new FileInfo(file).Length>64*1024*1024)continue;
                        using var doc=JsonDocument.Parse(File.ReadAllBytes(file),ScenarioCompatibility.Options);
                        var match=saved.Check(doc.RootElement,out var reason);
                        if(match==Match.None){
                            if(reason!=null)log.LogWarning("Scenario rejected: "+reason);
                            continue;
                        }
                        var dirs=match==Match.Exact?exact:compatible;
                        if(!dirs.Contains(dir))dirs.Add(dir);
                        var info=doc.RootElement.GetProperty("info");
                        log.LogInfo(match+" scenario candidate: "+info.GetProperty("version")+" / build "+info.GetProperty("build"));
                    }catch(Exception e){log.LogDebug("Scenario skipped: "+e.GetType().Name);}
                }
            }catch(IOException){continue;}catch(UnauthorizedAccessException){continue;}
        }
    }

    static string ReadXml(string dir,string name)
    {
        var path=Path.Combine(dir,name+".xml");
        if(!File.Exists(path)||!Plain(path)||new FileInfo(path).Length>16*1024*1024)return null;
        return File.ReadAllText(path);
    }

    static string ReadLanguage(List<string> dirs,string name,ScenarioCompatibility saved,
        out bool ambiguous,out int copied,out int placeholders)
    {
        ambiguous=false;copied=placeholders=0;
        if(string.IsNullOrEmpty(name)||name.Length>60)return null;
        foreach(char c in name)if(!char.IsLetterOrDigit(c)&&c!='-'&&c!='_'&&c!=' ')return null;
        string xml=null;
        foreach(string dir in dirs){
            try{
                var text=ReadXml(dir,name);
                if(text==null)continue;
                string english=null;
                if(name!="English"){
                    try{english=ReadXml(dir,"English");}
                    catch(IOException){}catch(UnauthorizedAccessException){}
                }
                var repaired=saved.Repair(text,english,out int fromEnglish,out int unknown,out var reason);
                if(repaired==null){log.LogWarning("Skipped "+name+" XML: "+reason);continue;}
                if(xml!=null && xml!=repaired){
                    log.LogWarning("Different matching "+name+" files. Skipping ambiguous language.");
                    ambiguous=true;return null;
                }
                xml=repaired;copied=fromEnglish;placeholders=unknown;
            }catch(Exception e){log.LogWarning("Cannot read "+name+" XML: "+e.GetType().Name);}
        }
        return xml;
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
            var saved=new ScenarioCompatibility(s.info.name,s.info.author,s.info.version,s.info.build,s.info.fileVersion);
            int maxId=0;
            foreach(var law in s.laws){saved.Add("Laws",law.id);maxId=Math.Max(maxId,law.id);}
            if(s.lawArticles!=null)foreach(var row in s.lawArticles)saved.Add("LawArticles",row.id);
            if(s.lawCommas!=null)foreach(var row in s.lawCommas)saved.Add("LawCommas",row.id);
            if(s.events!=null)foreach(var row in s.events)saved.Add("Events",row.id);
            if(s.buildings!=null)foreach(var row in s.buildings)saved.Add("Buildings",row.id);
            if(s.parameters!=null)foreach(var row in s.parameters)saved.Add("Parameters",row.id);
            if(s.resources!=null)foreach(var row in s.resources)saved.Add("Resources",row.id);
            if(s.nations!=null)foreach(var row in s.nations)saved.Add("Nations",row.id);
            if(s.cities!=null)foreach(var row in s.cities)saved.Add("Cities",row.id);
            if(s.media!=null)foreach(var row in s.media)saved.Add("Media",row.id);
            if(s.competences!=null)foreach(var row in s.competences)saved.Add("Competences",row.id);
            if(s.regions!=null)foreach(var row in s.regions)saved.Add("Regions",row.id);
            var exact=new List<string>();var compatible=new List<string>();
            log.LogInfo("Save scenario: "+saved.Name+" "+saved.Version+" / build "+saved.Build+" / format "+saved.Format);
            Find(saved,exact,compatible);
            if(exact.Count==0&&compatible.Count==0){log.LogWarning("No matching installed scenario. Check name, author, format, version and saved IDs.");return;}
            int restored=0,englishRows=0,unknownRows=0;bool usedFallback=false;
            foreach(int key in pending){
                try{
                    if(key<1||key>Language.localizations.Count)continue;
                    var loc=Language.localizations[key-1];
                    string name=loc.NameEnglish;
                    var xml=ReadLanguage(exact,name,saved,out var ambiguous,out int copied,out int placeholders);
                    bool fallback=xml==null&&!ambiguous;
                    if(fallback)xml=ReadLanguage(compatible,name,saved,out _,out copied,out placeholders);
                    if(xml==null){log.LogWarning("No unique usable XML for language #"+key);continue;}
                    var data=Language.Deserialize(xml)?.Cast<Language.Data>();
                    if(data?.System==null||data.Laws==null||data.Laws.Length<=maxId)continue;
                    s.localizations[key].languageData=data;
                    restored++;usedFallback|=fallback;
                    englishRows+=copied;unknownRows+=placeholders;
                    if(copied+placeholders>0)log.LogInfo(name+" entries repaired: "+copied+" English, "+placeholders+" placeholders.");
                    log.LogInfo("Recovered "+name+" from "+(fallback?"compatible scenario XML (fallback, in memory).":"scenario XML (in memory)."));
                }catch(Exception e){log.LogWarning("Skipped language #"+key+": "+e.GetType().Name);}
            }
            if(restored>0)RecoveryNotice.Schedule(restored,usedFallback,englishRows,unknownRows);
        } catch(Exception e){log.LogWarning("Recovery skipped: "+e.GetType().Name);}
    }
}


public sealed class RecoveryNotice : MonoBehaviour
{
    public RecoveryNotice(IntPtr ptr) : base(ptr) {}
    static int count,englishRows,unknownRows;
    static bool fallback;
    static long due, shown;
    static GUIStyle title, detail;

    internal static void Schedule(int restored,bool compatible,int copied,int placeholders)
    {
        count=restored;fallback=compatible;englishRows=copied;unknownRows=placeholders;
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
            float w=Math.Min(Screen.width-12,420*scale), h=(englishRows+unknownRows>0?100:72)*scale;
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
                GUI.Label(new Rect(x,y+37*scale,w,26*scale),(fallback?"Compatible scenario  ·  ":"Language Recovery  ·  ")+count+
                    (count==1?" language":" languages"),detail);
                if(englishRows+unknownRows>0)
                    GUI.Label(new Rect(x,y+63*scale,w,26*scale),
                        $"Entries repaired: {englishRows} English  ·  {unknownRows} placeholders",detail);
                if(now==shown)LanguageRecovery.log.LogInfo("Recovery notice displayed.");
            } finally { GUI.color=old; GUI.depth=depth; }
        } catch(Exception e){
            count=0;
            LanguageRecovery.log.LogWarning("Notice unavailable: "+e.Message);
        }
    }
}

