using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

// Unity creates its Direct3D device before Silksong calls Steamworks. Register
// the launcher with Steam first so Steam can see the child from its first frame.
internal static class SteamOverlay {
    // Windows Steam build 27590378. Use the game's own copy, never a DLL
    // beside the launcher or a library found on PATH.
    const string ApiHash="1ADD7F151FA644870A735AE86E68D1F019F296130D8E7C0A7ED3ECC7482DCCBC";
    const uint SearchDllDirectory=0x100,SearchSystem32=0x800;

    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
    [DllImport("kernel32.dll",ExactSpelling=true,CharSet=CharSet.Ansi)]
    static extern IntPtr GetProcAddress(IntPtr module,string name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int InitFlat([Out] byte[] error);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate void Shutdown();

    static Shutdown Connect(string runtime){
        var path=Path.Combine(runtime,Launch.Game+@"_Data\Plugins\x86_64\steam_api64.dll");
        IntPtr api;
        using(var file=File.OpenRead(path)){
            if(Bootstrap.Digest(file)!=ApiHash)throw new IOException("Unrecognized Steam API version.");
            api=LoadLibraryEx(path,IntPtr.Zero,SearchDllDirectory|SearchSystem32);
        }
        if(api==IntPtr.Zero)throw new IOException("Could not load the Steam API.");
        var init=(InitFlat)Marshal.GetDelegateForFunctionPointer(GetProcAddress(api,"SteamAPI_InitFlat"),typeof(InitFlat));
        var shutdown=(Shutdown)Marshal.GetDelegateForFunctionPointer(GetProcAddress(api,"SteamAPI_Shutdown"),typeof(Shutdown));

        // Steam looks for steam_appid.txt in the working directory. Bootstrap
        // already verified that file in the isolated runtime.
        string previous=Environment.CurrentDirectory;
        try{
            Environment.CurrentDirectory=runtime;
            if(init(new byte[1024])!=0)throw new IOException("Steam initialization failed.");
            return shutdown;
        }finally{Environment.CurrentDirectory=previous;}
    }

    public static Process Start(ProcessStartInfo start){
        Shutdown shutdown=null;
        try{shutdown=Connect(start.WorkingDirectory);}
        catch(Exception e){Console.Error.WriteLine("Starting without early Steam overlay support. "+e.Message);}
        // Start exactly once. Silksong owns its own Steam session from here.
        try{return Process.Start(start);}
        finally{
            if(shutdown!=null){
                try{shutdown();}
                catch(Exception e){Console.Error.WriteLine("Steam launcher cleanup failed. "+e.Message);}
            }
        }
    }
}
