using System;
using System.IO;
using UnityEngine;

namespace Threadbound {
    public sealed partial class RoomMenu {
        // Keep the local preference outside game saves. Only Apply publishes it.
        static string DesignPath {get{return Path.Combine(BepInEx.Paths.ConfigPath,"Threadbound.cloak");}}
        static CloakDesign LoadDesign(){
            try{
                var file=new FileInfo(DesignPath);
                if(!file.Exists || (file.Length!=CloakDesign.Size && file.Length!=CloakDesign.Legacy) || (file.Attributes&FileAttributes.ReparsePoint)!=0)return null;
                return CloakDesign.Parse(File.ReadAllText(file.FullName));
            }catch(Exception){return null;}
        }
        static bool SaveDesign(CloakDesign value){
            try{
                var path=DesignPath;
                if(File.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
                File.WriteAllText(path,value==null?"":value.Code,System.Text.Encoding.ASCII);
                return true;
            }catch(Exception){return false;}
        }

        static readonly Rect tile=new Rect(346,141,432,432);
        static readonly Rect disk=new Rect(866,209,212,212);
        static readonly Rect slider=new Rect(830,439,284,18);
        static readonly uint[] samples={
            0xffffff,0xffecbd,0xfbb35d,0xff6658,0xd33054,0xeb78b6,0xb384ff,0x706bff,
            0x171627,0x454059,0x9b7b6a,0xced859,0x60cd81,0x62e4d7,0x54baff,0x4250b8
        };
        static readonly string[] tools={"Brush","Eraser","Fill","Pick","Line","Box","Oval"};
        CloakPaint canvas;
        bool fabricMode,dirty,grid,confirmRemove;
        int penX,penY;
        float hue,sat,light;
        string editing,drag;
        Texture2D wheel,preview,painting;
        readonly Color32[] previewPixels=new Color32[144*144],paintPixels=new Color32[CloakDesign.Count];
        static Color32 RGB(uint n){return new Color32((byte)(n>>16),(byte)(n>>8),(byte)n,255);}
        static uint Pack(Color32 c){return (uint)(c.r<<16 | c.g<<8 | c.b);}
        void BeginEditor(){
            if(ready && !room.Host){Service.SetReady(false);ready=false;}
            canvas=new CloakPaint(Pack(PartyColors.For(room.Mine.ColorSlot)),design);
            SelectInk(false);penX=penY=11;dirty=true;confirmRemove=false;
            Switch(Page.Editor);
        }
        void EndEditor(){
            EndLine();editing=drag=null;canvas=null;
            if(wheel!=null)Destroy(wheel);
            if(preview!=null)Destroy(preview);
            if(painting!=null)Destroy(painting);
            wheel=preview=painting=null;
        }
        void OnDestroy(){
            EndEditor();
            if(current==this)current=null;
        }
        void SelectInk(bool fabric){
            fabricMode=fabric;
            Color.RGBToHSV(RGB(fabric?canvas.Fabric:canvas.Ink),out hue,out sat,out light);
        }
        void SetInk(uint value){
            if(fabricMode)canvas.Fabric=value;else canvas.Ink=value;
            dirty=true;status="";confirmRemove=false;
        }
        void EditorAction(string action){
            if(canvas==null)return;
            if(action!="remove")confirmRemove=false;
            status="";
            if(action=="apply" || action=="remove"){
                if(!CanEdit){Switch(Page.Room);return;}
                if(action=="remove" && !confirmRemove){confirmRemove=true;status="Choose Remove again to delete your saved design.";return;}
                var result=action=="remove"?null:canvas.Finish();
                if(result!=null && result.Solid && room.Taken(result.Fabric)){
                    editing=drag=null;status="That solid color is taken. Choose a different shade or paint a pattern.";return;
                }
                Service.SetAppearance(pick,result);
                room.Mine.Design=design=result;
                Switch(Page.Room);
                status=SaveDesign(design)?(design==null?"Saved design removed.":"Saved. Press F3 in game to wear it."):"Applied for this session. Could not save the design locally.";
                return;
            }
            if(action=="back" && editing!=null){editing=drag=null;canvas.End();return;}
            if(action=="back" || action=="cancel"){Back();return;}
            if(action=="undo" || action=="redo"){
                canvas.Undo(action=="redo");SelectInk(fabricMode);dirty=true;return;
            }
            if(action=="nextink"){SelectInk(false);canvas.Ink=samples[(Array.IndexOf(samples,canvas.Ink)+1)%samples.Length];SelectInk(false);return;}
            if(action=="grid" || action=="wheel" || action=="light"){
                if(editing==action){
                    if(action=="grid")StartPaint(penX,penY,false);
                    else editing=null;
                }else{editing=action;if(action!="grid" && fabricMode)canvas.Remember();}
                return;
            }
            editing=drag=null;canvas.End();
            if(action=="paint" || action=="fabric")SelectInk(action=="fabric");
            else if(action.StartsWith("tool/")){
                canvas.Tool=(BrushTool)int.Parse(action.Substring(5));SelectInk(false);
            }else if(action.StartsWith("sample/")){
                if(fabricMode)canvas.Remember();
                SetInk(samples[int.Parse(action.Substring(7))]);SelectInk(fabricMode);
            }else if(action.StartsWith("width/"))canvas.Radius=action[6]-'0';
            else if(action=="lines")grid=!grid;
            else if(action=="clear"){canvas.Clear();dirty=true;}
        }
        void StartPaint(int x,int y,bool erase){
            bool picking=!erase && canvas.Tool==BrushTool.Pick;
            canvas.Begin(x,y,erase);dirty=true;confirmRemove=false;status="";
            if(picking)SelectInk(false);
        }
        void Dye(){SetInk(Pack(Color.HSVToRGB(hue,sat,light)));}
        void SetWheel(float x,float y){
            hue=Mathf.Repeat(Mathf.Atan2(y,x)/(2*Mathf.PI),1);
            sat=Mathf.Clamp01(Mathf.Sqrt(x*x+y*y));Dye();
        }
        Vector2 CursorPoint(){
            float angle=hue*2*Mathf.PI;
            return new Vector2(Mathf.Cos(angle)*sat,Mathf.Sin(angle)*sat);
        }
        void AdjustEditor(int d){
            int dx=Math.Abs(d)==1?d:0,dy=d/2;
            if(editing=="wheel"){
                var v=CursorPoint();SetWheel(v.x+dx*.075f,v.y-dy*.075f);
            }else if(editing=="light"){
                light=Mathf.Clamp01(light+(dx-dy)*.05f);Dye();
            }else if(editing=="grid"){
                penX=Mathf.Clamp(penX+dx,0,23);penY=Mathf.Clamp(penY+dy,0,23);
                if(canvas.Drawing){canvas.Drag(penX,penY);dirty=true;}
            }
        }
        bool Pointer(EventType type,Vector2 pos,int button){
            if(Time.realtimeSinceStartup<acceptAfter)return false;
            if(type==EventType.MouseUp){if(drag!=null)canvas.End();drag=null;return false;}
            var v=(pos-disk.center)/(disk.width*.5f);
            bool begin=type==EventType.MouseDown && button<=1;
            if(begin){
                editing=null;
                drag=tile.Contains(pos)?"grid":button!=0?null:slider.Contains(pos)?"light":v.sqrMagnitude<=1?"wheel":null;
                if(drag==null)return false;
                selected=Array.IndexOf(actions,drag,0,buttons);
                if(drag!="grid" && fabricMode)canvas.Remember();
            }else if(type!=EventType.MouseDrag || drag==null)return false;
            if(drag=="wheel")SetWheel(v.x,-v.y);
            else if(drag=="light"){light=Mathf.Clamp01((pos.x-slider.x)/slider.width);Dye();}
            else{
                penX=Mathf.Clamp((int)((pos.x-tile.x)/18),0,23);
                penY=Mathf.Clamp((int)((pos.y-tile.y)/18),0,23);
                if(begin)StartPaint(penX,penY,button==1);
                else{canvas.Drag(penX,penY);dirty=true;}
            }
            return true;
        }
        static Texture2D MakeWheel(){
            const int width=224;
            var texture=new Texture2D(width,width,TextureFormat.RGBA32,false){hideFlags=HideFlags.HideAndDontSave};
            var pixels=new Color32[width*width];
            for(int i=0;i<pixels.Length;i++){
                float x=(i%width+.5f)/width*2-1,y=(i/width+.5f)/width*2-1;
                float r=Mathf.Sqrt(x*x+y*y);
                if(r>1)continue;
                var color=Color.HSVToRGB(Mathf.Repeat(Mathf.Atan2(y,x)/(2*Mathf.PI),1),r,1);
                color.a=Mathf.Clamp01((1-r)*width*.5f);pixels[i]=color;
            }
            texture.SetPixels32(pixels);texture.Apply(false,true);return texture;
        }
        void RenderPainting(){
            if(painting==null)painting=new Texture2D(24,24,TextureFormat.RGBA32,false){
                hideFlags=HideFlags.HideAndDontSave,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
            for(int i=0;i<paintPixels.Length;i++)paintPixels[(23-i/24)*24+i%24]=RGB(canvas.Pixel(i));
            painting.SetPixels32(paintPixels);painting.Apply(false,false);
            const int n=144;
            if(preview==null)preview=new Texture2D(n,n,TextureFormat.RGBA32,false){hideFlags=HideFlags.HideAndDontSave};
            for(int i=0;i<previewPixels.Length;i++){
                float x=(i%n+.5f)/n-.5f,y=1-(i/n+.5f)/n;
                float width=.122f+.36f*Mathf.Pow(y,1.55f);
                float f=x/width;
                if(Math.Abs(f)>1 || y<.065f+.038f*(1-f*f) || y>.87f+.062f*Mathf.Cos(f*10)-.066f*f*f)continue;
                int col=Mathf.FloorToInt(Mathf.Repeat(x*34+12-f*y*3,24));
                int row=Mathf.FloorToInt(Mathf.Repeat(y*34-5-f*f,24));
                Color color=RGB(canvas.Pixel(row*24+col));
                float shade=.81f+.16f*Mathf.Cos(f*10)+.08f*(1-y);
                if(y<.15f+.036f*(1-f*f))shade=.55f;
                color*=shade;color.a=1;previewPixels[i]=color;
            }
            preview.SetPixels32(previewPixels);preview.Apply(false,false);dirty=false;
        }
        void Border(Rect r,Color color,int size){
            Fill(r.x-size,r.y-size,r.width+size*2,size,color);Fill(r.x-size,r.yMax,r.width+size*2,size,color);
            Fill(r.x-size,r.y,size,r.height,color);Fill(r.xMax,r.y,size,r.height,color);
        }
        bool FieldFocus(string id){
            bool focus=selected==buttons;
            actions[buttons++]=id;return focus;
        }
        void DrawEditor(){
            Fill(0,0,1280,720,new Color(.025f,.02f,.04f,.91f));
            Fill(85,52,1110,628,Ink);Fill(85,52,1110,2,Gold);Fill(85,678,1110,2,Gold);
            Label(114,65,335,52,"Design your cloak",32,Color.white);
            Label(571,72,587,39,"Your preset stays available. Press F3 in game to switch.",18,Mint,TextAnchor.MiddleRight);
            bool focus=FieldFocus("grid");
            for(int i=0;i<8;i++){
                int x=115+i%2*106,y=141+i/2*56;
                Button(x,y,98,i==7?"Grid":tools[i],i==7?"lines":"tool/"+i);
                if(i==7?grid:(int)canvas.Tool==i)Fill(x,y+43,98,5,Mint);
            }
            for(int i=0;i<3;i++){
                int x=115+i*70;
                Button(x,368,63,(i*2+1)+" px","width/"+i);
                if(canvas.Radius==i)Fill(x,411,63,5,Mint);
            }
            Fill(115,431,204,142,new Color(.14f,.12f,.18f));
            Button(810,141,156,"Paint","paint");Button(978,141,156,"Fabric","fabric");
            Fill(810,181,156,8,RGB(canvas.Ink));Fill(978,181,156,8,RGB(canvas.Fabric));
            Border(new Rect(fabricMode?975:807,138,162,54),Mint,2);
            bool ring=FieldFocus("wheel"),bar=FieldFocus("light");
            for(int i=0;i<16;i++){
                int x=816+i%8*40,y=475+i/8*38;
                var box=new Rect(x,y,33,31);bool active=FieldFocus("sample/"+i);
                Fill(x,y,33,31,RGB(samples[i]));
                if(!indexing){
                    var e=Event.current;
                    if(box.Contains(e.mousePosition)){
                        if(e.type==EventType.MouseMove)selected=buttons-1;
                        if(e.type==EventType.MouseDown && e.button==0 && Time.realtimeSinceStartup>=acceptAfter){choice="sample/"+i;e.Use();}
                    }
                    if(active)Border(box,Gold,2);
                }
            }
            Label(812,546,320,27,(fabricMode?"FABRIC":"PAINT")+"    #"+(fabricMode?canvas.Fabric:canvas.Ink).ToString("X6"),16,Muted,TextAnchor.MiddleCenter);
            if(!indexing){
                var ev=Event.current;
                if(Pointer(ev.type,ev.mousePosition,ev.button))ev.Use();
                if(ev.type==EventType.Repaint){
                    if(wheel==null)wheel=MakeWheel();
                    if(dirty || preview==null)RenderPainting();
                    GUI.DrawTexture(disk,wheel);
                    if(ring)Border(disk,editing=="wheel"?Mint:Gold,2);
                    var v=CursorPoint();
                    var marker=new Rect(disk.center.x+106*v.x-4,disk.center.y-106*v.y-4,8,8);
                    Border(marker,Color.white,2);Border(new Rect(marker.x-2,marker.y-2,12,12),Ink,2);
                    for(int i=0;i<71;i++)Fill(slider.x+i*4,slider.y,4,slider.height,Color.HSVToRGB(hue,sat,i/70f));
                    if(bar)Border(slider,editing=="light"?Mint:Gold,2);
                    Fill(slider.x+light*284-3,436,6,24,Ink);Fill(slider.x+light*284-1,436,2,24,Color.white);
                    GUI.DrawTexture(tile,painting);
                    if(grid)for(int n=1;n<24;n++){
                        var gray=new Color(.04f,.04f,.07f,.36f);
                        Fill(tile.x+n*18,tile.y,1,432,gray);Fill(tile.x,tile.y+n*18,432,1,gray);
                    }
                    Border(tile,editing=="grid"?Mint:focus?Gold:Muted,2);
                    if(editing=="grid" || (!pad && tile.Contains(ev.mousePosition))){
                        int x=editing=="grid"?penX:(int)((ev.mousePosition.x-tile.x)/18);
                        int y=editing=="grid"?penY:(int)((ev.mousePosition.y-tile.y)/18);
                        int r=canvas.Tool==BrushTool.Pick || canvas.Tool==BrushTool.Fill?0:canvas.Radius;
                        var pen=new Rect(tile.x+(x-r)*18+2,tile.y+(y-r)*18+2,14+36*r,14+36*r);
                        Border(pen,Color.white,1);Border(new Rect(pen.x-1,pen.y-1,pen.width+2,pen.height+2),Ink,1);
                    }
                    GUI.DrawTexture(new Rect(146,431,142,142),preview);
                }
            }
            Label(115,580,1050,35,status!=""?status:editing=="grid"?"Hold A or Space to draw. Move with the stick or arrows. Back to finish.":editing!=null?"Move to adjust. Confirm or go back to finish.":pad?"D-pad  Move     A  Select     X  Next ink     Y  Save     B  Back":"Drag to draw     Right-click to erase     Ctrl+Z / Y  Undo / Redo     Fabric changes the background",17,status==""?Muted:Gold,TextAnchor.MiddleCenter);
            Button(115,616,100,"Undo","undo");Button(223,616,100,"Redo","redo");
            Button(331,616,100,"Clear","clear");
            if(design!=null)Button(447,616,174,confirmRemove?"Remove?":"Remove design","remove");
            Button(780,616,144,"Cancel","cancel");Button(934,616,200,"Save design","apply");
        }
    }
}
