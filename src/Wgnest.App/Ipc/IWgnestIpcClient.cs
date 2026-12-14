using Wgnest.Contracts;

namespace Wgnest.App.Ipc;

public interface IWgnestIpcClient : IVpnController, IServiceController, IAsyncDisposable
{
}
