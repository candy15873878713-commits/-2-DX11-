using System.Reflection;

// 使用真实共享程序集序列化与解码，验证新包及后续原版包的边界。
internal static class WeatherPacketCheck
{
    internal static int Run(Assembly client)
    {
        var shared=Assembly.Load("Shared");
        var packet=shared.GetType("Packet",true);
        var type=shared.GetType("ServerPackets.XianWeatherState",true);
        var old=shared.GetType("ServerPackets.TimeOfDay",true);
        var isServer=packet.GetField("IsServer");
        isServer.SetValue(null,false);
        byte[] Encode(object obj)=>((IEnumerable<byte>)packet.GetMethod("GetPacketBytes").Invoke(obj,null)).ToArray();
        object Decode(byte[] bytes,out byte[] extra)
        {
            object[] args={bytes,null};
            var result=packet.GetMethod("ReceivePacket").Invoke(null,args);
            extra=(byte[])args[1];return result;
        }
        for(byte mode=0;mode<=9;mode++)
        {
            var x=Activator.CreateInstance(type);
            type.GetField("MapIndex").SetValue(x,123);
            type.GetField("Mode").SetValue(x,mode);
            type.GetField("HasAmbient").SetValue(x,true);
            type.GetField("AmbientArgb").SetValue(x,Color.CornflowerBlue.ToArgb());
            byte[] tail=Encode(Activator.CreateInstance(old));
            var actual=Decode(Encode(x).Concat(tail).ToArray(),out var extra);
            if(actual?.GetType()!=type || (int)type.GetField("MapIndex").GetValue(actual)!=123 ||
                (byte)type.GetField("Mode").GetValue(actual)!=mode || !(bool)type.GetField("HasAmbient").GetValue(actual) ||
                (int)type.GetField("AmbientArgb").GetValue(actual)!=Color.CornflowerBlue.ToArgb() || !extra.SequenceEqual(tail))
                throw new InvalidOperationException("天气包往返失败");
            if(Decode(extra,out var rest)?.GetType()!=old || rest.Length!=0) throw new InvalidOperationException("后续原包解码失败");
        }
        Console.WriteLine("PASS 天气协议10种模式及原版后续包边界");
        return 0;
    }
}
