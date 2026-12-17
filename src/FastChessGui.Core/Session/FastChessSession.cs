using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FastChessGui.Session;

// NDJSON client for `fastchess.exe --gui` (see docs/gui-protocol.md in the fork).
// One long-lived process: request/reply by id, async engine_info/bestmove events,
// stderr drained on its own task. All state/rules live on the fastchess side.
public sealed class FastChessSession : IAsyncDisposable
{
    Process? process;
    StreamWriter? stdin;
    CancellationTokenSource? cts;
    Task? stdoutTask;
    Task? stderrTask;
    readonly ConcurrentDictionary<long, TaskCompletionSource<JsonElement>> pending = new();
    readonly SemaphoreSlim writeGate = new(1, 1);
    readonly TaskCompletionSource<bool> hello = new(TaskCreationOptions.RunContinuationsAsynchronously);
    long nextId;

    public bool Running => process is { HasExited: false };

    public event EventHandler<ChessBoardState>? StateChanged;
    public event EventHandler<EngineInfo>? EngineInfoReceived;
    public event EventHandler<BestMove>? BestMoveReceived;
    public event EventHandler<string>? ErrorReceived;
    // Raw protocol traffic for the toggleable console dock.
    public event EventHandler<string>? RawLineReceived;

    public async Task StartAsync(string fastchessPath, string arguments = "--gui", CancellationToken ct = default)
    {
        if (Running)
            throw new InvalidOperationException("Session already running.");
        var psi = new ProcessStartInfo(fastchessPath, arguments)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        process = Process.Start(psi) ?? throw new FastChessException($"Could not start {fastchessPath}.");
        stdin = process.StandardInput;
        cts = new CancellationTokenSource();
        stdoutTask = Task.Run(() => ReadStdoutAsync(process.StandardOutput, cts.Token), ct);
        stderrTask = Task.Run(() => DrainStderrAsync(process.StandardError, cts.Token), ct);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            await hello.Task.WaitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw new FastChessException("fastchess --gui did not send hello in time.");
        }
    }

    public async Task PingAsync(CancellationToken ct = default) =>
        await RequestAsync("ping", null, ct).ConfigureAwait(false);

    public Task<ChessBoardState> SetPositionAsync(string? fen = null, IEnumerable<string>? moves = null, CancellationToken ct = default)
    {
        var body = new JsonObject();
        if (!string.IsNullOrWhiteSpace(fen)) body["fen"] = fen;
        if (moves is not null) body["moves"] = new JsonArray(moves.Select(m => (JsonNode?)m).ToArray());
        return RequestStateAsync("set_position", body, ct);
    }

    public Task<ChessBoardState> ApplyMoveAsync(string move, CancellationToken ct = default)
    {
        var body = new JsonObject { ["move"] = move };
        return RequestStateAsync("apply_move", body, ct);
    }

    public Task<ChessBoardState> ImportPgnAsync(string pgn, CancellationToken ct = default)
    {
        var body = new JsonObject { ["pgn"] = pgn };
        return RequestStateAsync("import_pgn", body, ct);
    }

    public async Task<string> ExportPgnAsync(
        string? eventName = null, string? white = null, string? black = null, string? result = null,
        CancellationToken ct = default)
    {
        var body = new JsonObject();
        if (eventName is not null) body["event"] = eventName;
        if (white is not null) body["white"] = white;
        if (black is not null) body["black"] = black;
        if (result is not null) body["result"] = result;
        var r = await RequestAsync("export_pgn", body, ct).ConfigureAwait(false);
        return r.TryGetProperty("pgn", out var p) ? p.GetString() ?? string.Empty : string.Empty;
    }

    public async Task<EngineLoadInfo> EngineLoadAsync(
        string engineId, string path, string? args = null, string? name = null,
        string? dir = null, IDictionary<string, string>? options = null, CancellationToken ct = default)
    {
        var body = new JsonObject { ["engine_id"] = engineId, ["path"] = path };
        if (!string.IsNullOrEmpty(args)) body["args"] = args;
        if (!string.IsNullOrEmpty(name)) body["name"] = name;
        if (!string.IsNullOrEmpty(dir)) body["dir"] = dir;
        if (options is { Count: > 0 })
        {
            var o = new JsonObject();
            foreach (var kv in options) o[kv.Key] = kv.Value;
            body["options"] = o;
        }
        var r = await RequestAsync("engine_load", body, ct).ConfigureAwait(false);
        var opts = new List<EngineOptionInfo>();
        if (r.TryGetProperty("options", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var el in arr.EnumerateArray())
            {
                var vars = el.TryGetProperty("vars", out var v) && v.ValueKind == JsonValueKind.Array
                    ? v.EnumerateArray().Select(x => x.ToString()).ToList() : new List<string>();
                opts.Add(new EngineOptionInfo(
                    Str(el, "name"), Str(el, "type"), Str(el, "value"),
                    el.TryGetProperty("min", out var mn) ? mn.ToString() : null,
                    el.TryGetProperty("max", out var mx) ? mx.ToString() : null,
                    vars));
            }
        }
        return new EngineLoadInfo(engineId, Str(r, "name"), Str(r, "author"), opts);
    }

    public Task EngineNewGameAsync(string engineId, CancellationToken ct = default) =>
        RequestAsync("engine_newgame", new JsonObject { ["engine_id"] = engineId }, ct);

    public Task EngineSetOptionAsync(string engineId, string name, string value, CancellationToken ct = default) =>
        RequestAsync("engine_setoption", new JsonObject
        {
            ["engine_id"] = engineId, ["name"] = name, ["value"] = value,
        }, ct);

    public Task EngineGoAsync(
        string engineId, int? nodes = null, int? depth = null, int? movetimeMs = null,
        bool infinite = false, int? multiPv = null, long? wtime = null, long? btime = null,
        long? winc = null, long? binc = null, bool ponder = false, string? ponderMove = null,
        int? ply = null, CancellationToken ct = default)
    {
        var body = new JsonObject { ["engine_id"] = engineId };
        if (ply is not null) body["ply"] = ply.Value;
        if (ponder)
        {
            body["ponder"] = true;
            if (!string.IsNullOrWhiteSpace(ponderMove)) body["ponder_move"] = ponderMove;
        }
        if (nodes is not null) body["nodes"] = nodes.Value;
        else if (depth is not null) body["depth"] = depth.Value;
        else if (movetimeMs is not null) body["movetime"] = movetimeMs.Value;
        else if (wtime is not null || btime is not null)
        {
            if (wtime is not null) body["wtime"] = wtime.Value;
            if (btime is not null) body["btime"] = btime.Value;
            if (winc is not null) body["winc"] = winc.Value;
            if (binc is not null) body["binc"] = binc.Value;
        }
        else if (infinite) body["infinite"] = true;
        if (multiPv is not null) body["multipv"] = multiPv.Value;
        return RequestAsync("engine_go", body, ct);
    }

    public Task EnginePonderHitAsync(string engineId, CancellationToken ct = default) =>
        RequestAsync("engine_ponderhit", new JsonObject { ["engine_id"] = engineId }, ct);

    public Task EngineStopAsync(string engineId, CancellationToken ct = default) =>
        RequestAsync("engine_stop", new JsonObject { ["engine_id"] = engineId }, ct);

    public Task EngineUnloadAsync(string engineId, CancellationToken ct = default) =>
        RequestAsync("engine_unload", new JsonObject { ["engine_id"] = engineId }, ct);

    public async Task<bool> EngineComplianceAsync(string engineId, CancellationToken ct = default)
    {
        var r = await RequestAsync("engine_compliance", new JsonObject { ["engine_id"] = engineId }, ct).ConfigureAwait(false);
        return r.TryGetProperty("compliant", out var c) && c.ValueKind == JsonValueKind.True;
    }

    // --- internals ---------------------------------------------------------

    async Task<ChessBoardState> RequestStateAsync(string cmd, JsonObject? body, CancellationToken ct)
    {
        var r = await RequestAsync(cmd, body, ct).ConfigureAwait(false);
        var state = ChessBoardState.FromJson(r);
        StateChanged?.Invoke(this, state);
        return state;
    }

    async Task<JsonElement> RequestAsync(string cmd, JsonObject? body, CancellationToken ct)
    {
        if (!Running)
            throw new FastChessException("Session is not running.");
        var id = Interlocked.Increment(ref nextId);
        var obj = body ?? new JsonObject();
        obj["id"] = id;
        obj["cmd"] = cmd;
        var tcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        pending[id] = tcs;
        try
        {
            await writeGate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                await stdin!.WriteLineAsync(obj.ToJsonString().AsMemory(), ct).ConfigureAwait(false);
                await stdin.FlushAsync(ct).ConfigureAwait(false);
                RawLineReceived?.Invoke(this, ">> " + obj.ToJsonString());
            }
            finally
            {
                writeGate.Release();
            }
            using var reg = ct.Register(() => tcs.TrySetCanceled(ct));
            return await tcs.Task.ConfigureAwait(false);
        }
        finally
        {
            pending.TryRemove(id, out _);
        }
    }

    async Task ReadStdoutAsync(StreamReader stdout, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            string? line;
            try
            {
                line = await stdout.ReadLineAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            if (line is null)
            {
                FailPending(new FastChessException("fastchess --gui closed stdout."));
                return;
            }
            if (string.IsNullOrWhiteSpace(line))
                continue;
            RawLineReceived?.Invoke(this, "<< " + line);
            JsonElement ev;
            try
            {
                using var doc = JsonDocument.Parse(line);
                ev = doc.RootElement.Clone();
            }
            catch (JsonException)
            {
                continue;
            }
            var kind = ev.TryGetProperty("event", out var e) ? e.GetString() : null;
            switch (kind)
            {
                case "hello":
                    hello.TrySetResult(true);
                    break;
                case "reply":
                    if (ev.TryGetProperty("id", out var idEl) && idEl.TryGetInt64(out var id) &&
                        pending.TryRemove(id, out var tcs))
                    {
                        var ok = ev.TryGetProperty("ok", out var okEl) && okEl.ValueKind == JsonValueKind.True;
                        if (ok)
                            tcs.TrySetResult(ev);
                        else
                            tcs.TrySetException(new FastChessException(
                                ev.TryGetProperty("error", out var err) ? err.GetString() ?? "request failed" : "request failed"));
                    }
                    break;
                case "engine_info":
                    EngineInfoReceived?.Invoke(this, EngineInfo.FromJson(ev));
                    break;
                case "bestmove":
                    var ponder = Str(ev, "ponder");
                    BestMoveReceived?.Invoke(this, new BestMove(
                        Str(ev, "engine"), Str(ev, "move"),
                        ev.TryGetProperty("ok", out var bok) && bok.ValueKind == JsonValueKind.True,
                        ev.TryGetProperty("infinite", out var inf) && inf.ValueKind == JsonValueKind.True,
                        string.IsNullOrEmpty(ponder) ? null : ponder,
                        ev.TryGetProperty("was_ponder", out var wp) && wp.ValueKind == JsonValueKind.True));
                    break;
            }
        }
    }

    async Task DrainStderrAsync(StreamReader stderr, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            string? line;
            try
            {
                line = await stderr.ReadLineAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            if (line is null)
                return;
            RawLineReceived?.Invoke(this, "[stderr] " + line);
            ErrorReceived?.Invoke(this, line);
        }
    }

    void FailPending(Exception ex)
    {
        foreach (var key in pending.Keys.ToArray())
            if (pending.TryRemove(key, out var tcs))
                tcs.TrySetException(ex);
        hello.TrySetException(ex);
    }

    public async ValueTask DisposeAsync()
    {
        if (process is null)
            return;
        try
        {
            if (stdin is not null)
            {
                try { await stdin.FlushAsync().ConfigureAwait(false); } catch { }
                try { stdin.Close(); } catch { } // EOF -> server exits cleanly
            }
            if (!process.WaitForExit(2000))
                process.Kill(entireProcessTree: true);
        }
        catch { }
        try { cts?.Cancel(); } catch { }
        if (stdoutTask is not null)
            try { await stdoutTask.ConfigureAwait(false); } catch { }
        if (stderrTask is not null)
            try { await stderrTask.ConfigureAwait(false); } catch { }
        FailPending(new ObjectDisposedException(nameof(FastChessSession)));
        cts?.Dispose();
        writeGate.Dispose();
        process.Dispose();
        process = null;
    }

    static string Str(JsonElement e, string k) =>
        e.TryGetProperty(k, out var v) ? v.ToString() : string.Empty;
}
