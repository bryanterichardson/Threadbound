using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

internal static class SteamLibrary {
    static readonly Regex Entry=new Regex(@"""(?<key>[^""]+)""\s*""(?<value>[^""]*)""");
    static IEnumerable<string> Values(string file,string key){
        if(!File.Exists(file))yield break;
        foreach(Match m in Entry.Matches(File.ReadAllText(file)))
            if(String.Equals(m.Groups["key"].Value,key,StringComparison.OrdinalIgnoreCase))
                yield return m.Groups["value"].Value.Replace(@"\\",@"\");
    }
    static string RegistryPath(string key,string name){
        try{return Registry.GetValue(key,name,null) as string;}
        catch(UnauthorizedAccessException){return null;}
    }
    static IEnumerable<string> Roots(){
        yield return RegistryPath(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath");
        yield return RegistryPath(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam","InstallPath");
        yield return RegistryPath(@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam","InstallPath");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam");
    }
    internal static string Find(IEnumerable<string> roots){
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string root in roots){
            if(String.IsNullOrWhiteSpace(root) || !Directory.Exists(root))continue;
            var libraries=new List<string>{root};
            libraries.AddRange(Values(Path.Combine(root,@"steamapps\libraryfolders.vdf"),"path"));
            foreach(string lib in libraries){
                if(!Directory.Exists(lib) || !seen.Add(Path.GetFullPath(lib)))continue;
                string apps=Path.Combine(lib,"steamapps"),manifest=Path.Combine(apps,"appmanifest_1030300.acf");
                if(!File.Exists(manifest))continue;
                foreach(string name in Values(manifest,"installdir")){
                    if(name=="." || name==".." || String.IsNullOrEmpty(name) || Path.GetFileName(name)!=name)continue;
                    string folder=Path.GetFullPath(Path.Combine(apps,"common",name));
                    if(File.Exists(Path.Combine(folder,Launch.Game+".exe")))return folder;
                }
            }
        }
        throw new IOException("Silksong was not found in the Steam libraries. Install it in Steam or use --game with its installation folder.");
    }
    public static string Find(){return Find(Roots());}
}
