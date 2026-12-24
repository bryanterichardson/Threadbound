using System;
using System.Globalization;
namespace Threadbound {
    // Fixed-size, bounded RGB565 tile. Zero denotes unpainted fabric.
    // The wire format is a lobby member preference, never a gameplay packet.
    public sealed class CloakDesign {
        public const int Side=24, Count=Side*Side, Size=1540, Legacy=88;
        public const uint Blank=0x1000000;
        public readonly string Code;
        public readonly bool Solid;
        public readonly uint Fabric;
        readonly uint[] pixels;
        public uint Pixel(int x,int y){return pixels[y*Side+x];}
        public static byte Next(byte current,bool hasDesign){
            if(current>=5)return 0;
            if(current==0 && !hasDesign)return 2;
            return (byte)(current+1);
        }
        static int Pack(uint rgb){
            if(rgb==Blank)return 0;
            int n=(int)(((rgb>>8)&0xf800)|((rgb>>5)&0x7e0)|((rgb>>3)&31));
            return n==0?1:n;
        }
        static uint Unpack(int n){
            if(n==1)return 0;
            uint r=(uint)n>>11,g=((uint)n>>5)&63,b=(uint)n&31;
            return ((r<<3|r>>2)<<16)|((g<<2|g>>4)<<8)|(b<<3|b>>2);
        }
        CloakDesign(byte[] data){
            Code=Convert.ToBase64String(data);
            Fabric=Unpack(data[0]|data[1]<<8);
            pixels=new uint[Count];Solid=true;
            for(int i=0;i<Count;i++){
                int value=data[2+2*i]|data[3+2*i]<<8;
                if(value!=0)Solid=false;
                pixels[i]=value==0?Fabric:Unpack(value);
            }
        }
        public void CopyTo(uint[] dest){
            var data=Convert.FromBase64String(Code);
            for(int i=0;i<Count;i++)dest[i]=(data[2+i*2]|data[3+i*2])==0?Blank:pixels[i];
        }
        public static CloakDesign Create(uint fabric,uint[] cells){
            if(cells==null || cells.Length!=Count || fabric>=Blank)return null;
            var data=new byte[2+2*Count];
            for(int i=0;i<=Count;i++){
                uint rgb=i==0?fabric:cells[i-1];
                if(rgb>Blank)return null;
                int n=Pack(rgb);
                data[i*2]=(byte)n;data[i*2+1]=(byte)(n>>8);
            }
            return new CloakDesign(data);
        }
        public static CloakDesign Parse(string text){
            if(text==null)return null;
            if(text.Length==Legacy){
                // Expand an earlier 8x8 painting without touching the file until Save.
                var palette=new uint[4];
                for(int i=0;i<24;i++)if(!Uri.IsHexDigit(text[i]))return null;
                for(int i=0;i<4;i++)palette[i]=UInt32.Parse(text.Substring(6*i,6),NumberStyles.HexNumber,CultureInfo.InvariantCulture);
                var cells=new uint[Count];
                for(int i=0;i<Count;i++){
                    int ink=text[24+(i/Side/3)*8+i%Side/3]-'0';
                    if(ink<0 || ink>3)return null;
                    cells[i]=ink==0?Blank:palette[ink];
                }
                return Create(palette[0],cells);
            }
            if(text.Length!=Size)return null;
            try{
                byte[] data=Convert.FromBase64String(text);
                if(data.Length!=2+2*Count || (data[0]|data[1])==0)return null;
                var result=new CloakDesign(data);
                return result.Code==text?result:null;
            }catch(FormatException){return null;}
        }
    }
}
