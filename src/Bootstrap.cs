using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Web.Script.Serialization;

internal static class Bootstrap {
    public sealed class Entry {public string File {get;set;} public string Hash {get;set;}}
    static byte[] Resource(string name){
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using(var mem=new MemoryStream()){
            if(stream==null)throw new IOException("Missing embedded resource "+name);
            stream.CopyTo(mem);return mem.ToArray();
        }
    }
    internal static string Digest(Stream stream){
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
    }
    public static string Hash(string path){using(var f=File.OpenRead(path))return Digest(f);}
    public static void Plain(string path){
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("Unexpected file or folder link: "+path);
    }
    public static void Folder(string path){
        if(Directory.Exists(path)){Plain(path);return;}
        var parent=Directory.GetParent(path);
        if(parent!=null)Folder(parent.FullName);
        Directory.CreateDirectory(path);Plain(path);
    }
    static void Store(string path,byte[] bytes,string hash){
        if(hash!=null && Digest(new MemoryStream(bytes))!=hash)throw new IOException("Unexpected contents for "+Path.GetFileName(path));
        Folder(Path.GetDirectoryName(path));
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllBytes(temp,bytes);
            if(File.Exists(path)){
                Plain(path);File.Replace(temp,path,null);
            }else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    static byte[] Payload(string file){
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Runtime.zip")){
            if(stream==null)throw new IOException("Missing bundled runtime. Obtain a complete launcher from the host.");
            using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
                var entry=zip.GetEntry(file.Replace('\\','/'));
                if(entry==null)throw new IOException("Missing bundled file "+file+". Obtain a complete launcher from the host.");
                using(var src=entry.Open())using(var mem=new MemoryStream()){src.CopyTo(mem);return mem.ToArray();}
            }
        }
    }
    static bool Valid(string path,string expected){
        if(!File.Exists(path))return false;
        Plain(path);return Hash(path)==expected;
    }
    static void Text(string path,string content){
        if(File.Exists(path)){Plain(path);if(File.ReadAllText(path)==content)return;}
        Store(path,Encoding.UTF8.GetBytes(content),null);
    }
    static void RejectUnknown(string dir,HashSet<string> allowed){
        if(!Directory.Exists(dir))return;
        Plain(dir);
        foreach(string file in Directory.GetFiles(dir,"*.dll")){
            if(!allowed.Contains(file))throw new IOException("Extra DLL in the Threadbound profile. Move it aside first: "+file);
        }
        foreach(string d in Directory.GetDirectories(dir))RejectUnknown(d,allowed);
    }
    public static string Prepare(string game,string root,string runtime){
        var entries=new JavaScriptSerializer().Deserialize<Entry[]>(Encoding.UTF8.GetString(Resource("verified.json")).TrimStart('\uFEFF'));
        var files=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var e in entries)files.Add(e.File,e.Hash);
        foreach(string file in new[]{Launch.Game+".exe",Launch.Game+@"_Data\Managed\Assembly-CSharp.dll","UnityPlayer.dll","UnityCrashHandler64.exe"}){
            if(!Valid(Path.Combine(game,file),files[file]))throw new IOException("Silksong version mismatch. Requires Windows Steam build 27590378. Check the game files in Steam and use a matching Threadbound release.");
        }
        string bep=Path.Combine(root,"BepInEx");
        Folder(root);Folder(runtime);Folder(bep);
        var allowed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var e in entries)if(e.File.StartsWith(@"BepInEx\"))allowed.Add(Path.Combine(root,e.File));
        foreach(var dir in new[]{"plugins","patchers","core"})RejectUnknown(Path.Combine(bep,dir),allowed);
        string saves=Path.Combine(bep,"ThreadboundSaves");
        Folder(saves);
        foreach(string account in Directory.GetDirectories(saves))Plain(account);
        foreach(var e in entries){
            if(e.File.StartsWith(Launch.Game+"_Data\\") || e.File=="doorstop_config.ini")continue;
            string path=Path.Combine(e.File.StartsWith(@"BepInEx\")?root:runtime,e.File);
            if(Valid(path,e.Hash))continue;
            string source=Path.Combine(game,e.File);
            byte[] data;
            if(e.File==Launch.Game+".exe" || e.File=="UnityPlayer.dll" || e.File=="UnityCrashHandler64.exe")
                data=File.ReadAllBytes(source);
            else if(Path.GetFileName(e.File).StartsWith("Threadbound.",StringComparison.Ordinal))
                data=Resource(Path.GetFileName(e.File));
            else data=Payload(e.File);
            Store(path,data,e.Hash);
        }
        string cfg=Path.Combine(bep,@"config\BepInEx.cfg");
        if(!File.Exists(cfg)){
            var text=Encoding.UTF8.GetString(Payload("BepInEx/config/BepInEx.cfg"));
            text=new System.Text.RegularExpressions.Regex(@"(?s)(\[Logging.Console\].*?Enabled = )true").Replace(text,"$1false",1);
            Text(cfg,text);
        }
        string notices=Path.Combine(root,"ThirdParty.zip");
        byte[] credits=Resource("ThirdParty.zip");
        string checksum=Digest(new MemoryStream(credits));
        if(!Valid(notices,checksum))Store(notices,credits,checksum);
        string preloader=Path.Combine(bep,@"core\BepInEx.Preloader.dll");
        Text(Path.Combine(runtime,"doorstop_config.ini"),"[General]\r\nenabled=true\r\ntarget_assembly="+preloader+"\r\n");
        Console.WriteLine("Verified the game and bundled mods. Co-op saves: "+saves);
        return preloader;
    }
}
