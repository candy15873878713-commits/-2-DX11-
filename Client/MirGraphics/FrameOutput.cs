using System.Diagnostics;

namespace Client.MirGraphics;

// 场景绘制与最终输出分开，扩展后端可以独立管理交换链和缩放资源。
internal interface IFrameOutput : IDisposable
{
    string Name { get; }
    void Present();
}

internal static class FrameOutput
{
    private sealed class Dx9Output : IFrameOutput
    {
        public string Name => $"DX9 {DXManager.SceneAdapter}";
        public void Present() => DXManager.Device.Present();
        public void Dispose() { }
    }

    private static readonly Dx9Output Compatibility = new();
    private static IFrameOutput active = Compatibility;
    internal static string Name => active.Name;
    internal static double Milliseconds { get; private set; }

    internal static void Initialize()
    {
        active = (IFrameOutput)DXManager.Native ?? Compatibility;
    }

    internal static void Present()
    {
        long start = Stopwatch.GetTimestamp();
        try { active.Present(); }
        finally { Milliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds; }
    }

    internal static void Close()
    {
        var previous = active;
        active = Compatibility;
        previous.Dispose();
    }
}
