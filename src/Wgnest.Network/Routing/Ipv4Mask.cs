using System.Net;

namespace Wgnest.Network.Routing;

public static class Ipv4Mask
{
    public static IPAddress FromPrefixLength(int prefixLength)
    {
        if (prefixLength is < 0 or > 32)
        {
            throw new ArgumentOutOfRangeException(
                nameof(prefixLength),
                prefixLength,
                "An IPv4 prefix length must be between 0 and 32.");
        }

        var value = prefixLength == 0
            ? 0u
            : uint.MaxValue << (32 - prefixLength);

        Span<byte> bytes = stackalloc byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return new IPAddress(bytes);
    }
}
