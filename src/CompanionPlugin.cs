using System.Diagnostics;
using System.Reflection;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using DreadDelusionCompanion.Application;
using DreadDelusionCompanion.GameAdapter;
using DreadDelusionCompanion.Transport;

namespace DreadDelusionCompanion;

[BepInPlugin("dreaddelusion.companion", "Dread Delusion Companion", "0.1.0")]
public sealed class CompanionPlugin : BasePlugin
{
    private static CompanionPlugin? _instance;
    private TcpLineClient? _transport;
    private CompanionRuntime? _runtime;
    private readonly DreadDelusionV1Reader _reader = new();
    private bool _errorLogged;
    private long _lastReadTicks;
    // Game data changes slowly; reading more than 30 times per second only wastes main-thread time.
    private static readonly long ReadIntervalTicks = (long)(Stopwatch.Frequency / 30.0);
    public override void Load()
    {
        string? token = Environment.GetEnvironmentVariable("DROIDDECK_COMPANION_TOKEN");
        string? portText = Environment.GetEnvironmentVariable("DROIDDECK_COMPANION_PORT");
        if (string.IsNullOrEmpty(token) || token.Contains('\r') || token.Contains('\n')) { Log.LogError("Companion token missing or invalid; transport disabled."); return; }
        int port = 20001;
        if (!string.IsNullOrEmpty(portText) && (!int.TryParse(portText, out port) || port < 1 || port > 65535)) { Log.LogError("Companion port invalid; transport disabled."); return; }
        _transport = new TcpLineClient(port, token, line => _runtime?.Receive(line));
        _runtime = new CompanionRuntime(_transport);
        _transport.Start();
        _instance = this;
        try
        {
            var method = AccessTools.Method(typeof(DelusionStats), "SlowUpdate") ?? throw new MissingMethodException("DelusionStats.SlowUpdate");
            new Harmony("dreaddelusion.companion").Patch(method, postfix: new HarmonyMethod(typeof(CompanionPlugin).GetMethod(nameof(OnStats), BindingFlags.Static | BindingFlags.NonPublic)));
            var update = AccessTools.Method(typeof(DelusionPlayerActions), "Update") ?? throw new MissingMethodException("DelusionPlayerActions.Update");
            new Harmony("dreaddelusion.companion.commands").Patch(update, postfix: new HarmonyMethod(typeof(CompanionPlugin).GetMethod(nameof(OnUpdate), BindingFlags.Static | BindingFlags.NonPublic)));
            Log.LogInfo("Resource adapter installed; waiting for a loaded region.");
        }
        catch (Exception e) { Log.LogError("Cannot install game adapter: " + e.Message); }
    }
    private static void OnStats(DelusionStats __instance)
    {
        var self = _instance;
        if (self?._runtime == null) return;
        long now = Stopwatch.GetTimestamp();
        // A command was just executed: read immediately so its result reaches the page without delay.
        if (!self._runtime.Dirty && now - self._lastReadTicks < ReadIntervalTicks) return;
        self._lastReadTicks = now;
        self._runtime.ClearDirty();
        try { self._runtime.Publish(self._reader.Read(__instance)); }
        catch (Exception e) { self._reader.ClearContext(); self._runtime.Publish(DreadDelusionCompanion.Domain.ResourceSnapshot.Unavailable); if (!self._errorLogged) { self.Log.LogError("Game state unavailable: " + e.Message); self._errorLogged = true; } }
    }
    private static void OnUpdate()
    {
        var self = _instance;
        if (self?._runtime == null) return;
        var stats = DelusionStats.instance;
        if (stats != null) self._runtime.Process(command => self._reader.Use(stats, command, self._runtime.Last));
    }
    public override bool Unload() { _reader.ClearContext(); _transport?.Dispose(); _instance = null; return true; }
}
