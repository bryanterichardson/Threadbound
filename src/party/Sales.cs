using System;
using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
namespace Threadbound {
    // Unity work runs on the game thread. Network callbacks only publish boards.
    internal sealed class Sales {
        internal static Sales Current;
        readonly Action<string> notify;
        readonly Queue<Order> drops=new Queue<Order>();
        Order request,settlement;
        Func<bool> validate;
        Action accept,decline;
        float deadline;
        int chargedFrame=-1;
        bool replay;
        ItemReceptacle opening;
        float waitForKey;
        public bool Ready;
        internal Sales(Action<string> notice){notify=notice;}
        public bool Urgent {get{return request!=null || settlement!=null || drops.Count!=0;}}
        internal static ulong Id(string name){
            ulong value=14695981039346656037UL;
            foreach(char c in name)value=unchecked((value^c)*1099511628211UL);
            return value|1UL;
        }
        internal bool Collect(ulong key,int value){
            if(!Ready || drops.Count>=256 || value<=0 || value>9999)return false;
            drops.Enqueue(new Order{Kind=Intent.Pickup,Key=key,Price=value});
            return true;
        }
        void Clear(){
            request=null;accept=decline=null;validate=null;
        }
        void Reject(string reason){
            var rollback=decline;
            Clear();notify(reason);
            if(rollback!=null)rollback();
        }
        public void Update(bool connected){
            if(!connected)Ready=false;
            if(request!=null && (!connected || Time.realtimeSinceStartup>=deadline))
                Reject("Payment canceled. Try again.");
        }
        void Ask(Order action,Func<bool> valid,Action yes,Action no){
            if(!Ready || request!=null || settlement!=null){
                notify("Wait for the party wallet");no();return;
            }
            request=action;validate=valid;accept=yes;decline=no;
            deadline=Time.realtimeSinceStartup+6;
            notify("Checking party funds…");
        }
        public void Queue(Purse purse){
            // Allow CurrencyManager.LateUpdate to finish before sending the
            // matching balance delta and releasing the host's reservation.
            if(purse.Waiting!=null || purse.InFlight!=null || !purse.Linked)return;
            if(settlement!=null){
                if(chargedFrame==Time.frameCount)return;
                if(waitForKey!=0){
                    // Native key removal happens inside the unlock animation.
                    // Keep the reservation until that debit actually occurs.
                    bool opened=KeyDoors.Open(opening);
                    if(!opened && opening!=null && Time.realtimeSinceStartup<waitForKey)return;
                    if(!opened)settlement.Kind=Intent.Cancel;
                    opening=null;waitForKey=0;
                }
                purse.Waiting=settlement;settlement=null;
            }else if(request!=null)purse.Waiting=request;
            else if(drops.Count!=0)purse.Waiting=drops.Dequeue();
        }
        public void Receive(Order sent,Funds response){
            Ready=true;
            if(sent==null)return;
            Debug.Log("Threadbound payment "+sent.Kind+" "+response.Serial+" "+response.Result);
            if(sent.Kind!=Intent.Reserve)return;
            if(response.Result==Decision.Held){
                settlement=new Order{Kind=Intent.Cancel,Ticket=response.Serial};
                if(request!=sent)return;
                if(Time.realtimeSinceStartup>=deadline || !validate()){
                    Reject("Payment canceled. Check the item.");return;
                }
                var go=accept;
                Clear();
                chargedFrame=Time.frameCount;
                replay=true;
                try{go();settlement.Kind=Intent.Complete;notify("Party payment approved");}
                finally{replay=false;}
            }else if(request==sent){
                Reject(response.Result==Decision.Taken?"A teammate claimed this item.":
                    response.Result==Decision.Insufficient?"Party funds or key already in use.":"Payment declined. Try again.");
            }
        }
        static readonly System.Reflection.FieldInfo flag=AccessTools.Field(typeof(ShopItem),"playerDataBoolName");
        static bool Purchase(ShopItem __instance,Action __0,int __1){
            var s=Current;
            if(s==null || s.replay)return true;
            var item=__instance;
            var need=item.RequiredItem;
            int index=need==null?-1:Array.IndexOf(Funds.Items,need.name);
            int cost=item.Cost;
            int count=item.RequiredItemAmount;
            int price=item.CurrencyType==CurrencyType.Money?Math.Max(0,cost):0;
            string name=(string)flag.GetValue(item);
            // A claim is exclusive only when the catalog can actually deliver it.
            var catalog=CampaignLink.catalog;
            ulong unique=catalog!=null && catalog.Shares(name)?Id("flag/"+name):
                item.Item is ToolItem && catalog!=null && catalog.Shares("tool/"+item.Item.name)?Id("tool/"+item.Item.name):0;
            if(price==0 && index<1 && unique==0)return true;
            int scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
            var order=new Order{Kind=Intent.Reserve,Key=unique,Price=price};
            if(index>0 && count>0){order.Item=(byte)index;order.Count=count;}
            var done=__0;int choice=__1;
            s.Ask(order,()=>item!=null && SameScene(scene) && !item.IsPurchased &&
                    item.Cost==cost && PlayerData.instance.geo>=price &&
                    (item.CurrencyType==CurrencyType.Money || PlayerData.instance.ShellShards>=cost) &&
                    item.RequiredItem==need && (need==null || (item.RequiredItemAmount==count && need.CollectedAmount>=count)),
                ()=>item.SetPurchased(done,choice),()=>{if(done!=null)done();});
            return false;
        }
        static bool SameScene(int handle){
            return GameManager.instance!=null && !GameManager.instance.IsInSceneTransition &&
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle==handle &&
                HeroController.instance!=null && !HeroController.instance.cState.dead && !Spectator.Watching;
        }
        // Hold only a reversible choice. A story hand-in or a scripted removal
        // after another action has changed the world cannot safely be rewound.
        static bool Prompt(FsmStateAction a,Order order){
            var s=Current;
            if(s==null || s.replay || a.Fsm==null || a.State==null)return true;
            var previous=a.Fsm.PreviousActiveState;
            if(previous==null || previous.Transitions==null || a.State.Actions.Count(x=>x!=null && x.Enabled)!=1 || !a.Enabled)return true;
            var cancel=previous.Transitions.FirstOrDefault(t=>t.EventName=="NO" || t.EventName=="CANCEL" || t.EventName=="DECLINE");
            if(cancel==null || string.IsNullOrEmpty(cancel.ToState) || cancel.ToState==a.State.Name ||
                !a.Fsm.States.Any(x=>x.Name==cancel.ToState))return true;
            string room=Readout.Room;
            var owner=a.Owner;
            if(owner==null)return true;
            int scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
            if(order.Item!=0){
                var pos=owner.transform.position;
                order.Key=Id(room+"/"+owner.name+"/"+Mathf.RoundToInt(pos.x*100)+"/"+
                    Mathf.RoundToInt(pos.y*100)+"/"+a.Fsm.Name+"/"+a.State.Name);
            }
            Func<bool> active=()=>owner!=null && owner.activeInHierarchy && a.Fsm.ActiveState==a.State;
            s.Ask(order,()=>SameScene(scene) && active() && PlayerData.instance.geo>=order.Price &&
                (order.Item==0 || PlayerData.instance.Collectables.GetData(Funds.Items[order.Item]).Amount>=order.Count),
                ()=>a.OnEnter(),()=>{if(active())a.Fsm.SetState(cancel.ToState);});
            return false;
        }
        static bool Key(CollectableItemAction __instance){
            if(Current==null || Current.replay)return true;
            var v1=__instance as CollectableItemTake;
            var v2=__instance as CollectableItemTakeV2;
            if(v1==null && v2==null)return true;
            var item=__instance.Item.Value as CollectableItem;
            int index=item==null?-1:Array.IndexOf(Funds.Items,item.name);
            if(!Funds.IsKey(index))return true;
            var amount=v1!=null?v1.Amount:v2.Amount;
            int n=amount.IsNone?1:amount.Value;
            return n<1 || Prompt(__instance,new Order{Kind=Intent.Reserve,Item=(byte)index,Count=n});
        }
        static bool Unlock(ItemReceptacle __instance){
            var s=Current;var door=__instance;
            if(s==null || s.replay)return true;
            string key=KeyDoors.Identity(door);
            if(key==null)return true;
            if(KeyDoors.Open(door))return false;
            var item=AccessTools.Field(typeof(ItemReceptacle),"requiredItem").GetValue(door) as CollectableItem;
            int index=item==null?-1:Array.IndexOf(Funds.Items,item.name);
            int count=(int)AccessTools.Field(typeof(ItemReceptacle),"requiredItemCount").GetValue(door);
            if(!Funds.IsKey(index) || count<1)return true;
            int scene=door.gameObject.scene.handle;
            var order=new Order{Kind=Intent.Reserve,Key=Id("door/"+door.gameObject.scene.name+"/"+key),
                Item=(byte)index,Count=count};
            s.Ask(order,()=>SameScene(scene) && door!=null && door.isActiveAndEnabled &&
                !KeyDoors.Open(door) && item.CollectedAmount>=count,
                ()=>{
                    AccessTools.Method(typeof(ItemReceptacle),"AcceptedPrompt").Invoke(door,null);
                    s.opening=door;s.waitForKey=Time.realtimeSinceStartup+8;
                },()=>{
                    if(door!=null && door.isActiveAndEnabled && !KeyDoors.Open(door))
                        AccessTools.Method(typeof(ItemReceptacle),"CanceledPrompt").Invoke(door,null);
                });
            return false;
        }
        static bool Toll(TakeCurrency __instance){
            if(Current==null || Current.replay || __instance.CurrencyType.IsNone ||
                (CurrencyType)__instance.CurrencyType.Value!=CurrencyType.Money || __instance.Amount.Value<=0)return true;
            return Prompt(__instance,new Order{Kind=Intent.Reserve,Price=__instance.Amount.Value});
        }
        internal static void Install(Harmony h){
            h.Patch(AccessTools.Method(typeof(ItemReceptacle),"AcceptedPrompt"),prefix:new HarmonyMethod(typeof(Sales),"Unlock"));
            h.Patch(AccessTools.Method(typeof(ShopItem),"SetPurchased"),prefix:new HarmonyMethod(typeof(Sales),"Purchase"));
            h.Patch(AccessTools.Method(typeof(CollectableItemAction),"OnEnter"),prefix:new HarmonyMethod(typeof(Sales),"Key"));
            h.Patch(AccessTools.Method(typeof(TakeCurrency),"OnEnter"),prefix:new HarmonyMethod(typeof(Sales),"Toll"));
        }
    }
}
