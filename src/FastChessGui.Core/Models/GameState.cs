namespace FastChessGui.Models;

public enum Side { White, Black }

public enum PieceKind { Pawn, Knight, Bishop, Rook, Queen, King }

public sealed record Piece(Side Side, PieceKind Kind);

// Board state owned by the GUI (UCI philosophy: engines stay stateless).
// Move legality is NOT enforced here — the arbiter layer validates later.
// This type stays UI-free so the tests own it.
public sealed class GameState
{
    readonly Piece?[] squares = new Piece?[64];
    readonly List<string> moves = new();
    readonly List<PieceKind> whiteCaptured = new();
    readonly List<PieceKind> blackCaptured = new();

    public Side SideToMove { get; private set; } = Side.White;
    public IReadOnlyList<string> Moves => moves;
    public IReadOnlyList<PieceKind> WhiteCaptured => whiteCaptured;
    public IReadOnlyList<PieceKind> BlackCaptured => blackCaptured;

    public GameState()
    {
        LoadFen("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w");
    }

    public Piece? this[int file, int rank] => squares[Square(file, rank)];

    public Piece? this[string square] => squares[Square(square)];

    public static int Square(int file, int rank) => rank * 8 + file;

    public static int Square(string name)
    {
        if (name.Length < 2)
            throw new ArgumentException($"Bad square: {name}", nameof(name));
        var file = name[0] - 'a';
        var rank = name[1] - '1';
        if (file is < 0 or > 7 || rank is < 0 or > 7)
            throw new ArgumentException($"Bad square: {name}", nameof(name));
        return Square(file, rank);
    }

    public static string SquareName(int index) =>
        $"{(char)('a' + index % 8)}{(char)('1' + index / 8)}";

    public void LoadFen(string fen)
    {
        var fields = fen.Split(' ');
        if (fields.Length < 2)
            throw new ArgumentException("FEN needs placement and side fields.", nameof(fen));
        Array.Clear(squares);
        var rank = 7;
        var file = 0;
        foreach (var ch in fields[0])
        {
            if (ch == '/')
            {
                rank--;
                file = 0;
            }
            else if (char.IsDigit(ch))
            {
                file += ch - '0';
            }
            else
            {
                squares[Square(file, rank)] = new Piece(
                    char.IsUpper(ch) ? Side.White : Side.Black,
                    char.ToUpperInvariant(ch) switch
                    {
                        'P' => PieceKind.Pawn,
                        'N' => PieceKind.Knight,
                        'B' => PieceKind.Bishop,
                        'R' => PieceKind.Rook,
                        'Q' => PieceKind.Queen,
                        'K' => PieceKind.King,
                        _ => throw new ArgumentException($"Bad piece: {ch}", nameof(fen)),
                    });
                file++;
            }
        }
        SideToMove = fields[1] == "b" ? Side.Black : Side.White;
        moves.Clear();
        whiteCaptured.Clear();
        blackCaptured.Clear();
    }

    // Applies a UCI move (e2e4, e7e8q) without legality checks. Captures and
    // promotions included; castling is just king + rook squares moving.
    public void ApplyUciMove(string uci)
    {
        if (uci.Length is < 4 or > 5)
            throw new ArgumentException($"Bad UCI move: {uci}", nameof(uci));
        var from = Square(uci[..2]);
        var to = Square(uci.Substring(2, 2));
        var piece = squares[from] ?? throw new InvalidOperationException($"Empty from-square: {uci}");
        var diagonal = (to % 8) != (from % 8);
        PieceKind? captured = null;
        if (squares[to] is { } victimPiece && victimPiece.Side != piece.Side)
            captured = victimPiece.Kind;
        if (uci.Length == 5)
        {
            var kind = char.ToLowerInvariant(uci[4]) switch
            {
                'q' => PieceKind.Queen,
                'r' => PieceKind.Rook,
                'b' => PieceKind.Bishop,
                'n' => PieceKind.Knight,
                _ => throw new ArgumentException($"Bad promotion: {uci}", nameof(uci)),
            };
            piece = piece with { Kind = kind };
        }
        squares[to] = piece;
        squares[from] = null;

        // Castling: the king moved two squares, the rook hops over.
        if (piece.Kind == PieceKind.King && Math.Abs(to % 8 - from % 8) == 2)
        {
            var rank = from / 8;
            var rookFrom = (to % 8) == 6 ? Square(7, rank) : Square(0, rank);
            var rookTo = (to % 8) == 6 ? Square(5, rank) : Square(3, rank);
            squares[rookTo] = squares[rookFrom];
            squares[rookFrom] = null;
        }
        // En passant capture: pawn stepped diagonally onto an empty square.
        if (piece.Kind == PieceKind.Pawn && diagonal && captured is null)
        {
            var victim = Square(to % 8, from / 8);
            if (squares[victim] is { Kind: PieceKind.Pawn, } capturedPawn && capturedPawn.Side != piece.Side)
            {
                captured = PieceKind.Pawn;
                squares[victim] = null;
            }
        }
        if (captured is { } taken)
        {
            if (piece.Side == Side.White) whiteCaptured.Add(taken);
            else blackCaptured.Add(taken);
        }

        moves.Add(uci);
        SideToMove = SideToMove == Side.White ? Side.Black : Side.White;
    }

    public int PieceCount()
    {
        var n = 0;
        foreach (var p in squares)
            if (p is not null)
                n++;
        return n;
    }
}
