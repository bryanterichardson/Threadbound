using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SSMP.Api.Client;
using UnityEngine;

namespace Threadbound {
    // Reuse SSMP's map coordinates. No PlayerData or compass equip changes.
    sealed class PartyMap {
        static GameMap visible;
        static readonly FieldInfo compass=AccessTools.Field(typeof(GameMap),"compassIcon");
        readonly Dictionary<ushort,SpriteRenderer> pins=new Dictionary<ushort,SpriteRenderer>();
        readonly List<Renderer> hidden=new List<Renderer>();
        readonly List<Vector2> placed=new List<Vector2>(4);
        readonly Sprite[] dots=new Sprite[4];
        // Small high-contrast numerals remain legible when two cloaks match.
        static readonly string[] digits={
            "010110010010111","111001111100111","111001111001111","101101111001001"
        };
        GameMap map;
        MethodInfo locate;
        float next,nextRefresh;
        Board roster;
        FieldInfo sentIcon,lastPosition;
        bool refreshFailed;
        // SSMP sends deltas. A reconnecting guest has forgotten even a stationary
        // host. Request one native resend on roster changes, and repair missed
        // updates periodically without broadcasting coordinates of unmapped rooms.
        void Refresh(Panel owner,Board board,float now){
            if(board==null || board.Members.Length<2){roster=null;return;}
            if(refreshFailed || (roster==board && now<nextRefresh))return;
            bool changed=roster==null || roster.Members.Length!=board.Members.Length || roster.Self!=board.Self;
            for(int i=0;!changed && i<board.Members.Length;i++)
                changed=roster.Members[i].Id!=board.Members[i].Id;
            roster=board;
            if(!changed && now<nextRefresh)return;
            nextRefresh=now+6;
            try{
                var mm=owner.Api.ClientManager.MapManager;
                if(mm==null || GameManager.instance==null || GameManager.instance.IsInSceneTransition){
                    nextRefresh=now+.5f;return;
                }
                if(sentIcon==null){
                    sentIcon=AccessTools.Field(mm.GetType(),"_lastSentMapIcon");
                    lastPosition=AccessTools.Field(mm.GetType(),"_lastPosition");
                }
                if((bool)sentIcon.GetValue(mm)){
                    lastPosition.SetValue(mm,new Vector2(-1000,-1000));
                    sentIcon.SetValue(mm,false);
                }
            }catch(Exception e){
                refreshFailed=true;Debug.LogWarning("Threadbound map refresh unavailable: "+e.Message);
            }
        }
        bool failed;
        public void Install(){
            try{
                var h=new Harmony("threadbound.map");
                h.Patch(AccessTools.Method(typeof(GameMap),"WorldMap"),postfix:Hook("Open"));
                h.Patch(AccessTools.Method(typeof(GameMap),"TryOpenQuickMap"),postfix:Hook("Quick"));
                foreach(var method in new[]{"OnDisable","CloseQuickMap"})
                    h.Patch(AccessTools.Method(typeof(GameMap),method),prefix:Hook("Close"));
            }catch(Exception e){Fail(e);}
        }
        static HarmonyMethod Hook(string method){return new HarmonyMethod(typeof(PartyMap),method);}
        static void Quick(GameMap __instance,bool __result){if(__result)Open(__instance);}
        static void Open(GameMap __instance){visible=__instance;}
        static void Close(GameMap __instance){if(visible==__instance)visible=null;}
        void Fail(Exception e){
            failed=true;Clear();
            Debug.LogWarning("Threadbound map markers unavailable: "+e.Message);
        }
        public void Clear(){
            foreach(var r in hidden)if(r!=null)r.forceRenderingOff=false;
            hidden.Clear();
            foreach(var r in pins.Values)if(r!=null)UnityEngine.Object.Destroy(r.gameObject);
            pins.Clear();map=null;
        }
        void HideOriginal(GameObject icon){
            if(icon==null)return;
            var r=icon.GetComponent<Renderer>();
            if(r!=null && !r.forceRenderingOff){
                hidden.Add(r);r.forceRenderingOff=true;
            }
        }
        Sprite MakeDot(int seat){
            const int size=48;
            var t=new Texture2D(size,size,TextureFormat.RGBA32,false);
            for(int y=0;y<size;y++)for(int x=0;x<size;x++){
                var radius=new Vector2(x-23.5f,y-23.5f).magnitude;
                var c=radius<17?Color.white:radius<20?new Color(.09f,.09f,.12f):Color.white;
                if(x>=16 && x<31 && y>=11 && y<36 && digits[seat][(35-y)/5*3+(x-16)/5]=='1')
                    c=new Color(.08f,.06f,.1f);
                c.a=Mathf.Clamp01(23-radius);t.SetPixel(x,y,c);
            }
            t.Apply(false,true);
            return Sprite.Create(t,new Rect(0,0,size,size),new Vector2(.5f,.5f),size);
        }
        void Paint(Member person,Vector2 point,GameObject original,float width){
            // Unmapped scenes return (-1000,-1000); also reject invalid floats.
            if(person.ColorSlot>=4 || !(Math.Abs(point.x)<500 && Math.Abs(point.y)<500))return;
            SpriteRenderer pin;
            if(!pins.TryGetValue(person.Id,out pin) || pin==null){
                var go=new GameObject("Threadbound marker "+person.Id);
                go.layer=original.layer;
                go.transform.SetParent(map.transform,false);
                pin=go.AddComponent<SpriteRenderer>();pins[person.Id]=pin;
                var r=original.GetComponent<Renderer>();
                if(r!=null){pin.sortingLayerID=r.sortingLayerID;pin.sortingOrder=r.sortingOrder+4;}
            }
            // Separate overlapping dots at a bench or door without shifting
            // the reported coordinates or moving far from the actual room.
            Vector2 target=point;
            for(int k=0;k<6 && placed.Exists(x=>(x-target).sqrMagnitude<width*width*.66f);k++){
                float a=k*Mathf.PI/3;
                target=point+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*width;
            }
            placed.Add(target);
            byte slot=person.ColorSlot;
            int number=RoomMenu.NumberFor(slot)-1;
            if(number<0 || number>=dots.Length)number=slot;
            if(dots[number]==null)dots[number]=MakeDot(number);
            pin.sprite=dots[number];pin.color=PartyColors.For(slot);
            pin.transform.localPosition=new Vector3(target.x,target.y,original.transform.localPosition.z-.02f);
            pin.transform.localScale=Vector3.one*width;
            pin.enabled=true;
        }
        public void Tick(Panel owner,Board board,float now){
            if(failed)return;
            Refresh(owner,board,now);
            if(visible==null || board==null || map!=visible || !visible.gameObject.activeInHierarchy){
                if(pins.Count!=0 || hidden.Count!=0)Clear();
                if(visible==null || board==null || !visible.gameObject.activeInHierarchy)return;
            }
            if(now<next)return;
            next=now+.05f;
            try{
                map=visible;
                var original=(GameObject)compass.GetValue(map);
                foreach(var pin in pins.Values)if(pin!=null)pin.enabled=false;
                if(!original || GameManager.instance.IsInSceneTransition || map.IsLostInAbyssPreMap())return;
                var mm=owner.Api.ClientManager.MapManager;
                if(locate==null)locate=AccessTools.Method(mm.GetType(),"TryGetMapPosition");
                var renderer=original.GetComponent<Renderer>();
                float width=renderer==null?.32f:Mathf.Clamp(renderer.bounds.size.x/
                    Mathf.Max(.001f,Mathf.Abs(map.transform.lossyScale.x))*.78f,.24f,.5f);
                placed.Clear();
                foreach(var p in board.Members){
                    if(p.Room=="" || p.S.Mode==Mode.Loading)continue;
                    if(p.Id==board.Self){
                        var args=new object[]{Vector2.zero};
                        if(!(bool)locate.Invoke(mm,args))continue;
                        HideOriginal(original);
                        Paint(p,(Vector2)args[0],original,width);
                    }else{
                        IPlayerMapEntry entry;
                        if(!mm.TryGetEntry(p.Id,out entry) || entry==null || !entry.HasMapIcon)continue;
                        var icon=AccessTools.Property(entry.GetType(),"GameObject");
                        if(icon!=null)HideOriginal(icon.GetValue(entry,null) as GameObject);
                        Paint(p,new Vector2(entry.Position.X,entry.Position.Y),original,width);
                    }
                }
            }catch(Exception e){
                Clear();next=now+2;
                Debug.LogWarning("Threadbound retrying map markers: "+e.Message);
            }
        }
        public void Dispose(){
            Clear();
            foreach(var dot in dots)if(dot!=null){UnityEngine.Object.Destroy(dot.texture);UnityEngine.Object.Destroy(dot);}
        }
    }
}
