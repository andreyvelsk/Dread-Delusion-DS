using DreadDelusionCompanion.Domain;
using DreadDelusionCompanion.Protocol;
using DreadDelusionCompanion.Transport;

namespace DreadDelusionCompanion.Application;

internal sealed class CompanionRuntime
{
    private readonly TcpLineClient _transport;
    private ResourceSnapshot? _last;
    private long _sequence;
    public CompanionRuntime(TcpLineClient transport) { _transport = transport; Publish(new ResourceSnapshot(false, null, null, null)); }
    public void Publish(ResourceSnapshot snapshot)
    {
        if (snapshot == _last) return;
        _last = snapshot;
        _transport.Publish(StateSerializer.Serialize(snapshot, ++_sequence));
    }
}
