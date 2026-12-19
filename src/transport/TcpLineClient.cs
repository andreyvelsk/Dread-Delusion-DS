using System.Net;
using System.Net.Sockets;
using System.Text;

namespace DreadDelusionCompanion.Transport;

public sealed class TcpLineClient : IDisposable
{
    private readonly int _port;
    private readonly string _token;
    private readonly Action<string> _incoming;
    private readonly object _gate = new();
    private CancellationTokenSource? _cts;
    private System.Threading.Tasks.Task? _worker;
    private string? _latest;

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
                string? sent = null;
                var buffer = new byte[1024];
                while (!ct.IsCancellationRequested)
                {
                    if (client.Client.Poll(0, SelectMode.SelectRead) && client.Available == 0) break;
                    string? pending; lock (_gate) pending = _latest;
                    if (pending != null && pending != sent) { await writer.WriteLineAsync(pending).ConfigureAwait(false); sent = pending; }
                    // Incoming commands are deliberately discarded in phase 5, in bounded chunks.
                    if (client.Available > 0) await stream.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, client.Available)), ct).ConfigureAwait(false);
                    // DroidDeck WebView is frame-paced; 16 ms is a practical 60 Hz ceiling.
                    // The game adapter still controls the actual publish rate by state changes.
                    await System.Threading.Tasks.Task.Delay(16, ct).ConfigureAwait(false);
                }
                delay = TimeSpan.FromMilliseconds(250);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch { try { await System.Threading.Tasks.Task.Delay(delay, ct).ConfigureAwait(false); } catch (OperationCanceledException) { break; } delay = TimeSpan.FromMilliseconds(Math.Min(delay.TotalMilliseconds * 2, 5000)); }
        }
    }
    public void Dispose() { lock (_gate) _cts?.Cancel(); try { _worker?.Wait(1000); } catch { } _cts?.Dispose(); }
}
