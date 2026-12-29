using System;
using System.Linq;
using SSMP.Api.Client;
using SSMP.Api.Client.Networking;
using SSMP.Api.Command.Client;
using UnityEngine;
using HarmonyLib;
namespace Threadbound {
    public sealed class Client:ClientAddon,IClientCommand {
        protected override string Name {get{return "Threadbound";}}
        protected override string Version {get{return "0.3.15";}}
        public override bool NeedsNetwork {get{return true;}}
        public override uint ApiVersion {get{return 1;}}
        public string Trigger {get{return "/party";}}
        public string[] Aliases {get{return new[]{"/tb"};}}
        Panel panel;
        public void Execute(string[] args){panel.Open=!panel.Open;}
        public override void Initialize(IClientApi api){
            new Harmony("threadbound.campaign").Patch(AccessTools.Method(typeof(GameManager),"RunStartNewGame"),prefix:new HarmonyMethod(typeof(CampaignLink),"NewGame"));
            Sales.Install(new Harmony("threadbound.sales"));
            try{Drops.Install(new Harmony("threadbound.drops"));}
            catch(Exception e){Logger.Warn("Enemy drop sharing unavailable: "+e);}
            var go=new GameObject("Threadbound Party");
            UnityEngine.Object.DontDestroyOnLoad(go);
            panel=go.AddComponent<Panel>();
            panel.Api=api;
            Rumble.Install(panel);panel.Map.Install();
            go.AddComponent<RoomMenu>().Install(api);
            panel.Tx=api.NetClient.GetNetworkSender<Message>(this);
            var rx=api.NetClient.GetNetworkReceiver<Message>(this,Wire.Factory);
            rx.RegisterPacketHandler<Wire>(Message.Board,w=>panel.Receive(w.Snapshot));
            api.CommandManager.RegisterCommand(this);
            api.ClientManager.ConnectEvent+=()=>panel.Connect(true);
            api.ClientManager.DisconnectEvent+=()=>panel.Connect(false);
            try{Spectator.Bind();Logger.Info("Spectator bridge active");}catch(Exception e){Logger.Warn("Spectator unavailable: "+e);}
            BossClock.Install();
            LocalView.Bind();
            Logger.Info("Threadbound party ready");
        }
    }
    public sealed class Panel:MonoBehaviour {
        public IClientApi Api;
        public IClientAddonNetworkSender<Message> Tx;
        public bool Open;
        readonly object gate=new object();
        Board pending, board;
        volatile bool online;
        uint seq,bench,lastTicket,lastRescue,lastRetry;
        float confirmRetry,retryError;
        bool resting,canRest;
        float next,seen;
        int proposal=-1;
        float nextConfirm;
        public void ConfirmStory(){
            if(!Open || proposal<0 || board==null || board.World==null || !Host.LocalHosting() ||
                Time.realtimeSinceStartup<nextConfirm)return;
            nextConfirm=Time.realtimeSinceStartup+1;
            proposal=Host.Review(board.World.Campaign,true,proposal);
        }
        bool notified;
        CampaignLink link;
        string error;
        void Reject(string message){
            error=message;Debug.LogWarning("Threadbound blocked join "+message);
            Api.ClientManager.Disconnect();
        }
        float missingSince=-1;
        int roomAttempts;
        // An in-place reconnect can miss SSMP's scene hook. Give normal loading
        // priority, then republish our own room using SSMP's standard handler.
        void RestoreRoom(Board b,float now){
            var me=b.Members.FirstOrDefault(p=>p.Id==b.Self);
            if(me!=null && me.S.Seq!=0)RoomMenu.ConfirmColor(me.ColorSlot);
            if(me==null || me.Room!="" || me.S.Mode!=Mode.Roaming || !Readout.Sample().Safe){
                missingSince=-1;
                if(me!=null && me.Room!="")roomAttempts=0;
                return;
            }
            if(missingSince<0){missingSince=now;return;}
            if(now-missingSince<2 || roomAttempts>=3)return;
            missingSince=now;roomAttempts++;
            var manager=Api.ClientManager;
            var enter=AccessTools.Method(manager.GetType(),"OnEnterScene",Type.EmptyTypes);
            if(enter==null)return;
            enter.Invoke(manager,null);
            Debug.Log("Threadbound restored room announcement after reconnect");
        }
        public void Connect(bool on){
            lock(gate){
                if(on){link=new CampaignLink();error=null;}
                cloudKey=false;Outfit=0;
                proposal=-1;missingSince=-1;roomAttempts=0;online=on; pending=board=null; seq=bench=lastTicket=lastRescue=lastRetry=0;confirmRetry=retryError=0;
                Spectator.Active=false;Spectator.Current=null;notified=resting=canRest=Open=false;
            }
        }
        public void Receive(Board b){
            lock(gate){if(online && b!=null && (pending==null || b.Serial>pending.Serial))pending=b;}
        }
        readonly LocalView view=new LocalView();
        internal readonly PartyMap Map=new PartyMap();
        void OnDestroy(){Map.Dispose();}
        readonly PartyColors colors=new PartyColors();
        void OnDisable(){EnemyWatch.Clear();view.Clear();colors.Clear();Map.Clear();}
        void LateUpdate(){
            float now=Time.realtimeSinceStartup;
            var live=online && Spectator.Active && now-seen<3?board:null;
            EnemyWatch.Tick(live,now);
            clock.Tick(online,live);
            colors.Tick(this,live,now);Map.Tick(this,live,now);
            try{view.Tick(this,live,now);}
            catch(Exception){view.Clear();}
        }
        readonly BossClock clock=new BossClock();
        readonly PartyPause pause=new PartyPause();
        void Update(){
            bool connected=online && Api.NetClient.IsConnected;
            var sales=Sales.Current;
            var current=connected && link!=null?link.Sales:null;
            if(sales!=current){
                if(sales!=null)sales.Update(false);
                Sales.Current=current;
            }
            var now=Time.realtimeSinceStartup;
            uint old=pause.Request;
            pause.Tick(connected && Spectator.Active && now-seen<3 ? board:null,now);
            if(old!=pause.Request)next=0;
            if(!connected || current==null)return;
            current.Update(true);
            if(!notified){Api.UiManager.ChatBox.AddMessage("Threadbound  |  F6 opens your party and join code.");notified=true;}
            try{
                link.ObserveDeath();
                if(current.Urgent && next>now+.08f)next=now+.08f;
                if(now>=next){
                    next=now+(current.Urgent?.08f:.5f);
                    var s=Readout.Sample();Revival.Sample(s);s.Seq=++seq;s.Pause=pause.Request;
                    s.Outfit=Outfit;s.ColorPick=RoomMenu.GameColor;s.SeatNumber=RoomMenu.GameSeat;
                    s.RetryReady=s.RetryReady && !link.PendingWrite && !Api.UiManager.ChatBox.IsOpen;
                    if(s.Pause!=0 || (board!=null && board.Pauser!=ushort.MaxValue))next=Math.Min(next,now+.18f);
                    if(s.Mode!=Mode.Loading)s.Point=BenchSync.Read();
                    bool sitting=s.Mode==Mode.Resting && s.Point!=null && s.Point.Room==Readout.Room;
                    if(sitting && !resting && canRest)bench++;
                    canRest=s.Mode!=Mode.Loading && s.Mode!=Mode.Dead && !sitting;
                    resting=sitting;s.Bench=bench;
                    Tx.SendSingleData(Message.Pulse,new Wire{Pulse=s,Data=link.Sample(s),Money=link.Coins});
                }
                Board b; lock(gate){b=pending;}
                if(b!=null && (board==null || b.Serial>board.Serial)){
                    // A host in transit temporarily has no campaign sample.
                    // Retain the last roster briefly, never resend travel or apply a stale snapshot.
                    if(b.Access==Access.Pending && Spectator.Watching && board!=null &&
                        board.Access==Access.Active && now-seen<3)return;
                    seen=now;board=b;
                    int request=b.World==null?-1:Host.Review(b.World.Campaign,false,-1);
                    if(request!=proposal && request>=0)Debug.Log("Threadbound host review "+CampaignLink.catalog.NameAt(request));
                    proposal=request;
                    if(b.Access>=Access.Different){Reject(Hint());return;}
                    if(!link.Apply(b,bench)){Spectator.Active=false;return;}
                    RestoreRoom(b,now);Spectator.Current=b;Spectator.Active=true;
                    FightSignals.Observe(b);
                    if(b.Retry!=0){
                        if(b.Retry>lastRetry){
                            var owner=b.Members.FirstOrDefault(p=>p.Id==b.Self);
                            if(Spectator.Watching || (owner!=null && owner.Room==Readout.Room &&
                                owner.S.RetryReady && !link.PendingWrite && seq-owner.S.Seq<=3 && !Api.UiManager.ChatBox.IsOpen &&
                                Spectator.DownForRetry()))lastRetry=b.Retry;
                        }
                        return;
                    }
                    if(b.Rescue>lastRescue){
                        if(BenchSync.Recover(b))lastRescue=b.Rescue;
                        return;
                    }
                    if(b.ArenaGather && b.Phase==Phase.Travel && b.Pauser==ushort.MaxValue && !Api.UiManager.ChatBox.IsOpen){
                        ArenaTravel.TryEnter(this,b,seq,now);
                    }
                    if(!b.ArenaGather && b.Pauser==ushort.MaxValue && b.Phase==Phase.Travel && b.Ticket>lastTicket){
                        var me=b.Members.FirstOrDefault(p=>p.Id==b.Self);
                        var local=Readout.Sample();
                        if(me!=null && me.Room==Readout.Room && me.S.Flags==local.Flags && seq-me.S.Seq<=3 &&
                            Encounter.Follow(b.Event,Readout.Room,local) && !Api.UiManager.ChatBox.IsOpen){
                            lastTicket=b.Ticket;GameManager.instance.BeginSceneTransition(new GameManager.SceneLoadInfo {SceneName=Encounter.Room(b.Event), EntryGateName=Encounter.Gate(b.Event), EntryDelay=0.1f});
                        }
                    }
                }
                if(now-seen>4)Spectator.Active=false;
            }catch(Exception e){Debug.LogWarning("Threadbound: "+e);Reject("Sync stopped. Check co-op save and log.");}
        }
        string Hint(){
            if(board!=null)switch(board.Access){
                case Access.Pending:return "Waiting for host and co-op save";
                case Access.WaitBoss:return "Boss fight in progress. Joining after fight";
                case Access.Different:return "Use a fresh slot or this campaign’s slot";
                case Access.Ahead:return "Slot ahead of host. Check host save";
                case Access.Incompatible:return "Different game or mod versions";
                case Access.Chapter:return "Different act. Join in the same act";
                case Access.Capacity:return "Party full";
            }
            if(board==null || !Spectator.Active)return "Waiting for party updates";
            if(board.Retry!=0)return "Retrying at checkpoint";
            if(board.ArenaGather && board.Phase==Phase.Gathering)return Encounter.Name(board.Event)+"   /   arena in "+board.Left+"s";
            if(board.ArenaGather && board.Phase==Phase.Travel)return "Gathering  /  waiting for safe ground";
            if(board.ArenaGather && board.Phase==Phase.Mismatch)return "Unsafe route  /  F6 for recovery";
            if(board.Phase==Phase.Waiting && !board.ArenaGather &&
                board.Members.Any(p=>p.S.Unmapped || (p.S.Engaged && !p.S.Inside)))
                return "Arena unverified  /  F6 for recovery";
            var down=board.Members.FirstOrDefault(p=>p.S.Mode==Mode.Watching && p.Id!=board.Self);
            if(down!=null && board.Phase!=Phase.Wipe && !Spectator.Watching)
                return down.S.Engaged || (down.Room==Readout.Room && Spectator.Locked())?"Defeat the boss to revive your ally":"Strike their cocoon or rest at a bench";
            switch(board.Phase){
                case Phase.Mismatch:return "Progress differs  /  travel on hold";
                case Phase.Gathering:return Encounter.Name(board.Event)+"  /  gathering in "+board.Left+"s";
                case Phase.Travel:return "Regrouping   /   "+Encounter.Name(board.Event);
                case Phase.Together:return "Together   /   "+Encounter.Name(board.Event);
                case Phase.Waiting:return board.Members.Any(p=>p.Room=="")?"Connecting party...":"Waiting for safe travel";
                case Phase.Wipe:return "Party down  /  returning to benches";
                case Phase.Full:return "Only four party members supported";
                default:return "Free roam";
            }
        }
        bool cloudKey;
        internal byte Outfit;
        void OnApplicationFocus(bool focus){if(!focus)cloudKey=false;}
        void CloudKey(Event ev){
            if(ev.keyCode!=KeyCode.F3)return;
            if(ev.type==EventType.KeyUp){cloudKey=false;return;}
            if(ev.type!=EventType.KeyDown || cloudKey || ev.alt || ev.control || ev.shift ||
                Api.UiManager.ChatBox.IsOpen || !Spectator.Active || board==null || board.Access!=Access.Active)return;
            cloudKey=true;
            Outfit=CloakDesign.Next(Outfit,RoomMenu.Outfit(RoomMenu.GameColor,true)!=null);
            next=0;ev.Use();
        }
        void OnGUI(){
            if(!online || Api==null){
                if(error!=null && GUI.Button(new Rect(Screen.width-380,20,365,38),error+"    ×"))error=null;
                return;
            }
            view.Draw();
            if(link!=null && link.Until>Time.realtimeSinceStartup)GUI.Box(new Rect(15,54,360,30),link.Notice);
            var ev=Event.current;
            CloudKey(ev);
            if(ev.type==EventType.KeyDown && !Api.UiManager.ChatBox.IsOpen){
                if(ev.keyCode==KeyCode.F6){Open=!Open;ev.Use();}
                else if(ev.keyCode==KeyCode.F7 && Spectator.Watching){view.Cycle(board);ev.Use();}
                else if(ev.keyCode==KeyCode.F8 && Open && proposal>=0){ConfirmStory();ev.Use();}
            }
            if(board!=null && Spectator.Active && board.Pauser!=ushort.MaxValue){
                var holder=board.Members.FirstOrDefault(p=>p.Id==board.Pauser);
                string who=holder==null?"Party":RoomMenu.DisplayName(holder.Name);
                var area=new Rect((Screen.width-348)/2,14,348,35);
                if(Host.LocalHosting()){
                    if(GUI.Button(area,who+" paused   /   F9   Resume everyone") ||
                        (ev.type==EventType.KeyDown && ev.keyCode==KeyCode.F9 && !Api.UiManager.ChatBox.IsOpen)){
                        Host.Resume();ev.Use();
                    }
                }else GUI.Box(area,who+" paused the party");
            }
            if(proposal>=0){
                string review=Open?"F8  /  Confirm for party\n"+CampaignLink.catalog.NameAt(proposal):"F6  /  Review story progress";
                GUI.Box(new Rect(15,90,340,Open?56:30),review);
            }
            bool watch=Spectator.Watching;
            if(watch && !Open && (board==null || !board.ArenaGather || board.Phase!=Phase.Gathering))return;
            bool allyDown=board!=null && board.Members.Any(p=>p.S.Mode==Mode.Watching);
            if(!Open && !watch && !allyDown && (board==null || board.Phase==Phase.Roam || board.Phase==Phase.Together))return;
            float left=Screen.width-350;
            int count=board==null?0:board.Members.Length;
            bool full=Open || watch;
            bool canRetry=Open && Host.LocalHosting() && Spectator.Active && count>=2 && count<=4 &&
                board.Phase!=Phase.Wipe && board.Retry==0 && board.Pauser==ushort.MaxValue;
            if(!canRetry)confirmRetry=0;
            GUI.Box(new Rect(left,20,334,full?134+34*count+(canRetry?70:0):42),"");
            GUI.Label(new Rect(left+15,30,310,24),Hint()+"    /    F6");
            if(!full)return;
            float y=62;
            if(board!=null && board.Money!=null){
                GUI.Label(new Rect(left+14,y,315,24),"Party   /   "+board.Money.Amount[0]+" rosaries   /   "+board.Money.Amount[1]+" simple keys");
                y+=24;
            }
            if(board!=null)foreach(var p in board.Members){
                var previous=GUI.color;
                GUI.color=PartyColors.For(p.ColorSlot);
                GUI.Label(new Rect(left+14,y,175,24),"P"+RoomMenu.NumberFor(p.ColorSlot)+"   "+RoomMenu.DisplayName(p.Name)+(p.Id==board.Self?" (you)":""),Presentation.NameStyle);
                GUI.color=previous;
                GUI.Label(new Rect(left+180,y,150,24),p.S.Mode==Mode.Watching?"In cocoon":p.S.Mode+"    "+p.S.Hp+"/"+p.S.Max);
                GUI.Label(new Rect(left+14,y+15,315,22),"Act "+p.S.Act+"    "+p.Room);
                y+=34;
            }
            if(watch && board!=null){
                GUI.Label(new Rect(left+14,y+7,315,24),Spectator.Locked()?"Waiting for victory or a party wipe":"An ally can break your cocoon or rest at a bench",Presentation.NameStyle);
            }else if(RoomMenu.Code.Length==6){
                GUI.Label(new Rect(left+14,y+8,164,26),"Party code   "+RoomMenu.Code);
                if(GUI.Button(new Rect(left+185,y+5,130,31),"Copy code"))GUIUtility.systemCopyBuffer=RoomMenu.Code;
            }else GUI.Label(new Rect(left+14,y+7,315,24),"Steam party   /   F6 to close");
            if(canRetry){
                float time=Time.realtimeSinceStartup;
                bool armed=time<confirmRetry;
                GUI.Label(new Rect(left+14,y+39,320,24),retryError>time?"Wait for loads or saves. Close menus.":"Party wipe risks the shared rosaries.");
                bool key=ev.type==EventType.KeyDown && !Api.UiManager.ChatBox.IsOpen &&
                    ev.keyCode==(armed?KeyCode.F11:KeyCode.F10);
                if(GUI.Button(new Rect(left+14,y+64,306,31),armed?"Confirm checkpoint retry   /   F11":"Force party wipe   /   F10") || key){
                    if(key)ev.Use();
                    if(!armed)confirmRetry=time+5;
                    else if(key || confirmRetry-time<4.4f){
                        confirmRetry=0;
                        if(!Host.Retry())retryError=time+3;
                    }
                }
            }
        }
    }
}
