using System;
using System.Linq;
namespace Threadbound {
    // The code locates a friends-only Steam lobby. It is never a password.
    public static class JoinCode {
        public const string Keys="ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        const ulong Range=2176782336UL; // 36^6
        const ulong SteamLobby=0x0186000000000000UL;
        public static string Format(ulong id){
            if(id==0)return "";
            ulong n=(id&0xffffffffUL)%Range;
            var buf=new char[6];
            for(int i=5;i>=0;i--){buf[i]=Keys[(int)(n%36)];n/=36;}
            return new string(buf);
        }
        public static string Clean(string input){
            var text=(input??"").ToUpperInvariant().Replace(" ","").Replace("-","").Trim();
            return text.Length==6 && text.All(c=>Keys.IndexOf(c)>=0)?text:"";
        }
        public static ulong[] Candidates(string input){
            string text=Clean(input);
            if(text.Length!=6)return new ulong[0];
            ulong n=0;
            foreach(char c in text)n=n*36+(ulong)Keys.IndexOf(c);
            return new[]{n,n+Range}.Where(x=>x>0 && x<=uint.MaxValue).Select(x=>SteamLobby|x).ToArray();
        }
    }
}
