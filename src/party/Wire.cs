using System;
using System.Diagnostics;
using System.Linq;
using SSMP.Api.Server;
using SSMP.Api.Client;
using SSMP.Networking.Packet;

namespace Threadbound {
    public enum Message { Pulse, Board }
    public class Wire:IPacketData {
        public State Pulse;
        public Funds Money;
        static void WriteMoney(IPacket p,Funds f){
            p.Write(f!=null);if(f==null)return;
            p.Write(f.Serial);p.Write(f.Short);p.Write((byte)f.Result);
            var a=f.Action;
            p.Write((byte)(a==null?Intent.None:a.Kind));
            if(a!=null && a.Kind!=Intent.None){
                p.Write(a.Key);p.Write(a.Price);p.Write(a.Item);p.Write(a.Count);p.Write(a.Ticket);
            }
            for(int i=0;i<f.Amount.Length;i++){
                int n=f.Amount[i];if(n==0)continue;
                // High bit marks a signed byte. Keep full-width deltas for
                // larger balances so a full quest inventory fits the board.
                if(n>=sbyte.MinValue && n<=sbyte.MaxValue){
                    p.Write((byte)(0x80|(i+1)));p.Write(unchecked((byte)n));
                }else{p.Write((byte)(i+1));p.Write(n);}
            }
            p.Write((byte)0);
        }
        static Funds ReadMoney(IPacket p){
            if(!p.ReadBool())return null;
            var f=new Funds{Serial=p.ReadUInt(),Short=p.ReadBool(),Result=(Decision)p.ReadByte()};
            var kind=(Intent)p.ReadByte();
            if(kind>Intent.Pickup || f.Result>Decision.Credited)throw new FormatException();
            if(kind!=Intent.None)f.Action=new Order{Kind=kind,Key=p.ReadULong(),Price=p.ReadInt(),Item=p.ReadByte(),Count=p.ReadInt(),Ticket=p.ReadUInt()};
            int last=0;
            for(;;){
                int tag=p.ReadByte();if(tag==0)return f;
                int key=tag&0x7f;
                if(key<=last || key>f.Amount.Length)throw new FormatException();
                last=key;f.Amount[key-1]=(tag&0x80)!=0?unchecked((sbyte)p.ReadByte()):p.ReadInt();
            }
        }
        public Progress Data;
        static void Put(IPacket p,Progress w){
            int size=w==null?0:w.Bits.Length;
            if(size>Progress.Limit)throw new FormatException();
            p.Write((byte)size);
            if(size==0)return;
            p.Write(w.Campaign);p.Write(w.Process);p.Write(w.Schema);p.Write(w.Fresh);
            foreach(byte v in w.Bits)p.Write(v);
        }
        static Progress Take(IPacket p){
            int n=p.ReadByte();if(n==0)return null;
            if(n>Progress.Limit)throw new FormatException();
            var w=new Progress{Campaign=p.ReadULong(),Process=p.ReadULong(),Schema=p.ReadUInt(),Fresh=p.ReadBool(),Bits=new byte[n]};
            for(int i=0;i<n;i++)w.Bits[i]=p.ReadByte();
            return w;
        }
        public Board Snapshot;
        public bool IsReliable {get{return false;}}
        public bool DropReliableDataIfNewerExists {get{return true;}}
        public static IPacketData Factory(Message id){return new Wire();}
        static void WriteState(IPacket p,State s){
            p.Write(s.Pause);p.Write(s.Seq);p.Write(s.Flags);p.Write(s.Bench);p.Write(s.Act);p.Write(s.Hp);p.Write(s.Max);
            p.Write((byte)s.Mode);p.Write(s.Entrance);p.Write(s.Safe);p.Write(s.Engaged);p.Write(s.Inside);p.Write(s.BattleId);p.Write(s.Door);p.Write(s.Ended);p.Write(s.Restricted);p.Write(s.Unmapped);p.Write(s.RetryReady);p.Write(s.Outfit);
        }
        static byte ReadOutfit(IPacket p){
            var value=p.ReadByte();
            return value<=5?value:(byte)0;
        }
        static State ReadState(IPacket p){return new State{Pause=p.ReadUInt(),Seq=p.ReadUInt(),Flags=p.ReadUInt(),Bench=p.ReadUInt(),Act=p.ReadByte(),Hp=p.ReadByte(),Max=p.ReadByte(),Mode=(Mode)p.ReadByte(),Entrance=p.ReadBool(),Safe=p.ReadBool(),Engaged=p.ReadBool(),Inside=p.ReadBool(),BattleId=p.ReadByte(),Door=p.ReadByte(),Ended=p.ReadBool(),Restricted=p.ReadBool(),Unmapped=p.ReadBool(),RetryReady=p.ReadBool(),Outfit=ReadOutfit(p)};}
        static void WriteSeat(IPacket p,BenchPoint seat){
            p.Write(seat!=null);
            if(seat!=null){p.Write(seat.Room);p.Write(seat.Marker);}
        }
        static BenchPoint ReadSeat(IPacket p){
            if(!p.ReadBool())return null;
            var seat=new BenchPoint{Room=p.ReadString(),Marker=p.ReadString()};
            return seat.Valid?seat:null;
        }
        public void WriteData(IPacket p){
            p.Write(Pulse!=null);
            if(Pulse!=null){WriteState(p,Pulse);p.Write(Pulse.ColorPick);p.Write(Pulse.SeatNumber);WriteSeat(p,Pulse.Point);Put(p,Data);WriteMoney(p,Money);return;}
            var b=Snapshot;
            WriteSeat(p,b.Point);p.Write(b.RestSerial);p.Write(b.Retry);p.Write(b.AtCheckpoint);
            p.Write(b.Pauser);p.Write(b.Dismissed);Put(p,b.World);WriteMoney(p,b.Money);p.Write(b.Event);p.Write((byte)b.Access);p.Write(b.Regroup);p.Write(b.ArenaGather);p.Write(b.Serial);p.Write(b.Self);p.Write(b.Rescue);p.Write(b.Ticket);p.Write((byte)b.Phase);p.Write(b.Left);p.Write((byte)b.Members.Length);
            foreach(var m in b.Members){p.Write(m.Id);p.Write(m.ColorSlot);p.Write(Clean(m.Name,18));p.Write(Clean(m.Room,36));WriteState(p,m.S);}
        }
        static string Clean(string s,int limit){return new String(s.Where(c=>!Char.IsControl(c)&&c!='<'&&c!='>').Take(limit).ToArray());}
        public void ReadData(IPacket p){
            if(p.ReadBool()){Pulse=ReadState(p);Pulse.ColorPick=p.ReadByte();Pulse.SeatNumber=p.ReadByte();Pulse.Point=ReadSeat(p);Data=Take(p);Money=ReadMoney(p);return;}
            var b=new Board{Point=ReadSeat(p),RestSerial=p.ReadUInt(),Retry=p.ReadUInt(),AtCheckpoint=p.ReadBool(),Pauser=p.ReadUShort(),Dismissed=p.ReadUInt(),World=Take(p),Money=ReadMoney(p),Event=p.ReadByte(),Access=(Access)p.ReadByte(),Regroup=p.ReadBool(),ArenaGather=p.ReadBool(),Serial=p.ReadUInt(),Self=p.ReadUShort(),Rescue=p.ReadUInt(),Ticket=p.ReadUInt(),Phase=(Phase)p.ReadByte(),Left=p.ReadByte()};
            int count=p.ReadByte();
            if(count>4)throw new FormatException();
            b.Members=new Member[count];
            for(int i=0;i<count;i++) b.Members[i]=new Member{Id=p.ReadUShort(),ColorSlot=p.ReadByte(),Name=Clean(p.ReadString(),18),Room=Clean(p.ReadString(),36),S=ReadState(p)};
            Snapshot=b;
        }
    }
    public sealed class Host:ServerAddon {
        protected override string Name {get{return "Threadbound";}}
        protected override string Version {get{return "0.3.14";}}
        public override bool NeedsNetwork {get{return true;}}
        public override uint ApiVersion {get{return 1;}}
        readonly object gate=new object();
        public static Func<bool> LocalHosting=()=>false;
        static Host local;
        public static int Review(ulong campaign,bool confirm,int index){
            var instance=local;
            if(instance==null || !LocalHosting())return -1;
            lock(instance.gate){
                var c=instance.party.Campaign;
                if(c.World==null || c.World.Campaign!=campaign)return -1;
                if(confirm)c.Approve(campaign,index);
                return c.NextReview();
            }
        }
        readonly Stopwatch clock=Stopwatch.StartNew();
        public static bool Retry(){
            var instance=local;
            if(instance==null || !LocalHosting())return false;
            lock(instance.gate)return instance.party.RequestRetry(instance.clock.Elapsed.TotalSeconds);
        }
        public static void Resume(){
            var instance=local;
            if(instance==null || !LocalHosting())return;
            lock(instance.gate)instance.party.Resume();
        }
        static Party NewParty(){return new Party{Campaign=new CampaignServer(CampaignServer.Local),KnownSeat=BenchSync.Known};}
        Party party=NewParty();
        public override void Initialize(IServerApi api){
            local=this;
            LocalHosting=()=>api.NetServer.IsStarted;
            var tx=api.NetServer.GetNetworkSender<Message>(this);
            var rx=api.NetServer.GetNetworkReceiver<Message>(this,Wire.Factory);
            var manager=api.ServerManager;
            manager.PlayerConnectEvent+=p=>{lock(gate)party.Join(p.Id,p.Username);};
            manager.PlayerDisconnectEvent+=p=>{lock(gate)party.Leave(p.Id);};
            manager.ServerShutdownEvent+=()=>{lock(gate)party=NewParty();};
            rx.RegisterPacketHandler<Wire>(Message.Pulse,(id,w)=>{
                if(w.Pulse==null)return;
                lock(gate){
                    var player=manager.GetPlayer(id); if(player==null)return;
                    var catalog=CampaignLink.catalog;
                    if(catalog!=null)party.Campaign.ReviewMask=catalog.Review;
                    var board=party.Apply(id,player.CurrentScene,w.Pulse,clock.Elapsed.TotalSeconds,w.Data);
                    if(board==null)return;
                    if(board.Access==Access.Active)board.Money=party.Pool.Settle(id,party.Campaign.Leader==id,w.Money,clock.Elapsed.TotalSeconds);
                    board.Members=board.Members.Select(x=>new Member{Id=x.Id,ColorSlot=x.ColorSlot,Room=x.Room,Name=x.Name,S=x.S}).ToArray();
                    tx.SendSingleData(Message.Board,new Wire{Snapshot=board},id);
                }
            });
            Logger.Info("Threadbound host ready");
        }
    }
}
