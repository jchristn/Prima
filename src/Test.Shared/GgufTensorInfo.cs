namespace Test.Shared
{
    using Prima.Core.Export;

    internal sealed class GgufTensorInfo
    {
        internal string Name { get; set; } = string.Empty;

        internal long[] Dimensions { get; set; } = System.Array.Empty<long>();

        internal GgufConstants.GgmlType Type { get; set; }

        internal ulong Offset { get; set; }
    }
}
