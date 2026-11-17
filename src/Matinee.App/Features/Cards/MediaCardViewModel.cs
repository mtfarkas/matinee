using CommunityToolkit.Mvvm.Input;
using Matinee.App.Formatting;
using Matinee.Core;

namespace Matinee.App.Features.Cards;

public enum CardShape { Poster, Landscape }

/// <summary>Where a card's clicks go (the shell).</summary>
public interface ICardActions
{
    void Open(MediaItem item);
    Task PlayAsync(MediaItem item);
}

/// <summary>One card: a 2:3 poster or a 16:9 landscape tile with an optional progress bar.</summary>
public sealed partial class MediaCardViewModel
{
    private readonly ICardActions _actions;

    public MediaCardViewModel(MediaItem item, CardShape shape, ICardActions actions, string? subtitle = null, string? title = null)
    {
        Item = item;
        Shape = shape;
        _actions = actions;
        Image = shape == CardShape.Poster ? item.Poster : item.Landscape ?? item.Backdrop;
        Title = title ?? (item.Kind == MediaItemKind.Episode && shape == CardShape.Landscape ? item.SeriesName ?? item.Name : item.Name);
        Subtitle = subtitle ?? (shape == CardShape.Landscape ? Labels.NextUp(item) : null);
        Progress = Labels.Progress(item);
    }

    public MediaItem Item { get; }
    public CardShape Shape { get; }
    public ImageRef? Image { get; }
    public string Title { get; }
    public string? Subtitle { get; }
    public double? Progress { get; }
    public bool HasProgress => Progress is not null;
    public bool Played => Item.Played;

    /// <summary>The kind icon shown while there's no image (or none exists).</summary>
    public string PlaceholderIcon => Item.Kind switch
    {
        MediaItemKind.Movie => "IconMovies",
        MediaItemKind.Series or MediaItemKind.Season or MediaItemKind.Episode => "IconShows",
        _ => "IconFolder",
    };

    [RelayCommand]
    private void Open() => _actions.Open(Item);

    [RelayCommand]
    private Task PlayAsync() => _actions.PlayAsync(Item);
}
