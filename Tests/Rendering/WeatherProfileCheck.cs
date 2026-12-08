using System.Reflection;

// 纯规则测试：无需打开窗口或显卡，验证地图禁用、周期边界与昼夜连续性。
internal static class WeatherProfileCheck
{
    internal static int Run(Assembly client)
    {
        const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic;
        var type=client.GetType("Client.MirGraphics.WeatherProfiles",true);
        var profile=type.GetNestedType("Profile",BindingFlags.Public);
        var evaluate=type.GetMethod("Evaluate",flags);
        var ambient=type.GetMethod("EvaluateAmbient",flags);
        object p=Activator.CreateInstance(profile);
        void Set(string key,object value)=>profile.GetProperty(key).SetValue(p,value);
        int Mode(DateTime utc)=>(int)evaluate.Invoke(null,[p,utc]);
        Color? Light(DateTime utc)=>(Color?)ambient.Invoke(null,[p,utc]);
        DateTime zero=new DateTime(0,DateTimeKind.Utc);
        Set("Cycle",new[]{2,3,5}); Set("Minutes",20);
        if(Mode(zero)!=2 || Mode(zero.AddMinutes(20))!=3 || Mode(zero.AddMinutes(40))!=5 || Mode(zero.AddMinutes(60))!=2)
            throw new InvalidOperationException("天气周期边界不符");
        Set("Indoor",true);Set("DayNight",true);
        if(Mode(zero)!=1 || Light(zero)!=null)throw new InvalidOperationException("室内未屏蔽");
        Set("Indoor",false);Set("DayMinutes",120);
        if(Light(zero)==null || Light(zero.AddMinutes(60))!=Color.FromArgb(255,255,255) || Light(zero)!=Light(zero.AddMinutes(120)))
            throw new InvalidOperationException("昼夜端点不符");
        Color previous=Light(zero).Value;
        for(int second=1;second<=7200;second++)
        {
            Color next=Light(zero.AddSeconds(second)).Value;
            if(Math.Max(Math.Abs(next.R-previous.R),Math.Max(Math.Abs(next.G-previous.G),Math.Abs(next.B-previous.B)))>2)
                throw new InvalidOperationException("昼夜颜色跳变");
            previous=next;
        }
        var roofs=type.GetMethod("EvaluateRoofs",flags);
        Set("Roofs",new int[][]{new[]{10,20,4,5},new[]{1,2,-1,4},new[]{1,2,3}});
        var valid=(IReadOnlyList<Rectangle>)roofs.Invoke(null,[p]);
        if(valid.Count!=1 || valid[0]!=new Rectangle(10,20,4,5)) throw new InvalidOperationException("屋顶区域校验失败");
        Set("DayNight",false);
        if(Light(zero)!=null)throw new InvalidOperationException("默认光照未恢复");
        Console.WriteLine("PASS 地图天气周期、室内屏蔽及连续昼夜插值");
        return 0;
    }
}
