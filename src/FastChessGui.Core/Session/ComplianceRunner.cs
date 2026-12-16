using System.Diagnostics;
using System.Text.RegularExpressions;

namespace FastChessGui.Session;

public sealed record ComplianceResult(bool Passed, int ExitCode, string Output, bool TimedOut);

// Runs the real `fastchess.exe --compliance <engine> [args]` check with async
// stdout/stderr capture and a hard timeout (kills the process tree on timeout).
public static class ComplianceRunner
{
    static readonly Regex Ansi = new(@"\x1B\[[0-9;?]*[A-Za-z]", RegexOptions.Compiled);

    public static string CleanOutput(string text)
    {
        var normalized = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
        return Ansi.Replace(normalized, string.Empty).Trim();
    }

    public static async Task<ComplianceResult> RunAsync(
        string fastchessPath, string enginePath, string? engineArgs = null,
        int timeoutMs = 90_000, CancellationToken ct = default)
    {
        if (!File.Exists(fastchessPath))
            throw new FileNotFoundException("fastchess.exe not found", fastchessPath);
        if (!File.Exists(enginePath))
            throw new FileNotFoundException("engine executable not found", enginePath);

        var psi = new ProcessStartInfo
        {
            FileName = fastchessPath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        psi.ArgumentList.Add("--compliance");
        psi.ArgumentList.Add(enginePath);
        if (!string.IsNullOrWhiteSpace(engineArgs))
            psi.ArgumentList.Add(engineArgs.Trim());

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException("Could not start fastchess compliance check.");
        var outTask = process.StandardOutput.ReadToEndAsync();
        var errTask = process.StandardError.ReadToEndAsync();

        var timedOut = false;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);
        try
        {
            await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (ct.IsCancellationRequested)
                throw;
            timedOut = true;
            try { process.Kill(entireProcessTree: true); } catch { }
            try { await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false); } catch { }
        }

        var stdout = string.Empty;
        var stderr = string.Empty;
        try { stdout = await outTask.ConfigureAwait(false); } catch { }
        try { stderr = await errTask.ConfigureAwait(false); } catch { }

        var output = CleanOutput(string.Join("\n",
            new[] { stdout.Trim(), stderr.Trim() }.Where(s => s.Length > 0)));
        if (timedOut)
            output = (output + $"\nCompliance check timed out after {timeoutMs / 1000}s.").Trim();

        var exitCode = -1;
        if (!timedOut)
        {
            try { exitCode = process.ExitCode; } catch { }
        }
        return new ComplianceResult(!timedOut && exitCode == 0, exitCode, output, timedOut);
    }
}
