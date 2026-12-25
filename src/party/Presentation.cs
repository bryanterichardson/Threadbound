using System;
using System.Reflection;
using HarmonyLib;
using TMProOld;
using UnityEngine;

namespace Threadbound {
    static class Presentation {
        static GUIStyle nameStyle;
        public static GUIStyle NameStyle {
            get{return nameStyle??(nameStyle=new GUIStyle(GUI.skin.label){fontSize=12,wordWrap=false,richText=false,clipping=TextClipping.Clip});}
        }
        public static void Install(Harmony h,Assembly assembly){
            try{
                var pm=typeof(SSMP.Api.Client.IClientApi).Assembly.GetType("SSMP.Game.Client.PlayerManager",true);
                h.Patch(AccessTools.Method(pm,"AddNameToPlayer"),postfix:new HarmonyMethod(typeof(Presentation),"Name"));
                h.Patch(AccessTools.Method(assembly.GetType("EnemySyncRevamped.Client.CocoonVisual",true),"Create"),postfix:new HarmonyMethod(typeof(Presentation),"Down"));
            }catch(Exception ex){Debug.LogWarning("Threadbound optional visuals: "+ex.Message);}
        }
        static void Name(GameObject playerContainer){
            try{
                var child=playerContainer.transform.Find("Username");
                var label=child==null?null:child.GetComponent<TextMeshPro>();
                if(label==null)return;
                // SSMP may reactivate the name object when rebuilding a player.
                var mesh=label.GetComponent<Renderer>();
                if(mesh!=null)mesh.forceRenderingOff=true;
            }catch(Exception ex){Debug.LogWarning("Threadbound name: "+ex.Message);}
        }
        // Never play the death state machine on a living hero. Use only the
        // game's sprite frames, without clip events, input changes or physics.
        static void Down(Component __result,Renderer sortingReference){
            if(!Spectator.Active || sortingReference==null || __result==null)return;
            try{
                var anim=HeroController.instance.GetComponent<tk2dSpriteAnimator>();
                var clip=anim==null?null:anim.GetClipByName("Death");
                if(clip==null || clip.frames==null || clip.frames.Length==0)return;
                __result.gameObject.AddComponent<DownEffect>().Begin(clip,sortingReference);
            }catch(Exception ex){Debug.LogWarning("Threadbound down effect: "+ex.Message);}
        }
    }
    sealed class DownEffect:MonoBehaviour {
        tk2dSprite sprite;
        tk2dSpriteAnimationClip clip;
        SpriteRenderer shell;
        Color tint;
        float age;
        int frame;
        public void Begin(tk2dSpriteAnimationClip value,Renderer original){
            clip=value;
            var source=original.GetComponent<tk2dSprite>();
            tint=source==null?Color.white:source.color;
            tint.a=1;
            var pivot=transform.Find("Pivot");
            shell=pivot==null?null:pivot.GetComponent<SpriteRenderer>();
            var f=clip.frames[0];
            var ghost=new GameObject("Threadbound down effect");
            ghost.layer=original.gameObject.layer;
            ghost.transform.position=original.transform.position-Vector3.forward*.1f;
            ghost.transform.localScale=original.transform.lossyScale;
            ghost.transform.SetParent(transform,true);
            Destroy(ghost,1.2f);
            sprite=tk2dSprite.AddComponent(ghost,f.spriteCollection,f.spriteId);
            sprite.color=tint;
            var r=ghost.GetComponent<Renderer>();
            r.sortingLayerID=original.sortingLayerID;r.sortingOrder=original.sortingOrder+5;
            Debug.Log("Threadbound down animation frames="+clip.frames.Length);
        }
        void LateUpdate(){
            if(sprite==null){Destroy(this);return;}
            try{
                if(GameManager.instance!=null && GameManager.instance.isPaused)return;
                age+=Time.unscaledDeltaTime;
                float t=Mathf.Clamp01(age/.72f);
                int i=Mathf.Min((int)(t*clip.frames.Length),clip.frames.Length-1);
                if(i!=frame){
                    var f=clip.frames[i];sprite.SetSprite(f.spriteCollection,f.spriteId);frame=i;
                }
                // CocoonVisual updates the body each frame. Only fade its art.
                // Collision, health, hits, pause and revive all remain live.
                float show=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.48f,1,t));
                if(shell!=null){
                    var c=shell.color;c.a=show;shell.color=c;
                }
                tint.a=1-show;sprite.color=tint;
                if(t>=1)Destroy(this);
            }catch(Exception){Destroy(this);}
        }
        void OnDisable(){
            if(shell!=null){var c=shell.color;c.a=1;shell.color=c;}
            if(sprite!=null)Destroy(sprite.gameObject);
        }
    }
}
