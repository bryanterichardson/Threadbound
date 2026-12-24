using System;
using System.Collections.Generic;

namespace Threadbound {
    public enum BrushTool { Brush, Erase, Fill, Pick, Line, Box, Oval }

    // A stroke is one edit, regardless of mouse sample rate. Shape previews
    // start from the same original tile on each drag.
    public sealed class CloakPaint {
        const int Side=CloakDesign.Side;
        public uint Fabric,Ink=0xfff1c4;
        public readonly uint[] Cells=new uint[CloakDesign.Count];
        public int Radius;
        public BrushTool Tool;
        public bool Drawing {get;private set;}
        int startX,startY,lastX,lastY;
        BrushTool stroke;
        uint[] before;
        readonly List<uint[]> undo=new List<uint[]>(),redo=new List<uint[]>();
        public CloakPaint(uint fabric,CloakDesign saved){
            Fabric=saved==null?fabric:saved.Fabric;
            if(saved!=null)saved.CopyTo(Cells);
            else ClearCells();
        }
        public uint Pixel(int i){return Cells[i]==CloakDesign.Blank?Fabric:Cells[i];}
        public CloakDesign Finish(){return CloakDesign.Create(Fabric,Cells);}
        uint[] Snapshot(){
            uint[] state=new uint[Cells.Length+1];Cells.CopyTo(state,0);state[Cells.Length]=Fabric;return state;
        }
        void Restore(uint[] state){
            Array.Copy(state,Cells,Cells.Length);Fabric=state[Cells.Length];
        }
        public void Remember(){
            if(undo.Count==48)undo.RemoveAt(0);
            undo.Add(Snapshot());redo.Clear();
        }
        public void Undo(bool forward){
            End();
            var take=forward?redo:undo;var put=forward?undo:redo;
            if(take.Count==0)return;
            put.Add(Snapshot());int i=take.Count-1;Restore(take[i]);take.RemoveAt(i);
        }
        void ClearCells(){for(int i=0;i<Cells.Length;i++)Cells[i]=CloakDesign.Blank;}
        public void Clear(){End();Remember();ClearCells();}
        static bool Inside(int x,int y){return x>=0 && y>=0 && x<Side && y<Side;}
        public void Begin(int x,int y,bool erase){
            End();if(!Inside(x,y))return;
            stroke=erase?BrushTool.Erase:Tool;
            if(stroke==BrushTool.Pick){Ink=Pixel(y*Side+x);Tool=BrushTool.Brush;return;}
            Remember();
            if(stroke==BrushTool.Fill){Flood(x,y);return;}
            startX=lastX=x;startY=lastY=y;before=undo[undo.Count-1];Drawing=true;
            Drag(x,y);
        }
        public void Drag(int x,int y){
            if(!Drawing || !Inside(x,y))return;
            if(stroke==BrushTool.Brush || stroke==BrushTool.Erase)Line(lastX,lastY,x,y);
            else{
                Restore(before);
                if(stroke==BrushTool.Line)Line(startX,startY,x,y);
                else if(stroke==BrushTool.Box){
                    Line(startX,startY,x,startY);Line(x,startY,x,y);
                    Line(x,y,startX,y);Line(startX,y,startX,startY);
                }else{
                    double rx=(x-startX)*.5,ry=(y-startY)*.5;
                    int a=x,b=(int)Math.Round(startY+ry);
                    for(int i=1;i<=96;i++){
                        double angle=i*Math.PI/48;
                        int u=(int)Math.Round(startX+rx+rx*Math.Cos(angle));
                        int v=(int)Math.Round(startY+ry+ry*Math.Sin(angle));
                        Line(a,b,u,v);a=u;b=v;
                    }
                }
            }
            lastX=x;lastY=y;
        }
        public void End(){Drawing=false;before=null;}
        void Stamp(int x,int y){
            int r=Math.Max(0,Math.Min(2,Radius));
            for(int i=-r;i<=r;i++)for(int j=-r;j<=r;j++){
                if(i*i+j*j>r*r+1 || !Inside(x+i,y+j))continue;
                Cells[(y+j)*Side+x+i]=stroke==BrushTool.Erase?CloakDesign.Blank:Ink;
            }
        }
        void Line(int x,int y,int a,int b){
            int dx=Math.Abs(a-x),dy=-Math.Abs(b-y),err=dx+dy;
            for(;;){
                Stamp(x,y);if(x==a && y==b)break;
                int step=2*err;
                if(step>=dy){err+=dy;x+=x<a?1:-1;}
                if(step<=dx){err+=dx;y+=y<b?1:-1;}
            }
        }
        void Flood(int x,int y){
            int origin=y*Side+x;uint target=Pixel(origin);
            if(target==Ink)return;
            var queue=new Queue<int>();queue.Enqueue(origin);
            while(queue.Count>0){
                int i=queue.Dequeue();
                if(Pixel(i)!=target)continue;
                Cells[i]=Ink;
                if(i%Side>0)queue.Enqueue(i-1);
                if(i%Side<Side-1)queue.Enqueue(i+1);
                if(i>=Side)queue.Enqueue(i-Side);
                if(i<Cells.Length-Side)queue.Enqueue(i+Side);
            }
        }
    }
}
