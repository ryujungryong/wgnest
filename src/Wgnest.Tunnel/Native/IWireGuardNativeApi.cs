namespace Wgnest.Tunnel.Native;

public interface IWireGuardNativeApi
{
    void EnsureNativeDependencies();

    WireGuardAdapterHandle CreateAdapter(string name, Guid? requestedGuid);

    WireGuardAdapterHandle OpenAdapter(string name);

    void CloseAdapter(WireGuardAdapterHandle adapter);

    void SetConfiguration(
        WireGuardAdapterHandle adapter,
        WireGuardNativeConfiguration configuration);

    void SetAdapterState(
        WireGuardAdapterHandle adapter,
        WireGuardAdapterState state);

    WireGuardAdapterState GetAdapterState(WireGuardAdapterHandle adapter);

    void SetAdapterLogging(
        WireGuardAdapterHandle adapter,
        WireGuardAdapterLogState logState);
}
