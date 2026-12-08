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
        if(profiles==null) Load();
        string key=Path.GetFileNameWithoutExtension(fileName) ?? "";
        if(!profiles.TryGetValue(key,out var p)) return 0;
        if(p.Indoor) return 1;
        if(p.Cycle==null || p.Cycle.Length==0) return 0;
        long slice=utc.Ticks/TimeSpan.TicksPerMinute/Math.Clamp(p.Minutes,1,1440);
        int mode=p.Cycle[(int)(slice%p.Cycle.Length)];
        return mode>=1 && mode<=9 ? mode : 0;
    }
}
