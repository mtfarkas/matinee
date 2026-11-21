using Matinee.App.Features.Cards;

namespace Matinee.App.Tests;

public sealed class RowScrollTests
{
    [Fact] public void FocusOffsetPutsCardAtLeftEdge() => Assert.Equal(5 * 336, RowScroll.FocusOffset(5, 320, 16, 1000, 20 * 336));
    [Fact] public void FocusOffsetClampsAtEnd() => Assert.Equal(20 * 336 - 1000, RowScroll.FocusOffset(19, 320, 16, 1000, 20 * 336));
    [Fact] public void FocusOffsetWhenAllFit() => Assert.Equal(0, RowScroll.FocusOffset(2, 320, 16, 2000, 3 * 336));

    // At offset 0, viewport 1000: cards 0,1 full (0..656), card 2 (672..992) fits, card 3 is cut.
    [Fact] public void ForwardFromEdgeStartsAtFirstCutCard() => Assert.Equal(3 * 336, RowScroll.Forward(0, 1000, 20 * 336, 320, 16));

    // Mid-card: offset 500 -> visible 500..1500; card 4 (1344..1664) is the first not fully visible.
    [Fact] public void ForwardFromMidCardSnapsToCardStart() => Assert.Equal(4 * 336, RowScroll.Forward(500, 1000, 20 * 336, 320, 16));

    // Back from 4*336=1344: last card starting before 1344 is card 3 (1008..1328); smallest start keeping it in view: 336.
    [Fact] public void BackShowsLastHiddenCardFully() => Assert.Equal(336, RowScroll.Back(4 * 336, 1000, 20 * 336, 320, 16));

    // Back from 500: card 1 (336..656) starts before 500 -> 0.
    [Fact] public void BackFromMidCardSnapsToCardStart() => Assert.Equal(0, RowScroll.Back(500, 1000, 20 * 336, 320, 16));

    [Fact] public void ForwardClampsAtEnd() => Assert.Equal(20 * 336 - 1000, RowScroll.Forward(17 * 336, 1000, 20 * 336, 320, 16));

    [Fact]
    public void NarrowViewportStillAdvances()
    {
        Assert.Equal(336, RowScroll.Forward(0, 200, 20 * 336, 320, 16));     // card wider than viewport: next card
        Assert.Equal(336, RowScroll.Back(2 * 336, 200, 20 * 336, 320, 16)); // previous card, not stuck
    }

    [Fact]
    public void ArrowVisibility()
    {
        Assert.False(RowScroll.CanGoBack(0));
        Assert.True(RowScroll.CanGoBack(10));
        Assert.True(RowScroll.CanGoForward(0, 1000, 20 * 336));
        Assert.False(RowScroll.CanGoForward(20 * 336 - 1000, 1000, 20 * 336));
        Assert.False(RowScroll.CanGoForward(0, 2000, 3 * 336));
    }
}
