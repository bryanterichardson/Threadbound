using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Threadbound {
    // Cache one fabric mask per pose, shared by all players. Only create a
    // colored texture when that pose and color are actually drawn.
    sealed class CloudCloak {
        const int Size=96, Limit=160;
        sealed class Pose {
            public int Seen;
            public Mesh Mesh;
            public byte[] Mask,Light;
            public ushort[] Tile;
            public readonly byte[] Variants=new byte[4];
            public readonly string[] Designs=new string[4];
            public readonly Texture2D[] Cloth=new Texture2D[4];
            public readonly MaterialPropertyBlock[] Blocks=new MaterialPropertyBlock[4];
            public void Release(){
                if(Mesh!=null)UnityEngine.Object.Destroy(Mesh);
                foreach(var tex in Cloth)if(tex!=null)UnityEngine.Object.Destroy(tex);
            }
        }
        readonly Dictionary<tk2dSpriteDefinition,Pose> poses=new Dictionary<tk2dSpriteDefinition,Pose>();
        Material material;
        int pending,budgetFrame,started;
        bool disabled;
        // Bound asynchronous work rather than waiting on the GPU or reusing
        // a previous pose on the wrong animation frame.
        bool CanSample(bool active){
            if(budgetFrame!=Time.frameCount){budgetFrame=Time.frameCount;started=0;}
            return pending<6 && started<(active?4:2);
        }
        void Prepare(tk2dSpriteDefinition frame,Texture texture){
            if(frame==null || texture==null || poses.ContainsKey(frame))return;
            if(poses.Count>=Limit)Evict();
            var pose=new Pose{Seen=Time.frameCount};poses.Add(frame,pose);
            if(frame.uvs==null || frame.uvs.Length!=4 || frame.positions.Length!=4 || frame.indices.Length!=6)return;
            Sample(texture,frame,pose);
        }
        public void Warm(tk2dSprite sprite,tk2dSpriteAnimator anim){
            if(disabled || sprite==null || anim==null || !CanSample(false) || !SystemInfo.supportsAsyncGPUReadback)return;
            try{
                var clip=anim.CurrentClip;
                var active=sprite.CurrentSprite;
                if(clip==null || active==null || clip.frames==null)return;
                var mat=active.material;
                if(mat==null){
                    var source=sprite.GetComponent<MeshRenderer>();
                    if(source!=null)mat=source.sharedMaterial;
                }
                if(mat==null)return;
                var atlas=mat.mainTexture;
                Prepare(active,atlas);
                int count=clip.frames.Length;
                if(count==0 || !CanSample(false))return;
                int start=Math.Max(0,anim.CurrentFrame);
                for(int n=1;n<=Math.Min(10,count) && CanSample(false);n++){
                    var entry=clip.frames[(start+n)%count];
                    if(entry==null || entry.spriteCollection==null)continue;
                    var frames=entry.spriteCollection.spriteDefinitions;
                    if(entry.spriteId<0 || entry.spriteId>=frames.Length)continue;
                    var next=frames[entry.spriteId];
                    if(next!=null && (next.material!=null?next.material.mainTexture==atlas:
                        entry.spriteCollection==sprite.Collection && next.materialId==active.materialId))Prepare(next,atlas);
                }
            }catch(Exception){/* Optional look-ahead must never interrupt a game. */}
        }
        int generation;
        public void Clear(){
            if(poses.Count==0 && material==null)return;
            generation++;
            foreach(var pose in poses.Values)pose.Release();
            poses.Clear();
            if(material!=null)UnityEngine.Object.Destroy(material);
            material=null;
        }
        void Fallback(){
            disabled=true;Clear();
            Debug.LogWarning("Threadbound cloud cloak unavailable. Using party colors.");
        }
        public void Draw(tk2dSprite sprite,byte slot,CloakDesign design,byte variant){
            if(slot>=4 || disabled || sprite==null || !sprite.gameObject.activeInHierarchy || sprite.color.a<.98f)return;
            try{
                var source=sprite.GetComponent<MeshRenderer>();
                if(source==null || !source.enabled)return;
                if(material==null){
                    if(!SystemInfo.supportsAsyncGPUReadback){disabled=true;return;}
                    var shader=Shader.Find("Sprites/Default");
                    if(shader==null || !shader.isSupported){disabled=true;return;}
                    material=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
                }
                var frame=sprite.CurrentSprite;
                if(frame==null)return;
                Pose pose;
                if(!poses.TryGetValue(frame,out pose)){
                    if(CanSample(true))Prepare(frame,source.sharedMaterial.mainTexture);
                }else if(pose.Mask!=null){
                    string key=design==null?null:design.Code;
                    if(pose.Blocks[slot]==null || pose.Designs[slot]!=key || pose.Variants[slot]!=variant)
                        Dye(pose,slot,design,variant);
                    pose.Seen=Time.frameCount;
                    var matrix=sprite.transform.localToWorldMatrix*Matrix4x4.Scale(sprite.scale);
                    matrix.m23-=.003f;
                    Graphics.DrawMesh(pose.Mesh,matrix,material,sprite.gameObject.layer,null,0,pose.Blocks[slot],
                        ShadowCastingMode.Off,false,null,LightProbeUsage.Off,null);
                }
            }catch(Exception){Fallback();}
        }
        void Evict(){
            // Discard the least recently used pose, keeping common animations warm.
            tk2dSpriteDefinition oldest=null;
            foreach(var kv in poses)if(oldest==null || kv.Value.Seen<poses[oldest].Seen)oldest=kv.Key;
            var pose=poses[oldest];poses.Remove(oldest);
            pose.Release();
        }
        void Sample(Texture source,tk2dSpriteDefinition frame,Pose pose){
            var uv=frame.uvs;
            var low=Vector2.Min(uv[0],uv[3]);var size=Vector2.Max(uv[0],uv[3])-low;
            if(size.x<=0 || size.y<=0)return;
            var texcoords=new Vector2[4];
            for(int i=0;i<4;i++)texcoords[i]=new Vector2((uv[i].x-low.x)/size.x,(uv[i].y-low.y)/size.y);
            int token=generation;
            var rt=RenderTexture.GetTemporary(Size,Size,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var previous=RenderTexture.active;
            try{
                Graphics.Blit(source,rt,size,low);
                pending++;started++;
                AsyncGPUReadback.Request(rt,0,TextureFormat.RGBA32,request=>{
                    try{
                        if(token!=generation || disabled)return;
                        if(request.hasError){Fallback();return;}
                        Paint(request,frame,pose,texcoords);
                    }catch(Exception){Fallback();}
                    finally{pending--;RenderTexture.ReleaseTemporary(rt);}
                });
            }catch{pending=Math.Max(0,pending-1);RenderTexture.ReleaseTemporary(rt);throw;}
            finally{RenderTexture.active=previous;}
        }
        static bool Fabric(Color32 c){
            return c.a>200 && c.r>48 && c.r>c.g*1.55f && c.r>c.b*1.24f;
        }
        static float Cloud(float x,float y){
            float a=(x+.34f)*(x+.34f)+(y+.08f)*(y+.08f)-.073f;
            float b=(x+.04f)*(x+.04f)+(y-.11f)*(y-.11f)-.135f;
            float c=(x-.31f)*(x-.31f)+(y+.045f)*(y+.045f)-.08f;
            float tail=y+.20f-.45f*x*x;
            if(x>.12f && x<.84f)c=Mathf.Min(c,tail*tail-.035f*(.84f-x));
            return Mathf.Min(a,Mathf.Min(b,c));
        }
        static void Paint(AsyncGPUReadbackRequest request,tk2dSpriteDefinition frame,Pose pose,Vector2[] uv){
            var pixels=request.GetData<Color32>();
            var mask=new byte[Size*Size];
            var light=new byte[mask.Length];var tile=new ushort[mask.Length];
            Vector2 min=Vector2.one*10,max=-min;
            Vector2 across=uv[1]-uv[0],up=uv[2]-uv[0];
            int count=0;
            float w=(frame.positions[1]-frame.positions[0]).magnitude*64;
            float h=(frame.positions[2]-frame.positions[0]).magnitude*64;
            for(int i=0;i<mask.Length;i++){
                var col=pixels[i];
                if(!Fabric(col))continue;
                count++;
                var pt=new Vector2((i%Size+.5f)/Size,(i/Size+.5f)/Size)-uv[0];
                float x=(Vector2.Dot(pt,across)-.5f)*w;
                float y=(Vector2.Dot(pt,up)-.32f)*h;
                // Use local frame axes so rotated sprite atlas entries keep
                // their orientation. Preserve the fabric's highlights and folds.
                light[i]=(byte)(100+col.r*155/255);
                min=Vector2.Min(min,pt);max=Vector2.Max(max,pt);
                int row=Mathf.RoundToInt(y/41f);
                float dx=Mathf.Repeat(x+31f+row*27f,62f)-31f;
                float dist=Cloud(dx/28f,(y-row*41f)/28f);
                mask[i]=dist<-.012f?(byte)255:dist<.016f?(byte)254:(byte)(1+col.r/8);
            }
            if(count<35 || count>Size*Size/2)return;
            // Center the drawing on the cloth, independent of atlas trimming
            // and the changing bounds of the rest of the sprite.
            Vector2 middle=(min+max)*.5f;
            float spanX=Mathf.Max(1f/Size,Mathf.Abs(Vector2.Dot(max-min,across)));
            float spanY=Mathf.Max(1f/Size,Mathf.Abs(Vector2.Dot(max-min,up)));
            const int side=CloakDesign.Side;
            for(int i=0;i<mask.Length;i++){
                if(mask[i]==0)continue;
                var p=new Vector2((i%Size+.5f)/Size,(i/Size+.5f)/Size)-uv[0]-middle;
                int x=Mathf.Clamp((int)((.5f+Vector2.Dot(p,across)/spanX)*side),0,side-1);
                int y=Mathf.Clamp((int)((.5f-Vector2.Dot(p,up)/spanY)*side),0,side-1);
                tile[i]=(ushort)(x+y*side);
            }
            pose.Mask=mask;pose.Light=light;pose.Tile=tile;
            pose.Mesh=new Mesh{hideFlags=HideFlags.HideAndDontSave};
            pose.Mesh.vertices=frame.positions;pose.Mesh.uv=uv;
            pose.Mesh.colors32=new Color32[]{Color.white,Color.white,Color.white,Color.white};
            pose.Mesh.triangles=frame.indices;pose.Mesh.UploadMeshData(true);
        }
        // Sky, Amber, Mint and Violet keep their identities on the map.
        // Use contrasting cloth, clouds and trim even at the smallest zoom.
        static readonly Color32[] fabric={
            new Color32(8,9,18,252),new Color32(218,205,178,252),
            new Color32(2,54,54,252),new Color32(141,6,33,252)};
        static readonly Color32[] clouds={
            new Color32(215,30,50,255),new Color32(190,61,14,255),
            new Color32(102,243,191,255),new Color32(32,14,50,255)};
        static readonly Color32[] trim={
            new Color32(254,230,219,255),new Color32(79,44,27,255),
            new Color32(231,255,235,255),new Color32(255,197,240,255)};
        static void Dye(Pose pose,byte slot,CloakDesign design,byte variant){
            var col=fabric[variant];
            var pixels=new Color32[pose.Mask.Length];
            for(int i=0;i<pixels.Length;i++){
                int shade=pose.Mask[i];
                if(shade==0)continue;
                if(design!=null){
                    int cell=pose.Tile[i];
                    uint rgb=design.Pixel(cell%CloakDesign.Side,cell/CloakDesign.Side);
                    uint value=pose.Light[i];
                    pixels[i]=new Color32((byte)((rgb>>16)*value/255),
                        (byte)(((rgb>>8)&255)*value/255),(byte)((rgb&255)*value/255),255);
                    continue;
                }
                int light=shade-1;
                pixels[i]=shade==255?clouds[variant]:shade==254?trim[variant]:
                    new Color32((byte)(col.r+light),(byte)(col.g+light),(byte)(col.b+light),col.a);
            }
            // A single texture per pose and seat. Switching F3 never accumulates copies.
            if(pose.Cloth[slot]!=null)UnityEngine.Object.Destroy(pose.Cloth[slot]);
            pose.Variants[slot]=variant;
            pose.Designs[slot]=design==null?null:design.Code;
            var tex=pose.Cloth[slot]=new Texture2D(Size,Size,TextureFormat.RGBA32,false){
                wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
            tex.SetPixels32(pixels);tex.Apply(false,true);
            var block=pose.Blocks[slot]=new MaterialPropertyBlock();
            block.SetTexture("_MainTex",tex);
        }
    }
}
