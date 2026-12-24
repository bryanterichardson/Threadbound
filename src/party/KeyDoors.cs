using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Threadbound {
    internal static class KeyDoors {
        // Only permanent ItemReceptacles. Scene barriers, temporary switches and
        // inactive demo locks must never be inferred from an object name.
        internal static readonly Dictionary<string,string> Persistent=new Dictionary<string,string>{
            {"Crawl_02","aspid_sealed_gate_stone"},{"Dock_12","Diving Bell Door"},
            {"Hang_06","bank_door"},{"Under_17","Architect Shrine Door"},
            {"Ward_01","under_lift_large"},{"Ward_02","lock_machine"},
            {"Bay_Fort_08","bay_simple_key_gate"},{"Bay_Island","Interactable Parent"},
            {"Bay_Mansion_Interior_top","bay_mansion_key_gate"}
        };
        static readonly Dictionary<string,string> Flags=new Dictionary<string,string>{
            {"Belltown","BelltownHouseUnlocked"},{"Dust_02","UnlockedDustCage"},
            {"Room_Forge","openedSongGateDocks"}
        };
        static readonly System.Reflection.FieldInfo active=AccessTools.Field(typeof(ItemReceptacle),"isActivated"),
            flag=AccessTools.Field(typeof(ItemReceptacle),"playerDataBool"),
            record=AccessTools.Field(typeof(ItemReceptacle),"persistent");
        static readonly System.Reflection.MethodInfo opened=AccessTools.Method(typeof(ItemReceptacle),"StartedActivated");
        internal static bool Open(ItemReceptacle door){return door!=null && (bool)active.GetValue(door);}
        internal static string Identity(ItemReceptacle door){
            string room=door.gameObject.scene.name,key;
            if(Flags.TryGetValue(room,out key) && (string)flag.GetValue(door)==key)return key;
            if(!Persistent.TryGetValue(room,out key))return null;
            var x=record.GetValue(door) as PersistentBoolItem;
            return x!=null && x.GetSceneName()==room && x.GetId()==key && !x.GetIsSemiPersistent()?key:null;
        }
        public static void Refresh(PlayerData p){
            string room=Readout.Room,key;
            bool saved=Flags.TryGetValue(room,out key)
                ? (bool)typeof(PlayerData).GetField(key).GetValue(p)
                : Persistent.TryGetValue(room,out key) && SceneData.instance.PersistentBools.GetValueOrDefault(room,key);
            if(!saved)return;
            // Use the native already-open entry point, never replay the payment,
            // the unlocking cutscene, or the user's interaction with the lock.
            foreach(var door in UnityEngine.Object.FindObjectsByType<ItemReceptacle>(FindObjectsSortMode.None)){
                if(!door.isActiveAndEnabled || door.gameObject.scene.name!=room || Open(door) || Identity(door)!=key)continue;
                try{
                    active.SetValue(door,true);
                    opened.Invoke(door,null);
                }catch(Exception){
                    Debug.LogWarning("Threadbound saved the unlocked door. Re-enter this room to refresh it.");
                }
            }
        }
    }
}
