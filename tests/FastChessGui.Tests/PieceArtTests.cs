using FastChessGui.Art;
using FastChessGui.Models;

namespace FastChessGui.Tests;

public class PieceArtTests : IDisposable
{
    readonly PieceArt art = new();

    public void Dispose() => art.Dispose();

    [Theory]
    [InlineData(Side.White, Models.PieceKind.King)]
    [InlineData(Side.White, Models.PieceKind.Queen)]
    [InlineData(Side.White, Models.PieceKind.Rook)]
    [InlineData(Side.White, Models.PieceKind.Bishop)]
    [InlineData(Side.White, Models.PieceKind.Knight)]
    [InlineData(Side.White, Models.PieceKind.Pawn)]
    [InlineData(Side.Black, Models.PieceKind.King)]
    [InlineData(Side.Black, Models.PieceKind.Queen)]
    [InlineData(Side.Black, Models.PieceKind.Rook)]
    [InlineData(Side.Black, Models.PieceKind.Bishop)]
    [InlineData(Side.Black, Models.PieceKind.Knight)]
    [InlineData(Side.Black, Models.PieceKind.Pawn)]
    public void AllTwelve_RenderNonEmpty(Side side, Models.PieceKind kind)
    {
        using var img = art.Get(new Piece(side, kind), 64);
        Assert.Equal(64, img.Width);
        Assert.Equal(64, img.Height);
        Assert.NotEmpty(ImageBytes(img));
    }

    [Fact]
    public void SameRequest_ReturnsCachedInstance()
    {
        var piece = new Piece(Side.White, Models.PieceKind.Knight);
        Assert.Same(art.Get(piece, 64), art.Get(piece, 64));
    }

    static byte[] ImageBytes(SkiaSharp.SKImage img)
    {
        using var data = img.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
