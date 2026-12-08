using Server.MirObjects;

namespace Server.MirEnvir;

public sealed class MobThread
{
    private readonly object gate = new();
    private readonly SortedSet<(long Due, uint Id)> deadlines = new();
    private readonly Dictionary<uint, (long Due, MapObject Object)> entries = new();
    public long LastRunTime;

    internal void Schedule(MapObject ob, long earliest = long.MinValue)
    {
        lock (gate)
        {
            if (ob.Scheduler != this) return;
            long due = Math.Max(ob.OperateTime, earliest);
            if (entries.TryGetValue(ob.ObjectID, out var old))
            {
                if (old.Due == due) return;
                deadlines.Remove((old.Due, ob.ObjectID));
            }
            entries[ob.ObjectID] = (due, ob);
            deadlines.Add((due, ob.ObjectID));
        }
    }

    internal void Remove(MapObject ob)
    {
        lock (gate)
        {
            if (entries.Remove(ob.ObjectID, out var entry)) deadlines.Remove((entry.Due, ob.ObjectID));
        }
    }

    internal bool HasDue(long now)
    {
        lock (gate) return deadlines.Count != 0 && deadlines.Min.Due < now;
    }

    internal void Process(long now)
    {
        long start = Environment.TickCount64;
        while (Environment.TickCount64 - start < 10)
        {
            MapObject ob;
            lock (gate)
            {
                if (deadlines.Count == 0 || deadlines.Min.Due >= now) break;
                var next = deadlines.Min;
                deadlines.Remove(next);
                entries.Remove(next.Id, out var entry);
                ob = entry.Object;
            }

            if (ob.Scheduler != this) continue;
            if (ob.Master != null || ob.OperateTime >= now)
            {
                Schedule(ob, now + 10);
                continue;
            }
            ob.Process();
            if (ob.Scheduler != this) continue;
            ob.SetOperateTime();
            // Some actors leave their deadline unchanged. Retry on a later world tick.
            Schedule(ob, now);
        }
        LastRunTime = Environment.TickCount64 - start;
    }
}
