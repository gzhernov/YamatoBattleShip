using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace BattleShip.Navigation
{
    internal sealed class ChartData : IDisposable
    {
        internal const double MetresPerDegree = 120000;
        internal static readonly int[] Zooms =
            { 40000, 20000, 10000, 4000, 2000, 1000, 500, 200, 100, 50, 20, 10, 5, 2, 1 };

        private const int TileSize = TerrainTileDecoder.SampleCount;
        private const int TileIntervals = TileSize - 1;
        private readonly string root;
        private readonly FileStream overview;
        private readonly FileStream regional;
        private readonly TerrainArchiveIndex archiveIndex;
        private readonly TerrainArchiveReader archive;
        private readonly Cache regionalRows = new Cache(384);
        private readonly Cache detailTiles = new Cache(48);
        private readonly byte[] overviewRow = new byte[4320];

        private sealed class Cache
        {
            private readonly int capacity;
            private readonly Dictionary<int, LinkedListNode<(int key, byte[] bytes)>> entries =
                new Dictionary<int, LinkedListNode<(int, byte[])>>();
            private readonly LinkedList<(int key, byte[] bytes)> age = new LinkedList<(int, byte[])>();

            public Cache(int capacity) => this.capacity = capacity;

            public byte[] Find(int key)
            {
                if (!entries.TryGetValue(key, out var node))
                    return null;
                age.Remove(node);
                age.AddFirst(node);
                return node.Value.bytes;
            }

            public void Add(int key, byte[] bytes)
            {
                entries.Add(key, age.AddFirst((key, bytes)));
                if (entries.Count <= capacity)
                    return;
                entries.Remove(age.Last.Value.key);
                age.RemoveLast();
            }
        }

        internal ChartData(string root)
        {
            this.root = root;
            try
            {
                overview = Open("Maps/Map1/4320_2160.raw", 4320L * 2160);
                regional = Open("Maps/Map2/21600_10800.raw", 21600L * 10800);
                archiveIndex = new TerrainArchiveIndex(Path.Combine(root, "Data", "TerrainData.BFI"));
                archive = new TerrainArchiveReader(Path.Combine(root, "Data", "TerrainData.BFD"), archiveIndex.ArchiveLength);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal static int Source(int zoom) => zoom < 3 ? 1 : zoom < 6 ? 2 : 3;

        internal byte[] Rasterize(ChartView view, CancellationToken cancellation)
        {
            int intervals = Source(view.Zoom) == 1 ? 12 : Source(view.Zoom) == 2 ? 60 : TileIntervals;
            int rasterWidth = 360 * intervals;
            int rasterHeight = 180 * intervals;
            int[] columns = new int[view.Width];
            double west = view.Longitude - view.DegreesWide / 2;
            double south = view.Latitude - view.DegreesHigh / 2;
            for (int x = 0; x < columns.Length; x++)
            {
                double longitude = west + (x + 0.5) * view.DegreesWide / columns.Length;
                int column = (int)Math.Floor((longitude + 180) * intervals);
                columns[x] = (column % rasterWidth + rasterWidth) % rasterWidth;
            }

            byte[] raster = new byte[view.Width * view.Height];
            int previousRow = -1;
            int previousOutput = 0;
            for (int y = 0; y < view.Height; y++)
            {
                cancellation.ThrowIfCancellationRequested();
                int output = y * view.Width;
                double latitude = south + (y + 0.5) * view.DegreesHigh / view.Height;
                int row = (int)Math.Floor((90 - latitude) * intervals);
                if (row < 0 || row >= rasterHeight)
                    continue;
                if (row == previousRow)
                    Buffer.BlockCopy(raster, previousOutput, raster, output, view.Width);
                else
                    ReadRow(intervals, row, columns, raster, output);
                previousRow = row;
                previousOutput = output;
            }
            return raster;
        }

        private void ReadRow(int intervals, int row, int[] columns, byte[] target, int destination)
        {
            if (intervals == TileIntervals)
            {
                int tileY = row / TileIntervals;
                int tileRow = row % TileIntervals * TileSize;
                int previousTile = -1;
                byte[] tile = null;
                foreach (int column in columns)
                {
                    int tileX = column / TileIntervals;
                    if (tileX != previousTile)
                    {
                        tile = ReadTile(tileX, tileY);
                        previousTile = tileX;
                    }
                    target[destination++] = tile[tileRow + column % TileIntervals];
                }
                return;
            }

            byte[] source;
            if (intervals == 12)
            {
                source = overviewRow;
                ReadAt(overview, (long)row * source.Length, source);
            }
            else
            {
                source = regionalRows.Find(row);
                if (source == null)
                {
                    source = new byte[21600];
                    ReadAt(regional, (long)row * source.Length, source);
                    regionalRows.Add(row, source);
                }
            }
            foreach (int column in columns)
                target[destination++] = source[column];
        }

        private byte[] ReadTile(int tileX, int tileY)
        {
            int key = tileY * 360 + tileX;
            byte[] tile = detailTiles.Find(key);
            if (tile != null)
                return tile;
            int west = tileX - 180;
            int north = 90 - tileY;
            string name = TileName(west, north);
            string file = Path.Combine(root, "Data", name, name + ".ZHF");
            tile = File.Exists(file)
                ? TerrainTileDecoder.Decode(File.ReadAllBytes(file), isZhf: true)
                : archive.ReadTile(archiveIndex.GetEntry(name));
            detailTiles.Add(key, tile);
            return tile;
        }

        internal static string TileName(int west, int north) =>
            $"{(west > 0 ? 'E' : 'W')}{Math.Abs(west):000}{(north >= 0 ? 'N' : 'S')}{Math.Abs(north):000}";

        private FileStream Open(string relative, long expected = 0)
        {
            string path = Path.Combine(root, relative);
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.RandomAccess);
            if (expected == 0 || stream.Length == expected)
                return stream;
            stream.Dispose();
            throw new InvalidDataException($"Неверный размер данных карты: {relative}.");
        }

        private static void ReadAt(Stream stream, long offset, byte[] target)
        {
            stream.Position = offset;
            ReadFully(stream, target);
        }

        private static void ReadFully(Stream stream, byte[] bytes)
        {
            for (int offset = 0; offset < bytes.Length;)
            {
                int count = stream.Read(bytes, offset, bytes.Length - offset);
                if (count == 0)
                    throw new EndOfStreamException("Данные карты обрываются раньше ожидаемого.");
                offset += count;
            }
        }

        public void Dispose()
        {
            overview?.Dispose();
            regional?.Dispose();
            archive?.Dispose();
        }
    }

    internal readonly struct ChartView
    {
        public readonly double Longitude, Latitude, DegreesWide, DegreesHigh;
        public readonly int Zoom, Width, Height;

        public ChartView(double longitude, double latitude, double degreesWide, double degreesHigh, int zoom, int width, int height)
        {
            Longitude = longitude;
            Latitude = latitude;
            DegreesWide = degreesWide;
            DegreesHigh = degreesHigh;
            Zoom = zoom;
            Width = width;
            Height = height;
        }
    }
}
