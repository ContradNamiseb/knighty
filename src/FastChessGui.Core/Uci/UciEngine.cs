using System.Diagnostics;

namespace FastChessGui.Uci;

// Owns one engine child process and speaks UCI on its stdin/stdout.
// The GUI keeps the game state; the engine is stateless (one search at a time).
public sealed class UciEngine : IAsyncDisposable
{
    readonly SemaphoreSlim searchGate = new(1, 1);
    Process? process;
    StreamWriter? stdin;
    CancellationTokenSource? readerCts;
    Task? readerTask;
    Task? errorTask;
    TaskCompletionSource? uciOk;
    TaskCompletionSource? readyOk;
    TaskCompletionSource<(string Move, string? Ponder)>? bestMove;

    public string? Name { get; private set; }
    public string? Author { get; private set; }
    public IReadOnlyList<UciOption> Options { get; private set; } = Array.Empty<UciOption>();
    public bool Running => process is { HasExited: false };

    public event EventHandler<UciInfo>? InfoReceived;
    public event EventHandler<string>? ErrorReceived;

    static readonly TimeSpan HandshakeTimeout = TimeSpan.FromSeconds(10);

    public async Task StartAsync(string path, string args = "", CancellationToken ct = default)
    {
        if (Running)
            throw new InvalidOperationException("Engine already running.");
        var psi = new ProcessStartInfo(path, args)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        process = Process.Start(psi) ?? throw new InvalidOperationException($"Could not start {path}.");
        stdin = process.StandardInput;
        readerCts = new CancellationTokenSource();
        readerTask = Task.Run(() => ReadLoopAsync(process.StandardOutput, readerCts.Token), ct);
        errorTask = Task.Run(() => DrainErrorAsync(process.StandardError, readerCts.Token), ct);
        await Task.Delay(50, ct).ConfigureAwait(false); // let a missing exe fail fast
        if (process.HasExited)
            throw new InvalidOperationException($"Engine exited immediately (exit {process.ExitCode}).");
    }

