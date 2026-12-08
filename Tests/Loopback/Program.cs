using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.Loader;
using Server;
using Server.MirEnvir;

// 使用完整服务端和旧 Shared.dll，在独立的数据副本上验证正常的首次连接。
if (args.Length != 2 || !File.Exists(Path.Combine(args[0],"Server.MirADB")))
    throw new ArgumentException("需要测试数据副本目录和旧版 Shared.dll");
string previous=Environment.CurrentDirectory;
string baseline=Path.GetFullPath(args[1]);
Environment.CurrentDirectory=Path.GetFullPath(args[0]);
Settings.Load();
Settings.IPAddress="127.0.0.1";
Settings.Port=0;
Settings.StartHTTPService=false;
Packet.IsServer=true;
var world=Envir.Main;
const BindingFlags fields=BindingFlags.Instance|BindingFlags.NonPublic;
typeof(Envir).GetField("StatusPortEnabled",fields).SetValue(world,false);
var listener=typeof(Envir).GetField("_listener",fields);
world.Start();
try
{
    var until=DateTime.UtcNow.AddSeconds(90);
    IPEndPoint endpoint=null;
    while(DateTime.UtcNow<until && endpoint==null)
    {
        var socket=((TcpListener)listener.GetValue(world))?.Server;
        if(socket?.IsBound==true) endpoint=(IPEndPoint)socket.LocalEndPoint;
        else Thread.Sleep(25);
    }
    if(endpoint==null) throw new TimeoutException("服务端未建立回环监听");
    using var peer=new TcpClient();
    peer.Connect(endpoint);
    peer.ReceiveTimeout=5000;
    using var stream=peer.GetStream();
    byte[] header=new byte[4];
    stream.ReadExactly(header);
    int length=BitConverter.ToUInt16(header);
    byte[] payload=new byte[length];
    header.CopyTo(payload,0);
    stream.ReadExactly(payload.AsSpan(4));
    var context=new AssemblyLoadContext("旧客户端协议",true);
    var packet=context.LoadFromAssemblyPath(baseline).GetType("Packet",true);
    packet.GetField("IsServer").SetValue(null,false);
    object[] values=[payload,null];
    var decoded=packet.GetMethod("ReceivePacket").Invoke(null,values);
    if(decoded?.GetType().FullName!="ServerPackets.Connected" || ((byte[])values[1]).Length!=0)
        throw new InvalidDataException("旧版库无法识别服务器连接封包");
    Console.WriteLine($"PASS 完整服务端启动，回环 TCP 已连接；旧版协议解码 Connected，加载 {world.MapList.Count} 个地图实例。");
}
finally
{
    world.Stop();
    Environment.CurrentDirectory=previous;
}
