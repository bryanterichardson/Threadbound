using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Threadbound {
    // Draw a separate, transparent layer for the host. Only the small red fabric
    // mask of a new pose is sampled. Never edit a shared texture or renderer.
    sealed class CloudCloak {
        const int Size=96, Limit=160;
        sealed class Pose {
            public int Seen;
            public Mesh Mesh;
            public Texture2D Cloth;
            public MaterialPropertyBlock Block;
        }
        readonly Dictionary<tk2dSpriteDefinition,Pose> poses=new Dictionary<tk2dSpriteDefinition,Pose>();
        Material material;
        bool pending,disabled;
        int generation;
        public void Clear(){
            if(poses.Count==0 && material==null)return;
            generation++;
            foreach(var pose in poses.Values){
                if(pose.Mesh!=null)UnityEngine.Object.Destroy(pose.Mesh);
                if(pose.Cloth!=null)UnityEngine.Object.Destroy(pose.Cloth);
            }
            poses.Clear();
            if(material!=null)UnityEngine.Object.Destroy(material);
            material=null;
        }
        void Fallback(){
            disabled=true;Clear();
            Debug.LogWarning("Threadbound cloud cloak unavailable. Using party colors.");
        }
        public void Draw(tk2dSprite sprite){
            if(disabled || sprite==null || !sprite.gameObject.activeInHierarchy || sprite.color.a<.98f)return;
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
                    if(pending)return;
                    if(poses.Count>=Limit)Evict();
                    pose=new Pose{Seen=Time.frameCount};poses.Add(frame,pose);
                    if(frame.uvs.Length!=4 || frame.positions.Length!=4 || frame.indices.Length!=6)return;
                    var texture=source.sharedMaterial.mainTexture;
                    if(texture==null)return;
                    Sample(texture,frame,pose);
                }else if(pose.Block!=null){
                    pose.Seen=Time.frameCount;
                    var matrix=sprite.transform.localToWorldMatrix*Matrix4x4.Scale(sprite.scale);
                    matrix.m23-=.003f;
                    Graphics.DrawMesh(pose.Mesh,matrix,material,sprite.gameObject.layer,null,0,pose.Block,
                        ShadowCastingMode.Off,false,null,LightProbeUsage.Off,null);
                }
            }catch(Exception){Fallback();}
        }
        void Evict(){
            // Discard the least recently used pose, keeping common animations warm.
            tk2dSpriteDefinition oldest=null;
            foreach(var kv in poses)if(oldest==null || kv.Value.Seen<poses[oldest].Seen)oldest=kv.Key;
            var pose=poses[oldest];poses.Remove(oldest);
            if(pose.Mesh!=null)UnityEngine.Object.Destroy(pose.Mesh);
            if(pose.Cloth!=null)UnityEngine.Object.Destroy(pose.Cloth);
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
                pending=true;
                AsyncGPUReadback.Request(rt,0,TextureFormat.RGBA32,request=>{
                    try{
                        if(token!=generation || disabled)return;
                        if(request.hasError){Fallback();return;}
                        Paint(request,frame,pose,texcoords);
                    }catch(Exception){Fallback();}
                    finally{pending=false;RenderTexture.ReleaseTemporary(rt);}
                });
            }catch{RenderTexture.ReleaseTemporary(rt);throw;}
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
            var outPixels=new Color32[Size*Size];
            Vector2 across=uv[1]-uv[0],up=uv[2]-uv[0];
            int count=0;
            float w=(frame.positions[1]-frame.positions[0]).magnitude*64;
            float h=(frame.positions[2]-frame.positions[0]).magnitude*64;
            for(int i=0;i<outPixels.Length;i++){
                var col=pixels[i];
                if(!Fabric(col))continue;
                count++;
                var pt=new Vector2((i%Size+.5f)/Size,(i/Size+.5f)/Size)-uv[0];
                float x=(Vector2.Dot(pt,across)-.5f)*w;
                float y=(Vector2.Dot(pt,up)-.32f)*h;
                int row=Mathf.RoundToInt(y/41f);
                float dx=Mathf.Repeat(x+31f+row*27f,62f)-31f;
                float dist=Cloud(dx/28f,(y-row*41f)/28f);
                byte light=(byte)(col.r/8);
                outPixels[i]=dist<-.012f?new Color32(215,30,50,255):
                    dist<.016f?new Color32(254,230,219,255):
                    new Color32((byte)(8+light),(byte)(9+light),(byte)(18+light),252);
            }
            if(count<35 || count>Size*Size/2)return;
            pose.Cloth=new Texture2D(Size,Size,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
            pose.Cloth.SetPixels32(outPixels);pose.Cloth.Apply(false,true);
            pose.Mesh=new Mesh{hideFlags=HideFlags.HideAndDontSave};
            pose.Mesh.vertices=frame.positions;pose.Mesh.uv=uv;
            pose.Mesh.colors32=new Color32[]{Color.white,Color.white,Color.white,Color.white};
            pose.Mesh.triangles=frame.indices;pose.Mesh.UploadMeshData(true);
            pose.Block=new MaterialPropertyBlock();pose.Block.SetTexture("_MainTex",pose.Cloth);
        }
    }
}
