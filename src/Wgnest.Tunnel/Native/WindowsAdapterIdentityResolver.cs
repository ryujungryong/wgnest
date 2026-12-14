using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Wgnest.Tunnel.Native;

internal sealed partial class WindowsAdapterIdentityResolver
    : IAdapterIdentityResolver
{
    private const string IpHelperLibrary = "iphlpapi.dll";

    public (ulong Luid, uint Index) Resolve(string adapterAlias)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(adapterAlias);

        var status = ConvertInterfaceAliasToLuid(adapterAlias, out var luid);
        if (status != 0)
        {
            throw Failure(nameof(ConvertInterfaceAliasToLuid), status, adapterAlias);
        }

        if (luid == 0)
        {
            throw new InvalidOperationException(
                $"ConvertInterfaceAliasToLuid returned a zero LUID for adapter " +
                $"'{adapterAlias}'.");
        }

        status = ConvertInterfaceLuidToIndex(ref luid, out var index);
        if (status != 0)
        {
            throw Failure(nameof(ConvertInterfaceLuidToIndex), status, adapterAlias);
        }

        if (index == 0)
        {
            throw new InvalidOperationException(
                $"ConvertInterfaceLuidToIndex returned a zero index for adapter " +
                $"'{adapterAlias}'.");
        }

        return (luid, index);
    }

    private static NativeOperationException Failure(
        string operation,
        uint status,
        string adapterAlias)
        => new(
            operation,
            unchecked((int)status),
            IpHelperLibrary,
            new InvalidOperationException(
                $"Adapter alias '{adapterAlias}' could not be resolved."),
            isHResult: false);

    [LibraryImport(
        IpHelperLibrary,
        EntryPoint = "ConvertInterfaceAliasToLuid",
        SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint ConvertInterfaceAliasToLuid(
        string interfaceAlias,
        out ulong interfaceLuid);

    [LibraryImport(
        IpHelperLibrary,
        EntryPoint = "ConvertInterfaceLuidToIndex",
        SetLastError = true)]
    private static partial uint ConvertInterfaceLuidToIndex(
        ref ulong interfaceLuid,
        out uint interfaceIndex);
}
