using System;
using System.IO;

namespace BattleShip.Navigation
{
    internal sealed class TerrainArchiveReader : IDisposable
    {
        private readonly string dataDirectory;
        private readonly TerrainArchiveIndex index;
        private readonly FileStream archive;
        private readonly object readLock = new object();

        public TerrainArchiveReader(string terrainDirectory)
        {
            dataDirectory = Path.Combine(terrainDirectory, "Data");
            index = new TerrainArchiveIndex(Path.Combine(dataDirectory, "TerrainData.BFI"));
            archive = new FileStream(Path.Combine(dataDirectory, "TerrainData.BFD"),
                FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.RandomAccess);
            if (archive.Length == index.ArchiveLength)
                return;

            archive.Dispose();
            throw new InvalidDataException("Размер TerrainData.BFD не соответствует индексу.");
        }

        public byte[] ReadTile(string tileName)
        {
            string localTile = Path.Combine(dataDirectory, tileName, tileName + ".ZHF");
            return File.Exists(localTile)
                ? TerrainTileDecoder.Decode(File.ReadAllBytes(localTile), isZhf: true)
                : ReadArchiveTile(index.GetEntry(tileName));
        }

        private byte[] ReadArchiveTile(TerrainArchiveEntry entry)
        {
            byte[] data;
            lock (readLock)
            {
                if (entry.Offset < 0 || entry.Length < 7 || entry.Offset > archive.Length - entry.Length)
                    throw new InvalidDataException("Блок квадрата выходит за пределы TerrainData.BFD.");

                data = new byte[entry.Length];
                archive.Position = entry.Offset;
                for (int offset = 0; offset < data.Length;)
                {
                    int count = archive.Read(data, offset, data.Length - offset);
                    if (count == 0)
                        throw new EndOfStreamException("Данные квадрата в TerrainData.BFD обрываются раньше ожидаемого.");
                    offset += count;
                }
            }

            return TerrainTileDecoder.Decode(data, entry.IsZhf);
        }

        public void Dispose()
        {
            lock (readLock)
                archive.Dispose();
        }
    }
}
