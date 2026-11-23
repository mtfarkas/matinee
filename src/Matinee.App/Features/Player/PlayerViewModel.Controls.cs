using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Matinee.App.Features.Details;
using Matinee.Core;

namespace Matinee.App.Features.Player;

/// <summary>Issue #36: chapter navigation, percent seek, track cycling and the key help.</summary>
public sealed partial class PlayerViewModel
{
    /// <summary>Within this of a chapter's start, "previous chapter" goes to the one before (as mpv does).</summary>
    private static readonly TimeSpan ChapterRestartThreshold = TimeSpan.FromSeconds(3);

    /// <summary>A chapter must start this far past the position to count as "next" (a seek still landing).</summary>
    private static readonly TimeSpan ChapterAhead = TimeSpan.FromMilliseconds(500);

    /// <summary>The file has two or more chapters: the chapter buttons show.</summary>
    [ObservableProperty] public partial bool HasChapters { get; private set; }

    /// <summary>The key map is shown over the video.</summary>
    [ObservableProperty] public partial bool IsKeyHelpOpen { get; set; }

    /// <summary>The key help's rows, from the key map itself.</summary>
    public IReadOnlyList<PlayerKeyHelp> KeyHelp { get; } = PlayerKeys.Help();

    partial void OnIsKeyHelpOpenChanged(bool value)
    {
        if (value) ControlsVisible = true;
        else RestartHideTimer();
    }

    [RelayCommand]
    private void ToggleKeyHelp() => IsKeyHelpOpen = !IsKeyHelpOpen;

    private List<Chapter> OrderedChapters() => [.. Current.Source.Chapters.OrderBy(c => c.Start)];

    /// <summary>The start of the next chapter, if there's one after the position.</summary>
    [RelayCommand]
    private void NextChapter()
    {
        if (_player is not { } p) return;
        var chapters = OrderedChapters();
        var index = chapters.FindIndex(c => c.Start > p.State.Position + ChapterAhead);
        if (index >= 0) GoToChapter(p, chapters, index);
    }

    /// <summary>The start of this chapter, or of the one before when near this one's start.</summary>
    [RelayCommand]
    private void PreviousChapter()
    {
        if (_player is not { } p) return;
        var chapters = OrderedChapters();
        if (chapters.Count == 0) return;
        var position = p.State.Position;
        var current = chapters.FindLastIndex(c => c.Start <= position);
        if (current >= 0 && position - chapters[current].Start > ChapterRestartThreshold) GoToChapter(p, chapters, current);
        else if (current > 0) GoToChapter(p, chapters, current - 1);
        else p.Seek(TimeSpan.Zero);
    }

    private void GoToChapter(Core.Playback.IPlayer player, List<Chapter> chapters, int index)
    {
        player.Seek(chapters[index].Start);
        var name = chapters[index].Name;
        ShowNotice(string.IsNullOrWhiteSpace(name) ? $"Chapter {index + 1}" : name);
    }

    private void SeekPercent(int percent) => SeekTo(percent / 100.0);

    /// <summary>The next subtitle option ("Off" included), picked as the track menu would (so it's remembered).</summary>
    private void CycleSubtitles()
    {
        var options = Tracks.SubtitleOptions;
        if (options.Count <= 1)
        {
            ShowNotice("No subtitles");
            return;
        }
        var next = NextOf(options, Tracks.SelectedSubtitle);
        Tracks.SelectedSubtitle = next;
        ShowNotice(next.Subtitle is null ? "Subtitles off" : $"Subtitles: {next.Label}");
    }

    /// <summary>The next audio track, picked as the track menu would (so it's remembered).</summary>
    private void CycleAudio()
    {
        var options = Tracks.AudioOptions;
        if (options.Count <= 1)
        {
            ShowNotice("Only one audio track");
            return;
        }
        var next = NextOf(options, Tracks.SelectedAudio);
        Tracks.SelectedAudio = next;
        ShowNotice($"Audio: {next.Label}");
    }

    private static TrackOption NextOf(IList<TrackOption> options, TrackOption? selected) =>
        options[(options.IndexOf(selected!) + 1) % options.Count];

    // ---- Auto-skip ----

    private static readonly TimeSpan AutoSkippedNoteFor = TimeSpan.FromSeconds(5);
    private ITimer? _autoSkipTimer;

    /// <summary>"Skipped intro" / "Skipped credits" with an Undo button, for a few seconds after an auto-skip.</summary>
    [ObservableProperty] public partial string? AutoSkippedLabel { get; private set; }

    private void OnAutoSkipped(Core.SkipSegment segment)
    {
        AutoSkippedLabel = segment.Kind == Core.SegmentKind.Intro ? "Skipped intro" : "Skipped credits";
        _autoSkipTimer?.Dispose();
        _autoSkipTimer = _time.CreateTimer(_ => _post(() => AutoSkippedLabel = null), null, AutoSkippedNoteFor,
            Timeout.InfiniteTimeSpan);
    }

    [RelayCommand]
    private void UndoAutoSkip()
    {
        _autoSkipTimer?.Dispose();
        AutoSkippedLabel = null;
        _session?.UndoAutoSkip();
    }
}
