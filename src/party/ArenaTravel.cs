using System;
using System.Linq;
using UnityEngine;

namespace Threadbound {
    static class ArenaTravel {
        static float retry;
        const int Terrain=1<<8;
        const int Danger=(1<<4)|(1<<11)|(1<<12)|(1<<22)|(1<<23);
        static bool ClearFloor(Vector2 expected,ref Vector3 spot){
            // Require actual terrain and enough room for the player. Avoid
            // moving platforms, steep slopes, projectiles and occupied tiles.
            var hit=Physics2D.Raycast(expected+Vector2.up*.25f,Vector2.down,2.6f,Terrain);
            if(hit.collider==null || hit.collider.isTrigger || hit.rigidbody!=null || hit.normal.y<.94f)return false;
            var center=hit.point+Vector2.up*.98f;
            if(Physics2D.OverlapBox(center,new Vector2(1.05f,1.8f),0,Terrain|Danger)!=null)return false;
            spot.x=center.x;spot.y=center.y;
            return true;
        }
        static bool FindSpot(Panel panel,Member lead,byte id,ushort self,ref Vector3 spot){
            float offset=self%4;
            if(id==1){spot.x=48f+offset;spot.y=18f;return true;}
            if(id==2 && ClearFloor(new Vector2(72+offset,4.1f),ref spot))return true;
            if(id==4){
                // Stay on the entrance side of Lace's arena. Rotate through
                // checked landings even when the fighter is airborne.
                for(int i=0;i<4;i++)
                    if(ClearFloor(new Vector2(82f+(self+i)%4*1.5f,8.1f),ref spot))return true;
                return false;
            }
            if(id==5 && ClearFloor(new Vector2(31+offset,5.2f),ref spot))return true;
            // For other rooms use only the locally visible ally and local
            // physics. Never accept a world position on the party protocol.
            var other=panel.Api.ClientManager.GetPlayer(lead.Id);
            if(other==null || !other.IsInLocalScene || other.PlayerObject==null ||
               !other.PlayerObject.activeInHierarchy || (!lead.S.Safe && lead.S.Mode!=Mode.Watching))return false;
            Vector2 p=other.PlayerObject.transform.position;
            if(!(p.x>.5f && p.y>.5f && p.x<5000 && p.y<5000))return false;
            return ClearFloor(p,ref spot);
        }
        static string VerifiedDoor(Member source,byte id){
            string name=id==1?Party.Gate:id==2?"left1":Battle.Gate(source.S.Door);
            if(name==null)return null;
            var map=SceneTeleportMap.GetTeleportMap();
            if(!map.ContainsKey(source.Room))return null;
            var gates=map[source.Room].TransitionGates;
            return gates!=null && gates.Contains(name)?name:null;
        }
        public static void TryEnter(Panel panel,Board b,uint sent,float now){
            var g=GameManager.instance;
            var spec=Battle.Get(b.Event);
            if(now<retry || spec==null || g==null || g.isPaused || g.IsInSceneTransition)return;
            var me=b.Members.FirstOrDefault(p=>p.Id==b.Self);
            var lead=b.Members.Where(p=>Battle.Active(p) && Battle.Key(p)==b.Event)
                .OrderByDescending(p=>p.S.Safe).ThenByDescending(p=>p.S.Door!=0).FirstOrDefault();
            if(me==null || lead==null || me.Room!=Readout.Room || sent-me.S.Seq>3 ||
                Battle.Inside(me,b.Event) || !Battle.CanJoin(me,lead))return;
            var s=Readout.Sample();
            if(s.Restricted || s.Act!=lead.S.Act || s.Mode!=me.S.Mode || s.Door!=me.S.Door ||
               (s.Mode!=Mode.Watching && !s.Safe) || (s.Engaged && Readout.Room!=spec.Room))return;
            var h=HeroController.instance;
            if(h.cState.dead || h.cState.hazardDeath || h.cState.hazardRespawning || h.cState.transitioning ||
                h.BlockSceneTransition && s.Mode!=Mode.Watching)return;
            if(Readout.Room!=spec.Room){
                string door=VerifiedDoor(lead,b.Event);
                if(door==null || (s.Mode==Mode.Watching && !Spectator.Rescue()))return;
                retry=now+1.5f;
                g.BeginSceneTransition(new GameManager.SceneLoadInfo{SceneName=spec.Room,EntryGateName=door,EntryDelay=.1f});
                return;
            }
            if(s.Inside || s.Ended || s.BattleId!=b.Event)return;
            var pos=h.transform.position;
            if(!FindSpot(panel,lead,b.Event,b.Self,ref pos))return;
            if(s.Mode==Mode.Watching && !Spectator.Rescue())return;
            retry=now+1.5f;
            h.transform.position=pos;
            h.SetHazardRespawn(pos,true);
            FightSignals.Landed();
            Debug.Log("Threadbound rallied inside "+spec.Label+" gates in "+spec.Room);
        }
    }
}
