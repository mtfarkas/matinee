using System.Collections;
using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input.GestureRecognizers;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Matinee.App.Features.Cards;

namespace Matinee.App.Tests;

public sealed class CardRowTests
{
    private static (Window Window, CardRow Row) Host(IEnumerable items, int? focus)
    {
        var row = new CardRow
        {
            ItemWidth = 320,
            ImageHeight = 180,
            ItemsSource = items,
            FocusIndex = focus,
            ItemTemplate = new FuncDataTemplate<object>((_, _) => new Border { Width = 320, Height = 180, Background = Brushes.Gray }),
        };
        var window = new Window { Width = 1200, Height = 600, Content = row };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, row);
    }

    private static List<int> Items(int n) => Enumerable.Range(0, n).ToList();

    [AvaloniaFact]
    public void FocusPutsItemFirst()
    {
        var (w, row) = Host(Items(30), 10);
        Assert.Equal(10 * 336, row.Scroller.Offset.X);
        w.Close();
    }

    [AvaloniaFact]
    public void FocusNearEndClampsToEnd()
    {
        var (w, row) = Host(Items(30), 29);
        Assert.Equal(row.Scroller.Extent.Width - row.Scroller.Viewport.Width, row.Scroller.Offset.X);
        w.Close();
    }

    [AvaloniaFact]
    public void NoFocusStartsAtBeginning()
    {
        var (w, row) = Host(Items(30), null);
        Assert.Equal(0, row.Scroller.Offset.X);
        Assert.False(row.BackArrow.IsVisible);
        Assert.True(row.ForwardArrow.IsVisible);
        w.Close();
    }

    [AvaloniaFact]
    public void ReloadReappliesFocus()
    {
        var items = new ObservableCollection<int>(Items(30));
        var (w, row) = Host(items, 10);
        row.Scroller.Offset = new Vector(0, 0);
        Dispatcher.UIThread.RunJobs();
        items.Clear();
        foreach (var i in Items(30)) items.Add(i);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(10 * 336, row.Scroller.Offset.X);
        w.Close();
    }

    [AvaloniaFact]
    public void AppendingWhileScrolledKeepsOffset()
    {
        var items = new ObservableCollection<int>(Items(30));
        var (w, row) = Host(items, 10);
        row.Scroller.Offset = new Vector(0, 0);
        Dispatcher.UIThread.RunJobs();
        items.Add(30);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0, row.Scroller.Offset.X);
        w.Close();
    }

    [AvaloniaFact]
    public void ArrowsAreNotKeyboardTabStops()
    {
        var (w, row) = Host(Items(30), null);
        Assert.False(row.BackArrow.Focusable);
        Assert.False(row.ForwardArrow.Focusable);
        w.Close();
    }

    [AvaloniaFact]
    public void ArrowsAreClickableOnlyWhileHovered()
    {
        var (w, row) = Host(Items(30), null);
        w.MouseMove(new Point(5000, 5000));
        Dispatcher.UIThread.RunJobs();
        Assert.False(row.ForwardArrow.IsHitTestVisible);

        w.MouseMove(new Point(600, 100)); // over the row
        Dispatcher.UIThread.RunJobs();
        Assert.True(row.IsPointerOver);
        Assert.True(row.ForwardArrow.IsHitTestVisible);
        Assert.True(row.ForwardArrow.IsEffectivelyVisible);
        w.Close();
    }

    [AvaloniaFact]
    public void ForwardArrowSnapsToNextCard()
    {
        var (w, row) = Host(Items(30), null);
        var s = row.Scroller;
        var expected = RowScroll.Forward(0, s.Viewport.Width, s.Extent.Width, 320, 16);
        row.ForwardArrow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.True(expected > 0);
        Assert.Equal(expected, s.Offset.X);
        w.Close();
    }

    [AvaloniaFact]
    public void OnlyVisibleCardsAreCreated()
    {
        var (w, row) = Host(Items(500), null);
        var items = row.GetVisualDescendants().OfType<ItemsControl>().Single();
        Assert.True(items.GetRealizedContainers().Count() < 20);
        w.Close();
    }

    [AvaloniaFact]
    public void TouchPanningIsEnabled()
    {
        var (w, row) = Host(Items(30), null);
        var presenter = row.Scroller.GetVisualDescendants().OfType<ScrollContentPresenter>().First();
        var recognizer = presenter.GestureRecognizers.OfType<ScrollGestureRecognizer>().Single();
        Assert.True(recognizer.CanHorizontallyScroll);
        Assert.True(row.Scroller.IsScrollChainingEnabled);
        w.Close();
    }
}
