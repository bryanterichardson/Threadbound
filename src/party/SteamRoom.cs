using System;
using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using Steamworks;
using MP=SSMP.Game.SteamManager;
namespace Threadbound {
    public class Seat {
        public ulong Id;
        public string Name;
        public bool Ready;
        public byte Pinned=PartyRoom.Auto, ColorSlot, Number, LiveNumber;
        public CloakDesign Design;
        public bool UseAuto;
        public void ReadAppearance(string value){
            Pinned=PartyRoom.Auto;LiveNumber=0;Design=null;
            if(String.IsNullOrEmpty(value) || (value.Length!=1 && value.Length!=1+CloakDesign.Size))return;
            if(value[0]>='A' && value[0]<='T'){
                int state=value[0]-'A';
                Pinned=(byte)(state%4);LiveNumber=(byte)(state/4);
            }else if(value[0]!='-')return;
            if(value.Length>1)Design=CloakDesign.Parse(value.Substring(1));
        }
        public static string Appearance(byte slot,CloakDesign design,byte number=0){
            char tag=slot<4 && number<=4?(char)('A'+number*4+slot):'-';
            return tag+(design==null?"":design.Code);
        }
    }
    public sealed class PartyRoom {
        public const byte Auto=255;
        public ulong Lobby,Owner,Self;
        public Seat Mine {get{return People.First(s=>s.Id==Self);}}
        public Seat Holder(byte slot){
            return People.FirstOrDefault(p=>p.Pinned==slot && p.ColorSlot==slot);
        }
        public bool Available(byte slot){
            var holder=Holder(slot);
            return slot<4 && (holder==null || holder.Id==Self);
        }
        // Preserve live numbers across late joins. Waiting players may take
        // any unclaimed swatch, even when all four seats are occupied.
        public void AssignColors(){
            if(!Complete)return;
            People=People.OrderByDescending(p=>p.Id==Owner).ThenBy(p=>p.Id).ToArray();
            int numbers=0,colors=0;
            foreach(var p in People){
                p.Number=0;p.ColorSlot=Auto;
                if(p.LiveNumber==0 || p.LiveNumber>4 || (numbers&(1<<p.LiveNumber))!=0)continue;
                p.Number=p.LiveNumber;numbers|=1<<p.Number;
            }
            foreach(var p in People){
                if(p.Number!=0)continue;
                byte number=1;
                while((numbers&(1<<number))!=0)number++;
                p.Number=number;numbers|=1<<number;
            }
            People=People.OrderBy(p=>p.Number).ToArray();
            foreach(var p in People.OrderByDescending(x=>x.LiveNumber!=0)){
                if(p.Pinned>=4 || (colors&(1<<p.Pinned))!=0)continue;
                p.ColorSlot=p.Pinned;colors|=1<<p.Pinned;
            }
            foreach(var p in People){
                if(p.ColorSlot!=Auto)continue;
                byte slot=0;
                while((colors&(1<<slot))!=0)slot++;
                p.ColorSlot=slot;colors|=1<<slot;
            }
            var solids=new HashSet<uint>();
            foreach(var p in People.OrderByDescending(x=>x.LiveNumber!=0))
                p.UseAuto=p.Design!=null && p.Design.Solid && !solids.Add(p.Design.Fabric);
        }
        public bool Taken(uint rgb){
            return People.Any(p=>p.Id!=Self && p.Design!=null && p.Design.Solid && p.Design.Fabric==rgb);
        }
        public string Phase;
        public Seat[] People=new Seat[0];
        public bool Host {get{return Self!=0 && Owner==Self;}}
        public bool Complete {get{return People.Length>=1 && People.Length<=4 &&
            People.Any(x=>x.Id==Owner) && People.Any(x=>x.Id==Self) &&
            People.All(x=>x.Id!=0) && People.Select(x=>x.Id).Distinct().Count()==People.Length;}}
        public bool CanStart {get{return Host && Phase=="wait" && Complete && People.All(x=>x.Id==Owner || x.Ready);}}
        public static string Clean(string name,ulong id){
            var n=new string((name??"").Where(char.IsLetterOrDigit).Take(20).ToArray());
            return n.Length==0?"Weaver"+(id%1000000):n;
        }
        public string Username(){
            // Steam display names need not be unique. SSMP reserves alphanumeric IDs of up to 20 characters.
            var assigned=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var p in People.OrderByDescending(x=>x.Id==Owner).ThenBy(x=>x.Id)){
                string original=Clean(p.Name,p.Id),name=original;
                for(int i=2;!assigned.Add(name);i++)name=original.Substring(0,Math.Min(17,original.Length))+i;
                if(p.Id==Self)return name;
            }
            throw new InvalidOperationException("Steam player missing");
        }
    }
    public interface IRoomService {
        bool Available {get;}
        string Name {get;}
        void Create();
        void Join(ulong lobby);
        void Leave();
        void SetPhase(string phase);
        void SetReady(bool ready);
        void SetAppearance(byte slot,CloakDesign design,byte number=0);
        PartyRoom Read();
        ulong FindCode(string code,bool request);
    }
    sealed class SteamRoom : IRoomService {
        const string Tag="threadbound0314", State="tb0314phase", Ready="tb0314ready", StyleKey="tb0314cloak";
        static readonly System.Reflection.MethodInfo getLobby=AccessTools.PropertyGetter(typeof(MP),"CurrentLobbyId");
        static CSteamID Lobby { get{return (CSteamID)getLobby.Invoke(null,null);} }
        public bool Available {get{return MP.IsInitialized && SteamUser.BLoggedOn();}}
        public string Name {get{return Available?SteamFriends.GetPersonaName():"Steam offline";}}
        public void Create(){MP.CreateLobby(Name,4,ELobbyType.k_ELobbyTypeFriendsOnly);}
        public void Join(ulong lobby){MP.JoinLobby(new CSteamID(lobby));}
        public void Leave(){if(MP.IsInLobby)MP.LeaveLobby();}
        public void SetPhase(string phase){
            if(!MP.IsHostingLobby || !SteamMatchmaking.SetLobbyData(Lobby,Tag,SteamUser.GetSteamID().m_SteamID.ToString()) ||
               !SteamMatchmaking.SetLobbyData(Lobby,State,phase))
                throw new InvalidOperationException("Steam could not update party");
            if(phase=="wait" || phase=="live")MP.SetLobbyReady(true);
        }
        public void SetReady(bool ready){SteamMatchmaking.SetLobbyMemberData(Lobby,Ready,ready?"1":"0");}
        public void SetAppearance(byte slot,CloakDesign design,byte number=0){
            SteamMatchmaking.SetLobbyMemberData(Lobby,StyleKey,Seat.Appearance(slot,design,number));
        }
        public static bool IsFriend(CSteamID id){return SteamFriends.GetFriendRelationship(id)==EFriendRelationship.k_EFriendRelationshipFriend;}
        public static bool InParty(CSteamID id){
            if(!MP.IsHostingLobby || !MP.IsInLobby)return false;
            if(id==SteamUser.GetSteamID())return true;
            if(!IsFriend(id))return false;
            var lobby=Lobby;
            for(int i=0;i<SteamMatchmaking.GetNumLobbyMembers(lobby);i++)
                if(SteamMatchmaking.GetLobbyMemberByIndex(lobby,i)==id)return true;
            return false;
        }
        public PartyRoom Read(){
            if(!MP.IsInLobby)return null;
            var l=Lobby;
            var me=SteamUser.GetSteamID();
            var owner=SteamMatchmaking.GetLobbyOwner(l);
            if(owner.m_SteamID==0)return null;
            if(owner!=me && !IsFriend(owner))throw new InvalidOperationException("Join a Steam friend's Threadbound party.");
            if(MP.IsHostingLobby!=(owner==me))throw new InvalidOperationException("The host left. Start a new party.");
            var r=new PartyRoom{Lobby=l.m_SteamID,Self=me.m_SteamID,Owner=owner.m_SteamID,Phase=SteamMatchmaking.GetLobbyData(l,State)};
            var list=new List<Seat>();
            int n=SteamMatchmaking.GetNumLobbyMembers(l);
            if(n>4)throw new InvalidOperationException("This lobby is not a Threadbound party.");
            for(int i=0;i<n;i++){
                var id=SteamMatchmaking.GetLobbyMemberByIndex(l,i);
                list.Add(new Seat{Id=id.m_SteamID,Name=id==me?Name:SteamFriends.GetFriendPersonaName(id),
                    Ready=id==owner || SteamMatchmaking.GetLobbyMemberData(l,id,Ready)=="1"});
                list[list.Count-1].ReadAppearance(SteamMatchmaking.GetLobbyMemberData(l,id,StyleKey));
            }
            r.People=list.OrderByDescending(s=>s.Id==r.Owner).ToArray();
            return r;
        }
        public ulong FindCode(string code,bool request){
            // Resolve only the possible lobby IDs, never enumerate the friends list.
            ulong found=0;
            foreach(ulong raw in JoinCode.Candidates(code)){
                var id=new CSteamID(raw);
                if(request){SteamMatchmaking.RequestLobbyData(id);continue;}
                ulong owner;
                if(!ulong.TryParse(SteamMatchmaking.GetLobbyData(id,Tag),out owner) || !IsFriend(new CSteamID(owner)))continue;
                var phase=SteamMatchmaking.GetLobbyData(id,State);
                if(phase!="wait" && phase!="slots" && phase!="live")continue;
                if(found!=0)return 0;
                found=raw;
            }
            return found;
        }
    }
}
