using System.Text;

namespace FastChessGui.Models;

// Editable 64-square board setup model that builds a canonical 6-field FEN.
// Final legality validation is always delegated to fastchess --gui set_position.
public sealed class BoardSetupModel
{
    public const string StartPositionFen =
        "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    readonly Piece?[] squares = new Piece?[64];

    public Side SideToMove { get; set; } = Side.White;
    public bool WhiteCastleK { get; set; } = true;
    public bool WhiteCastleQ { get; set; } = true;
    public bool BlackCastleK { get; set; } = true;
    public bool BlackCastleQ { get; set; } = true;

    public BoardSetupModel()
    {
        LoadFen(StartPositionFen);
    }

    public Piece? this[int file, int rank]
    {
        get => squares[GameState.Square(file, rank)];
        set => squares[GameState.Square(file, rank)] = value;
    }

    public Piece? this[string square]
    {
        get => squares[GameState.Square(square)];
        set => squares[GameState.Square(square)] = value;
    }

    public void Clear()
    {
        Array.Clear(squares);
        SideToMove = Side.White;
        WhiteCastleK = WhiteCastleQ = BlackCastleK = BlackCastleQ = false;
    }

    public void LoadStartPosition() => LoadFen(StartPositionFen);

    public void LoadFen(string fen)
    {
        var gs = new GameState();
        gs.LoadFen(fen);
        for (var i = 0; i < 64; i++)
            squares[i] = gs[i % 8, i / 8];
        SideToMove = gs.SideToMove;
        var fields = fen.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var castle = fields.Length >= 3 ? fields[2] : "-";
        WhiteCastleK = castle.Contains('K');
        WhiteCastleQ = castle.Contains('Q');
        BlackCastleK = castle.Contains('k');
        BlackCastleQ = castle.Contains('q');
    }

    public int CountPiece(Side side, PieceKind kind)
    {
        var n = 0;
        foreach (var p in squares)
            if (p is not null && p.Side == side && p.Kind == kind)
                n++;
        return n;
    }

    public string? ValidateBasic()
    {
        if (CountPiece(Side.White, PieceKind.King) != 1)
            return "Board must have exactly one White king.";
        if (CountPiece(Side.Black, PieceKind.King) != 1)
            return "Board must have exactly one Black king.";
        for (var file = 0; file < 8; file++)
        {
            if (this[file, 0]?.Kind == PieceKind.Pawn || this[file, 7]?.Kind == PieceKind.Pawn)
                return "Pawns cannot be placed on rank 1 or rank 8.";
        }
        return null;
    }

    public string ToFen()
    {
        var sb = new StringBuilder(72);
        for (var rank = 7; rank >= 0; rank--)
        {
            var empty = 0;
            for (var file = 0; file < 8; file++)
            {
                var p = this[file, rank];
                if (p is null)
                {
                    empty++;
                }
                else
                {
                    if (empty > 0) { sb.Append(empty); empty = 0; }
                    sb.Append(PieceChar(p));
                }
            }
            if (empty > 0) sb.Append(empty);
            if (rank > 0) sb.Append('/');
        }
        sb.Append(SideToMove == Side.White ? " w " : " b ");

        // Only emit castling rights that are physically plausible for standard chess.
        var castle = new StringBuilder(4);
        var wkHome = this[4, 0] == new Piece(Side.White, PieceKind.King);
        var bkHome = this[4, 7] == new Piece(Side.Black, PieceKind.King);
        if (WhiteCastleK && wkHome && this[7, 0] == new Piece(Side.White, PieceKind.Rook)) castle.Append('K');
        if (WhiteCastleQ && wkHome && this[0, 0] == new Piece(Side.White, PieceKind.Rook)) castle.Append('Q');
        if (BlackCastleK && bkHome && this[7, 7] == new Piece(Side.Black, PieceKind.Rook)) castle.Append('k');
        if (BlackCastleQ && bkHome && this[0, 7] == new Piece(Side.Black, PieceKind.Rook)) castle.Append('q');
        sb.Append(castle.Length > 0 ? castle.ToString() : "-");
        sb.Append(" - 0 1");
        return sb.ToString();
    }

    static char PieceChar(Piece p)
    {
        var c = p.Kind switch
        {
            PieceKind.King => 'k',
            PieceKind.Queen => 'q',
            PieceKind.Rook => 'r',
            PieceKind.Bishop => 'b',
            PieceKind.Knight => 'n',
            _ => 'p',
        };
        return p.Side == Side.White ? char.ToUpperInvariant(c) : c;
    }
}
