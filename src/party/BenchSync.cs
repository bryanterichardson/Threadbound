using System;
using System.Collections.Generic;
using UnityEngine;
namespace Threadbound {
    static class BenchSync {
        // Created on the main thread from the installed game's own teleport map.
        // The network callback sees only the completed, immutable set.
        static volatile HashSet<string> points;
        public static bool Known(BenchPoint seat){
            var set=points;
            return seat!=null && seat.Valid && set!=null && set.Contains(seat.Room+"\n"+seat.Marker);
        }
        public static BenchPoint Read(){
            var pd=PlayerData.instance;
            if(points==null){
                var set=new HashSet<string>(StringComparer.Ordinal);
                foreach(var item in SceneTeleportMap.GetTeleportMap()){
                    if(item.Value.RespawnPoints==null)continue;
                    foreach(var name in item.Value.RespawnPoints)
                        if(name!=null && name.StartsWith("RestBench",StringComparison.Ordinal))set.Add(item.Key+"\n"+name);
                }
                points=set;
            }
            if(pd.respawnType!=1)return null;
            var p=new BenchPoint{Room=pd.respawnScene,Marker=pd.respawnMarkerName};
            return Known(p)?p:null;
        }
        public static bool Matches(BenchPoint seat){
            var pd=PlayerData.instance;
            return Known(seat) && pd.respawnType==1 && pd.respawnScene==seat.Room && pd.respawnMarkerName==seat.Marker;
        }
        public static bool Apply(BenchPoint seat){
            if(!Known(seat) || Matches(seat))return false;
            var pd=PlayerData.instance;
            var info=SceneTeleportMap.GetTeleportMap()[seat.Room];
            pd.respawnScene=seat.Room;pd.respawnMarkerName=seat.Marker;pd.respawnType=1;
            pd.mapZone=info.MapZone;pd.extraRestZone=info.ExtraRestZone;
            return true;
        }
        public static bool Recover(Board b){
            if(!Spectator.Watching)return true;
            var g=GameManager.instance;
            if(g==null || g.isPaused || g.IsInSceneTransition || b.Pauser!=ushort.MaxValue)return false;
            if(!b.AtCheckpoint)return Spectator.Rescue();
            var pd=PlayerData.instance;
            if(!Matches(b.Point) || !String.IsNullOrEmpty(pd.tempRespawnScene) || !String.IsNullOrEmpty(pd.nonLethalRespawnScene))
                return Spectator.Rescue();
            if(!Spectator.Rescue())return false;
            Debug.Log("Threadbound bench recovery "+b.Point.Room+" / "+b.Point.Marker);
            g.ReadyForRespawn(false);
            return true;
        }
    }
}
