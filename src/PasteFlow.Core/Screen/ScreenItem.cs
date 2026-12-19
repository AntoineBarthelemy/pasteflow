namespace PasteFlow.Core.Screen;

/// <summary>
/// A text of a page and the place it takes on screen, in pixels.
/// </summary>
/// <param name="Text">The text.</param>
/// <param name="Left">The left edge.</param>
/// <param name="Top">The top edge.</param>
/// <param name="Right">The right edge.</param>
/// <param name="Bottom">The bottom edge.</param>
public sealed record ScreenItem(string Text, double Left, double Top, double Right, double Bottom);
