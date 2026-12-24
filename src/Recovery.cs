using System;
using System.IO;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;

// Runs in the launcher, never on Unity's main thread. Keep the game save
// and the campaign receipt from the same quiet interval together.
internal sealed class Recovery {
    readonly string root;
    DateTime next;
    const string Format="yyyyMMdd-HHmmss-fff";
    public Recovery(string root){this.root=root;}

    public void Capture(bool running){
        var now=DateTime.UtcNow;
        if(running && now<next)return;
        next=now.AddMinutes(1);
        try{
            string saves=Path.Combine(root,@"BepInEx\ThreadboundSaves");
            if(!Directory.Exists(saves))return;
            Bootstrap.Plain(Path.Combine(root,"BepInEx"));
            Bootstrap.Plain(saves);
            foreach(string account in Directory.GetDirectories(saves)){
                Bootstrap.Plain(account);
                for(int i=1;i<=4;i++){
                    try{Snapshot(account,"user"+i,now,running);}
                    catch(Exception e){Warn(e);}
                }
            }
        }catch(Exception e){Warn(e);}
    }
    bool warned;
    void Warn(Exception e){
        if(warned)return;
        warned=true;
        Console.Error.WriteLine("Co-op backup skipped. "+e.Message);
    }
    static byte[] Read(string path){
        Bootstrap.Plain(path);
        using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            if(f.Length<1 || f.Length>16777216)throw new IOException("Unexpected save size.");
            var data=new byte[(int)f.Length];
            for(int i=0;i<data.Length;){
                int read=f.Read(data,i,data.Length-i);
                if(read==0)throw new EndOfStreamException();
                i+=read;
            }
            return data;
        }
    }
    static string[] Archives(string dir){
        return Directory.GetDirectories(dir).Where(f=>{
            DateTime stamp;
            return DateTime.TryParseExact(Path.GetFileName(f),Format,CultureInfo.InvariantCulture,DateTimeStyles.None,out stamp);
        }).OrderByDescending(f=>f,StringComparer.Ordinal).ToArray();
    }
    internal void Snapshot(string account,string slot,DateTime now,bool running){
        var names=new[]{slot+".dat",slot+".threadbound"};
        string save=Path.Combine(account,names[0]);
        if(!File.Exists(save) || File.Exists(save+".new") || File.Exists(Path.Combine(account,slot+".threadbound.tmp")))return;
        var existing=names.Where(n=>File.Exists(Path.Combine(account,n))).ToArray();
        if(running && existing.Any(n=>File.GetLastWriteTimeUtc(Path.Combine(account,n))>now.AddSeconds(-10)))return;
        string dir=Path.Combine(root,"Backups",Path.GetFileName(account),slot);
        Bootstrap.Folder(Path.Combine(root,"Backups"));
        Bootstrap.Folder(Path.GetDirectoryName(dir));
        Bootstrap.Folder(dir);
        string stamp=now.ToString(Format,CultureInfo.InvariantCulture);
        string last=Archives(dir).FirstOrDefault();
        if(running && last!=null && Path.GetFileName(last).StartsWith(stamp.Substring(0,11),StringComparison.Ordinal))return;
        var data=existing.ToDictionary(n=>n,n=>Read(Path.Combine(account,n)));
        if(!data.ContainsKey(names[0]))return;
        if(last!=null){
            Bootstrap.Plain(last);
            if(names.All(n=>File.Exists(Path.Combine(last,n))==data.ContainsKey(n) &&
                (!data.ContainsKey(n) || Read(Path.Combine(last,n)).SequenceEqual(data[n]))))return;
        }
        string tmp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp");
        Directory.CreateDirectory(tmp);
        try{
            foreach(var pair in data)File.WriteAllBytes(Path.Combine(tmp,pair.Key),pair.Value);
            foreach(string n in names){
                string path=Path.Combine(account,n);
                if(File.Exists(path)!=data.ContainsKey(n) || (data.ContainsKey(n) &&
                    (!data[n].SequenceEqual(Read(path)) || !data[n].SequenceEqual(Read(Path.Combine(tmp,n))))))return;
            }
            Directory.Move(tmp,Path.Combine(dir,stamp));
        }finally{if(Directory.Exists(tmp))RemoveCopy(tmp,names);}
        // Keep recent session boundaries, plus snapshots from distinct active hours and days.
        var hours=new HashSet<string>();var days=new HashSet<string>();
        int count=0;
        foreach(string file in Archives(dir)){
            string name=Path.GetFileName(file);
            bool hourly=hours.Add(name.Substring(0,11)) && hours.Count<=12;
            bool daily=days.Add(name.Substring(0,8)) && days.Count<=14;
            if(++count<=3 || hourly || daily)continue;
            RemoveCopy(file,names);
        }
    }
    static void RemoveCopy(string dir,string[] names){
        Bootstrap.Plain(dir);
        var files=Directory.GetFileSystemEntries(dir);
        if(files.Any(f=>!names.Contains(Path.GetFileName(f)) || !File.Exists(f)))return;
        foreach(var f in files)Bootstrap.Plain(f);
        foreach(var f in files)File.Delete(f);
        Directory.Delete(dir);
    }
}
