using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using Wgnest.Tunnel.Native;

namespace Wgnest.Tunnel;

public static class WireGuardAllowedIpParser
{
    public const ushort AddressFamilyInet = (ushort)AddressFamily.InterNetwork;
    public const ushort AddressFamilyInet6 = (ushort)AddressFamily.InterNetworkV6;

    public static WireGuardAllowedIp Parse(
        string value,
        string fieldName = "AllowedIPs")
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new WireGuardConfigurationException(
                $"{fieldName} must not be empty.",
                fieldName);
        }

        var text = value.Trim();
        var slash = text.LastIndexOf('/');
        var addressText = slash < 0 ? text : text[..slash];
        var prefixText = slash < 0 ? null : text[(slash + 1)..];

        if (!IPAddress.TryParse(addressText.Trim(), out var address))
        {
            throw new WireGuardConfigurationException(
                $"{fieldName} contains an invalid IP address: '{addressText}'.",
                fieldName);
        }

        var maxPrefix = address.AddressFamily switch
        {
            AddressFamily.InterNetwork => 32,
            AddressFamily.InterNetworkV6 => 128,
            _ => throw new WireGuardConfigurationException(
                $"{fieldName} uses unsupported address family " +
                $"{address.AddressFamily}.",
                fieldName)
        };

        var prefix = maxPrefix;
        if (prefixText is not null &&
            (!int.TryParse(prefixText.Trim(), out prefix) ||
             prefix < 0 ||
             prefix > maxPrefix))
        {
            throw new WireGuardConfigurationException(
                $"{fieldName} CIDR prefix must be between 0 and {maxPrefix}.",
                fieldName);
        }

        var allowedIp = new WireGuardAllowedIp
        {
            AddressFamily = address.AddressFamily == AddressFamily.InterNetwork
                ? AddressFamilyInet
                : AddressFamilyInet6,
            Cidr = (byte)prefix,
            Flags = WireGuardAllowedIpFlags.None
        };

        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            allowedIp.Address.V4 = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        }
        else
        {
            unsafe
            {
                for (var index = 0; index < bytes.Length; index++)
                {
                    allowedIp.Address.V6[index] = bytes[index];
                }
            }
        }

        return allowedIp;
    }

    public static unsafe byte[] GetAddressBytes(WireGuardAllowedIp value)
    {
        var length = value.AddressFamily switch
        {
            AddressFamilyInet => 4,
            AddressFamilyInet6 => 16,
            _ => throw new ArgumentOutOfRangeException(
                nameof(value),
                value.AddressFamily,
                "Unknown WireGuard address family.")
        };

        var bytes = new byte[length];
        if (length == 4)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(
                bytes,
                value.Address.V4);
        }
        else
        {
            for (var index = 0; index < bytes.Length; index++)
            {
                bytes[index] = value.Address.V6[index];
            }
        }

        return bytes;
    }
}
