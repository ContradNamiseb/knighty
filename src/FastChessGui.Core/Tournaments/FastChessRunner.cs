using System.Diagnostics;
using System.Text.Json;
using FastChessGui.Uci;

namespace FastChessGui.Tournaments;

// Spawns ONE fastchess.exe per tournament and streams its `-events` feed.
// Invoke with `-events file=- info=true interval=200` (file= is required).
// Human-readable stdout is ignored. StandardError is drained on its own task:
// a filled 4 KB pipe would otherwise deadlock the child on Windows.
public sealed class FastChessRunner : IAsyncDisposable
{
    Process? process;
    CancellationTokenSource? readerCts;
    Task? readerTask;
    Task? errorTask;

    public bool Running => process is { HasExited: false };

    public event EventHandler<FastChessEvent>? EventReceived;
    public event EventHandler<string>? ErrorReceived;

    public Task StartAsync(string fastchessPath, string args, CancellationToken ct = default)
    {
        if (Running)
            throw new InvalidOperationException("A tournament is already running.");
        var psi = new ProcessStartInfo(fastchessPath, args)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        process = Process.Start(psi) ?? throw new InvalidOperationException($"Could not start {fastchessPath}.");
        readerCts = new CancellationTokenSource();
        readerTask = Task.Run(() => ReadLoopAsync(process.StandardOutput, readerCts.Token), ct);
        errorTask = Task.Run(() => DrainErrorAsync(process.StandardError, readerCts.Token), ct);
        return Task.CompletedTask;
    }

    // Completes when the process exits on its own (tournament done).
    public async Task WaitForExitAsync(CancellationToken ct = default)
    {
        if (process is null)
            return;
        await process.WaitForExitAsync(ct).ConfigureAwait(false);
        if (readerTask is not null)
            try { await readerTask.ConfigureAwait(false); } catch { }
        if (errorTask is not null)
            try { await errorTask.ConfigureAwait(false); } catch { }
    }

