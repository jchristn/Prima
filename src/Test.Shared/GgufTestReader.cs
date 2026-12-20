namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    using Prima.Core.Export;

    internal static class GgufTestReader
    {
        internal static List<GgufTensorInfo> ReadTensorInfo(string filePath)
        {
            return ReadTensorInfo(filePath, out _);
        }

        internal static List<GgufTensorInfo> ReadTensorInfo(string filePath, out long dataStart)
        {
            List<GgufTensorInfo> tensors = new List<GgufTensorInfo>();

            using FileStream stream = File.OpenRead(filePath);
            using BinaryReader reader = new BinaryReader(stream);

            reader.ReadUInt32();
            reader.ReadUInt32();
            ulong tensorCount = reader.ReadUInt64();
            ulong metadataCount = reader.ReadUInt64();

            for (ulong index = 0; index < metadataCount; index++)
            {
                SkipGgufString(reader);
                SkipGgufMetadataValue(reader);
            }

            for (ulong index = 0; index < tensorCount; index++)
            {
                string name = ReadGgufString(reader);
                uint dimensionCount = reader.ReadUInt32();
                long[] dimensions = new long[dimensionCount];

                for (int dimensionIndex = 0; dimensionIndex < dimensionCount; dimensionIndex++)
                {
                    dimensions[dimensionIndex] = (long)reader.ReadUInt64();
                }

                GgufConstants.GgmlType type = (GgufConstants.GgmlType)reader.ReadUInt32();
                ulong offset = reader.ReadUInt64();

                tensors.Add(new GgufTensorInfo
                {
                    Name = name,
                    Dimensions = dimensions,
                    Type = type,
                    Offset = offset
                });
            }

            Dictionary<string, object> metadata = ReadMetadata(filePath);
            uint alignment = metadata.TryGetValue("general.alignment", out object? value) ? (uint)value : 32u;
            long infoEnd = reader.BaseStream.Position;
            dataStart = (infoEnd + alignment - 1) / alignment * alignment;
            return tensors;
        }

        internal static Dictionary<string, object> ReadMetadata(string filePath)
        {
            Dictionary<string, object> metadata = new Dictionary<string, object>();

            using FileStream stream = File.OpenRead(filePath);
            using BinaryReader reader = new BinaryReader(stream);

            reader.ReadUInt32();
            reader.ReadUInt32();
            reader.ReadUInt64();
            ulong metadataCount = reader.ReadUInt64();

            for (ulong index = 0; index < metadataCount; index++)
            {
                string key = ReadGgufString(reader);
                object value = ReadGgufMetadataValue(reader);
                metadata[key] = value;
            }

            return metadata;
        }

        private static string ReadGgufString(BinaryReader reader)
        {
            ulong length = reader.ReadUInt64();
            byte[] bytes = reader.ReadBytes((int)length);
            return Encoding.UTF8.GetString(bytes);
        }

        private static void SkipGgufString(BinaryReader reader)
        {
            ulong length = reader.ReadUInt64();
            reader.BaseStream.Position += (long)length;
        }

        private static object ReadGgufMetadataValue(BinaryReader reader)
        {
            GgufConstants.MetadataValueType type = (GgufConstants.MetadataValueType)reader.ReadUInt32();
            if (type == GgufConstants.MetadataValueType.Array)
            {
                GgufConstants.MetadataValueType elementType = (GgufConstants.MetadataValueType)reader.ReadUInt32();
                ulong count = reader.ReadUInt64();
                object[] items = new object[count];
                for (ulong index = 0; index < count; index++)
                {
                    items[index] = ReadGgufScalar(reader, elementType);
                }

                return items;
            }

            return ReadGgufScalar(reader, type);
        }

        private static object ReadGgufScalar(BinaryReader reader, GgufConstants.MetadataValueType type)
        {
            switch (type)
            {
                case GgufConstants.MetadataValueType.Uint8:
                    return reader.ReadByte();
                case GgufConstants.MetadataValueType.Int8:
                    return reader.ReadSByte();
                case GgufConstants.MetadataValueType.Uint16:
                    return reader.ReadUInt16();
                case GgufConstants.MetadataValueType.Int16:
                    return reader.ReadInt16();
                case GgufConstants.MetadataValueType.Uint32:
                    return reader.ReadUInt32();
                case GgufConstants.MetadataValueType.Int32:
                    return reader.ReadInt32();
                case GgufConstants.MetadataValueType.Float32:
                    return reader.ReadSingle();
                case GgufConstants.MetadataValueType.Bool:
                    return reader.ReadByte() != 0;
                case GgufConstants.MetadataValueType.String:
                    return ReadGgufString(reader);
                case GgufConstants.MetadataValueType.Uint64:
                    return reader.ReadUInt64();
                case GgufConstants.MetadataValueType.Int64:
                    return reader.ReadInt64();
                case GgufConstants.MetadataValueType.Float64:
                    return reader.ReadDouble();
                default:
                    throw new NotSupportedException("Unsupported GGUF metadata type: " + type);
            }
        }

        private static void SkipGgufMetadataValue(BinaryReader reader)
        {
            GgufConstants.MetadataValueType type = (GgufConstants.MetadataValueType)reader.ReadUInt32();
            if (type == GgufConstants.MetadataValueType.Array)
            {
                GgufConstants.MetadataValueType elementType = (GgufConstants.MetadataValueType)reader.ReadUInt32();
                ulong count = reader.ReadUInt64();
                for (ulong index = 0; index < count; index++)
                {
                    SkipGgufScalar(reader, elementType);
                }

                return;
            }

            SkipGgufScalar(reader, type);
        }

        private static void SkipGgufScalar(BinaryReader reader, GgufConstants.MetadataValueType type)
        {
            switch (type)
            {
                case GgufConstants.MetadataValueType.Uint8:
                case GgufConstants.MetadataValueType.Int8:
                case GgufConstants.MetadataValueType.Bool:
                    reader.ReadByte();
                    break;
                case GgufConstants.MetadataValueType.Uint16:
                case GgufConstants.MetadataValueType.Int16:
                    reader.ReadUInt16();
                    break;
                case GgufConstants.MetadataValueType.Uint32:
                case GgufConstants.MetadataValueType.Int32:
                case GgufConstants.MetadataValueType.Float32:
                    reader.ReadUInt32();
                    break;
                case GgufConstants.MetadataValueType.Uint64:
                case GgufConstants.MetadataValueType.Int64:
                case GgufConstants.MetadataValueType.Float64:
                    reader.ReadUInt64();
                    break;
                case GgufConstants.MetadataValueType.String:
                    SkipGgufString(reader);
                    break;
                default:
                    throw new NotSupportedException("Unsupported GGUF metadata type: " + type);
            }
        }
    }
}
