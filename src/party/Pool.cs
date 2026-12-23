using System;
using System.Collections.Generic;
namespace Threadbound {
    public sealed class Funds {
        // Index 0 is loose rosaries. Only ordinary stack counts are pooled.
        public static readonly string[] Items=("Rosaries|Simple Key|Architect Key|Belltown House Key|Dock Key|Slab Key|Ward Key|Ward Boss Key|Fort Cell Key|Mansion Bedroom Key|Bay Island Lab Key|Silver Bellclapper|Craw Summons|Fixer Idol|Beastfly Remains|Broodmother Remains|Conchfly Remains|Giant Gull Remains|Hunter Heart|Clover Heart|Coral Heart|Flower Heart|Cog Heart Pieces|Mossberry|Mossberry Stew|Pilgrim Rag|Crow Feather|White Flower|Shell Flower|Plasmium Gland|Coral Ingredient|Vintage Nectar|Skull King Fragment|Courier Supplies|Courier Supplies Gourmand|Courier Supplies Mask Maker|Courier Supplies Slave|Snare Soul Bell Hermit|Snare Soul Churchkeeper|Snare Soul Swamp Bug|Rosary_Set_Frayed|Rosary_Set_Huge_Pearl|Rosary_Set_Huge_White|Rosary_Set_Large|Rosary_Set_Medium|Rosary_Set_Small").Split('|');
        public uint Serial;
        public bool Short;
        public Order Action;
        public Decision Result;
        public int[] Amount=new int[Items.Length];
        public Funds Copy(){return new Funds{Serial=Serial,Short=Short,Amount=(int[])Amount.Clone()};}
        public static int Cap(int i){
            if(i==0)return 9999999;
            if((i>=2 && i<=11) || i==24 || i==27 || (i>=37 && i<=39))return 1;
            return 999;
        }
    }
    // Each sender has one unacknowledged change at a time. A replay resends
    // the latest balance with the same receipt. It cannot apply the delta twice.
    public sealed class Bank {
        Funds total;
        readonly Checkout shop=new Checkout();
        readonly Dictionary<ushort,uint> receipts=new Dictionary<ushort,uint>();
        readonly HashSet<ushort> shortfalls=new HashSet<ushort>();
        public void Leave(ushort id,bool host){
            shop.Leave(id,host);receipts.Remove(id);shortfalls.Remove(id);
            if(host){total=null;receipts.Clear();shortfalls.Clear();}
        }
        public Funds Exchange(ushort id,bool host,Funds request){return Settle(id,host,request,0);}
        public Funds Settle(ushort id,bool host,Funds request,double now){
            if(request==null || request.Amount.Length!=Funds.Items.Length)return null;
            if(total==null){
                if(!host || request.Serial!=0)return null;
                total=new Funds();
                for(int i=0;i<total.Amount.Length;i++)total.Amount[i]=Math.Max(0,Math.Min(request.Amount[i],Funds.Cap(i)));
            }
            uint ack;
            bool known=receipts.TryGetValue(id,out ack);
            if(!known && request.Serial==0)receipts[id]=0;
            if(known && request.Serial!=0 && request.Serial==ack+1){
                shortfalls.Remove(id);
                for(int i=0;i<total.Amount.Length;i++){
                    long n=(long)total.Amount[i]+request.Amount[i];
                    if(n<0)shortfalls.Add(id);
                    total.Amount[i]=(int)Math.Max(0,Math.Min(n,Funds.Cap(i)));
                }
                shop.Process(id,request,total,now);
                receipts[id]=ack=request.Serial;
            }
            var result=total.Copy();result.Serial=ack;result.Result=shop.Last(id);result.Short=shortfalls.Contains(id);return result;
        }
    }
    public sealed class Purse {
        Funds flight;
        int[] last;
        uint ack;
        public bool Linked {get;private set;}
        public Order Waiting {get;set;}
        public Order InFlight {get{return flight==null?null:flight.Action;}}
        public Funds Send(int[] values,bool host){
            if(!Linked){
                if(flight==null){
                    flight=new Funds();
                    if(host)flight.Amount=(int[])values.Clone();
                    last=(int[])values.Clone();
                }
                return flight;
            }
            if(flight!=null)return flight;
            bool changed=false;
            var packet=new Funds{Serial=ack};
            for(int i=0;i<values.Length;i++){
                packet.Amount[i]=values[i]-last[i];
                if(packet.Amount[i]!=0)changed=true;
            }
            if(changed || Waiting!=null){
                packet.Action=Waiting;Waiting=null;
                packet.Serial=ack+1;flight=packet;last=(int[])values.Clone();
            }
            return packet;
        }
        public void IgnoreGuestDeath(){if(last!=null)last[0]=0;}
        public int[] Receive(Funds world,int[] current,bool host){
            if(world==null || last==null || world.Serial!=(flight==null?ack:flight.Serial))return null;
            var next=(int[])world.Amount.Clone();
            for(int i=0;i<next.Length;i++){
                // Preserve local pickups made while another update was in flight.
                int pending=Linked||host?current[i]-last[i]:0;
                next[i]=Math.Max(0,Math.Min(next[i]+pending,Funds.Cap(i)));
            }
            ack=world.Serial;flight=null;Linked=true;last=(int[])world.Amount.Clone();return next;
        }
    }
}
