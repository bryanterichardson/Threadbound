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
        public byte Pick=PartyRoom.Auto, ColorSlot;
        public bool Playing, Claimed;
    }
    public sealed class PartyRoom {
        public const byte Auto=255;
        public ulong Lobby,Owner,Self;
        public Seat Mine {get{return People.First(s=>s.Id==Self);}}
        public Seat Holder(byte slot){return People.FirstOrDefault(s=>s.Claimed && s.ColorSlot==slot);}
        public bool Available(byte slot){
            var holder=Holder(slot);
            return slot<4 && (holder==null || holder.Id==Self);
        }
        public void AssignColors(){
            if(!Complete)return;
            // Every lobby sees the same numbers regardless of its local Steam enumeration.
            People=People.OrderByDescending(p=>p.Id==Owner).ThenBy(p=>p.Id).ToArray();
            int used=0;
            foreach(var p in People.OrderByDescending(s=>s.Playing)){
                p.Claimed=p.Pick<4 && (used&(1<<p.Pick))==0;
                if(!p.Claimed)continue;
                p.ColorSlot=p.Pick;used|=1<<p.Pick;
            }
            // Only explicit picks are locked. Even a full party can customize its colors.
            foreach(var p in People.Where(s=>!s.Claimed)){
                byte slot=0;
                while((used&(1<<slot))!=0)slot++;
                p.ColorSlot=slot;used|=1<<slot;
            }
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
        void SetColor(byte slot,bool playing);
        bool Overlay(bool invite);
        PartyRoom Read();
        Seat[] Friends();
        Seat[] Contacts();
        bool Send(ulong id);
        ulong FindCode(string code,bool request);
    }
    sealed class SteamRoom : IRoomService {
        const string Tag="threadbound0310", State="tb0310phase", Ready="tb0310ready", ColorKey="tb0310color";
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
            if(phase=="wait" || phase=="live"){
                MP.SetLobbyReady(true);
                SteamFriends.SetRichPresence(Tag,Lobby.m_SteamID.ToString());
            }
        }
        public void SetReady(bool ready){SteamMatchmaking.SetLobbyMemberData(Lobby,Ready,ready?"1":"0");}
        public void SetColor(byte slot,bool playing){
            var value=slot<4?(playing?"live":"pick")+slot:"auto";
            SteamMatchmaking.SetLobbyMemberData(Lobby,ColorKey,value);
        }
        public static void ReadColor(Seat seat,string value){
            if(value==null || value.Length!=5 || value[4]<'0' || value[4]>'3')return;
            string kind=value.Substring(0,4);
            if(kind!="live" && kind!="pick")return;
            seat.Pick=(byte)(value[4]-'0');seat.Playing=kind=="live";
        }
        public bool Overlay(bool invite){
            if(!Available || !SteamUtils.IsOverlayEnabled())return false;
            if(invite){
                if(!MP.IsHostingLobby)return false;
                MP.OpenInviteDialog();
            }else SteamFriends.ActivateGameOverlay("Friends");
            return true;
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
                ReadColor(list[list.Count-1],SteamMatchmaking.GetLobbyMemberData(l,id,ColorKey));
            }
            r.People=list.OrderByDescending(s=>s.Id==r.Owner).ToArray();
            return r;
        }
        public Seat[] Contacts(){
            var result=new List<Seat>();
            var flags=EFriendFlags.k_EFriendFlagImmediate;
            var present=Read().People.Select(s=>s.Id).ToArray();
            int count=SteamFriends.GetFriendCount(flags);
            for(int i=0;i<count;i++){
                var id=SteamFriends.GetFriendByIndex(i,flags);
                if(present.Contains(id.m_SteamID) || SteamFriends.GetFriendPersonaState(id)==EPersonaState.k_EPersonaStateOffline)continue;
                FriendGameInfo_t game;
                bool playing=SteamFriends.GetFriendGamePlayed(id,out game) && game.m_gameID.AppID()==SteamUtils.GetAppID();
                result.Add(new Seat{Id=id.m_SteamID,Name=SteamFriends.GetFriendPersonaName(id),Ready=playing});
            }
            return result.OrderByDescending(p=>p.Ready).ThenBy(p=>p.Name,StringComparer.OrdinalIgnoreCase).ToArray();
        }
        public bool Send(ulong id){
            var target=new CSteamID(id);
            return Available && MP.IsHostingLobby && IsFriend(target) && !InParty(target) &&
                SteamMatchmaking.GetNumLobbyMembers(Lobby)<4 && SteamMatchmaking.InviteUserToLobby(Lobby,target);
        }
        public ulong FindCode(string code,bool request){
            // Check friends' presence first. If a friend has hidden game details,
            // resolve the two possible 32-bit handles through lobby metadata.
            var found=new HashSet<ulong>();
            if(request)foreach(var seat in Friends())
                if(JoinCode.Format(seat.Id)==code)found.Add(seat.Id);
            foreach(ulong raw in JoinCode.Candidates(code)){
                var id=new CSteamID(raw);
                if(request && found.Count==0)SteamMatchmaking.RequestLobbyData(id);
                ulong owner;
                if(!ulong.TryParse(SteamMatchmaking.GetLobbyData(id,Tag),out owner) || !IsFriend(new CSteamID(owner)))continue;
                var phase=SteamMatchmaking.GetLobbyData(id,State);
                if(phase=="wait" || phase=="slots" || phase=="live")found.Add(raw);
            }
            return found.Count==1?found.First():0;
        }
        public Seat[] Friends(){
            var result=new List<Seat>();
            var flags=EFriendFlags.k_EFriendFlagImmediate;
            int n=SteamFriends.GetFriendCount(flags);
            for(int i=0;i<n;i++){
                var f=SteamFriends.GetFriendByIndex(i,flags);
                FriendGameInfo_t game;
                if(!SteamFriends.GetFriendGamePlayed(f,out game) || game.m_gameID.AppID()!=SteamUtils.GetAppID())continue;
                ulong id;
                if(ulong.TryParse(SteamFriends.GetFriendRichPresence(f,Tag),out id) && id!=0)
                    result.Add(new Seat{Id=id,Name=SteamFriends.GetFriendPersonaName(f)});
            }
            return result.ToArray();
        }
    }
}
