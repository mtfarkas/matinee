using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Matinee.Core;

namespace Matinee.App.Images;

/// <summary>
/// Attached properties that load a server image into an <see cref="Image"/>:
/// <c>&lt;Image img:RemoteImage.Source="{Binding Poster}" img:RemoteImage.DecodeWidth="150" Classes="remote" /&gt;</c>.
/// A change of either property cancels the previous load (a recycled grid cell never shows the old item's art).
/// A null source leaves the image empty, so the card's placeholder behind it shows.
/// </summary>
public static class RemoteImage
{
    public static readonly AttachedProperty<ImageRef?> SourceProperty =
        AvaloniaProperty.RegisterAttached<Image, ImageRef?>("Source", typeof(RemoteImage));

    public static readonly AttachedProperty<double> DecodeWidthProperty =
        AvaloniaProperty.RegisterAttached<Image, double>("DecodeWidth", typeof(RemoteImage), 320);

    private static readonly AttachedProperty<CancellationTokenSource?> LoadProperty =
        AvaloniaProperty.RegisterAttached<Image, CancellationTokenSource?>("Load", typeof(RemoteImage));

    static RemoteImage()
    {
        SourceProperty.Changed.AddClassHandler<Image>((image, _) => Refresh(image));
        DecodeWidthProperty.Changed.AddClassHandler<Image>((image, _) => Refresh(image));
    }

    /// <summary>Set once by the composition root.</summary>
    public static ImageLoader? Loader { get; set; }

    public static ImageRef? GetSource(Image image) => image.GetValue(SourceProperty);
    public static void SetSource(Image image, ImageRef? value) => image.SetValue(SourceProperty, value);
    public static double GetDecodeWidth(Image image) => image.GetValue(DecodeWidthProperty);
    public static void SetDecodeWidth(Image image, double value) => image.SetValue(DecodeWidthProperty, value);

    private static void Refresh(Image image)
    {
        image.GetValue(LoadProperty)?.Cancel();
        image.SetValue(LoadProperty, null);
        image.Source = null;

        if (GetSource(image) is not { } source || Loader is not { } loader) return;
        var scaling = TopLevel.GetTopLevel(image)?.RenderScaling ?? 1.0;
        var bucket = ImageSizes.Bucket(GetDecodeWidth(image), scaling);

        if (loader.TryGetCached(source, bucket, out var cached))
        {
            image.Opacity = 1;
            image.Source = cached;
            return;
        }

        var cts = new CancellationTokenSource();
        image.SetValue(LoadProperty, cts);
        image.Opacity = 0;
        _ = LoadAsync(image, loader, source, bucket, cts);
    }

    private static async Task LoadAsync(Image image, ImageLoader loader, ImageRef source, int bucket, CancellationTokenSource cts)
    {
        try
        {
            var bitmap = await loader.LoadAsync(source, bucket, cts.Token).ConfigureAwait(false);
            if (bitmap is null) return;
            Dispatcher.UIThread.Post(() =>
            {
                if (cts.IsCancellationRequested || GetSource(image) != source) return;
                image.Source = bitmap;
                image.Opacity = 1; // fades in via the Image.remote transition
            });
        }
        catch (OperationCanceledException)
        {
        }
    }
}
