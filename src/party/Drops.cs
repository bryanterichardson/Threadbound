using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
namespace Threadbound {
    // Only tag coins from a registered enemy's SpawnCurrency call. Unity pools
    // these objects, so an OnEnable always invalidates the previous identity.
    static class Drops {
        sealed class Mark {public string Source;public int Index;public bool Collected;}
        sealed class Batch {public string Source;public int Next;}
        static readonly ConditionalWeakTable<GeoControl,Mark> coins=new ConditionalWeakTable<GeoControl,Mark>();
        static Batch batch;
        static MethodInfo lookup;
        static FieldInfo core,reference;
        static PropertyInfo entity,life;
        static void Start(HealthManager __instance,out Batch __state){
            __state=batch;batch=null;
            var b=Spectator.Current;
            if(!Spectator.Active || b==null || Sales.Current==null || !Sales.Current.Ready ||
                !b.Members.Any(p=>p.Id!=b.Self && p.Room==Readout.Room))return;
            var enemy=lookup.Invoke(null,new object[]{__instance});
            if(enemy==null)return;
            var data=core.GetValue(enemy);
            if(data==null)return;
            string id=Readout.Room+"/"+entity.GetValue(data,null)+"/"+life.GetValue(data,null);
            batch=new Batch{Source=id};
        }
        static void End(Batch __state){batch=__state;}
        static void Reuse(GeoControl __instance){coins.Remove(__instance);}
        static void Spawned(List<GameObject> __3){
            if(batch==null || __3==null)return;
            foreach(var obj in __3){
                if(obj==null)continue;
                var coin=obj.GetComponent<GeoControl>();
                if(coin==null)continue;
                coins.Remove(coin);
                coins.Add(coin,new Mark{Source=batch.Source,Index=batch.Next++});
            }
        }
        static bool Take(GeoControl __instance,ref bool __result){
            Mark mark;
            if(!coins.TryGetValue(__instance,out mark))return true;
            if(!mark.Collected){
                var value=reference.GetValue(__instance) as CostReference;
                if(value==null || Sales.Current==null || !Sales.Current.Collect(
                   Sales.Id("enemy/"+mark.Source+"/"+mark.Index+"/"+value.Value),value.Value))return true;
                mark.Collected=true;
            }
            __result=true;
            return false;
        }
        public static void Install(Harmony h){
            var registry=Type.GetType("EnemySyncRevamped.Client.EnemyRegistry, EnemySyncRevamped",true);
            lookup=AccessTools.Method(registry,"Get",new[]{typeof(HealthManager)});
            core=AccessTools.Field(lookup.ReturnType,"Core");
            entity=AccessTools.Property(core.FieldType,"Id");life=AccessTools.Property(core.FieldType,"Life");
            reference=AccessTools.Field(typeof(GeoControl),"valueReference");
            if(entity==null || life==null || reference==null)throw new MissingMemberException();
            h.Patch(AccessTools.Method(typeof(GeoControl),"OnEnable"),prefix:new HarmonyMethod(typeof(Drops),"Reuse"));
            h.Patch(AccessTools.Method(typeof(FlingUtils),"SpawnAndFling"),postfix:new HarmonyMethod(typeof(Drops),"Spawned"));
            h.Patch(AccessTools.Method(typeof(GeoControl),"Collected"),prefix:new HarmonyMethod(typeof(Drops),"Take"));
            h.Patch(AccessTools.Method(typeof(HealthManager),"SpawnCurrency"),prefix:new HarmonyMethod(typeof(Drops),"Start"),finalizer:new HarmonyMethod(typeof(Drops),"End"));
        }
    }
}
