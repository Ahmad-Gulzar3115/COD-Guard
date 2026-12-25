namespace CODGuard.Web.ViewModels;

/// <summary>
/// One key figure on a dashboard. Icon is a Bootstrap Icons class; Tone is "good", "watch", "bad", "info",
/// "neutral" or empty for the brand colour. ColourValue also colours the number itself.
/// </summary>
public sealed record StatTileViewModel(
    string Label, string Value, string Icon, string Tone = "", string? Note = null,
    bool ColourValue = false, bool Highlight = false);
