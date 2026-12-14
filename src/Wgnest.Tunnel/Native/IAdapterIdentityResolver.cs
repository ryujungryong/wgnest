namespace Wgnest.Tunnel.Native;

internal interface IAdapterIdentityResolver
{
    (ulong Luid, uint Index) Resolve(string adapterAlias);
}
