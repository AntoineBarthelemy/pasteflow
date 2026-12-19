using PasteFlow.Core.Screen;

namespace PasteFlow.Core.Tests.Screen;

public sealed class PageElementsTests
{
    [Fact]
    public void Group_CardsOneUnderTheOther_AreSeparatedByTheirWiderSpace()
    {
        // Two cards of a dashboard: 20 px lines 6 px apart inside a card, 40 px between the cards
        var items = new[]
        {
            new ScreenItem("Décisions", 10, 0, 200, 30),
            new ScreenItem("Remplico", 20, 70, 90, 90),
            new ScreenItem("remontée hier", 20, 96, 160, 116),
            new ScreenItem("Remplico : 6 choix à faire", 20, 122, 300, 142),
            new ScreenItem("Plus tard", 20, 150, 100, 176),
            new ScreenItem("Polos", 20, 216, 70, 236),
            new ScreenItem("Polos : prix du polo", 20, 242, 260, 262),
            new ScreenItem("Plus tard", 20, 270, 100, 296),
        };

        var elements = PageElements.Group(items);

        Assert.Equal(
            new[] { "Remplico\nremontée hier\nRemplico : 6 choix à faire\nPlus tard", "Polos\nPolos : prix du polo\nPlus tard" },
            elements);
    }

    [Fact]
    public void Group_CardsSideBySide_AreTwoBlocks()
    {
        // The reading order goes down the left card, then up to the top of the right one
        var items = new[]
        {
            new ScreenItem("Lundi", 0, 0, 80, 20),
            new ScreenItem("Cours de 8 h à 12 h", 0, 26, 180, 46),
            new ScreenItem("Mardi", 220, 0, 300, 20),
            new ScreenItem("Stage", 220, 26, 300, 46),
        };

        Assert.Equal(new[] { "Lundi\nCours de 8 h à 12 h", "Mardi\nStage" }, PageElements.Group(items));
    }

    [Fact]
    public void Group_ALabelAndItsValueOnOneLine_StayTogether()
    {
        var items = new[]
        {
            new ScreenItem("Client :", 0, 0, 60, 20),
            new ScreenItem("Hélène Moreau", 70, 0, 200, 20),
            new ScreenItem("Ville :", 0, 26, 50, 46),
            new ScreenItem("Reims", 60, 26, 120, 46),
        };

        Assert.Equal(new[] { "Client :\nHélène Moreau\nVille :\nReims" }, PageElements.Group(items));
    }

    [Fact]
    public void Group_ATextAlone_IsNoBlock()
    {
        var items = new[]
        {
            new ScreenItem("Titre", 0, 0, 80, 20),
            new ScreenItem("Un paragraphe loin du titre", 0, 100, 300, 120),
        };

        Assert.Empty(PageElements.Group(items));
    }
}
