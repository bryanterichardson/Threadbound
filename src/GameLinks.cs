using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

// NTFS directory junctions require no symlink privilege. Only the three
// named links in the launcher runtime are created or removed. Never walk
// those directories recursively, and never write through them.
internal sealed class GameLinks : IDisposable {
    const uint DirectoryFlag=0x02000000, OpenLink=0x00200000;
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint disposition,uint flags,IntPtr template);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle h,uint code,byte[] input,int size,IntPtr output,int capacity,out int count,IntPtr overlapped);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern uint GetFinalPathNameByHandle(SafeFileHandle h,StringBuilder name,uint capacity,uint flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool RemoveDirectory(string path);
    readonly Dictionary<string,string> owned=new Dictionary<string,string>();
    static SafeFileHandle Open(string path,bool link){
        var h=CreateFile(path,link?0x40000000u:0,7,IntPtr.Zero,3,DirectoryFlag|(link?OpenLink:0),IntPtr.Zero);
        if(h.IsInvalid)throw new Win32Exception(Marshal.GetLastWin32Error(),"Cannot open "+path);
        return h;
    }
    static string Resolved(string path){
        using(var h=Open(path,false)){
            var name=new StringBuilder(4096);
            uint n=GetFinalPathNameByHandle(h,name,(uint)name.Capacity,0);
            if(n==0 || n>=name.Capacity)throw new IOException("Cannot verify "+path);
            return name.ToString();
        }
    }
    static bool Matches(string path,string resolved){
        return (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0 &&
            String.Equals(Resolved(path),resolved,StringComparison.OrdinalIgnoreCase);
    }
    static void Create(string path,string target){
        string nt=@"\??\"+target;
        int a=nt.Length*2,b=target.Length*2;
        byte[] buffer=new byte[20+a+b];
        using(var w=new BinaryWriter(new MemoryStream(buffer))){
            w.Write(0xA0000003u);
            w.Write(checked((ushort)(buffer.Length-8)));w.Write((ushort)0);
            w.Write((ushort)0);w.Write((ushort)a);w.Write((ushort)(a+2));w.Write((ushort)b);
            w.Write(Encoding.Unicode.GetBytes(nt+"\0"+target+"\0"));
        }
        Directory.CreateDirectory(path);
        using(var h=Open(path,true)){
            int done;
            if(!DeviceIoControl(h,0x900A4,buffer,buffer.Length,IntPtr.Zero,0,out done,IntPtr.Zero))
                throw new IOException("Cannot link the Steam data. Use a local NTFS folder. "+new Win32Exception(Marshal.GetLastWin32Error()).Message);
        }
    }
    public void Attach(string runtime,string game){
        foreach(var part in new[]{Launch.Game+"_Data","MonoBleedingEdge","D3D12"}){
            string path=Path.Combine(runtime,part),target=Path.Combine(game,part);
            string final=Resolved(target);
            if(!Directory.Exists(path))Create(path,target);
            if(!Matches(path,final))throw new IOException("Refusing to replace an unexpected folder or link: "+path);
            owned.Add(path,final);
        }
    }
    public void Dispose(){
        foreach(var kv in owned){
            try{
                // RemoveDirectory on a junction unlinks just the junction.
                if(Matches(kv.Key,kv.Value) && !RemoveDirectory(kv.Key))
                    Console.Error.WriteLine("Link still in use: "+kv.Key);
            }catch(IOException e){Console.Error.WriteLine(e.Message);}
        }
        owned.Clear();
    }
}
