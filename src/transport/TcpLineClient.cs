using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace DreadDelusionCompanion.Transport;

public sealed class TcpLineClient : IDisposable
{
    private const int MaxIncomingLine = 8192;
    private const int MaxOutgoingQueue = 256;

    // State snapshots are delivered at most 30 times per second. Changes that happen
    // inside the window are coalesced: only the latest snapshot is sent when it expires.
    private static readonly TimeSpan StateInterval = TimeSpan.FromMilliseconds(1000.0 / 30.0);

    private readonly int _port;
    private readonly string _token;
    private readonly Action<string> _incoming;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _signal = new(0, 1);
    private CancellationTokenSource? _cts;
    private System.Threading.Tasks.Task? _worker;
    private string? _latest;
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _outgoing = new();

    public TcpLineClient(int port, string token, Action<string> incoming)
    {
        if (port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        if (string.IsNullOrEmpty(token) || token.Contains('\n') || token.Contains('\r')) throw new ArgumentException("Token is required and must be one line.", nameof(token));
        _port = port; _token = token; _incoming = incoming ?? throw new ArgumentNullException(nameof(incoming));
    }

    public void Start() { lock (_gate) { if (_worker != null) return; _cts = new(); _worker = System.Threading.Tasks.Task.Run(() => RunAsync(_cts.Token)); } }

    public void Publish(string line)
    {
        if (string.IsNullOrEmpty(line) || line.Contains('\n') || line.Contains('\r')) throw new ArgumentException("Message must be one non-empty line.", nameof(line));
        lock (_gate) _latest = line;
        Signal();
    }

    public void Send(string line)
    {
        if (string.IsNullOrEmpty(line) || line.Contains('\n') || line.Contains('\r')) throw new ArgumentException("Message must be one non-empty line.", nameof(line));
        lock (_gate) { if (_outgoing.Count < MaxOutgoingQueue) _outgoing.Enqueue(line); }
        Signal();
    }

    // Coalescing wake-up: the writer only needs to know that something changed, not how often.
    private void Signal()
    {
        if (_signal.CurrentCount != 0) return;
        try { _signal.Release(); } catch (SemaphoreFullException) { }
    }

    private async System.Threading.Tasks.Task RunAsync(CancellationToken ct)
    {
        var delay = TimeSpan.FromMilliseconds(250);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, _port, ct).ConfigureAwait(false);
                using var stream = client.GetStream();
                using var writer = new StreamWriter(stream, new UTF8Encoding(false)) { NewLine = "\n", AutoFlush = true };
                await writer.WriteLineAsync(_token).ConfigureAwait(false);
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var reader = ReadLoopAsync(stream, linked.Token);
                var writerTask = WriteLoopAsync(writer, linked.Token);
                await System.Threading.Tasks.Task.WhenAny(reader, writerTask).ConfigureAwait(false);
                linked.Cancel();
                client.Close();
                try { await System.Threading.Tasks.Task.WhenAll(reader, writerTask).WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false); } catch { }
                delay = TimeSpan.FromMilliseconds(250);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch { try { await System.Threading.Tasks.Task.Delay(delay, ct).ConfigureAwait(false); } catch (OperationCanceledException) { break; } delay = TimeSpan.FromMilliseconds(Math.Min(delay.TotalMilliseconds * 2, 5000)); }
        }
    }

    // Incoming lines are read with a blocking read, so the connection costs nothing while idle.
    private async System.Threading.Tasks.Task ReadLoopAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[1024];
        var incoming = new System.Collections.Generic.List<byte>();
        bool oversized = false;
        while (!ct.IsCancellationRequested)
        {
            int count = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false);
            if (count == 0) break;
            for (int i = 0; i < count; i++)
            {
                byte b = buffer[i];
                if (b == 10)
                {
                    if (!oversized && incoming.Count > 0)
                    {
                        try
                        {
                            if (incoming[incoming.Count - 1] == 13) incoming.RemoveAt(incoming.Count - 1);
                            string line = new UTF8Encoding(false, true).GetString(incoming.ToArray());
                            if (line.Length > 0) _incoming(line);
                        }
                        catch (DecoderFallbackException) { }
                    }
                    incoming.Clear();
                    oversized = false;
                }
                else if (!oversized)
                {
                    if (incoming.Count >= MaxIncomingLine) { incoming.Clear(); oversized = true; }
                    else incoming.Add(b);
                }
            }
        }
    }

    // Outgoing lines are written only when there is something to write: command results
    // immediately, state snapshots on change and no faster than StateInterval.
    private async System.Threading.Tasks.Task WriteLoopAsync(StreamWriter writer, CancellationToken ct)
    {
        string? sent = null;
        long lastStateTicks = 0;
        while (!ct.IsCancellationRequested)
        {
            while (_outgoing.TryDequeue(out var response)) await writer.WriteLineAsync(response).ConfigureAwait(false);
            string? pending; lock (_gate) pending = _latest;
            if (pending != null && pending != sent)
            {
                if (lastStateTicks != 0)
                {
                    var elapsed = TimeSpan.FromSeconds((double)(Stopwatch.GetTimestamp() - lastStateTicks) / Stopwatch.Frequency);
                    var remaining = StateInterval - elapsed;
                    if (remaining > TimeSpan.Zero) await System.Threading.Tasks.Task.Delay(remaining, ct).ConfigureAwait(false);
                }
                await writer.WriteLineAsync(pending).ConfigureAwait(false);
                sent = pending;
                lastStateTicks = Stopwatch.GetTimestamp();
            }
            else
            {
                await _signal.WaitAsync(ct).ConfigureAwait(false);
            }
        }
    }

    public void Dispose() { lock (_gate) _cts?.Cancel(); try { _worker?.Wait(1000); } catch { } _cts?.Dispose(); }
}
