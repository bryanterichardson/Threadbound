using System;
using System.Linq;
using HarmonyLib;
using SSMP.Api.Client;
using Steamworks;
using UnityEngine;
using MP=SSMP.Game.SteamManager;
namespace Threadbound {
    public sealed partial class RoomMenu:MonoBehaviour {
        enum Page { Closed, Home, Code, Lookup, Busy, Editor, Room, Slots, Connecting, Playing }
        static RoomMenu current;
        Page page;
        IClientApi api;
        object ui;
        public IRoomService Service=new SteamRoom();
        PartyRoom room;
        bool lateJoin;
        byte pick=PartyRoom.Auto;
        CloakDesign design;
        static byte LiveNumber {get{return (byte)(GameSeat>4?GameSeat-4:GameSeat);}}
        internal static int NumberFor(byte slot){
            if(current!=null && current.room!=null){
                foreach(var person in current.room.People)
                    if(person.ColorSlot==slot && person.Number!=0)return person.Number;
            }
            return slot+1;
        }
        internal static byte GameColor=PartyRoom.Auto,GameSeat;
        string status="";
        float next,deadline;
        bool ready,creating,oldCursor;
        ulong expectedOwner,joining;
        volatile bool connected,disconnected,failed;
        bool Visible {get{return page>=Page.Home && page<=Page.Room;}}
        public static string DisplayName(string id){
            if(current==null || current.room==null)return id;
            var members=current.room.People;
            var candidates=members.Where(s=>PartyRoom.Clean(s.Name,s.Id)==id).ToArray();
            if(candidates.Length!=1)return id;
            return candidates[0].Name.Replace("<","").Replace(">","");
        }
        public static string Code {get{return current!=null && current.room!=null?JoinCode.Format(current.room.Lobby):"";}}
        internal static CloakDesign Outfit(byte slot,bool self){
            if(current==null || current.room==null || slot>=4)return null;
            if(self)return current.room.Mine.UseAuto?null:current.design;
            Seat owner=null;
            foreach(var seat in current.room.People){
                if(seat.Id==current.room.Self || seat.Pinned!=slot)continue;
                if(owner!=null)return null;
                owner=seat;
            }
            return owner==null || owner.UseAuto?null:owner.Design;
        }
        public void Install(IClientApi client){
            current=this;api=client;ui=api.UiManager;
            var h=new Harmony("threadbound.steamroom");
            var type=ui.GetType();
            h.Patch(AccessTools.Method(type,"ShowMultiplayerMenu"),prefix:Hook("Show"));
            h.Patch(AccessTools.Method(type,"OnFailedConnect"),postfix:Hook("Failed"));
            h.Patch(AccessTools.Method(type,"OnReturnToMainMenu"),prefix:Hook("ResetMenu"));
            h.Patch(AccessTools.Method(AccessTools.TypeByName("SSMP.Ui.ConnectInterface"),"OnLobbyJoined"),prefix:Hook("Defer"));
            h.Patch(AccessTools.Method(typeof(MP),"JoinLobby"),prefix:Hook("CodeOnly"));
            h.Patch(AccessTools.Method(AccessTools.TypeByName("SSMP.Networking.Transport.SteamP2P.SteamEncryptedTransportServer"),"OnP2PSessionRequest"),prefix:Hook("MemberOnly"));
            h.Patch(AccessTools.Method(type,"OverrideSaveMenuBackButton"),postfix:Hook("ProfileShown"));
            h.Patch(AccessTools.Method(typeof(InControl.HollowKnightInputModule),"Process"),prefix:Hook("ProfileInput"));
            api.ClientManager.ConnectEvent+=()=>connected=true;
            api.ClientManager.DisconnectEvent+=()=>disconnected=true;
            Debug.Log("Threadbound Steam room installed");
        }
        static HarmonyMethod Hook(string method){return new HarmonyMethod(typeof(RoomMenu),method);}
        static bool MemberOnly(P2PSessionRequest_t __0){return SteamRoom.InParty(__0.m_steamIDRemote);}
        static bool Defer(){return false;}
        // Ignore outside lobby callbacks. Only accept the exact room just resolved by code.
        static bool CodeOnly(CSteamID __0){return current!=null && current.joining!=0 && current.joining==__0.m_SteamID;}
        static void Failed(){if(current!=null)current.failed=true;}
        static void ResetMenu(){if(current!=null)current.Close();}
        static bool Show(){
            if(current==null)return true;
            current.Open();
            return false;
        }
        object Call(string name,params object[] args){return AccessTools.Method(ui.GetType(),name).Invoke(ui,args);}
        void Switch(Page value){
            if(page==value)return;
            if(page==Page.Editor)EndEditor();
            bool was=Visible;page=value;selected=buttons=0;status="";next=0;acceptAfter=Time.realtimeSinceStartup+.25f;
            if(Visible && !was){oldCursor=Cursor.visible;Cursor.visible=true;}
            if(!Visible && was)Cursor.visible=oldCursor;
            Debug.Log("Threadbound menu "+value);
        }
        void Open(){
            if(page==Page.Slots && room!=null && room.Host){
                Service.SetAppearance(pick,design);Service.SetPhase("wait");Switch(Page.Room);return;
            }
            if(page==Page.Connecting || (page==Page.Playing && room!=null && !room.Host))Clear();
            Switch(Page.Home);
        }
        void Clear(){
            GameColor=pick=PartyRoom.Auto;GameSeat=0;lateJoin=false;
            Service.Leave();room=null;ready=creating=false;expectedOwner=0;
        }
        void Close(){Clear();Switch(Page.Closed);}
        void Home(string text){
            Clear();Switch(Page.Home);status=text;
        }
        void Back(){
            if(page==Page.Home){Close();Call("HandlePauseKey");}
            else if(page==Page.Code)Switch(Page.Home);
            else if(page==Page.Lookup)Switch(Page.Code);
            else if(page==Page.Editor)Switch(Page.Room);
            else if(page==Page.Room || page==Page.Busy)Home("");
        }
        void Begin(ulong lobby){
            if(!Service.Available){status="Start Steam in online mode first.";return;}
            Switch(Page.Busy);deadline=Time.realtimeSinceStartup+18;
            GameColor=pick=PartyRoom.Auto;GameSeat=0;lateJoin=false;
            design=LoadDesign();
            creating=lobby==0;ready=false;expectedOwner=0;
            if(creating)Service.Create();
            else{
                try{joining=lobby;Service.Join(lobby);}
                finally{joining=0;}
            }
        }
        internal static void ApplyPartyDisplay(object server){
            AccessTools.Property(server.GetType(),"AlwaysShowMapIcons").SetValue(server,true,null);
            AccessTools.Property(server.GetType(),"DisplayNames").SetValue(server,false,null);
        }
        internal static void ConfirmColor(byte slot){
            // A race at game start may have been settled after the last Steam read.
            // Advertise the server's final choice to friends joining later.
            if(current==null || current.page!=Page.Playing || current.room==null ||
               slot>=4 || slot==GameColor)return;
            GameColor=slot;
            try{current.Service.SetAppearance(slot,current.design,LiveNumber);}
            catch(Exception){Debug.LogWarning("Threadbound could not refresh the lobby color.");}
        }
        void RefreshColors(PartyRoom snapshot){
            var me=snapshot.Mine;
            me.Design=design;me.Pinned=pick;me.LiveNumber=0;
            snapshot.AssignColors();
            if(pick<4 && me.ColorSlot!=pick){
                pick=me.Pinned=PartyRoom.Auto;
                Service.SetAppearance(pick,design);
                status="That color was taken. You have the next free color.";
            }
            if(me.UseAuto){
                // Only a simultaneous claim or a preset from a previous lobby
                // can reach this path. Keep the saved preset intact for next time.
                design=me.Design=null;
                Service.SetAppearance(pick,null);
                status="That solid is taken. Your preset is still available.";
            }
        }
        bool CanEdit {get{return room!=null && (room.Phase=="wait" || (lateJoin && room.Phase=="live"));}}
        void PickColor(byte slot){
            if(!CanEdit || !room.Available(slot))return;
            pick=slot;
            if(ready && !room.Host){ready=false;Service.SetReady(false);}
            Service.SetAppearance(pick,design);
            RefreshColors(room);next=0;status="";
        }
        void JoinLive(){
            Switch(Page.Connecting);deadline=Time.realtimeSinceStartup+25;Connect(false);
        }
        void StartParty(){
            var check=Service.Read();
            if(check==null || !check.CanStart || check.Lobby!=room.Lobby){status="Waiting for everyone to be ready.";return;}
            RefreshColors(check);room=check; Service.SetPhase("slots");
            Switch(Page.Slots);
            var settings=AccessTools.Field(ui.GetType(),"_modSettings").GetValue(ui);
            var server=AccessTools.Property(settings.GetType(),"ServerSettings").GetValue(settings,null);
            ApplyPartyDisplay(server);
            AccessTools.Property(server.GetType(),"IsPvpEnabled").SetValue(server,false,null);
            AccessTools.Property(settings.GetType(),"FullSynchronisation").SetValue(settings,false,null);
            Connect(true);
        }
        void Connect(bool host){
            GameColor=room.Mine.ColorSlot;
            // Ranks 1–4 belong to the starting lobby. Friends joining a live
            // campaign use 5–8 so simultaneous late picks still use P1–P4 order.
            GameSeat=(byte)((lateJoin?4:0)+room.Mine.Number);
            Service.SetAppearance(GameColor,design,LiveNumber);
            string method=host?"OnStartHostRequested":"OnConnectRequested";
            var action=AccessTools.Method(ui.GetType(),method);
            object transport=Enum.Parse(action.GetParameters()[3].ParameterType,"Steam");
            action.Invoke(ui,new object[]{host?"0.0.0.0":room.Owner.ToString(),0,room.Username(),transport,null});
        }
        void Tick(){
            float now=Time.realtimeSinceStartup;
            if(disconnected || failed){
                bool error=failed;disconnected=failed=connected=false;
                if(room!=null){
                    if(page==Page.Connecting || (error && Readout.Room=="Menu_Title"))Home("Could not connect. Check that everyone has the same build.");
                    else Close();
                }
            }
            if(connected){
                connected=false;
                if(room!=null){
                    if(room.Host)Service.SetPhase("live");
                    Switch(Page.Playing);
                }
            }
            if(Visible){
                IndexActions();
                ReadPad(InControl.InputManager.ActiveDevice,now);
            }
            if(now<next)return;
            next=now+.3f;
            if((page==Page.Home || page==Page.Closed) && room==null && MP.IsInLobby){Service.Leave();return;}
            if(page==Page.Playing && room!=null && Service.Available){
                try{
                    var live=Service.Read();
                    if(live!=null && live.Complete && live.Owner==expectedOwner){
                        live.Mine.Pinned=GameColor;live.Mine.LiveNumber=LiveNumber;live.Mine.Design=design;
                        live.AssignColors();room=live;
                    }
                }catch{Close();}
                return;
            }
            if(page==Page.Lookup){
                ulong match=Service.FindCode(typed,false);
                if(match!=0)Begin(match);
                else if(now>=deadline){Switch(Page.Code);status="No match. Check the code, host friendship and mod version.";}
                return;
            }
            if(page!=Page.Busy && page!=Page.Room && page!=Page.Editor && page!=Page.Connecting)return;
            if(!Service.Available){Home("Steam disconnected. Reconnect and try again.");return;}
            if(page==Page.Connecting){
                if(now>=deadline){api.ClientManager.Disconnect();Home("Could not reach the host. Try joining again.");}
                return;
            }
            var snapshot=Service.Read();
            if(snapshot==null || !snapshot.Complete){
                if(page!=Page.Busy || now>deadline)Home("Party unavailable. Check the code with your host.");
                return;
            }
            if(snapshot.Host!=creating || (expectedOwner!=0 && snapshot.Owner!=expectedOwner)){
                Home("The host left the party.");return;
            }
            if(page==Page.Busy && creating){
                Service.SetPhase("wait");snapshot.Phase="wait";
            }
            if(snapshot.Phase!="wait" && snapshot.Phase!="slots" && snapshot.Phase!="live"){
                if(page!=Page.Busy || now>deadline)Home("This party needs the same Threadbound version.");
                return;
            }
            if(page==Page.Busy)Service.SetAppearance(pick,design);
            if(page==Page.Busy)lateJoin=!snapshot.Host && snapshot.Phase!="wait";
            if(snapshot.Phase=="wait")lateJoin=false;
            RefreshColors(snapshot);
            expectedOwner=snapshot.Owner;room=snapshot;
            if(page==Page.Editor && CanEdit)return;
            if(page!=Page.Room)Switch(Page.Room);
            if(!room.Host && room.Phase=="live" && !lateJoin)JoinLive();
        }
        void Update(){
            try{Tick();}catch(Exception e){Recover(e);}
        }
        void Recover(Exception e){
            Debug.LogWarning("Threadbound room error "+e);
            if(page==Page.Editor){Switch(Page.Room);status="Editor unavailable. Your previous cloak is still selected.";return;}
            try{Home("Couldn't open the party. Check Steam and try again.");}
            catch{Switch(Page.Closed);}
        }
        void Act(string action){
            try{
                if(page==Page.Editor)EditorAction(action);
                else if(action=="back")Back();
                else if(action=="host" && page==Page.Home)Begin(0);
                else if(action=="code" && page==Page.Home){typed="";Switch(Page.Code);}
                else if(action=="copy" && room!=null){GUIUtility.systemCopyBuffer=Code;status="Party code copied.";}
                else if(page==Page.Code && action.StartsWith("key/")){
                    if(typed.Length<6){typed+=action.Substring(4);status="";if(typed.Length==6)selected=37;}
                }else if(page==Page.Code && action=="delete"){
                    status="";if(typed.Length>0)typed=typed.Substring(0,typed.Length-1);
                    if(selected==37)selected=0;
                }else if(page==Page.Code && action=="lookup"){
                    if(typed.Length!=6){status="Enter all six characters.";return;}
                    Switch(Page.Lookup);deadline=Time.realtimeSinceStartup+6;
                    ulong match=Service.FindCode(typed,true);
                    if(match!=0)Begin(match);
                }
                else if(page==Page.Room && action.StartsWith("color/"))PickColor(byte.Parse(action.Substring(6)));
                else if(action=="design" && page==Page.Room && CanEdit)BeginEditor();
                else if(page==Page.Room && action=="enter" && lateJoin && !room.Host && room.Phase=="live")JoinLive();
                else if(action=="start" && page==Page.Room && room.Host)StartParty();
                else if(action=="ready" && page==Page.Room && !room.Host && room.Phase=="wait"){
                    if(!ready && pick>=4)PickColor(room.Mine.ColorSlot);
                    ready=!ready;Service.SetReady(ready);
                }
            }catch(Exception e){Recover(e);}
        }
    }
}
