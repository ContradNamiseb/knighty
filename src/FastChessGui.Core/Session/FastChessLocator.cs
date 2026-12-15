namespace FastChessGui.Session;

public static class FastChessLocator
{
    // Looks for fastchess.exe next to the app, via env var, or in the local
    // development fork build folder. Returns null when nothing is found.
    public static string? Find()
    {
        var candidates = new List<string>();
        var env = Environment.GetEnvironmentVariable("FASTCHESS_PATH");
        if (!string.IsNullOrWhiteSpace(env)) candidates.Add(env);
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "fastchess.exe"));
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "fastchess", "fastchess.exe"));
        candidates.Add(Path.Combine(Environment.CurrentDirectory, "fastchess.exe"));
        candidates.Add(@"C:\Users\Contrad\Documents\Code\repos\fastchess\build-win\fastchess.exe");
        foreach (var c in candidates)
            if (File.Exists(c)) return c;
        return null;
    }
}
