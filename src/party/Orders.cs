using System;
using System.Collections.Generic;
namespace Threadbound {
    public enum Intent:byte { None, Reserve, Complete, Cancel, Pickup }
    public enum Decision:byte { None, Held, Spent, Canceled, Taken, Insufficient, Invalid, Credited }
    public sealed class Order {
        public Intent Kind;
        public ulong Key;
        public int Price, Count;
        public byte Item;
        public uint Ticket;
    }
    // Reservations are private to this host session. Held resources stay visible
    // in the game until its own transaction runs, but cannot be reserved twice.
    public sealed class Checkout {
        sealed class Hold {
            public ulong Key;
            public uint Ticket;
            public int Price,Count,Item;
            public double Until;
        }
        readonly Dictionary<ushort,Hold> holds=new Dictionary<ushort,Hold>();
        readonly HashSet<ulong> bought=new HashSet<ulong>();
        readonly Dictionary<ulong,double> drops=new Dictionary<ulong,double>();
        readonly Dictionary<ushort,Decision> results=new Dictionary<ushort,Decision>();
        readonly List<ulong> stale=new List<ulong>();
        double cleanup;
        public void Leave(ushort id,bool leader){
            holds.Remove(id);results.Remove(id);
            if(leader){holds.Clear();bought.Clear();drops.Clear();results.Clear();cleanup=0;}
        }
        public Decision Last(ushort id){
            Decision d;return results.TryGetValue(id,out d)?d:Decision.None;
        }
        public void Process(ushort id,Funds request,Funds pool,double now){
            results[id]=Apply(id,request.Serial,request.Action,pool.Amount,now);
        }
        Decision Apply(ushort id,uint sequence,Order action,int[] totals,double now){
            if(action==null)return Decision.None;
            if(action.Kind==Intent.Pickup){
                if(action.Key==0 || action.Price<=0 || action.Price>9999)return Decision.Invalid;
                if(now>=cleanup){
                    foreach(var d in drops)if(now>=d.Value)stale.Add(d.Key);
                    foreach(var key in stale)drops.Remove(key);
                    stale.Clear();cleanup=now+15;
                }
                double until;
                if(drops.TryGetValue(action.Key,out until) && now<until)return Decision.Taken;
                drops[action.Key]=now+90;
                totals[0]=Math.Min(Funds.Cap(0),totals[0]+action.Price);
                return Decision.Credited;
            }
            Hold existing;
            if(action.Kind==Intent.Complete || action.Kind==Intent.Cancel){
                if(!holds.TryGetValue(id,out existing) || existing.Ticket!=action.Ticket)return Decision.Invalid;
                holds.Remove(id);
                if(action.Kind==Intent.Cancel)return Decision.Canceled;
                // The same numbered wallet packet already carries the game's
                // net debit, including any simultaneous earnings.
                if(existing.Key!=0)bought.Add(existing.Key);
                return Decision.Spent;
            }
            if(action.Kind!=Intent.Reserve || action.Price<0 || action.Count<0 ||
                action.Item>=totals.Length || (action.Item==0)!=(action.Count==0) ||
                (action.Key==0 && action.Price==0 && action.Count==0))return Decision.Invalid;
            if(action.Key!=0 && bought.Contains(action.Key))return Decision.Taken;
            long cash=totals[0],items=totals[action.Item];
            foreach(var entry in holds){
                var h=entry.Value;
                if(now>=h.Until)continue;
                if(entry.Key==id)return Decision.Invalid;
                if(action.Key!=0 && h.Key==action.Key)return Decision.Taken;
                cash-=h.Price;
                if(h.Item==action.Item)items-=h.Count;
            }
            if(cash<action.Price || items<action.Count)return Decision.Insufficient;
            holds[id]=new Hold{Key=action.Key,Ticket=sequence,Price=action.Price,
                Count=action.Count,Item=action.Item,Until=now+15};
            return Decision.Held;
        }
    }
}
