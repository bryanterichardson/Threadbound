using System;
using System.Collections.Generic;
using UnityEngine;

namespace Threadbound {
    // Independent vertex colors leave shared materials and SpriteFlash alone.
    sealed class PartyColors {
        static readonly Color[] palette={
            new Color32(99,210,255,255),new Color32(255,186,79,255),
            new Color32(90,240,165,255),new Color32(238,144,255,255)
        };
        public static Color For(byte slot){return slot<palette.Length?palette[slot]:Color.white;}
        sealed class Mark {
            public tk2dSprite Sprite;
            public Color Original,Applied;
            public bool Used,Overlay;
            public CloakDesign Design;
            public byte Slot,Variant;
            public tk2dSpriteAnimator Animator;
            public float WarmUntil;
            static bool Same(Color a,Color b){
                return Mathf.Abs(a.r-b.r)<.006f && Mathf.Abs(a.g-b.g)<.006f && Mathf.Abs(a.b-b.b)<.006f;
            }
            public void Paint(){
                if(Sprite!=null && Same(Sprite.color,Color.white)){
                    var c=Applied;c.a=Sprite.color.a;Sprite.color=c;
                }
            }
            public void Release(){
                if(Sprite!=null && Same(Sprite.color,Applied)){
                    var c=Original;c.a=Sprite.color.a;Sprite.color=c;
                }
            }
        }
        readonly List<Mark> marks=new List<Mark>();
        readonly CloudCloak cloak=new CloudCloak();
        float next;
        bool disabled;
        public void Clear(){
            foreach(var m in marks)m.Release();
            marks.Clear();cloak.Clear();
        }
        void DrawCloaks(float now){
            foreach(var mark in marks){
                mark.Paint();
                if(mark.Overlay)cloak.Draw(mark.Sprite,mark.Slot,mark.Design,mark.Variant);
            }
            // Live poses get first use of the upload budget.
            foreach(var mark in marks)if(mark.Overlay || now<mark.WarmUntil)cloak.Warm(mark.Sprite,mark.Animator);
        }
        public void Tick(Panel panel,Board b,float now){
            if(disabled)return;
            try{
                if(b==null || b.Members.Length==0){
                    if(marks.Count>0)Clear();
                    return;
                }
                if(now<next){DrawCloaks(now);return;}
                next=now+.15f;
                foreach(var m in marks)m.Used=false;
                foreach(var member in b.Members){
                    bool self=member.Id==b.Self;
                    if(member.Room!=Readout.Room || (self && HeroController.instance==null))continue;
                    var other=self?null:panel.Api.ClientManager.GetPlayer(member.Id);
                    var root=self?HeroController.instance.gameObject:other!=null && other.IsInLocalScene?other.PlayerObject:null;
                    if(root==null || !root.activeInHierarchy)continue;
                    var sprite=root.GetComponent<tk2dSprite>();
                    if(sprite==null)continue;
                    var mark=marks.Find(x=>x.Sprite==sprite);
                    Color tint=For(member.ColorSlot);
                    if(mark!=null && mark.Applied!=tint){
                        mark.Release();marks.Remove(mark);mark=null;
                    }
                    if(mark==null){
                        mark=new Mark{Sprite=sprite,Animator=sprite.GetComponent<tk2dSpriteAnimator>(),Original=Color.white,
                            Applied=tint,WarmUntil=now+1f};
                        marks.Add(mark);
                    }
                    byte outfit=self?panel.Outfit:member.S.Outfit;
                    var saved=RoomMenu.Outfit(member.ColorSlot,self);
                    if(saved==null)mark.WarmUntil=0;
                    mark.Design=outfit==1?saved:null;
                    mark.Overlay=(outfit>=2 || mark.Design!=null) && member.S.Standing && member.ColorSlot<4;
                    mark.Variant=(byte)((member.ColorSlot+Math.Max(0,outfit-2))%4);
                    mark.Slot=member.ColorSlot;
                    mark.Used=true;mark.Paint();
                }
                for(int i=marks.Count-1;i>=0;i--)if(!marks[i].Used){marks[i].Release();marks.RemoveAt(i);}
                DrawCloaks(now);
            }catch(Exception e){
                disabled=true;Debug.LogWarning("Threadbound colors unavailable: "+e.Message);
                Clear();
            }
        }
    }
}
