using System.Diagnostics;
using System.Reflection;
using Vortice.Direct3D11;

// 在少量抽样帧上查询场景绘制的显卡时间，不包含呈现和后处理。
internal sealed class RouteGpuTimer : IDisposable
{
    private readonly ID3D11DeviceContext context;
    private readonly ID3D11Query clock, start, stop;
    internal RouteGpuTimer(object native)
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var device=(ID3D11Device)native.GetType().GetProperty("Device",flags).GetValue(native);
        context=(ID3D11DeviceContext)native.GetType().GetProperty("Context",flags).GetValue(native);
        clock=device.CreateQuery(new QueryDescription(QueryType.TimestampDisjoint));
        start=device.CreateQuery(new QueryDescription(QueryType.Timestamp));
        stop=device.CreateQuery(new QueryDescription(QueryType.Timestamp));
    }
    internal void Begin() { context.Begin(clock); context.End(start); }
    internal bool Pending { get; private set; }
    internal void End() { context.End(stop); context.End(clock); Pending=true; }
    internal double? Read()
    {
        // 只读取已就绪的查询，走图期间不强制刷新或阻塞 CPU。
        if(!Pending || !context.GetData(clock,AsyncGetDataFlags.DoNotFlush,out QueryDataTimestampDisjoint counter)) return null;
        if(counter.Disjoint) { Pending=false; return null; }
        if(!context.GetData(start,AsyncGetDataFlags.DoNotFlush,out ulong first) ||
            !context.GetData(stop,AsyncGetDataFlags.DoNotFlush,out ulong last)) return null;
        Pending=false;
        return (last-first)*1000.0/counter.Frequency;
    }
    internal double FilterMedian(object native)
    {
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var type=native.GetType();
        var filters=type.GetField("filters",flags).GetValue(native);
        var target=(ID3D11RenderTargetView)type.GetField("output",flags).GetValue(native);
        var main=type.GetProperty("Main",flags).GetValue(native);
        var source=(ID3D11ShaderResourceView)main.GetType().GetField("View",flags).GetValue(main);
        var size=(Size)type.GetField("windowSize",flags).GetValue(native);
        var render=filters.GetType().GetMethod("Render",flags)
            .CreateDelegate<Action<ID3D11ShaderResourceView,ID3D11RenderTargetView,Size>>(filters);
        var times=new List<double>();
        // 独立测后处理，不把等待读回查询的时间带入路线样本。
        for(int i=0;i<65;i++)
        {
            Begin();render(source,target,size);End();context.Flush();
            long tick=Stopwatch.GetTimestamp();
            while(Pending)
            {
                var duration=Read();
                if(i>0 && duration.HasValue) times.Add(duration.Value);
                if(Stopwatch.GetElapsedTime(tick).TotalSeconds>3) throw new TimeoutException("滤镜查询超时");
                Thread.Yield();
            }
        }
        return times.Order().ElementAt(times.Count/2);
    }
    public void Dispose() { stop.Dispose(); start.Dispose(); clock.Dispose(); }
}
