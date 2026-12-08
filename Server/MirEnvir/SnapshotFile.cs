namespace Server.MirEnvir;

// One writer per database path, shared by the live environment and the editor.
internal sealed class SnapshotFile
{
    private readonly object gate = new();
    private Task pending = Task.CompletedTask;

    internal void Save(string path, string backupDir, string prefix, Action<Stream> serialize, bool background)
    {
        lock (gate)
        {
            if (background && !pending.IsCompleted) return;
            pending.GetAwaiter().GetResult();
            using var snapshot = new MemoryStream();
            serialize(snapshot);
            var data = snapshot.GetBuffer();
            int length = checked((int)snapshot.Length);
            void Write()
            {
                string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        output.Write(data, 0, length);
                        output.Flush(true);
                    }
                    if (File.Exists(path))
                    {
                        Directory.CreateDirectory(backupDir);
                        string backup = Path.Combine(backupDir, $"{prefix} {DateTime.Now:yyyy-MM-dd HH-mm-ss-fffffff}.bak");
                        File.Replace(temp, path, backup);
                    }
                    else File.Move(temp, path);
                }
                finally
                {
                    if (File.Exists(temp)) File.Delete(temp);
                }
            }

            if (!background) Write();
            else pending = Task.Run(() =>
            {
                try { Write(); }
                catch (Exception ex) { MessageQueue.Instance.Enqueue(ex); }
            });
        }
    }

    internal void Wait()
    {
        lock (gate) pending.GetAwaiter().GetResult();
    }
}
