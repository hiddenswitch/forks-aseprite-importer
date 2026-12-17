using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace UnityEditor.U2D.Aseprite
{
    /// <summary>Aseprite 0x2022. All coordinates are integer pixels, Y down.</summary>
    public sealed class SliceChunk : BaseChunk
    {
        /// <inheritdoc />
        public override ChunkTypes chunkType => ChunkTypes.Slice;
        /// <summary>Original UTF-8 slice name.</summary>
        public string name { get; private set; }
        /// <summary>Keys in file order. A key applies until replaced.</summary>
        public IReadOnlyList<Key> keys { get; private set; }

        /// <summary>Center and pivot are relative to the upper left of bounds.</summary>
        public readonly struct Key
        {
            public readonly uint frame;
            public readonly RectInt bounds;
            public readonly RectInt? center;
            public readonly Vector2Int? pivot;

            internal Key(RectInt area)
            {
                frame = 0;
                bounds = area;
                center = null;
                pivot = null;
            }

            internal Key(BinaryReader reader, uint flags)
            {
                frame = reader.ReadUInt32();
                bounds = ReadRect(reader);
                center = (flags & 1) != 0 ? ReadRect(reader) : (RectInt?)null;
                pivot = (flags & 2) != 0 ? new Vector2Int(reader.ReadInt32(), reader.ReadInt32()) : (Vector2Int?)null;
            }

            static RectInt ReadRect(BinaryReader r) => new RectInt(r.ReadInt32(), r.ReadInt32(),
                checked((int)r.ReadUInt32()), checked((int)r.ReadUInt32()));
        }

        internal SliceChunk(uint chunkSize) : base(chunkSize) { }

        protected override void InternalRead(BinaryReader reader)
        {
            var count = reader.ReadUInt32();
            var flags = reader.ReadUInt32();
            reader.ReadUInt32(); // Reserved
            name = AsepriteUtilities.ReadString(reader);
            var stride = 20 + ((flags & 1) != 0 ? 16 : 0) + ((flags & 2) != 0 ? 8 : 0);
            if (count > (reader.BaseStream.Length - reader.BaseStream.Position) / stride)
                throw new InvalidDataException("Truncated slice keys.");
            var data = new Key[count];
            for (var i = 0; i < data.Length; ++i)
            {
                data[i] = new Key(reader, flags);
                if (i > 0 && data[i].frame < data[i - 1].frame)
                    throw new InvalidDataException("Slice frames must be ordered.");
            }
            keys = Array.AsReadOnly(data);
        }
    }
}
