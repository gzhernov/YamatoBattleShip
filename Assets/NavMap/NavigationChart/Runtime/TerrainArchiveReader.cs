using System;
using System.IO;

namespace BattleShip.Navigation
{
    internal sealed class TerrainArchiveReader : IDisposable
    {
        private readonly FileStream archive;
        private readonly object readLock = new object();

        public TerrainArchiveReader(string path, long expectedLength)
        {
            archive = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.RandomAccess);
            if (archive.Length == expectedLength)
                return;

            archive.Dispose();
            throw new InvalidDataException("Размер TerrainData.BFD не соответствует индексу.");
        }

        public byte[] ReadTile(TerrainArchiveEntry entry)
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
