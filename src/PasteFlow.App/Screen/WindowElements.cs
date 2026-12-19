using System.Runtime.InteropServices;
using System.Windows.Automation;
using PasteFlow.Core.Screen;

namespace PasteFlow.App.Screen;

/// <summary>
/// Reads the blocks a page shows, such as the cards of a dashboard or the boxes of a site, so that one of them can be
/// pasted whole (asked by Antoine on 18/12/2026).
/// </summary>
/// <remarks>
/// A card made of plain boxes has no place of its own in what Windows reads of a web page (Chrome, 19/12/2026): the
/// texts and buttons of the pages are read with where they sit, scrolled out of sight or not, and grouped as the screen
/// shows them. A tab hidden behind another is not part of the page read.
/// </remarks>
internal static class WindowElements
{
    /// <summary>
    /// The largest number of texts read in a window.
    /// </summary>
    internal const int MaxItems = 3000;

    private static readonly Condition DocumentCondition =
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document);

    private static readonly Condition ItemCondition = new OrCondition(
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text),
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));

    /// <summary>
    /// Reads the blocks of the pages of a window.
    /// </summary>
    /// <param name="handle">The window.</param>
    /// <returns>The text of each block, its texts one per line; empty when the window has no page or shows no block.</returns>
    public static IReadOnlyList<string> Read(IntPtr handle)
    {
        var elements = new List<string>();
        try
        {
            var window = AutomationElement.FromHandle(handle);
            foreach (AutomationElement document in window.FindAll(TreeScope.Descendants, DocumentCondition))
            {
                var request = new CacheRequest { AutomationElementMode = AutomationElementMode.None };
                request.Add(AutomationElement.NameProperty);
                request.Add(AutomationElement.BoundingRectangleProperty);
                AutomationElementCollection found;
                using (request.Activate())
                {
                    found = document.FindAll(TreeScope.Descendants, ItemCondition);
                }

                var items = new List<ScreenItem>();
                foreach (AutomationElement element in found)
                {
                    if (items.Count == MaxItems)
                    {
                        break;
                    }

                    if (element.GetCachedPropertyValue(AutomationElement.NameProperty) is string text && !string.IsNullOrWhiteSpace(text)
                        && element.GetCachedPropertyValue(AutomationElement.BoundingRectangleProperty) is System.Windows.Rect place && !place.IsEmpty)
                    {
                        items.Add(new ScreenItem(text, place.Left, place.Top, place.Right, place.Bottom));
                    }
                }

                elements.AddRange(PageElements.Group(items));
            }
        }
        catch (Exception exception) when (exception is ElementNotAvailableException or COMException or InvalidOperationException or ArgumentException)
        {
            // A window closed or answering badly: its text is pasted by line or by page
        }

        return elements;
    }
}
