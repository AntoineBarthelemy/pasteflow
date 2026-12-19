namespace PasteFlow.Core.Screen;

/// <summary>
/// Groups the texts of a page into the blocks the screen shows, such as the cards of a dashboard, the boxes of a page
/// or the sections of a document, from where each text sits on screen.
/// </summary>
/// <remarks>
/// <para>A web page does not tell where a card starts: a card made of plain boxes has no place of its own in what
/// Windows reads of the page (seen in Chrome on 19/12/2026). The screen shows it, though: the texts of one card are
/// close to each other, and a wider space, or another column, separates two cards.</para>
/// <para>Each text follows the previous one in the reading order. It stays in the same block when it is on the same
/// line close after it, or just below it, less than a line apart, in the same column.</para>
/// </remarks>
public static class PageElements
{
    /// <summary>
    /// The space between two texts of one block, in lines of text: a wider space starts another block.
    /// </summary>
    private const double MaxGapInLines = 1.2;

    private const int MaxItems = 5000;

    /// <summary>
    /// Groups texts, in their reading order, into the blocks of the page.
    /// </summary>
    /// <param name="items">The texts of the page with where they sit, in reading order.</param>
    /// <returns>The text of each block of at least two texts, its texts one per line, in reading order.</returns>
    public static IReadOnlyList<string> Group(IReadOnlyList<ScreenItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        var placed = items
            .Take(MaxItems)
            .Where(item => !string.IsNullOrWhiteSpace(item.Text) && item.Bottom > item.Top && item.Right > item.Left)
            .ToList();
        var elements = new List<string>();
        if (placed.Count < 2)
        {
            return elements;
        }

        // The height of a line of text: the usual height of a text of the page, a long paragraph counting as one
        var heights = placed.Select(item => item.Bottom - item.Top).Order().ToList();
        var lineHeight = heights[heights.Count / 4];

        var block = new List<ScreenItem> { placed[0] };
        double left = placed[0].Left;
        double right = placed[0].Right;
        for (var index = 1; index < placed.Count; index++)
        {
            var previous = block[^1];
            var item = placed[index];
            if (IsInTheSameBlock(previous, item, left, right, lineHeight))
            {
                block.Add(item);
                left = Math.Min(left, item.Left);
                right = Math.Max(right, item.Right);
                continue;
            }

            Add(elements, block);
            block = new List<ScreenItem> { item };
            left = item.Left;
            right = item.Right;
        }

        Add(elements, block);
        return elements;
    }

    private static bool IsInTheSameBlock(ScreenItem previous, ScreenItem item, double left, double right, double lineHeight)
    {
        // On the same line, close after it: a label and its value, a tag and its title
        var isOnTheSameLine = item.Top < previous.Bottom && item.Bottom > previous.Top;
        if (isOnTheSameLine)
        {
            return item.Left >= previous.Left && item.Left - previous.Right < 3 * lineHeight;
        }

        // Below it in the same column, less than a line apart; a text higher up starts another column
        var gap = item.Top - previous.Bottom;
        var isInTheColumn = item.Left < right && item.Right > left;
        return isInTheColumn && gap > -lineHeight / 2 && gap < MaxGapInLines * lineHeight;
    }

    private static void Add(List<string> elements, List<ScreenItem> block)
    {
        if (block.Count < 2)
        {
            return;
        }

        var text = string.Join('\n', block.Select(item => item.Text.Trim()));
        if (!elements.Contains(text, StringComparer.Ordinal))
        {
            elements.Add(text);
        }
    }
}
