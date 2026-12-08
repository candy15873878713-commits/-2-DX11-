using System.Drawing;
using System.Text.Json;
using System.Collections.Concurrent;
using S=ServerPackets;

namespace Server.MirEnvir
{
    // 服务端规则默认关闭；旧客户端收到新编号会丢弃数据，必须统一升级后启用。
    internal static class XianWeatherRules
    {
        public sealed class Profile
        {
            public bool Indoor {get;set;}
            public int[] Cycle {get;set;} = Array.Empty<int>();
            public int Minutes {get;set;}=20;
            public bool DayNight {get;set;}
            public int DayMinutes {get;set;}=120;
        }
        public sealed class Config
        {
            public bool Enabled {get;set;}
            public Dictionary<string,Profile> Maps {get;set;}=new();
        }
        private static readonly Lazy<Config> config=new(Load);
        private static readonly ConcurrentDictionary<int,int> overrides=new();
        // GM 临时覆盖仅允许显式启用的地图，重启后恢复自动规则。
        internal static bool TryOverride(string fileName,int mapIndex,int mode)
        {
            var c=config.Value;
            if(!c.Enabled || !c.Maps.TryGetValue(Path.GetFileNameWithoutExtension(fileName)??"",out var p) || p==null) return false;
            if(mode==-1) { overrides.TryRemove(mapIndex,out _); return true; }
            if(mode<1 || mode>9 || (p.Indoor && mode!=1)) return false;
            overrides[mapIndex]=mode;
            return true;
        }
        private static Config Load()
        {
            try
            {
                if(!File.Exists("XianWeatherServer.json")) return new Config();
                var c=JsonSerializer.Deserialize<Config>(File.ReadAllText("XianWeatherServer.json"),
                    new JsonSerializerOptions {PropertyNameCaseInsensitive=true}) ?? new Config();
                c.Maps=c.Maps==null ? new(StringComparer.OrdinalIgnoreCase) :
                    new Dictionary<string,Profile>(c.Maps,StringComparer.OrdinalIgnoreCase);
                return c;
            }
            catch { return new Config(); } // 配置异常时安全关闭，不影响地图线程。
        }
        internal static bool TryState(string fileName,int mapIndex,DateTime utc,out S.XianWeatherState state)
        {
            state=null;
            var c=config.Value;
            if(!c.Enabled || !c.Maps.TryGetValue(Path.GetFileNameWithoutExtension(fileName)??"",out var p) || p==null) return false;
            state=Evaluate(p,mapIndex,utc);
            if(!p.Indoor && overrides.TryGetValue(mapIndex,out int mode)) state.Mode=(byte)mode;
            return true;
        }
        internal static S.XianWeatherState Evaluate(Profile p,int mapIndex,DateTime utc)
        {
            int mode=p.Indoor?1:0;
            if(!p.Indoor && p.Cycle?.Length>0)
            {
                long slice=utc.Ticks/TimeSpan.TicksPerMinute/Math.Clamp(p.Minutes,1,1440);
                int selected=p.Cycle[(int)(slice%p.Cycle.Length)];
                mode=selected>=1 && selected<=9?selected:0;
            }
            var state=new S.XianWeatherState{MapIndex=mapIndex,Mode=(byte)mode};
            if(!p.Indoor && p.DayNight)
            {
                long period=TimeSpan.TicksPerMinute*Math.Clamp(p.DayMinutes,4,1440);
                double hour=(utc.Ticks%period)/(double)period*24;
                double[] times={0,5,7,12,17,19,24};
                Color[] colors={Color.FromArgb(85,100,135),Color.FromArgb(85,100,135),
                    Color.FromArgb(239,214,184),Color.White,Color.FromArgb(255,232,194),
                    Color.FromArgb(85,100,135),Color.FromArgb(85,100,135)};
                int i=0;while(i<times.Length-2 && hour>=times[i+1])i++;
                double t=(hour-times[i])/(times[i+1]-times[i]);t=t*t*(3-2*t);
                int Mix(int a,int b)=>(int)Math.Round(a+(b-a)*t);
                state.HasAmbient=true;
                state.AmbientArgb=Color.FromArgb(Mix(colors[i].R,colors[i+1].R),Mix(colors[i].G,colors[i+1].G),Mix(colors[i].B,colors[i+1].B)).ToArgb();
            }
            return state;
        }
    }
}
