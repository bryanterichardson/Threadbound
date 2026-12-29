using System;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using UnityEngine;
namespace Threadbound {
    sealed class CampaignLink {
        internal static volatile Catalog catalog;
        int slot;
        int missingPollip=-1;
        uint appliedRest;
        readonly InventoryLink bag=new InventoryLink();
        public Funds Coins;
        public Sales Sales {get{return bag.Sales;}}
        float paymentUntil;
        public CampaignLink(){
            bag.Sales=new Sales(message=>{Tell(message);paymentUntil=Time.realtimeSinceStartup+2.5f;});
        }
        internal bool PendingWrite {get{return saving || bag.Settling;}}
        bool upgrade;
        public void ObserveDeath(){
            if(slot!=0 && GameManager.instance!=null && GameManager.instance.profileID==slot)bag.ObserveDeath(Host.LocalHosting());
        }
        string path;
        Progress accepted;
        bool fresh,dirty,saving,apply=true;
        float due,travelAfter;
        public string Notice;
        public float Until;
        public static string Folder(){
            var dp=Platform.Current as DesktopPlatform;
            string dir=Path.GetFullPath((string)AccessTools.Field(typeof(DesktopPlatform),"saveDirPath").GetValue(dp));
            if(Path.GetDirectoryName(dir)!=Path.GetFullPath(Path.Combine(Paths.BepInExRootPath,"ThreadboundSaves")) ||
                (File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException("Save isolation unavailable");
            return dir;
        }
        static string FileName(int id){return Path.Combine(Folder(),"user"+id+".threadbound");}
        public static void NewGame(GameManager __instance){
            string file=FileName(__instance.profileID);
            if(File.Exists(file))File.Move(file,file+"."+DateTime.UtcNow.Ticks);
        }
        void Tell(string message){
            Debug.Log("Threadbound "+message);Notice=message;Until=Time.realtimeSinceStartup+5;
        }
        void Write(Progress next){
            if(next.Campaign==0)throw new IOException("Missing campaign");
            string tmp=path+".tmp";
            File.WriteAllLines(tmp,new[]{next.Campaign.ToString(),next.Schema.ToString(),Convert.ToBase64String(next.Bits)});
            if(File.Exists(path))File.Replace(tmp,path,path+".prev");else File.Move(tmp,path);
            accepted=next;
        }
        void Bind(Progress world){
            string save=Path.Combine(Folder(),"user"+slot+".dat");
            if(File.Exists(save))File.Copy(save,path+".before-"+DateTime.UtcNow.Ticks+".dat");
            Write(world.Copy());
            Tell("Linked to campaign "+world.Campaign.ToString("X16").Substring(0,6));
        }
        bool Valid(State s){
            return s.Act!=0 && s.Mode!=Mode.Loading && !PlayerData.instance.HasStoredMemoryState &&
                !PlayerData.instance.bossRushMode && !GameManager.instance.IsMemoryScene() && !BossSceneController.IsBossScene;
        }
        public Progress Sample(State s){
            Coins=null;
            if(!Valid(s))return null;
            var p=PlayerData.instance;
            int id=GameManager.instance.profileID;
            if(id<1 || id>4)throw new IOException("No co-op slot "+id);
            if(catalog==null)catalog=new Catalog();
            var bits=catalog.Read(p);
            if(slot!=0 && id!=slot)throw new IOException("Changed slot during play");
            if(accepted==null){
                path=FileName(id);slot=id;
                fresh=s.Act==1 && (Readout.Room=="Tut_01" || Readout.Room=="Tut_01b") && p.playTime<600 && (s.Flags==0);
                var saved=new Progress{Schema=catalog.Schema,Bits=new byte[bits.Length]};
                if(File.Exists(path)){
                    var lines=File.ReadAllLines(path);
                    saved.Campaign=ulong.Parse(lines[0]);saved.Schema=uint.Parse(lines[1]);saved.Bits=Convert.FromBase64String(lines[2]);
                    upgrade=catalog.Upgrade(saved);
                    if(saved.Campaign==0 || saved.Schema!=catalog.Schema || saved.Bits.Length!=bits.Length)throw new IOException("Catalog changed");
                    if(Host.LocalHosting())missingPollip=catalog.MissingPollip(saved.Bits);
                    Tell("Loaded campaign "+saved.Campaign.ToString("X16").Substring(0,6));
                }else if(Host.LocalHosting()){
                    saved.Campaign=Progress.NewId();saved.Add(bits);Bind(saved);
                }
                accepted=saved;
            }
            var outgoing=accepted.Copy();outgoing.Process=CampaignServer.Local;outgoing.Fresh=fresh;
            outgoing.Schema=catalog.SessionSchema;
            if(upgrade && !Host.LocalHosting())catalog.HideNewFacts(bits);
            outgoing.Add(bits);
            // Include the repair in host snapshots until normal campaign apply persists it.
            if(missingPollip>=0){
                int i=missingPollip/8;
                byte bit=(byte)(1<<(missingPollip%8));
                if((accepted.Bits[i]&bit)!=0)missingPollip=-1;
                else outgoing.Bits[i]|=bit;
            }
            Coins=bag.Sample(s,Host.LocalHosting());
            return outgoing;
        }
        public bool Apply(Board b,uint rest){
            var w=b.World;
            if(w==null || accepted==null || b.Access!=Access.Active)return false;
            State s=Readout.Sample();
            if(!Valid(s))return false;
            if(GameManager.instance.profileID!=slot || w.Schema!=catalog.SessionSchema || w.Bits.Length!=accepted.Bits.Length ||
                (accepted.Campaign==0?!fresh:w.Campaign!=accepted.Campaign))throw new IOException("Wrong campaign");
            if(upgrade){
                File.Copy(path,path+".pre039-"+DateTime.UtcNow.Ticks);
                Bind(accepted);upgrade=false;
            }
            if(accepted.Campaign==0){
                var saved=w.Copy();saved.Schema=catalog.Schema;Bind(saved);
            }
            else if(!accepted.Contains(w.Bits)){
                var merged=accepted.Copy();merged.Add(w.Bits);Write(merged);apply=true;
                dirty=true;
            }
            if(bag.Apply(s,b.Money,Host.LocalHosting()))dirty=true;
            var me=Array.Find(b.Members,x=>x.Id==b.Self);
            // A reply from before our sit must never overwrite a fresh native checkpoint.
            if(b.RestSerial!=appliedRest && BenchSync.Known(b.Point) && me!=null &&
                me.S.Act==s.Act && me.S.Bench==rest && me.Room==Readout.Room && s.Mode!=Mode.Dead &&
                !(s.Mode==Mode.Resting && me.S.Mode!=Mode.Resting)){
                // Apply once per rest. Never continuously undo story respawns.
                appliedRest=b.RestSerial;
                if(BenchSync.Apply(b.Point)){dirty=true;Tell("Party checkpoint  /  "+b.Point.Room);}
            }
            if(b.Retry==0 && (s.Safe || s.Mode==Mode.Resting) && (!s.Engaged || catalog.Won(s.BattleId,accepted.Bits))){
                int count=apply?catalog.Grant(PlayerData.instance,accepted.Bits):0;
                apply=false;
                if(count!=0){dirty=true;if(Time.realtimeSinceStartup>=paymentUntil)Tell("Caught up on "+count+" unlock"+(count==1?"":"s"));}
                float now=Time.realtimeSinceStartup;
                if(dirty && !saving && !bag.Settling && now>=due && s.Safe){
                    saving=true;dirty=false;due=now+6;
                    GameManager.instance.SaveGame(ok=>{saving=false;if(!ok)dirty=true;Debug.Log("Threadbound saved campaign "+ok);});
                }
                if(b.Regroup && s.Safe && now>=travelAfter && s.Act==1 && Party.Origin(Readout.Room) && Encounter.Done(b.Event,Readout.Sample().Flags) && Readout.Room!=Encounter.Room(b.Event)){
                    travelAfter=now+6;Tell("Regrouping after victory");
                    GameManager.instance.BeginSceneTransition(new GameManager.SceneLoadInfo{SceneName=Encounter.Room(b.Event),EntryGateName=Encounter.Gate(b.Event),EntryDelay=.1f});
                    return false;
                }
            }
            return true;
        }
    }
}
