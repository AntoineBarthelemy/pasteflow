using System.Runtime.InteropServices;
using PasteFlow.App.Interop;
using PasteFlow.App.Picking;

namespace PasteFlow.App.Tests.Picking;

public sealed class KeyboardTextInserterTests
{
    private const uint KeyUp = 0x2;
    private const uint Unicode = 0x4;

    [Fact]
    public void Keystrokes_TypesEachCharacterDownThenUp()
    {
        var inputs = KeyboardTextInserter.Keystrokes("Léa");

        Assert.Equal(6, inputs.Length);
        Assert.Equal(new ushort[] { 'L', 'L', 'é', 'é', 'a', 'a' }, inputs.Select(input => input.Union.Keyboard.Scan));
        Assert.Equal(new[] { Unicode, Unicode | KeyUp }, inputs.Take(2).Select(input => input.Union.Keyboard.Flags));
    }

    [Fact]
    public void Keystrokes_TypesLineBreaksAsShiftEnter()
    {
        var inputs = KeyboardTextInserter.Keystrokes("a\r\nb");

        Assert.Equal(8, inputs.Length);
        Assert.Equal(new ushort[] { 0x10, 0x0D, 0x0D, 0x10 }, inputs.Skip(2).Take(4).Select(input => input.Union.Keyboard.VirtualKey));
    }

    [Fact]
    public void PasteKeystrokes_PressShiftInsertThenReleaseBoth()
    {
        // Seen on 12/11/2026: a value typed key by key was not written in Windows Terminal; a terminal is pasted into
        var inputs = KeyboardTextInserter.PasteKeystrokes();

        Assert.Equal(new ushort[] { 0x10, 0x2D, 0x2D, 0x10 }, inputs.Select(input => input.Union.Keyboard.VirtualKey));
        Assert.Equal(new[] { false, false, true, true }, inputs.Select(input => (input.Union.Keyboard.Flags & KeyUp) != 0));
        Assert.All(inputs, input => Assert.Equal(0u, input.Union.Keyboard.Flags & Unicode));
    }

    [Fact]
    public void PasteKeystrokes_OutsideATerminal_PressCtrlVThenReleaseBoth()
    {
        var inputs = KeyboardTextInserter.PasteKeystrokes(isTerminal: false);

        Assert.Equal(new ushort[] { 0x11, 0x56, 0x56, 0x11 }, inputs.Select(input => input.Union.Keyboard.VirtualKey));
        Assert.Equal(new[] { false, false, true, true }, inputs.Select(input => (input.Union.Keyboard.Flags & KeyUp) != 0));
    }

    [Theory]
    [InlineData("Hélène Moreau", false)]
    [InlineData("helene.moreau@moreau-conseil.fr", false)]
    [InlineData("12 rue des Lilas, 51100 Reims", false)]
    [InlineData("FR76 3000 6000 0112 3456 7890 189", false)]
    [InlineData("Bonjour, je vous écris au sujet de la commande CMD-4471 livrée hier.", true)]
    [InlineData("Commande : CMD-4471\nTotal : 49,90 €", true)]
    public void IsPastedWhole_AValueIsTypedAndAPassagePastedAtOnce(string text, bool isPastedWhole)
    {
        // Seen by Antoine on 18/12/2026: a long passage typed key by key showed word after word in the Claude app
        Assert.Equal(isPastedWhole, KeyboardTextInserter.IsPastedWhole(text));
    }

    [Theory]
    [InlineData("WindowsTerminal", true)]
    [InlineData("powershell", true)]
    [InlineData("cmd", true)]
    [InlineData("mintty", true)]
    [InlineData("chrome", false)]
    [InlineData("notepad", false)]
    [InlineData("", false)]
    public void TerminalWindows_KnowsTheTerminals(string program, bool isTerminal)
    {
        Assert.Equal(isTerminal, TerminalWindows.IsTerminal(program));
    }

    [Fact]
    public void Keystrokes_TypesTabsAsSpaces()
    {
        var inputs = KeyboardTextInserter.Keystrokes("\t");

        Assert.All(inputs, input => Assert.Equal(' ', input.Union.Keyboard.Scan));
    }

    [Fact]
    public void Input_HasTheSizeWindowsExpects()
    {
        Assert.Equal(IntPtr.Size == 8 ? 40 : 28, Marshal.SizeOf<Input>());
    }
}
