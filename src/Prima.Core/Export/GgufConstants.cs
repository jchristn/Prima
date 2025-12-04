namespace Prima.Core.Export
{
    /// <summary>
    /// GGUF file format constants and types.
    /// Based on llama.cpp GGUF specification (version 3).
    /// </summary>
    public static class GgufConstants
    {
        /// <summary>
        /// GGUF magic number: "GGUF" in little-endian.
        /// </summary>
        public const uint Magic = 0x46554747;

        /// <summary>
        /// GGUF format version.
        /// </summary>
        public const uint Version = 3;

        /// <summary>
        /// GGML data types for tensor storage.
        /// </summary>
        public enum GgmlType : uint
        {
            F32 = 0,
            F16 = 1,
            Q4_0 = 2,
            Q4_1 = 3,
            Q5_0 = 6,
            Q5_1 = 7,
            Q8_0 = 8,
            Q8_1 = 9,
            Q2_K = 10,
            Q3_K = 11,
            Q4_K = 12,
            Q5_K = 13,
            Q6_K = 14,
            Q8_K = 15,
            I8 = 16,
            I16 = 17,
            I32 = 18,
            I64 = 19,
            F64 = 20,
            BF16 = 21
        }

        /// <summary>
        /// GGUF metadata value types.
        /// </summary>
        public enum MetadataValueType : uint
        {
            Uint8 = 0,
            Int8 = 1,
            Uint16 = 2,
            Int16 = 3,
            Uint32 = 4,
            Int32 = 5,
            Float32 = 6,
            Bool = 7,
            String = 8,
            Array = 9,
            Uint64 = 10,
            Int64 = 11,
            Float64 = 12
        }

        /// <summary>
        /// Gets the byte size per element for a given GGML type.
        /// For quantized types, returns the average bytes per element.
        /// </summary>
        public static float GetBytesPerElement(GgmlType type)
        {
            return type switch
            {
                GgmlType.F32 => 4.0f,
                GgmlType.F16 => 2.0f,
                GgmlType.Q8_0 => 36.0f / 32.0f, // 36 bytes per 32 elements
                GgmlType.Q4_0 => 18.0f / 32.0f, // 18 bytes per 32 elements
                GgmlType.Q4_1 => 20.0f / 32.0f,
                GgmlType.Q5_0 => 22.0f / 32.0f,
                GgmlType.Q5_1 => 24.0f / 32.0f,
                _ => 4.0f // Default to F32
            };
        }

        /// <summary>
        /// Gets the block size for quantized types.
        /// </summary>
        public static int GetBlockSize(GgmlType type)
        {
            return type switch
            {
                GgmlType.Q8_0 => 32,
                GgmlType.Q4_0 => 32,
                GgmlType.Q4_1 => 32,
                GgmlType.Q5_0 => 32,
                GgmlType.Q5_1 => 32,
                _ => 1
            };
        }
    }
}
