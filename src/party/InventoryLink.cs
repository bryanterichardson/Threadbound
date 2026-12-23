using System;
using UnityEngine;
namespace Threadbound {
    sealed class InventoryLink {
        public Sales Sales;
        public bool Settling {get{return Sales.Urgent || purse.Waiting!=null || purse.InFlight!=null;}}
        readonly Purse purse=new Purse();
        static int[] Read(){
            var p=PlayerData.instance;
            var values=new int[Funds.Items.Length];values[0]=p.geo;
            for(int i=1;i<values.Length;i++)values[i]=p.Collectables.GetData(Funds.Items[i]).Amount;
            return values;
        }
        static bool Usable(State s){
            return s.Act!=0 && s.Mode!=Mode.Dead && s.Mode!=Mode.Watching &&
                PlayerData.instance.TempGeoStore<=0 && !HeroController.instance.cState.dead;
        }
        public void ObserveDeath(bool host){
            if(!purse.Linked || host)return;
            var hero=HeroController.instance;
            if(hero==null || hero.cState==null || !hero.cState.dead || PlayerData.instance==null)return;
            // Only the host's native death cocoon can hold party money.
            PlayerData.instance.geo=0;PlayerData.instance.HeroCorpseMoneyPool=0;
            purse.IgnoreGuestDeath();
        }
        public Funds Sample(State s,bool host){
            if(!Usable(s))return null;
            Sales.Queue(purse);
            return purse.Send(Read(),host);
        }
        uint lastNotice,lastSaved;
        public bool Apply(State s,Funds f,bool host){
            if(f==null || !Usable(s))return false;
            var p=PlayerData.instance;
            var prior=Read();
            var sent=purse.InFlight;
            var next=purse.Receive(f,prior,host);
            if(next==null)return false;
            bool changed=false;
            if(next[0]!=prior[0]){
                p.geo=next[0];p.HasSeenGeo|=p.geo>0;
                CurrencyCounter.ToValue(p.geo,CurrencyType.Money);
                changed=true;
            }
            bool refresh=false;
            for(int i=1;i<next.Length;i++)if(next[i]!=prior[i]){
                string name=Funds.Items[i];
                var record=p.Collectables.GetData(name);record.Amount=next[i];
                p.Collectables.SetData(name,record);refresh=true;
            }
            if(refresh)CollectableItemManager.IncrementVersion();
            if(f.Short && lastNotice!=f.Serial){lastNotice=f.Serial;Debug.LogWarning("Threadbound simultaneous spending exceeded the party balance");}
            Sales.Receive(sent,f);
            bool localChange=lastSaved!=f.Serial;
            lastSaved=f.Serial;
            return changed || refresh || localChange;
        }
    }
}
