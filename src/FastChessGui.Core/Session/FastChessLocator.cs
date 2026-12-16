namespace FastChessGui.Session;

public static class FastChessLocator
{
    // Looks for fastchess.exe via FASTCHESS_PATH, next to the executable, in
    // the current working directory, in a sibling fastchess checkout's build
    // folder, or on PATH. Returns null when nothing is found.
    public static string? Find()
    {
        var candidates = new List<string>();
        var env = Environment.GetEnvironmentVariable("FASTCHESS_PATH");
        if (!string.IsNullOrWhiteSpace(env))
            candidates.Add(env.Trim().Trim('"'));

        var baseDir = AppContext.BaseDirectory;
        candidates.Add(Path.Combine(baseDir, "fastchess.exe"));
        candidates.Add(Path.Combine(baseDir, "fastchess", "fastchess.exe"));
        candidates.Add(Path.Combine(Environment.CurrentDirectory, "fastchess.exe"));

        // Walk up from the executable directory to find a sibling ../fastchess/build-win/fastchess.exe
        // during local development without embedding user-specific absolute paths.
        var dir = new DirectoryInfo(baseDir);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            candidates.Add(Path.Combine(dir.FullName, "fastchess", "build-win", "fastchess.exe"));
            candidates.Add(Path.Combine(dir.FullName, "fastchess", "fastchess.exe"));
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(pathEnv))
        {
            foreach (var entry in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    candidates.Add(Path.Combine(entry.Trim().Trim('"'), "fastchess.exe"));
                }
                catch { }
            }
        }

        foreach (var c in candidates)
            if (File.Exists(c))
                return c;
        return null;
    }
}
