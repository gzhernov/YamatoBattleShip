using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace BattleShip.Navigation
{
    internal readonly struct TerrainArchiveEntry
    {
        public readonly long Offset;
        public readonly int Length;
        public readonly bool IsZhf;

        public TerrainArchiveEntry(long offset, int length, bool isZhf)
        {
            Offset = offset;
            Length = length;
            IsZhf = isZhf;
        }
    }

    internal sealed class TerrainArchiveIndex
    {
        private const int EntryCount = 360 * 180;
        private const int TileNameLength = 8;
        private const int EntryNameLength = 21;
        private readonly Dictionary<string, TerrainArchiveEntry> entries =
            new Dictionary<string, TerrainArchiveEntry>(EntryCount, StringComparer.Ordinal);

        public long ArchiveLength { get; }

        public TerrainArchiveIndex(string path)
        {
            using var index = new BinaryReader(File.OpenRead(path), Encoding.ASCII);
            if (index.ReadInt32() != EntryCount)
                throw new InvalidDataException("Некорректное число записей в TerrainData.BFI.");

            var nameBuffer = new StringBuilder(EntryNameLength);
            long offset = 0;
            for (int entryNumber = 0; entryNumber < EntryCount; entryNumber++)
            {
                nameBuffer.Clear();
                for (byte value = index.ReadByte(); value != 0; value = index.ReadByte())
                {
                    if (nameBuffer.Length >= EntryNameLength)
                        throw new InvalidDataException("Повреждена запись TerrainData.BFI.");
                    nameBuffer.Append((char)value);
                }

                string name = nameBuffer.ToString();
                int length = index.ReadInt32();
                bool isZhf = name.EndsWith(".ZHF", StringComparison.OrdinalIgnoreCase);
                if (name.Length != EntryNameLength || name[TileNameLength] != '/' || length < 7
                    || (!isZhf && !name.EndsWith(".RL2", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("Неподдерживаемая запись TerrainData.BFI.");

                string tileName = name.Substring(0, TileNameLength);
                if (!entries.TryAdd(tileName, new TerrainArchiveEntry(offset, length, isZhf)))
                    throw new InvalidDataException($"Повторяющийся квадрат в TerrainData.BFI: {tileName}.");
                offset += length;
            }

            if (index.BaseStream.Position != index.BaseStream.Length)
                throw new InvalidDataException("После индекса TerrainData.BFI остались лишние данные.");
            ArchiveLength = offset;
        }

        public TerrainArchiveEntry GetEntry(string tileName)
        {
            if (entries.TryGetValue(tileName, out TerrainArchiveEntry entry))
                return entry;
            throw new InvalidDataException($"Квадрат {tileName} отсутствует в TerrainData.BFI.");
        }
    }
}
