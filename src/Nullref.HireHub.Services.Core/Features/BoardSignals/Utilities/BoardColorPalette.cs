namespace Nullref.HireHub.Services.Core.Features.BoardSignals.Utilities;

/// <summary>
/// The fixed list of colour keys a job or a colour rule may use on the board (Chunk 52d). The server only knows the KEYS; the light and
/// dark colours behind them live once, in the Angular app (<c>shared/utils/board-palette.ts</c>): keep the two lists identical (a test in
/// each project checks its own copy). A key that is not on this list is refused wherever it is written.
/// </summary>
public static class BoardColorPalette
{
    public static readonly IReadOnlyList<string> Keys = ["violet", "cyan", "blue", "slate", "amber", "teal", "rose", "green"];

    /// <summary>The key in its canonical lower-case form, or null when it is not on the list (matching ignores case and surrounding blanks).</summary>
    public static string? Normalize(string? key)
    {
        var trimmed = key?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : Keys.FirstOrDefault(x => string.Equals(x, trimmed, StringComparison.OrdinalIgnoreCase));
    }

    public static string ValidKeysText => string.Join(", ", Keys);
}
