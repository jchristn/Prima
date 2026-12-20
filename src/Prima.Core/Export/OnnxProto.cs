namespace Prima.Core.Export
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    /// <summary>
    /// Minimal Protocol Buffers wire-format encoder and decoder for the subset of the ONNX schema
    /// (onnx/onnx.proto, IR version 7-10) that Prima's exporter writes.
    /// Field numbers below are taken from the official onnx.proto and must not be changed.
    /// </summary>
    public static class OnnxProto
    {
        /// <summary>ONNX TensorProto.DataType.FLOAT.</summary>
        public const int DataTypeFloat = 1;

        /// <summary>ONNX TensorProto.DataType.INT64.</summary>
        public const int DataTypeInt64 = 7;

        // ModelProto
        internal const int ModelIrVersion = 1;
        internal const int ModelProducerName = 2;
        internal const int ModelProducerVersion = 3;
        internal const int ModelDomain = 4;
        internal const int ModelModelVersion = 5;
        internal const int ModelDocString = 6;
        internal const int ModelGraph = 7;
        internal const int ModelOpsetImport = 8;
        internal const int ModelMetadataProps = 14;

        // OperatorSetIdProto
        internal const int OpsetDomain = 1;
        internal const int OpsetVersion = 2;

        // StringStringEntryProto
        internal const int EntryKey = 1;
        internal const int EntryValue = 2;

        // GraphProto
        internal const int GraphNode = 1;
        internal const int GraphName = 2;
        internal const int GraphInitializer = 5;
        internal const int GraphDocString = 10;
        internal const int GraphInput = 11;
        internal const int GraphOutput = 12;

        // NodeProto
        internal const int NodeInput = 1;
        internal const int NodeOutput = 2;
        internal const int NodeName = 3;
        internal const int NodeOpType = 4;
        internal const int NodeAttribute = 5;

        // AttributeProto
        internal const int AttrName = 1;
        internal const int AttrF = 2;
        internal const int AttrI = 3;
        internal const int AttrInts = 8;
        internal const int AttrType = 20;
        internal const int AttrTypeFloat = 1;
        internal const int AttrTypeInt = 2;
        internal const int AttrTypeInts = 7;

        // TensorProto
        internal const int TensorDims = 1;
        internal const int TensorDataType = 2;
        internal const int TensorName = 8;
        internal const int TensorRawData = 9;

        // ValueInfoProto / TypeProto / TensorShapeProto
        internal const int ValueInfoName = 1;
        internal const int ValueInfoType = 2;
        internal const int TypeTensorType = 1;
        internal const int TensorTypeElemType = 1;
        internal const int TensorTypeShape = 2;
        internal const int ShapeDim = 1;
        internal const int DimValue = 1;
        internal const int DimParam = 2;

        /// <summary>
        /// Builds a protobuf message by appending fields.
        /// </summary>
        public sealed class Message
        {
            private readonly MemoryStream _buffer = new MemoryStream();

            /// <summary>Gets the encoded length in bytes.</summary>
            public long Length => _buffer.Length;

            /// <summary>Writes a varint (int32/int64/enum/bool) field.</summary>
            public Message Varint(int field, long value)
            {
                WriteTag(field, 0);
                WriteRawVarint((ulong)value);
                return this;
            }

            /// <summary>Writes a 32-bit float field.</summary>
            public Message Float(int field, float value)
            {
                WriteTag(field, 5);
                Span<byte> bytes = stackalloc byte[4];
                BitConverter.TryWriteBytes(bytes, value);
                if (!BitConverter.IsLittleEndian)
                {
                    bytes.Reverse();
                }

                _buffer.Write(bytes);
                return this;
            }

            /// <summary>Writes a UTF-8 string field.</summary>
            public Message String(int field, string value)
            {
                return Bytes(field, Encoding.UTF8.GetBytes(value));
            }

            /// <summary>Writes a length-delimited bytes field.</summary>
            public Message Bytes(int field, ReadOnlySpan<byte> value)
            {
                WriteTag(field, 2);
                WriteRawVarint((ulong)value.Length);
                _buffer.Write(value);
                return this;
            }

            /// <summary>Writes an embedded message field.</summary>
            public Message Embedded(int field, Message message)
            {
                WriteTag(field, 2);
                WriteRawVarint((ulong)message._buffer.Length);
                message._buffer.Position = 0;
                message._buffer.CopyTo(_buffer);
                return this;
            }

            /// <summary>Writes a packed repeated varint field.</summary>
            public Message PackedVarints(int field, IEnumerable<long> values)
            {
                Message packed = new Message();
                foreach (long value in values)
                {
                    packed.WriteRawVarint((ulong)value);
                }

                return Bytes(field, packed._buffer.ToArray());
            }

            /// <summary>Copies the encoded message to a stream.</summary>
            public void WriteTo(Stream stream)
            {
                _buffer.Position = 0;
                _buffer.CopyTo(stream);
            }

            /// <summary>Returns the encoded message bytes.</summary>
            public byte[] ToArray() => _buffer.ToArray();

            private void WriteTag(int field, int wireType)
            {
                WriteRawVarint((ulong)((field << 3) | wireType));
            }

            private void WriteRawVarint(ulong value)
            {
                while (value >= 0x80)
                {
                    _buffer.WriteByte((byte)(value | 0x80));
                    value >>= 7;
                }

                _buffer.WriteByte((byte)value);
            }
        }

        /// <summary>
        /// A decoded protobuf field (wire types 0, 1, 2 and 5 only).
        /// </summary>
        public readonly struct Field
        {
            /// <summary>Initializes a new field.</summary>
            public Field(int number, int wireType, ulong scalar, ReadOnlyMemory<byte> payload)
            {
                Number = number;
                WireType = wireType;
                Scalar = scalar;
                Payload = payload;
            }

            /// <summary>Gets the field number.</summary>
            public int Number { get; }

            /// <summary>Gets the wire type.</summary>
            public int WireType { get; }

            /// <summary>Gets the scalar value for varint and fixed-width fields.</summary>
            public ulong Scalar { get; }

            /// <summary>Gets the payload for length-delimited fields.</summary>
            public ReadOnlyMemory<byte> Payload { get; }

            /// <summary>Decodes the payload as UTF-8.</summary>
            public string AsString() => Encoding.UTF8.GetString(Payload.Span);
        }

        /// <summary>
        /// Decodes the top-level fields of a protobuf message. Throws <see cref="InvalidDataException"/>
        /// if the bytes are not well-formed protobuf.
        /// </summary>
        public static List<Field> Parse(ReadOnlyMemory<byte> data)
        {
            List<Field> fields = new List<Field>();
            ReadOnlySpan<byte> span = data.Span;
            int position = 0;

            while (position < span.Length)
            {
                ulong tag = ReadVarint(span, ref position);
                int number = (int)(tag >> 3);
                int wireType = (int)(tag & 7);
                if (number <= 0)
                {
                    throw new InvalidDataException("Invalid protobuf field number.");
                }

                switch (wireType)
                {
                    case 0:
                        fields.Add(new Field(number, wireType, ReadVarint(span, ref position), ReadOnlyMemory<byte>.Empty));
                        break;
                    case 1:
                        EnsureAvailable(span, position, 8);
                        fields.Add(new Field(number, wireType, BitConverter.ToUInt64(span.Slice(position, 8)), ReadOnlyMemory<byte>.Empty));
                        position += 8;
                        break;
                    case 2:
                        ulong length = ReadVarint(span, ref position);
                        if (length > (ulong)(span.Length - position))
                        {
                            throw new InvalidDataException("Truncated protobuf length-delimited field.");
                        }

                        fields.Add(new Field(number, wireType, length, data.Slice(position, (int)length)));
                        position += (int)length;
                        break;
                    case 5:
                        EnsureAvailable(span, position, 4);
                        fields.Add(new Field(number, wireType, BitConverter.ToUInt32(span.Slice(position, 4)), ReadOnlyMemory<byte>.Empty));
                        position += 4;
                        break;
                    default:
                        throw new InvalidDataException("Unsupported protobuf wire type " + wireType + ".");
                }
            }

            return fields;
        }

        /// <summary>Decodes a packed repeated varint payload.</summary>
        public static List<long> ParsePackedVarints(ReadOnlyMemory<byte> payload)
        {
            List<long> values = new List<long>();
            ReadOnlySpan<byte> span = payload.Span;
            int position = 0;
            while (position < span.Length)
            {
                values.Add((long)ReadVarint(span, ref position));
            }

            return values;
        }

        private static void EnsureAvailable(ReadOnlySpan<byte> span, int position, int count)
        {
            if (span.Length - position < count)
            {
                throw new InvalidDataException("Truncated protobuf field.");
            }
        }

        private static ulong ReadVarint(ReadOnlySpan<byte> span, ref int position)
        {
            ulong result = 0;
            for (int shift = 0; shift < 64; shift += 7)
            {
                if (position >= span.Length)
                {
                    throw new InvalidDataException("Truncated protobuf varint.");
                }

                byte b = span[position++];
                result |= (ulong)(b & 0x7F) << shift;
                if ((b & 0x80) == 0)
                {
                    return result;
                }
            }

            throw new InvalidDataException("Malformed protobuf varint.");
        }
    }
}