    public async ValueTask DisposeAsync()
    {
        if (process is null)
            return;
        if (!process.HasExited)
        {
            // Ask fastchess (-events control=true) to wind the tournament down
            // instead of killing it: its destructor saves the config output and
            // stops the engine processes cleanly.
            try
            {
                await process.StandardInput.WriteLineAsync("stop").ConfigureAwait(false);
                await process.StandardInput.FlushAsync().ConfigureAwait(false);
            }
            catch { }
            using var waitCts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            try
            {
                await process.WaitForExitAsync(waitCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                try { process.WaitForExit(2000); } catch { }
            }
        }
        try { process.StandardInput.Close(); } catch { }
        try { process.StandardOutput.Close(); } catch { }
        try { process.StandardError.Close(); } catch { }
        try { readerCts?.Cancel(); } catch { }
        if (readerTask is not null)
            try { await readerTask.ConfigureAwait(false); } catch { }
        if (errorTask is not null)
            try { await errorTask.ConfigureAwait(false); } catch { }
        readerCts?.Dispose();
        process.Dispose();
        process = null;
    }

    async Task ReadLoopAsync(StreamReader stdout, CancellationToken ct)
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
                return;
            if (!line.StartsWith("{\"event\":", StringComparison.Ordinal))
                continue; // human-readable output, not our feed
            var ev = Parse(line);
            if (ev is not null)
                EventReceived?.Invoke(this, ev);
        }
    }

    async Task DrainErrorAsync(StreamReader stderr, CancellationToken ct)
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
            ErrorReceived?.Invoke(this, line);
        }
    }

    public static FastChessEvent? Parse(string line)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(line);
        }
        catch (JsonException)
        {
            return null;
        }
        using (doc)
        {
            if (!doc.RootElement.TryGetProperty("event", out var nameEl))
                return null;
            var name = nameEl.GetString() ?? string.Empty;
            var root = doc.RootElement;
            return name switch
            {
                "tournament_started" => new TournamentStarted(
                    Int(root, "schema"), Str(root, "version"), Strings(root, "engines"),
                    Int(root, "total_games"), Int(root, "concurrency"), Bool(root, "sprt")),
                "game_started" => new GameStarted(
                    Int(root, "game"), Int(root, "round"), Str(root, "white"), Str(root, "black"),
                    Str(root, "start_fen"), Strings(root, "opening"), LongNull(root, "wtime"), LongNull(root, "btime")),
                "move" => new MoveMade(
                    Int(root, "game"), Int(root, "ply"), Str(root, "side"), Str(root, "engine"),
                    Str(root, "move"), Bool(root, "legal"), Str(root, "fen"),
                    Score(root), Int(root, "depth"), Strings(root, "pv"),
                    LongNull(root, "wtime"), LongNull(root, "btime"), Str(root, "san")),
                "thinking" => Thinking(root),
                "game_finished" => new GameFinished(
                    Int(root, "game"), Str(root, "result"), Str(root, "termination"),
                    Str(root, "reason"), Int(root, "plies")),
                "game_aborted" => new GameAborted(Int(root, "game"), Str(root, "reason")),
                "tournament_finished" => new TournamentFinished(Str(root, "reason"), Bool(root, "resumable")),
                "standings" => Standings(root),
                _ => new UnknownEvent(name, line),
            };
        }
    }

    static FastChessEvent? Thinking(JsonElement root)
    {
        var score = Score(root);
        if (score is null)
            return null; // fastchess only emits thinking with a score; guard anyway
        int? wdlW = null, wdlD = null, wdlL = null;
        if (root.TryGetProperty("wdl", out var wdl) && wdl.ValueKind == JsonValueKind.Array && wdl.GetArrayLength() >= 3 &&
            wdl[0].TryGetInt32(out var w0) && wdl[1].TryGetInt32(out var w1) && wdl[2].TryGetInt32(out var w2))
        {
            wdlW = w0; wdlD = w1; wdlL = w2;
        }
        return new ThinkingUpdate(
            Int(root, "game"), Int(root, "ply"), Str(root, "side"), Str(root, "engine"),
            score, Bound(root), Int(root, "depth"), Strings(root, "pv"),
            Math.Max(1, Int(root, "multipv")), LongNull(root, "nodes"), LongNull(root, "nps"),
            IntNull(root, "seldepth"), LongNull(root, "eps"), IntNull(root, "movesleft"),
            wdlW, wdlD, wdlL, IntNull(root, "hashfull"), LongNull(root, "tbhits"));
    }

    static StandingsUpdate Standings(JsonElement root)
    {
        var engines = new List<EngineStanding>();
        if (root.TryGetProperty("engines", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var e in arr.EnumerateArray())
            {
                engines.Add(new EngineStanding(
                    Str(e, "name"), Int(e, "games"), Int(e, "wins"), Int(e, "losses"), Int(e, "draws"),
                    Double(e, "score"), Double(e, "elo"), Double(e, "elo_error")));
            }
        }
        double? llr = null;
        SprtStatus? sprtStatus = null;
        if (root.TryGetProperty("sprt", out var sprt) && sprt.ValueKind == JsonValueKind.Object &&
            sprt.TryGetProperty("llr", out var l) && l.TryGetDouble(out var lv))
        {
            llr = lv;
            if (sprt.TryGetProperty("lower_bound", out var lb) && lb.TryGetDouble(out var lbv) &&
                sprt.TryGetProperty("upper_bound", out var ub) && ub.TryGetDouble(out var ubv))
            {
                var result = sprt.TryGetProperty("result", out var rs) ? rs.GetString() ?? "continue" : "continue";
                sprtStatus = new SprtStatus(lv, lbv, ubv, result);
            }
        }
        var h2h = new List<HeadToHead>();
        if (root.TryGetProperty("h2h", out var harr) && harr.ValueKind == JsonValueKind.Array)
        {
            foreach (var h in harr.EnumerateArray())
                h2h.Add(new HeadToHead(Str(h, "a"), Str(h, "b"), Int(h, "wins"), Int(h, "losses"), Int(h, "draws")));
        }
        return new StandingsUpdate(
            Int(root, "games_played"), Int(root, "total_games"), Bool(root, "sprt_enabled"), llr, engines,
            sprtStatus, h2h);
    }

    static int? IntNull(JsonElement root, string prop) =>
        root.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var v)
            ? v : null;

    static long? LongNull(JsonElement root, string prop) =>
        root.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt64(out var v)
            ? v : null;

    static double Double(JsonElement root, string prop) =>
        root.TryGetProperty(prop, out var el) && el.TryGetDouble(out var v) ? v : 0.0;

    static UciScore? Score(JsonElement root)
    {
        if (!root.TryGetProperty("score", out var el) || el.ValueKind != JsonValueKind.Object)
            return null;
        if (el.TryGetProperty("cp", out var cp) && cp.TryGetInt32(out var c))
            return new UciScore(false, c, null);
        if (el.TryGetProperty("mate", out var mate) && mate.TryGetInt32(out var m))
            return new UciScore(true, m, null);
        return null;
    }

    static string? Bound(JsonElement root)
    {
        if (!root.TryGetProperty("bound", out var el))
            return null;
        var b = el.GetString();
        return b is "lower" or "upper" ? b : null;
    }

    static string Str(JsonElement root, string prop) =>
        root.TryGetProperty(prop, out var el) ? el.ToString() : string.Empty;

    static int Int(JsonElement root, string prop) =>
        root.TryGetProperty(prop, out var el) && el.TryGetInt32(out var v) ? v : 0;

    static bool Bool(JsonElement root, string prop) =>
        root.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.True;

    static IReadOnlyList<string> Strings(JsonElement root, string prop)
    {
        if (!root.TryGetProperty(prop, out var el) || el.ValueKind != JsonValueKind.Array)
            return Array.Empty<string>();
        return el.EnumerateArray().Select(e => e.ToString()).ToArray();
    }
}
