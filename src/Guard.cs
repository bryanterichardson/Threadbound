using System;
using System.IO;
using BepInEx;
using UnityEngine;
using System.Reflection;

[BepInPlugin("threadbound.guard","Threadbound Save Guard","0.1.0")]
public sealed class Guard : BaseUnityPlugin {
    static bool SkipDirectoryCheck(){return false;}
    void Awake(){
        var t=HarmonyLib.AccessTools.TypeByName("SSMP.Ui.ConnectInterface");
        if(t!=null)new HarmonyLib.Harmony("threadbound.steamonly").Patch(HarmonyLib.AccessTools.Method(t,"BeginMatchmakingVersionCheck"),prefix:new HarmonyLib.HarmonyMethod(typeof(Guard),"SkipDirectoryCheck"));
    }
    bool verified;
    readonly int checkIndex=Array.IndexOf(Environment.GetCommandLineArgs(),"-threadbound-launch-check");
    float next;
    void Update(){
        if(verified){
            if(checkIndex>=0 &&
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().name=="Menu_Title" && Time.realtimeSinceStartup>19){
                string[] args=Environment.GetCommandLineArgs();
                if(checkIndex+1<args.Length){
                    string marker=Path.Combine(Paths.BepInExRootPath,"TitleCheck.txt");
                    if(!File.Exists(marker) || (File.GetAttributes(marker)&FileAttributes.ReparsePoint)==0)
                        File.WriteAllText(marker,args[checkIndex+1]);
                }
                Logger.LogInfo("THREADBOUND TITLE CHECK PASSED");Application.Quit();
            }
            return;
        }
        if(Time.realtimeSinceStartup<next)return;
        next=Time.realtimeSinceStartup+1;
        var dp=Platform.Current as DesktopPlatform;
        var actual=dp==null ? null : (string)typeof(DesktopPlatform).GetField("saveDirPath",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).GetValue(dp);
        if(dp==null || String.IsNullOrEmpty(actual)) return;
        var dir=Path.GetFullPath(actual);
        string root=Path.GetFullPath(Path.Combine(Paths.BepInExRootPath,"ThreadboundSaves"));
        var handler=dp.SaveRestoreHandler;
        var data=handler.GetType().GetField("DATA_PATH",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public);
        if(!String.Equals(Path.GetDirectoryName(dir),root,StringComparison.OrdinalIgnoreCase)
            || data==null || (string)data.GetValue(handler)!=actual
            || (Directory.Exists(dir) && (File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)){
            Logger.LogError("Isolation failed. Quitting before play."); Application.Quit(); return;
        }
        Directory.CreateDirectory(dir);
        verified=true;
        Logger.LogInfo("THREADBOUND VERIFIED: isolated account folder and restore handler. Game "+Application.version);
    }
    void OnGUI(){
        if(verified && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name!="Menu_Title")return;
        GUI.Box(new Rect(10,10,266,28), verified?"THREADBOUND    /    CO-OP SAVES":"Checking co-op saves...");
    }
}
