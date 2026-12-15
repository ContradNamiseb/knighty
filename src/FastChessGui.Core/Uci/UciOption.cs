namespace FastChessGui.Uci;

// A single `option name ...` line from the engine's `uci` reply.
// Var is populated only for combo options.
public sealed record UciOption(
    string Name,
    string Type,
    string? Default,
    string? Min,
    string? Max,
    IReadOnlyList<string>? Vars);
