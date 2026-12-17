using FastChessGui.Uci;

namespace FastChessGui.Tournaments;

// Mirror of fastchess `-events` SCHEMA 1 (app/src/core/events/events.hpp,
// app/src/matchmaking/game_events.hpp). Scores in this stream are ALWAYS
// White POV (scoreJson flips by mover). Unknown future events arrive as
// UnknownEvent rather than throwing.
public abstract record FastChessEvent;

public sealed record TournamentStarted(
    int Schema,
    string Version,
    IReadOnlyList<string> Engines,
    int TotalGames,
    int Concurrency,
    bool Sprt) : FastChessEvent;

public sealed record GameStarted(
    int Game,
    int Round,
    string White,
    string Black,
    string StartFen,
    IReadOnlyList<string> Opening,
    long? Wtime = null,
    long? Btime = null) : FastChessEvent;

public sealed record MoveMade(
    int Game,
    int Ply,
    string Side,
    string Engine,
    string Move,
    bool Legal,
    string Fen,
    UciScore? Score,
    int Depth,
    IReadOnlyList<string> Pv,
    long? Wtime = null,
    long? Btime = null,
    string San = "") : FastChessEvent;

public sealed record ThinkingUpdate(
    int Game,
    int Ply,
    string Side,
    string Engine,
    UciScore Score,
    string? Bound,
    int Depth,
    IReadOnlyList<string> Pv,
    int MultiPv = 1,
    long? Nodes = null,
    long? Nps = null,
    int? SelDepth = null,
    long? Eps = null,
    int? MovesLeft = null,
    int? WdlWin = null,
    int? WdlDraw = null,
    int? WdlLoss = null,
    int? Hashfull = null,
    long? TbHits = null) : FastChessEvent;

public sealed record GameFinished(
    int Game,
    string Result,
    string Termination,
    string Reason,
    int Plies) : FastChessEvent;

public sealed record GameAborted(int Game, string Reason) : FastChessEvent;

public sealed record TournamentFinished(string Reason, bool Resumable) : FastChessEvent;

public sealed record EngineStanding(
    string Name, int Games, int Wins, int Losses, int Draws,
    double Score, double Elo, double EloError);

public sealed record SprtStatus(double Llr, double LowerBound, double UpperBound, string Result);

public sealed record HeadToHead(string A, string B, int Wins, int Losses, int Draws);

public sealed record StandingsUpdate(
    int GamesPlayed,
    int TotalGames,
    bool SprtEnabled,
    double? SprtLlr,
    IReadOnlyList<EngineStanding> Engines,
    SprtStatus? Sprt = null,
    IReadOnlyList<HeadToHead>? H2H = null) : FastChessEvent;

public sealed record UnknownEvent(string Name, string Raw) : FastChessEvent;
