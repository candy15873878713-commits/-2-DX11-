using System.Text.Json;

namespace Client.MirGraphics;

// 可选客户端地图规则。默认空配置，不擅自把现有地图判定为室内。
// 自动周期使用 UTC 时间片，仅为客户端视觉效果，不是服务器权威状态。
internal static class WeatherProfiles
{
    public sealed class Profile
    {
        public bool Indoor {get;set;}
        public int[] Cycle {get;set;} = Array.Empty<int>();
        public int Minutes {get;set;} = 20;
        public bool DayNight {get;set;}
        public int DayMinutes {get;set;} = 120;
        // 每项 [地图格X,地图格Y,宽,高]，仅显式配置的避雨区域生效。
        public int[][] Roofs {get;set;} = Array.Empty<int[]>();
    }
    private static Dictionary<string,Profile> profiles;
    private static void Load()
    {
        profiles=new(StringComparer.OrdinalIgnoreCase);
        try
        {
            const string path="WeatherProfiles.json";
            if(!File.Exists(path)) return;
            var data=JsonSerializer.Deserialize<Dictionary<string,Profile>>(File.ReadAllText(path),
                new JsonSerializerOptions {PropertyNameCaseInsensitive=true});
            if(data==null) return;
            foreach(var pair in data)
                if(pair.Value!=null) profiles[pair.Key]=pair.Value;
        }
        catch(Exception error) { CMain.SaveError("仙侠地图天气配置："+error.Message); }
    }
    internal static int Resolve(string fileName,DateTime utc)
    {
        var p=Find(fileName);
        return Evaluate(p,utc);
    }
    private static Profile Find(string fileName)
    {
        if(profiles==null) Load();
        string key=Path.GetFileNameWithoutExtension(fileName) ?? "";
        return profiles.TryGetValue(key,out var p) ? p : null;
    }
    internal static int Evaluate(Profile p,DateTime utc)
    {
        if(p==null) return 0;
        if(p.Indoor) return 1;
        if(p.Cycle==null || p.Cycle.Length==0) return 0;
        long slice=utc.Ticks/TimeSpan.TicksPerMinute/Math.Clamp(p.Minutes,1,1440);
        int mode=p.Cycle[(int)(slice%p.Cycle.Length)];
        return mode>=1 && mode<=9 ? mode : 0;
    }
    internal static bool IsIndoor(string fileName) => Find(fileName)?.Indoor==true;
    internal static IReadOnlyList<Rectangle> Roofs(string fileName) => EvaluateRoofs(Find(fileName));
    internal static IReadOnlyList<Rectangle> EvaluateRoofs(Profile p)
    {
        var result=new List<Rectangle>();
        if(p?.Roofs==null) return result;
        foreach(var r in p.Roofs.Take(256))
            if(r?.Length==4 && r[0]>=0 && r[1]>=0 && r[0]<=100000 && r[1]<=100000 && r[2]>0 && r[3]>0 && r[2]<=10000 && r[3]<=10000)
                result.Add(new Rectangle(r[0],r[1],r[2],r[3]));
        return result;
    }
    internal static Color? Ambient(string fileName,DateTime utc) => EvaluateAmbient(Find(fileName),utc);
    internal static Color? EvaluateAmbient(Profile p,DateTime utc)
    {
        if(p==null || p.Indoor || !p.DayNight) return null;
        long period=TimeSpan.TicksPerMinute*Math.Clamp(p.DayMinutes,4,1440);
        double hour=(utc.Ticks%period)/(double)period*24;
        // 夜色保留最低亮度；昼夜在关键色之间连续插值，不做全屏闪烁。
        var times=new double[]{0,5,7,12,17,19,24};
        var colors=new Color[]{Color.FromArgb(85,100,135),Color.FromArgb(85,100,135),
            Color.FromArgb(239,214,184),Color.White,Color.FromArgb(255,232,194),
            Color.FromArgb(85,100,135),Color.FromArgb(85,100,135)};
        int i=0; while(i<times.Length-2 && hour>=times[i+1]) i++;
        double t=(hour-times[i])/(times[i+1]-times[i]); t=t*t*(3-2*t);
        int Mix(int a,int b)=>(int)Math.Round(a+(b-a)*t);
        return Color.FromArgb(Mix(colors[i].R,colors[i+1].R),Mix(colors[i].G,colors[i+1].G),Mix(colors[i].B,colors[i+1].B));
    }
}
