using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

internal static class Launch {
    internal const string Game="Hollow Knight Silksong";
    static bool Running(string name){
        Process[] ps=Process.GetProcessesByName(name);
        foreach(Process p in ps)p.Dispose();
        return ps.Length!=0;
    }
    static bool Inside(string path,string parent){
        return (path.TrimEnd('\\')+"\\").StartsWith(parent.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);
    }
    static bool Verified(string log,DateTime since){
        if(!File.Exists(log) || File.GetLastWriteTimeUtc(log)<since)return false;
        try{
            using(var file=new FileStream(log,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            using(var reader=new StreamReader(file)){
                string text=reader.ReadToEnd();
                return text.Contains("THREADBOUND VERIFIED:") && text.Contains("Threadbound party ready") && text.Contains("Threadbound host ready");
            }
        }catch(IOException){return false;}
    }
    static void Run(string root,string runtime,string preloader,bool smoke){
        string log=Path.Combine(root,@"BepInEx\LogOutput.log");
        string exe=Path.Combine(runtime,Game+".exe");
        string ticket=Guid.NewGuid().ToString("N");
        var start=new ProcessStartInfo(exe){
            WorkingDirectory=runtime,UseShellExecute=false,
            Arguments="--doorstop-enabled true --doorstop-target-assembly \""+preloader+"\""+
                (smoke?" -threadbound-launch-check "+ticket+" -screen-fullscreen 0 -screen-width 960 -screen-height 540"+
                    " -logFile \""+Path.Combine(root,@"BepInEx\TitleCheck.log")+"\"":"")
        };
        if(smoke)start.WindowStyle=ProcessWindowStyle.Hidden;
        Console.WriteLine("Starting Silksong. Wait for THREADBOUND / CO-OP SAVES before choosing a slot.");
        var recovery=new Recovery(root);
        recovery.Capture(false);
        var since=DateTime.UtcNow;
        start.RedirectStandardOutput=true;
        start.RedirectStandardError=true;
        using(var trace=new StreamWriter(Path.Combine(runtime,"UnityStartup.log"),false))
        using(var proc=SteamOverlay.Start(start)){
            if(proc==null)throw new IOException("Silksong failed to start.");
            trace.AutoFlush=true;
            DataReceivedEventHandler record=(sender,line)=>{
                if(line.Data==null)return;
                try{lock(trace)trace.WriteLine(line.Data);}catch(IOException){}catch(ObjectDisposedException){}
            };
            proc.OutputDataReceived+=record;proc.ErrorDataReceived+=record;
            proc.BeginOutputReadLine();proc.BeginErrorReadLine();
            bool ok=false;
            while(!proc.WaitForExit(500)){
                recovery.Capture(true);
                if(ok)continue;
                if(Verified(log,since)){
                    ok=true;Console.WriteLine("Co-op saves and multiplayer verified. Enjoy the game!");
                }else if((DateTime.UtcNow-since).TotalSeconds>90){
                    Console.Error.WriteLine("Unable to verify co-op. Do not select a save. Please close Silksong.");
                    proc.WaitForExit();break;
                }
            }
            proc.WaitForExit();
            recovery.Capture(false);
            if(!ok && !Verified(log,since))throw new IOException("Co-op startup was not verified. Check "+log);
            if(smoke){
                string marker=Path.Combine(root,@"BepInEx\TitleCheck.txt");
                if(!File.Exists(marker) || File.ReadAllText(marker)!=ticket)
                    throw new IOException("The title screen check did not complete.");
                Console.WriteLine("Verified title screen and clean exit.");
            }
        }
    }
    static int Main(string[] args){
        bool check=false,smoke=false,portable=false;
        try{
            string game=null;
            for(int i=0;i<args.Length;i++){
                if(args[i]=="--check")check=true;
                else if(args[i]=="--test-launch")smoke=true;
                else if(args[i]=="--portable")portable=true;
                else if(args[i]=="--game" && i+1<args.Length)game=Path.GetFullPath(args[++i]);
                else throw new ArgumentException("Options: --check, --test-launch, --portable, --game \"Silksong folder\"");
            }
            using(var mutex=new Mutex(false,@"Local\Threadbound.Silksong.Launcher")){
                try{if(!mutex.WaitOne(0))throw new IOException("Threadbound is already starting or running.");}
                catch(AbandonedMutexException){}
                game=game??SteamLibrary.Find();
                Console.WriteLine("Steam installation: "+game);
                if(Running(Game))throw new IOException("Close Silksong before starting Threadbound.");
                if(!check && !Running("steam"))throw new IOException("Start Steam, then open Threadbound again.");
                if(!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOORSTOP_DISABLE")))
                    throw new IOException("The mod loader is disabled.");
                var here=new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
                string legacy=here.Parent==null?null:Path.Combine(here.Parent.FullName,@"work\game");
                bool existing=!portable && here.Name.Equals("dist",StringComparison.OrdinalIgnoreCase) &&
                    legacy!=null && Directory.Exists(Path.Combine(legacy,@"BepInEx\ThreadboundSaves"));
                string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string root=existing?legacy:portable?Path.Combine(here.FullName,"ThreadboundData"):
                    Path.Combine(local,@"Threadbound\Silksong");
                string runtime=existing?Path.Combine(here.Parent.FullName,@"work\LinkedLaunch"):Path.Combine(root,"Runtime");
                if(existing)Bootstrap.Plain(Path.Combine(here.Parent.FullName,"work"));
                if(Inside(root,game) || Inside(runtime,game) || Inside(game,runtime))
                    throw new IOException("Keep the launcher data outside Steam's game directory.");
                string preloader=Bootstrap.Prepare(game,root,runtime);
                using(var links=new GameLinks()){
                    links.Attach(runtime,game);
                    Console.WriteLine("Linked Steam data. No second installation required.");
                    if(!check)Run(root,runtime,preloader,smoke);
                }
                return 0;
            }
        }catch(Exception e){
            string error="Threadbound could not start.\n\n"+e.Message;
            Console.Error.WriteLine(error);
            if(args.Length==0 && Environment.UserInteractive)MessageBox.Show(error,"Threadbound",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            return 1;
        }
    }
}
