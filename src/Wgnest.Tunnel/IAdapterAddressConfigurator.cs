namespace Wgnest.Tunnel;

public interface IAdapterAddressConfigurator
{
    Task ApplyAsync(
        string adapterName,
        IReadOnlyList<string> addresses,
        CancellationToken cancellationToken = default);
}
