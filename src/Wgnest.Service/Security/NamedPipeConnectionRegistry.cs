using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.IO.Pipes;

namespace Wgnest.Service.Security;

public sealed class NamedPipeConnectionRegistry
{
    private readonly ConcurrentDictionary<string, NamedPipeServerStream> _pipes =
        new(StringComparer.Ordinal);

    internal void Register(string connectionId, NamedPipeServerStream pipe)
        => _pipes[connectionId] = pipe;

    internal void Unregister(string connectionId)
        => _pipes.TryRemove(connectionId, out _);

    public bool TryGet(
        string connectionId,
        [NotNullWhen(true)] out NamedPipeServerStream? pipe)
        => _pipes.TryGetValue(connectionId, out pipe);
}
