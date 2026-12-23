using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using Mono.Cecil;
using Mono.Cecil.Cil;

// BepInEx 5 preloader. Changes the in-memory assembly only, before save discovery.
public static class ThreadboundSaves {
    public static IEnumerable<string> TargetDLLs { get { yield return "Assembly-CSharp.dll"; } }
    public static void Patch(AssemblyDefinition assembly) {
        var module = assembly.MainModule;
        if (module.Mvid.ToString()!="0f04ab70-e438-45ea-a360-a5dc129ea0d7")
            throw new NotSupportedException("Threadbound requires Silksong 1.1.33404. Do not select a save.");
        var awake = module.GetType("DesktopPlatform").Methods.Single(m=>m.Name=="Awake");
        var directory = module.GetType("Platform").Methods.Single(m=>m.Name=="get_UserDataDirectory");
        var targets = new[]{awake,directory}.Select(m=>m.Body.Instructions.Single(i=>
            i.OpCode==OpCodes.Call && i.Operand.ToString()=="System.String UnityEngine.Application::get_persistentDataPath()")).ToArray();
        if(targets[0].Next.OpCode!=OpCodes.Stfld || ((FieldReference)targets[0].Next.Operand).Name!="saveDirPath")
            throw new InvalidOperationException("Unrecognized save layout");
        var root=Path.GetFullPath(Path.Combine(BepInEx.Paths.BepInExRootPath,"ThreadboundSaves"));
        Directory.CreateDirectory(root);
        if((File.GetAttributes(root) & FileAttributes.ReparsePoint)!=0) throw new IOException("Save path is a link");
        foreach(var i in targets){ i.OpCode=OpCodes.Ldstr; i.Operand=root; }
        Console.WriteLine("[Threadbound] Patched desktop save root");
    }
}
