using System.Collections.Concurrent;
using System.IO.Compression;
using Client.MirObjects;

namespace Client.MirGraphics;

internal sealed class MapTexturePrefetch
{
    private const int ByteBudget = 32 * 1024 * 1024;
    private static MapTexturePrefetch current;
    private readonly long expires = Environment.TickCount64 + 5000;
    private readonly ConcurrentDictionary<(MLibrary Library, int Index), byte[]> ready = new();

    internal static void Clear() => Volatile.Write(ref current, null);

    internal static void Expire()
    {
        if (current != null && Environment.TickCount64 >= current.expires) Clear();
    }

    internal static byte[] Take(MLibrary library, int index)
    {
        var batch = current;
        if (batch != null && batch.ready.TryRemove((library, index), out var data))
            return data;
        return null;
    }

    internal static void Start(CellInfo[,] cells, Point center, int rangeX, int rangeY)
    {
        Clear();
        if (cells == null || !Volatile.Read(ref Libraries.Loaded)) return;

        var batch = new MapTexturePrefetch();
        Volatile.Write(ref current, batch);
        _ = Task.Run(() => batch.Decode(cells, center, rangeX, rangeY));
    }

    private void Decode(CellInfo[,] cells, Point center, int rangeX, int rangeY)
    {
        var seen = new HashSet<(MLibrary, int)>();
        var readers = new Dictionary<string, BinaryReader>();
        int remaining = ByteBudget;
        int minX = Math.Max(0, center.X - rangeX), maxX = Math.Min(cells.GetLength(0) - 1, center.X + rangeX);
        int minY = Math.Max(1, center.Y - rangeY), maxY = Math.Min(cells.GetLength(1) - 1, center.Y + rangeY + 25);
        try
        {
            for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                {
                    if (Volatile.Read(ref current) != this || Environment.TickCount64 >= expires) return;
                    ref readonly var cell = ref cells[x, y];
                    if ((x & 1) == 0 && (y & 1) == 0 && y <= center.Y + rangeY)
                        Read(cell.BackIndex, (cell.BackImage & 0x1fffffff) - 1);
                    Read(cell.MiddleIndex, cell.MiddleImage - 1);
                    Read(cell.FrontIndex, (cell.FrontImage & 0x7fff) - 1);
                }
        }
        catch (IOException) { /* Normal synchronous loading remains available. */ }
        catch (InvalidDataException) { /* Unsupported data is handled by the original reader. */ }
        catch (UnauthorizedAccessException) { /* The renderer may already have an open file. */ }
        finally
        {
            foreach (var reader in readers.Values) reader.Dispose();
        }

        void Read(int libraryIndex, int index)
        {
            if (index < 0 || (uint)libraryIndex >= Libraries.MapLibs.Length) return;
            var library = Libraries.MapLibs[libraryIndex];
            if (library == null || !seen.Add((library, index)) ||
                !library.TryGetPrefetchSource(index, out var path, out var offset)) return;
            if (!readers.TryGetValue(path, out var reader))
            {
                reader = new BinaryReader(File.OpenRead(path));
                readers.Add(path, reader);
            }
            reader.BaseStream.Position = offset;
            int width = reader.ReadInt16(), height = reader.ReadInt16();
            reader.BaseStream.Seek(8, SeekOrigin.Current);
            bool masked = (reader.ReadByte() & 128) != 0;
            int compressed = reader.ReadInt32();
            long size = (long)width * height * 4;
            if (masked || width <= 0 || height <= 0 || size > remaining || compressed <= 0 ||
                compressed > ByteBudget || compressed > reader.BaseStream.Length - reader.BaseStream.Position) return;

            var pixels = new byte[(int)size];
            using var source = new MemoryStream(reader.ReadBytes(compressed), false);
            using var gzip = new GZipStream(source, CompressionMode.Decompress);
            gzip.ReadExactly(pixels);
            if (gzip.ReadByte() != -1) return;
            ready.TryAdd((library, index), pixels);
            remaining -= pixels.Length;
        }
    }
}
