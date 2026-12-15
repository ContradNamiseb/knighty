// A UI theme: every colour the app may use, as hex strings. No MAUI types.
public sealed record Theme(
    string Name,
    bool Dark,
    string Background,
    string Panel,
    string Card,
    string Text,
    string Muted,
    string Accent,
    string AccentText,
    string Secondary,
    string LightSquare,
    string DarkSquare,
    string LastMove,
    string EvalWhite,
    string EvalBlack,
    string Border,
    string Success,
    string Warning
);