    public async Task HandshakeAsync(CancellationToken ct = default)
    {
        RequireRunning();
        var opts = new List<UciOption>();
        using var timeout = new CancellationTokenSource(HandshakeTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        uciOk = tcs;
        string? name = null, author = null;

        await SendAsync("uci", linked.Token).ConfigureAwait(false);
        try
        {
            // uciok can arrive while earlier lines are still queued, so drain
            // everything that arrived with it instead of stopping at the flag.
            while (true)
            {
                if (tcs.Task.IsCompleted)
                {
                    while (TryTakeHandshakeLine(out var rest))
                        ProcessHandshakeLine(rest, opts, ref name, ref author);
                    break;
                }
                var line = await TakeHandshakeLineAsync(linked.Token).ConfigureAwait(false);
                ProcessHandshakeLine(line, opts, ref name, ref author);
            }
        }
        finally
        {
            uciOk = null;
        }
        Name = name;
        Author = author;
        Options = opts;
    }

    static void ProcessHandshakeLine(string line, List<UciOption> opts, ref string? name, ref string? author)
    {
        if (line.StartsWith("id name ", StringComparison.Ordinal))
            name = line["id name ".Length..];
        else if (line.StartsWith("id author ", StringComparison.Ordinal))
            author = line["id author ".Length..];
        else if (line.StartsWith("option ", StringComparison.Ordinal))
        {
            var opt = UciParser.ParseOption(line);
            if (opt is not null)
                opts.Add(opt);
        }
    }

    public Task SetOptionAsync(string name, string value, CancellationToken ct = default)
    {
        RequireRunning();
        return SendAsync($"setoption name {name} value {value}", ct);
    }

    public Task NewGameAsync(CancellationToken ct = default)
    {
        RequireRunning();
        return SendAsync("ucinewgame", ct);
    }

    public async Task ReadyAsync(CancellationToken ct = default)
    {
        RequireRunning();
        using var timeout = new CancellationTokenSource(HandshakeTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        readyOk = tcs;
        try
        {
            await SendAsync("isready", linked.Token).ConfigureAwait(false);
            await tcs.Task.WaitAsync(linked.Token).ConfigureAwait(false);
        }
        finally
        {
            readyOk = null;
        }
    }

    public Task SetPositionAsync(IEnumerable<string> moves, string? startFen = null, CancellationToken ct = default)
    {
        RequireRunning();
        var pos = startFen is null ? "position startpos" : $"position fen {startFen}";
        var list = moves.ToList();
        if (list.Count > 0)
            pos += " moves " + string.Join(' ', list);
        return SendAsync(pos, ct);
    }

    // Starts one search; completes with the engine's bestmove. Info updates
    // arrive on InfoReceived while the search runs. Stopped via StopAsync.
    public async Task<(string Move, string? Ponder)> GoAsync(
        long whiteMs, long blackMs, long whiteIncMs, long blackIncMs,
        int? movesToGo = null, CancellationToken ct = default)
    {
        RequireRunning();
        await searchGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var tcs = new TaskCompletionSource<(string, string?)>(TaskCreationOptions.RunContinuationsAsynchronously);
            bestMove = tcs;
            try
            {
                var cmd = $"go wtime {whiteMs} btime {blackMs} winc {whiteIncMs} binc {blackIncMs}";
                if (movesToGo.HasValue)
                    cmd += $" movestogo {movesToGo.Value}";
                await SendAsync(cmd, ct).ConfigureAwait(false);
                using var reg = ct.Register(() => tcs.TrySetCanceled());
                return await tcs.Task.ConfigureAwait(false);
            }
            finally
            {
                bestMove = null;
            }
        }
        finally
        {
            searchGate.Release();
        }
    }

    public Task StopAsync(CancellationToken ct = default)
    {
        if (!Running)
            return Task.CompletedTask;
        return SendAsync("stop", ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (process is null)
            return;
        try
        {
            if (!process.HasExited)
            {
                try { await SendAsync("quit", CancellationToken.None).ConfigureAwait(false); } catch { }
                if (!process.WaitForExit(1000))
                    process.Kill(entireProcessTree: true);
            }
        }
        catch { }
        try { readerCts?.Cancel(); } catch { }
        if (readerTask is not null)
            try { await readerTask.ConfigureAwait(false); } catch { }
        if (errorTask is not null)
            try { await errorTask.ConfigureAwait(false); } catch { }
        readerCts?.Dispose();
        searchGate.Dispose();
        process.Dispose();
        process = null;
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

    void RequireRunning()
    {
        if (!Running)
            throw new InvalidOperationException("Engine is not running.");
    }

    async Task SendAsync(string cmd, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await stdin!.WriteLineAsync(cmd.AsMemory(), ct).ConfigureAwait(false);
    }

    // Lines consumed by the handshake loop; the reader loop stashes handshake
    // lines here so uciok/readyok/bestmove rendezvous stay race-free.
    readonly Queue<string> handshakeLines = new();
    readonly SemaphoreSlim handshakeSignal = new(0);

    async Task<string> TakeHandshakeLineAsync(CancellationToken ct)
    {
        await handshakeSignal.WaitAsync(ct).ConfigureAwait(false);
        lock (handshakeLines)
            return handshakeLines.Dequeue();
    }

    bool TryTakeHandshakeLine(out string line)
    {
        // Consume through the semaphore so its count stays balanced with the queue.
        if (!handshakeSignal.Wait(0))
        {
            line = string.Empty;
            return false;
        }
        lock (handshakeLines)
        {
            line = handshakeLines.Dequeue();
            return true;
        }
    }

    void EnqueueHandshakeLine(string line)
    {
        lock (handshakeLines)
            handshakeLines.Enqueue(line);
        handshakeSignal.Release();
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
            {
                bestMove?.TrySetException(new IOException("Engine closed stdout."));
                uciOk?.TrySetException(new IOException("Engine closed stdout."));
                readyOk?.TrySetException(new IOException("Engine closed stdout."));
                return;
            }

            if (line == "uciok")
            {
                uciOk?.TrySetResult();
                continue;
            }
            if (line == "readyok")
            {
                readyOk?.TrySetResult();
                continue;
            }
            if (line.StartsWith("bestmove ", StringComparison.Ordinal))
            {
                var bm = UciParser.ParseBestMove(line);
                if (bm.HasValue)
                    bestMove?.TrySetResult(bm.Value);
                else
                    bestMove?.TrySetException(new FormatException($"Unparseable bestmove: {line}"));
                continue;
            }
            if (line.StartsWith("info depth ", StringComparison.Ordinal))
            {
                var info = UciParser.ParseInfo(line);
                if (info is not null)
                    InfoReceived?.Invoke(this, info);
                continue;
            }
            if (uciOk is not null || readyOk is not null)
                EnqueueHandshakeLine(line);
            // Anything else (info string, option chatter outside handshake) is ignored.
        }
    }
}
