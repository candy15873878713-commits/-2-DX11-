using System.Reflection;

// 无声卡测试：直接读取生成样本，不调用 Windows 播放设备。
internal static class WeatherAudioCheck
{
    internal static int Run(Assembly client)
    {
        var type=client.GetType("Client.MirSounds.WeatherAmbience",true);
        var set=type.GetMethod("Set",BindingFlags.Instance|BindingFlags.NonPublic);
        var read=type.GetMethod("Read");
        var signatures=new HashSet<string>();
        for(int mode=2;mode<=9;mode++)
        {
            object sound=Activator.CreateInstance(type,true);
            var buffer=new float[88200];
            set.Invoke(sound,[mode,100]);
            int count=(int)read.Invoke(sound,[buffer,0,buffer.Length]);
            if(count!=buffer.Length || buffer.Any(v=>!float.IsFinite(v)||Math.Abs(v)>.221f)
                || buffer.All(v=>v==0)) throw new InvalidOperationException("天气音频无效："+mode);
            string hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Runtime.InteropServices.MemoryMarshal.AsBytes(buffer.AsSpan())));
            if(!signatures.Add(hash)) throw new InvalidOperationException("不同天气音色重复");
            set.Invoke(sound,[1,0]);
            for(int i=0;i<5;i++)read.Invoke(sound,[buffer,0,buffer.Length]);
            if(buffer.Any(v=>v!=0))throw new InvalidOperationException("关闭天气后仍有音频");
            Console.WriteLine("PASS 天象音频 "+mode+" "+hash);
        }
        return 0;
    }
}
