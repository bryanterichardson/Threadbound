using System;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Threadbound {
    // Encountered flags survive a wipe. Trust a new edge or title in this
    // scene, never an old flag alone when returning through a door.
    static class FightSignals {
        static int handle=-1,title=-1;
        static Battle spec;
        static FieldInfo completed,encountered;
        static bool seen,active,arrived;
        static FieldInfo Flag(string name){
            if(name=="")return null;
            var f=typeof(PlayerData).GetField(name,BindingFlags.Instance|BindingFlags.Public);
            return f!=null && f.FieldType==typeof(bool)?f:null;
        }
        static bool IsSet(FieldInfo f,PlayerData p){return f!=null && (bool)f.GetValue(p);}
        static void Select(Scene scene,PlayerData p){
            handle=scene.handle;spec=null;active=arrived=partyWon=false;
            foreach(var candidate in Battle.ForRoom(scene.name)){
                var field=Flag(candidate.Win);
                if(field==null)continue;
                spec=candidate;completed=field;encountered=Flag(candidate.Start);
                if(!IsSet(completed,p))break;
            }
            seen=spec!=null && IsSet(encountered,p);
        }
        static Vector2 anchor;
        static Rect bounds;
        static int observed=-1;
        static float nextScan;
        static bool Usable(Vector2 p){return p.x>2 && p.y>1 && p.x<5000 && p.y<5000;}
        static bool ContainsFight(Vector2 pos){
            if(arrived)return true;
            if(!active)return false;
            if(observed!=handle){
                observed=handle;bounds=new Rect();nextScan=0;
            }
            if(bounds.width==0 && Time.realtimeSinceStartup>=nextScan){
                nextScan=Time.realtimeSinceStartup+1;
                // A title can be synchronized across the entire room. Prefer
                // an actual battle camera volume over the title's owner.
                Rect found=new Rect();
                foreach(var area in UnityEngine.Object.FindObjectsByType<CameraLockArea>(FindObjectsSortMode.None)){
                    string name=area.name.ToLowerInvariant();
                    if(!name.Contains("battle") && !name.Contains("boss") && !name.Contains("arena"))continue;
                    if(!(area.gameObject.scene.name??"").StartsWith(spec.Room,StringComparison.Ordinal))continue;
                    var box=area.GetComponent<BoxCollider2D>();
                    if(box==null || !box.enabled)continue;
                    var size=box.bounds.size;var min=box.bounds.min;
                    if(size.x<14 || size.y<7 || size.x>90 || size.y>75)continue;
                    var zone=new Rect(min.x,min.y,size.x,size.y);
                    if(title==handle && Usable(anchor) && !zone.Contains(anchor))continue;
                    if(found.width!=0){found=new Rect();break;}
                    found=zone;
                }
                if(found.width!=0)bounds=found;
                else if(title==handle && Usable(anchor)){
                    // Freeze the area at the intro, never chase a moving boss.
                    bounds=new Rect(anchor.x-17,anchor.y-13,34,26);
                }
            }
            if(bounds.width!=0 && bounds.Contains(pos)){arrived=true;return true;}
            return false;
        }
        public static void Title(GameObject owner){
            title=SceneManager.GetActiveScene().handle;
            anchor=owner==null?Vector2.zero:(Vector2)owner.transform.position;
            nextScan=0;
            Debug.Log("Threadbound boss title in "+Readout.Room+" near "+anchor);
        }
        static bool partyWon;
        public static void Observe(Board b){
            if(spec==null || handle!=SceneManager.GetActiveScene().handle || !active || b.Phase==Phase.Waiting)return;
            // A victory can be confirmed by the other participant while our
            // local flag is delayed. This only releases the combat restrictions.
            if(b.Members.Any(p=>p.S.Standing && Battle.Key(p)==spec.Id && Battle.Cleared(p)))
                partyWon=true;
        }
        public static bool UnknownTitle {get{return spec==null && title==SceneManager.GetActiveScene().handle;}}
        public static void Landed(){arrived=true;}
        public static void Sample(State s,PlayerData p,Vector3 pos,string gate){
            var scene=SceneManager.GetActiveScene();
            if(scene.handle!=handle)Select(scene,p);
            s.Door=Battle.Door(gate);
            s.Restricted=GameManager.instance.IsMemoryScene() || BossSceneController.IsBossScene ||
                !string.IsNullOrEmpty(p.tempRespawnScene) || !string.IsNullOrEmpty(p.nonLethalRespawnScene) ||
                scene.name.Contains("Memory") || scene.name.StartsWith("Cradle_") || scene.name.StartsWith("Cinematic");
            if(spec==null){s.Unmapped=title==handle;return;}
            s.BattleId=spec.Id;
            s.Ended=partyWon || IsSet(completed,p);
            bool current=IsSet(encountered,p);
            if((current && !seen) || title==handle)active=true;
            seen=current;
            if(s.Ended)active=false;
            s.Engaged=active;
            // In multi-use rooms, only the fighting side counts as inside.
            // A reported gate position is never taken from a network packet.
            switch(spec.Id){
                case 1:s.Inside=pos.x>44.1f && pos.x<70f && pos.y>15f && pos.y<36f;break;
                case 2:s.Inside=pos.x>68.2f && pos.x<103f && pos.y>1 && pos.y<20;break;
                case 4:s.Inside=Battle.InsideFirstLace(pos.x,pos.y);break;
                case 5:s.Inside=pos.x>26.2f && pos.x<53.8f && pos.y>2 && pos.y<19;break;
                default:s.Inside=ContainsFight(pos);break;
            }
            // Some retries omit the title and reuse the persistent intro flag.
            if(s.Inside && current && !s.Ended && (spec.Id==1 || spec.Id==2 || spec.Id==4 || spec.Id==5))s.Engaged=true;
        }
    }
}
