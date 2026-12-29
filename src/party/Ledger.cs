using System;
using System.Linq;
using System.Collections.Generic;
namespace Threadbound {
    // Monotonic facts only. Repeated and reordered snapshots never grant a second item.
    public sealed class Progress {
        public const int Limit=224;
        public ulong Campaign,Process;
        public uint Schema;
        public bool Fresh;
        public byte[] Bits=new byte[0];
        public static ulong NewId(){return BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(),0)|1UL;}
        public bool Contains(byte[] other){
            if(other.Length!=Bits.Length)return false;
            for(int i=0;i<Bits.Length;i++)if((other[i]&~Bits[i])!=0)return false;
            return true;
        }
        public void Add(byte[] other){
            if(other.Length!=Bits.Length)throw new ArgumentException("Wrong catalog");
            for(int i=0;i<Bits.Length;i++)Bits[i]|=other[i];
        }
        public Progress Copy(){return new Progress{Campaign=Campaign,Schema=Schema,Bits=(byte[])Bits.Clone()};}
    }
    public enum Access:byte { None, Active, Pending, WaitBoss, Different, Ahead, Incompatible, Chapter, Capacity }
    public sealed class CampaignServer {
        public static readonly ulong Local=Progress.NewId();
        readonly ulong owner;
        public Progress World;
        public byte[] ReviewMask;
        byte[] proposed;
        public int NextReview(){
            if(proposed==null || World==null)return -1;
            for(int i=0;i<proposed.Length;i++){
                int bits=proposed[i]&~World.Bits[i];
                if(bits==0)continue;
                for(int j=0;j<8;j++)if((bits&(1<<j))!=0)return i*8+j;
            }
            return -1;
        }
        public bool Approve(ulong campaign,int index){
            if(World==null || World.Campaign!=campaign || index<0 || NextReview()!=index)return false;
            World.Bits[index/8]|=(byte)(1<<(index%8));
            return true;
        }
        void Merge(ushort id,Progress input){
            if(id==Leader || ReviewMask==null){World.Add(input.Bits);return;}
            if(proposed==null)proposed=new byte[input.Bits.Length];
            for(int i=0;i<input.Bits.Length;i++){
                proposed[i]|=(byte)(input.Bits[i]&ReviewMask[i]);
                World.Bits[i]|=(byte)(input.Bits[i]&~ReviewMask[i]);
            }
        }
        public ushort? Leader;
        public readonly HashSet<ushort> Live=new HashSet<ushort>();
        readonly HashSet<ushort> delayed=new HashSet<ushort>();
        public CampaignServer(ulong process){owner=process;}
        public void Leave(ushort id){
            Live.Remove(id);delayed.Remove(id);
            if(Leader==id){Leader=null;Live.Clear();delayed.Clear();World=null;proposed=null;}
        }
        public Access Check(ushort id,Progress input,byte act,byte hostAct,bool boss,bool available,out bool regroup){
            regroup=false;
            if(input==null || act==0)return Access.Pending;
            if(input.Schema==0 || input.Bits.Length<1 || input.Bits.Length>Progress.Limit)return Access.Incompatible;
            if(!Leader.HasValue && input.Process==owner && input.Campaign!=0){
                Leader=id;World=input.Copy();Live.Add(id);
            }
            if(!Leader.HasValue)return Access.Pending;
            if(World.Schema!=input.Schema || input.Bits.Length!=World.Bits.Length)return Access.Incompatible;
            if(input.Campaign!=World.Campaign && !(input.Campaign==0 && input.Fresh))return Access.Different;
            if(!Live.Contains(id)){
                if(Live.Count>=4)return Access.Capacity;
                if(boss){delayed.Add(id);return Access.WaitBoss;}
                if(!available || hostAct==0)return Access.Pending;
                if(act!=hostAct)return Access.Chapter;
                if(!World.Contains(input.Bits))return Access.Ahead;
                Live.Add(id);
            }
            if(id!=Leader && (hostAct==0 || !available))return Access.Pending;
            // Native act changes can arrive several pulses apart. Once bound, keep
            // sharing progress and let Party gate travel until everyone catches up.
            if(id!=Leader && act!=hostAct && input.Campaign!=World.Campaign)return Access.Pending;
            if(input.Campaign==World.Campaign)Merge(id,input);
            regroup=delayed.Contains(id);
            return Access.Active;
        }
        public void Arrived(ushort id){delayed.Remove(id);}
    }
}
