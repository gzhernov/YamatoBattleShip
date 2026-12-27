using System;
using System.IO;
using System.IO.Compression;

namespace BattleShip.Navigation
{
    internal static class TerrainTileDecoder
    {
        public const int SampleCount = 601;

        public static byte[] Decode(byte[] data, bool isZhf)
        {
            const int outputSize = SampleCount * SampleCount;
            if (data.Length < 7 || Int32(data) != outputSize)
                throw new InvalidDataException("Неверный размер квадрата SH4.");
            byte[] tile = new byte[outputSize];
            if (isZhf)
            {
                if (data.Length < 11 || (data[4] & 15) != 8 || (data[5] & 32) != 0
                    || ((data[4] << 8) | data[5]) % 31 != 0)
                    throw new InvalidDataException("Неверный заголовок ZHF.");
                using (var input = new MemoryStream(data, 6, data.Length - 10, false))
                using (var reader = new DeflateStream(input, CompressionMode.Decompress))
                {
                    ReadFully(reader, tile);
                    if (reader.ReadByte() >= 0)
                        throw new InvalidDataException("Лишние данные в квадрате ZHF.");
                }
                return tile;
            }

            int inputOffset = 4;
            int outputOffset = 0;
            while (inputOffset + 2 < data.Length)
            {
                int run = (short)(data[inputOffset] | data[inputOffset + 1] << 8);
                inputOffset += 2;
                int length = Math.Abs(run);
                if (length == 0 || length > tile.Length - outputOffset)
                    throw new InvalidDataException("Повреждена серия RL2.");
                if (run > 0)
                {
                    byte value = data[inputOffset++];
                    if (value != 0)
                        for (int i = outputOffset; i < outputOffset + length; i++)
                            tile[i] = value;
                }
                else
                {
                    if (length > data.Length - inputOffset)
                        throw new InvalidDataException("Обрезана серия RL2.");
                    Buffer.BlockCopy(data, inputOffset, tile, outputOffset, length);
                    inputOffset += length;
                }
                outputOffset += length;
            }
            if (inputOffset != data.Length || outputOffset != tile.Length)
                throw new InvalidDataException("Повреждён квадрат RL2.");
            return tile;
        }

        private static int Int32(byte[] bytes) => bytes[0] | bytes[1] << 8 | bytes[2] << 16 | bytes[3] << 24;

        private static void ReadFully(Stream stream, byte[] tile)
        {
            for (int offset = 0; offset < tile.Length;)
            {
                int count = stream.Read(tile, offset, tile.Length - offset);
                if (count == 0)
                    throw new EndOfStreamException("Данные квадрата ZHF обрываются раньше ожидаемого.");
                offset += count;
            }
        }
    }
}
