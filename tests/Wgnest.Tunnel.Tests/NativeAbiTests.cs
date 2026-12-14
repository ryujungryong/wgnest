using System.Runtime.InteropServices;
using Wgnest.Tunnel.Native;
using Xunit;

namespace Wgnest.Tunnel.Tests;

public sealed class NativeAbiTests
{
    [Fact]
    public void AssertsDocumentedStructSizesAndOffsets()
    {
        WireGuardNativeAbi.Verify();

        Assert.Equal(IntPtr.Size, Marshal.SizeOf<WireGuardAdapterHandle>());
        Assert.Equal(IntPtr.Size, Marshal.SizeOf<WintunAdapterHandle>());
        Assert.Equal(IntPtr.Size, Marshal.SizeOf<WintunSessionHandle>());
        Assert.Equal(16, Marshal.SizeOf<WireGuardAddress>());
        Assert.Equal(28, Marshal.SizeOf<SockaddrInet>());
        Assert.Equal(24, Marshal.SizeOf<WireGuardAllowedIp>());
        Assert.Equal(136, Marshal.SizeOf<WireGuardPeer>());
        Assert.Equal(80, Marshal.SizeOf<WireGuardInterface>());

        Assert.Equal(72, Marshal.OffsetOf<WireGuardPeer>(
            nameof(WireGuardPeer.PersistentKeepalive)).ToInt32());
        Assert.Equal(76, Marshal.OffsetOf<WireGuardPeer>(
            nameof(WireGuardPeer.Endpoint)).ToInt32());
        Assert.Equal(104, Marshal.OffsetOf<WireGuardPeer>(
            nameof(WireGuardPeer.TxBytes)).ToInt32());
        Assert.Equal(20, Marshal.OffsetOf<WireGuardAllowedIp>(
            nameof(WireGuardAllowedIp.Flags)).ToInt32());
        Assert.Equal(72, Marshal.OffsetOf<WireGuardInterface>(
            nameof(WireGuardInterface.PeersCount)).ToInt32());
    }

    [Fact]
    public void MissingBinaryMessageNamesFilesAndExpectedPaths()
    {
        var exception = new NativeBinariesMissingException(
            ["wintun.dll", "wireguard.dll"],
            [
                @"C:\app\wintun.dll",
                @"C:\app\x64\wintun.dll",
                @"C:\app\wireguard.dll",
                @"C:\app\x64\wireguard.dll"
            ]);

        Assert.Contains("Native binaries not installed", exception.Message);
        Assert.Contains("wintun.dll", exception.Message);
        Assert.Contains(@"C:\app\x64\wireguard.dll", exception.Message);
    }

    [Fact]
    public void BadImageLibraryLoadThrowsTypedNativeFailure()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            $"wgnest-bad-image-{Guid.NewGuid():N}.dll");
        File.WriteAllText(path, "This is not a PE image.");

        try
        {
            var exception = Assert.Throws<NativeOperationException>(
                () => NativeLibraryResolver.LoadNativeLibrary(
                    path,
                    NativeDependencyPaths.WireGuardFileName));

            Assert.Equal("NativeLibrary.Load", exception.Operation);
            Assert.Equal(
                NativeDependencyPaths.WireGuardFileName,
                exception.NativeLibrary);
            Assert.True(exception.IsHResult);
            Assert.NotEqual(0, exception.ErrorCode);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
