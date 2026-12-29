using System;
using System.Collections.Generic;
using System.Linq;
namespace Threadbound {
    public enum Mode:byte { Loading, Roaming, Busy, Resting, Watching, Dead }
    public enum Phase:byte { Roam, Waiting, Mismatch, Gathering, Travel, Together, Full, Wipe }
    public sealed class BenchPoint {
        public string Room,Marker;
        public bool Valid {get{return !String.IsNullOrEmpty(Room) && Room.Length<=64 &&
            Marker!=null && Marker.Length<=64 && (Marker=="RestBench" || Marker.StartsWith("RestBench (",StringComparison.Ordinal));}}
    }
    public class State {
        public BenchPoint Point;
        public uint Seq, Flags, Bench, Pause;
        public byte Act, Hp, Max, BattleId, Door;
        public bool Ended,Restricted,Unmapped,RetryReady;
        public Mode Mode;
        public bool Entrance, Safe, Engaged, Inside;
        public byte Outfit;
        public byte ColorPick=PartyRoom.Auto, SeatNumber;
        public bool Standing { get {return Mode==Mode.Roaming || Mode==Mode.Busy || Mode==Mode.Resting;} }
    }
    public class Member {
        public byte ColorSlot;
        public ushort Id;
        public string Name="", Room="";
        public State S=new State();
        public double Seen=-100;
        public uint Rescue, Dismissed;
        public byte DownIn;
        public bool AtCheckpoint;
        public uint LastRest;
        public bool Fresh(double now){return !String.IsNullOrEmpty(Room) && now-Seen<3 && S.Mode!=Mode.Loading;}
    }
    public class Board {
        public uint Serial, Rescue, Ticket, Dismissed, RestSerial, Retry;
        public ushort Pauser=ushort.MaxValue;
        public Access Access;
        public Progress World;
        public Funds Money;
        public byte Event;
        public bool Regroup, ArenaGather, AtCheckpoint;
        public BenchPoint Point;
        public ushort Self;
        public Phase Phase;
        public byte Left;
        public Member[] Members=new Member[0];
    }
    public static class Encounter {
        public static byte At(string room){return (byte)(room=="Tut_03"?1:room=="Bone_05"?2:room=="Mosstown_02"?3:0);}
        public static string Room(byte id){var spec=Battle.Get(id);return spec==null?null:spec.Room;}
        public static string Gate(byte id){return id==1?"right1":id==2?"left1":id==3?"bot1":null;}
        public static string Name(byte id){var spec=Battle.Get(id);return spec==null?"Party":spec.Label;}
        public static bool Done(byte id,uint flags){return (flags&(id==1?1u:id==2?128u:id==3?4096u:0u))!=0;}
        public static bool Trigger(Member p){
            byte id=At(p.Room);
            return id!=0 && p.S.Entrance && p.S.Standing && !Done(id,p.S.Flags) &&
                (id!=2 || (p.S.Flags&4096)!=0);
        }
        public static bool Follow(byte id,string room,State s){
            return Room(id)!=null && room!=Room(id) && Party.Origin(room) && s.Act==1 && !s.Engaged &&
                !Done(id,s.Flags) && s.Safe && s.Mode==Mode.Roaming;
        }
    }
    public class Party {
        public readonly Bank Pool=new Bank();
        byte target;
        BenchPoint point;
        byte pointAct;
        uint restSerial;
        public Func<BenchPoint,bool> KnownSeat=p=>p.Valid;
        public CampaignServer Campaign;
        public const string Arena="Tut_03";
        public const string Gate="right1";
        public const int Seconds=5;
        public readonly Dictionary<ushort,Member> Players=new Dictionary<ushort,Member>();
        uint serial, ticket, recovery;
        double start=-1;
        bool committed,arenaGather;
        public static bool Origin(string room){return !String.IsNullOrEmpty(room) && !room.Contains("_boss") &&
            (room.StartsWith("Tut_",StringComparison.Ordinal)||room.StartsWith("Bone_",StringComparison.Ordinal)||
             room.StartsWith("Mosstown_",StringComparison.Ordinal)||room=="Bonetown");}
        public static bool CanFollow(string room,State s){return Origin(room)&&s.Act==1 && (s.Flags&1)==0 && s.Safe && s.Mode==Mode.Roaming;}
        uint retrySerial;
        double retryUntil=-1;
        bool RetrySafe(Member[] group,double now){
            return group.Length>=2 && group.Length<=4 &&
                group.All(p=>p.Fresh(now) && p.S.Act==group[0].S.Act && p.S.Act!=0 &&
                    p.Rescue==0 && !p.S.Restricted && (p.S.Pause==0 || p.S.Pause==p.Dismissed) &&
                    (p.S.Mode==Mode.Watching || (p.S.RetryReady &&
                        (p.S.Mode==Mode.Roaming || p.S.Mode==Mode.Busy))));
        }
        // Only the local server UI can initiate this. A pulse cannot request a wipe.
        public bool RequestRetry(double now){
            var group=Players.Values.Where(x=>Campaign==null || Campaign.Live.Contains(x.Id)).ToArray();
            // A broken dialogue or closed gate can strand two living players.
            if(Campaign!=null && (!Campaign.Leader.HasValue || !Campaign.Live.Contains(Campaign.Leader.Value)))return false;
            if(retryUntil>now || !RetrySafe(group,now) || !group.Any(p=>p.S.Standing))return false;
            Reset(); retrySerial++;retryUntil=now+8;
            return true;
        }
        void Reset(){target=0;start=-1;committed=arenaGather=false;}
        public void Join(ushort id,string name){
            byte slot=0;
            while(slot<4 && Players.Values.Any(x=>x.Id!=id && x.ColorSlot==slot))slot++;
            retryUntil=-1;Players[id]=new Member{Id=id,Name=name,ColorSlot=slot};
            Reset();
        }
        public void Leave(ushort id){retryUntil=-1;if(Campaign!=null && Campaign.Leader==id)point=null;Pool.Leave(id,Campaign!=null && Campaign.Leader==id);Players.Remove(id);if(Campaign!=null)Campaign.Leave(id);Reset();}
        // Only the first pulse can request a color. Resolve before broadcasting,
        // even when a newly joined client has not sent its first pulse yet.
        static int Priority(byte number){return number>=1 && number<=8?number:9;}
        void Claim(Member member,State state){
            byte color=state.ColorPick;
            if(color>=4 || color==member.ColorSlot)return;
            var other=Players.Values.FirstOrDefault(p=>p.ColorSlot==color);
            if(other!=null){
                // The transport can connect P3 before P2. Compare the displayed
                // lobby numbers first. Mid-session arrivals take the remaining slots.
                if(other.S.Seq!=0){
                    int current=Priority(other.S.SeatNumber),incoming=Priority(state.SeatNumber);
                    if(incoming>4 && current<=4)return;
                    if(other.S.ColorPick==color && (current<incoming ||
                        (current==incoming && other.Id<member.Id)))return;
                }
                other.ColorSlot=member.ColorSlot;
            }
            member.ColorSlot=color;
        }
        void Countdown(Board b,double now){
            if(start<0){start=now;ticket++;}
            b.Left=(byte)Math.Max(0,Math.Ceiling(Seconds-(now-start)));
            if(b.Left==0)committed=true;
            b.Phase=committed?Phase.Travel:Phase.Gathering;
            b.Ticket=ticket;
        }
        public void Resume(){
            foreach(var p in Players.Values)if(p.S.Pause!=0)p.Dismissed=p.S.Pause;
        }
        public Board Pulse(ushort id,string room,State s,double now){return Apply(id,room,s,now,null);}
        public Board Apply(ushort id,string room,State s,double now,Progress input){
            Member m;
            if(!Players.TryGetValue(id,out m) || s.Seq<=m.S.Seq)return null;
            if(m.S.Seq==0)Claim(m,s);
            else {s.ColorPick=m.S.ColorPick;s.SeatNumber=m.S.SeatNumber;}
            bool regroup=false;byte reunion=0;
            if(Campaign!=null){
                Member host=null;
                if(Campaign.Leader.HasValue)Players.TryGetValue(Campaign.Leader.Value,out host);
                bool boss=now<retryUntil || Players.Values.Any(x=>Campaign.Live.Contains(x.Id) && x.S.Engaged && !Encounter.Done(Encounter.At(x.Room),x.S.Flags) && x.Fresh(now));
                var state=Campaign.Check(id,input,s.Act,host==null?(byte)0:host.S.Act,boss,host!=null && now-host.Seen<3 && (Campaign.Live.Contains(id) || (host.S.Standing && host.Room!="")),out regroup);
                if(state!=Access.Active){
                    if(state>=Access.Different)Campaign.Leave(id);
                    m.S=s;m.Seen=now;m.Room=room??"";
                    return new Board{Self=id,Serial=++serial,Access=state,Phase=Phase.Waiting};
                }
                if(regroup && host!=null){
                    reunion=Encounter.At(host.Room);
                    if(host.Room==room || !Encounter.Done(reunion,host.S.Flags)){
                        Campaign.Arrived(id);regroup=false;
                    }
                }
            }
            bool valid=s.Point!=null && s.Point.Valid && KnownSeat(s.Point);
            if(point==null && Campaign!=null && Campaign.Leader==id && valid){point=s.Point;pointAct=s.Act;restSerial++;}
            bool rest=s.Bench>m.LastRest && s.Mode==Mode.Resting && valid && s.Point.Room==room && !s.Engaged;
            if(rest){m.LastRest=s.Bench;point=s.Point;pointAct=s.Act;restSerial++;}
            if(s.Mode!=Mode.Watching || m.Room!=room)m.DownIn=0;
            m.S=s;m.Room=room??"";m.Seen=now;
            var all=Players.Values.Where(x=>Campaign==null || Campaign.Live.Contains(x.Id)).OrderBy(x=>x.Id).ToArray();
            // One fresh, engaged participant can attest the encounter. A missed
            // intro must not make another participant ineligible for revival.
            var source=all.Where(p=>p.Fresh(now) && Battle.Active(p))
                .OrderByDescending(p=>Battle.Key(p)==target).ThenByDescending(p=>p.S.Standing)
                .ThenByDescending(p=>p.S.Door!=0).FirstOrDefault();
            byte key=source==null?(byte)0:Battle.Key(source);
            bool arena=key!=0 && !all.Any(x=>x.Fresh(now) && Battle.Key(x)==key && Battle.Cleared(x));
            foreach(var p in all.Where(x=>x.Fresh(now) && x.S.Mode==Mode.Watching)){
                if(p.S.Engaged && Battle.Key(p)!=0)p.DownIn=Battle.Key(p);
                else if(Battle.Inside(p,key) || (arenaGather && Battle.Inside(p,target)))p.DownIn=Battle.Key(p);
            }
            bool fresh=all.All(x=>x.Fresh(now));
            bool aligned=fresh && all.All(x=>x.S.Act==s.Act && x.S.Flags==s.Flags);
            bool win=Battle.Cleared(m) && s.Standing;
            if(all.Length<=4 && (rest || win)){
                foreach(var p in all.Where(x=>x.S.Mode==Mode.Watching && x.Rescue==0 && x.S.Act==s.Act)){
                    if((rest && p.DownIn==0) || (win && p.Room==m.Room && p.DownIn==Battle.Key(m))){
                        p.Rescue=++recovery;p.AtCheckpoint=rest;
                    }
                }
            }
            if(s.Mode!=Mode.Watching){m.Rescue=0;m.AtCheckpoint=false;}
            var b=new Board{Self=id,Serial=++serial,Regroup=regroup,Access=Access.Active,World=Campaign==null?null:Campaign.World.Copy(),Rescue=m.Rescue,Members=all.Take(4).ToArray()};
            b.Dismissed=m.Dismissed;b.Point=pointAct==s.Act?point:null;b.RestSerial=restSerial;b.AtCheckpoint=m.AtCheckpoint;
            if(now<retryUntil){
                if(RetrySafe(all,now) && all.Any(x=>x.S.Standing)){
                    b.Phase=Phase.Waiting;b.Regroup=false;b.Retry=retrySerial;return b;
                }
                retryUntil=-1;
            }
            var holder=all.FirstOrDefault(x=>x.Fresh(now) && x.S.Pause!=0 && x.S.Pause!=x.Dismissed);
            if(holder!=null && all.Length>1 && all.Length<=4){
                Reset();b.Pauser=holder.Id;b.Phase=Phase.Waiting;b.Regroup=false;return b;
            }

            if(fresh && all.Any(x=>x.S.Act!=s.Act)){
                Reset();b.Regroup=false;
                b.Phase=all.All(x=>!x.S.Standing)?Phase.Wipe:Phase.Mismatch;
                return b;
            }
            var leader=all.Where(Encounter.Trigger).OrderByDescending(x=>x.S.Engaged).ThenByDescending(x=>Encounter.At(x.Room)==target).FirstOrDefault();
            byte selected=arena?key:leader==null?(byte)0:Encounter.At(leader.Room);
            if(target!=selected || arenaGather!=arena)Reset();
            arenaGather=arena;b.ArenaGather=arena;
            target=selected;
            b.Event=regroup?reunion:target;
            string destination=Encounter.Room(target);
            if(all.Length>4)b.Phase=Phase.Full;
            else if(!fresh)b.Phase=Phase.Waiting;
            else if(all.All(x=>!x.S.Standing))b.Phase=Phase.Wipe;
            else if(arena && all.Length>=2 && !regroup){
                if(all.All(p=>Battle.Inside(p,key)))b.Phase=Phase.Together;
                else if(!all.All(x=>Battle.CanJoin(x,source)))b.Phase=Phase.Mismatch;
                else {
                    // The warning runs even while someone is airborne or in a menu.
                    // Each client checks its own input and scene state before moving.
                    Countdown(b,now);return b;
                }
            }
            else if(all.Length>=2 && all.Any(p=>p.S.Unmapped || (p.S.Engaged && Battle.Key(p)!=0 && !p.S.Inside)))b.Phase=Phase.Waiting;
            else if(!aligned)b.Phase=Phase.Mismatch;
            else if(all.Length>=2 && s.Act==1 && target!=0 && !regroup){
                if(all.All(x=>x.Room==destination)) b.Phase=Phase.Together;
                else if(!all.All(x=>x.Room==destination || Encounter.Follow(target,x.Room,x.S))) b.Phase=Phase.Waiting;
                else {
                    Countdown(b,now);return b;
                }
            }
            if(!committed || b.Phase!=Phase.Waiting || now-start>20)Reset();
            return b;
        }
    }
}
