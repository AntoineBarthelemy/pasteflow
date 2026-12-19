using System.IO;
using PasteFlow.App.Screen;
using PasteFlow.Core.Candidates;
using PasteFlow.Core.Picking;

namespace PasteFlow.App.Tests.Bench;

/// <summary>
/// Pastes one card of a dashboard shown in a real browser, as Antoine wanted to on 18/12/2026: the cards are plain
/// boxes, which the browser does not show as such to Windows.
/// </summary>
public sealed class BrowserElementsTests : IDisposable
{
    private const string Page = """
        <!doctype html><meta charset="utf-8"><title>Tableau des choix</title>
        <style>
          body { font: 15px/1.4 sans-serif; margin: 16px; }
          .item { border: 1px solid #ccc; border-radius: 8px; padding: 14px; margin: 0 0 12px; max-width: 560px; }
          .item p { margin: 4px 0; }
          .tag { font-size: 12px; background: #eef; padding: 2px 6px; border-radius: 4px; }
        </style>
        <h2>Décisions à prendre</h2>
        <div class="item"><span class="tag">Remplico</span><p>remontée hier à 16 h</p><p class="q">Remplico : 6 choix à faire</p><p>Le banc complet du navigateur a joué 67 scénarios.</p><button>Plus tard</button></div>
        <div class="item"><span class="tag">Polos</span><p>remontée ce matin</p><p class="q">Polos : prix du polo en précommande</p><p>Trois prix possibles, de 49 à 75 euros.</p><button>Plus tard</button></div>
        <p id="fin">Fin du tableau</p>
        """;

    private readonly string _file = Path.Combine(Path.GetTempPath(), $"pasteflow-cartes-{Guid.NewGuid():N}.html");

    [SkippableFact]
    public async Task ElementCut_PastesTheWholeCardAndNotThePage()
    {
        Skip.If(BrowserWindow.BrowserPath is null, "Aucun navigateur Edge ou Chrome sur cette machine.");
        File.WriteAllText(_file, Page);
        using var browser = BrowserWindow.Open(new Uri(_file), "Fin du tableau");

        var reading = await new UiAutomationWindowTextReader().ReadWithFallbackAsync(browser.Handle, 1, CancellationToken.None);
        Assert.NotNull(reading);
        var finder = new PassageFinder(new[] { reading! }, Array.Empty<Candidate>());

        var card = finder.Find("prix du polo", PassageCut.Element);

        Assert.True(
            card.Count > 0 && card[0].Text == "Polos\nremontée ce matin\nPolos : prix du polo en précommande\nTrois prix possibles, de 49 à 75 euros.\nPlus tard",
            $"Blocs lus : {string.Join(" || ", reading!.Elements)} ; trouvé : {string.Join(" || ", card.Select(passage => passage.Text))}");
    }

    public void Dispose()
    {
        File.Delete(_file);
    }
}
