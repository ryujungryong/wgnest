using System.Globalization;
using System.Net;

namespace Wgnest.Network.Routing;

/// <summary>
/// Versioned REG_MULTI_SZ line format:
/// v2|state|destination|mask|prefixLength|nextHop|interfaceLuid|interfaceIndex|metric
/// Legacy v1 lines are read as Pending because they carry no creation confirmation.
/// </summary>
public static class RouteRecordCodec
{
    private const string Version1 = "v1";
    private const string Version2 = "v2";
    private const string PendingToken = "pending";
    private const string CreatedToken = "created";

    public static string Format(RouteRecord record)
    {
        var entry = record.Entry;
        entry.Validate();

        return string.Join(
            '|',
            Version2,
            StateToken(record.State),
            entry.Destination,
            entry.Mask,
            entry.PrefixLength.ToString(CultureInfo.InvariantCulture),
            entry.NextHop,
            entry.InterfaceLuid.ToString(CultureInfo.InvariantCulture),
            entry.InterfaceIndex.ToString(CultureInfo.InvariantCulture),
            entry.Metric.ToString(CultureInfo.InvariantCulture));
    }

    public static bool TryParse(string value, out RouteRecord? record)
    {
        record = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var fields = value.Split('|');
        if (fields.Length == 8 &&
            string.Equals(fields[0], Version1, StringComparison.Ordinal))
        {
            if (!TryParseEntry(fields, offset: 1, out var legacyEntry))
            {
                return false;
            }

            record = new RouteRecord(legacyEntry!, RouteRecordState.Pending);
            return true;
        }

        if (fields.Length != 9 ||
            !string.Equals(fields[0], Version2, StringComparison.Ordinal) ||
            !TryParseState(fields[1], out var state) ||
            !TryParseEntry(fields, offset: 2, out var entry))
        {
            return false;
        }

        record = new RouteRecord(entry!, state);
        return true;
    }

    private static bool TryParseEntry(string[] fields, int offset, out RouteEntry? entry)
    {
        entry = null;

        if (!IPAddress.TryParse(fields[offset], out var destination) ||
            destination.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork ||
            !IPAddress.TryParse(fields[offset + 1], out var mask) ||
            !IPAddress.TryParse(fields[offset + 3], out var nextHop) ||
            nextHop.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork ||
            !int.TryParse(
                fields[offset + 2],
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var prefixLength) ||
            !ulong.TryParse(
                fields[offset + 4],
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var interfaceLuid) ||
            !uint.TryParse(
                fields[offset + 5],
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var interfaceIndex) ||
            !uint.TryParse(
                fields[offset + 6],
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var metric))
        {
            return false;
        }

        if (prefixLength is < 0 or > 32 ||
            !mask.Equals(Ipv4Mask.FromPrefixLength(prefixLength)) ||
            interfaceLuid == 0)
        {
            return false;
        }

        entry = new RouteEntry(
            destination,
            prefixLength,
            nextHop,
            interfaceLuid,
            interfaceIndex,
            metric);
        return true;
    }

    private static string StateToken(RouteRecordState state)
        => state switch
        {
            RouteRecordState.Pending => PendingToken,
            RouteRecordState.Created => CreatedToken,
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown route record state.")
        };

    private static bool TryParseState(string value, out RouteRecordState state)
    {
        if (string.Equals(value, PendingToken, StringComparison.OrdinalIgnoreCase))
        {
            state = RouteRecordState.Pending;
            return true;
        }

        if (string.Equals(value, CreatedToken, StringComparison.OrdinalIgnoreCase))
        {
            state = RouteRecordState.Created;
            return true;
        }

        state = default;
        return false;
    }
}
