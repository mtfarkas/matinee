using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Matinee.Core;
using Matinee.App.Diagnostics;

namespace Matinee.App.Images;

/// <summary>
/// Attached properties that load a server image into an <see cref="Image"/>:
/// <c>&lt;Image img:RemoteImage.Source="{Binding Poster}" img:RemoteImage.DecodeWidth="150" Classes="remote" /&gt;</c>.
/// A change of either property cancels the previous load (a recycled grid cell never shows the old item's art).
/// The image holds its bitmap only while it's in the visual tree, so the cache can dispose bitmaps nothing shows.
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

    private static readonly AttachedProperty<Bitmap?> ShownProperty =
        AvaloniaProperty.RegisterAttached<Image, Bitmap?>("Shown", typeof(RemoteImage));

    private static readonly AttachedProperty<bool> HookedProperty =
        AvaloniaProperty.RegisterAttached<Image, bool>("Hooked", typeof(RemoteImage));

    static RemoteImage()
    {
        SourceProperty.Changed.AddClassHandler<Image>((image, _) => Refresh(image));
        DecodeWidthProperty.Changed.AddClassHandler<Image>((image, _) => Refresh(image));
    }

    /// <summary>Set once at app startup (App.OnFrameworkInitializationCompleted); null in tests unless one sets it.</summary>
    public static ImageLoader? Loader { get; set; }

    public static ImageRef? GetSource(Image image) => image.GetValue(SourceProperty);
    public static void SetSource(Image image, ImageRef? value) => image.SetValue(SourceProperty, value);
    public static double GetDecodeWidth(Image image) => image.GetValue(DecodeWidthProperty);
    public static void SetDecodeWidth(Image image, double value) => image.SetValue(DecodeWidthProperty, value);

    private static void Refresh(Image image)
    {
        Hook(image);
        Clear(image);
        // Not on screen yet: load when attached (the render scaling is only known then).
        if (GetSource(image) is not { } source || Loader is not { } loader || TopLevel.GetTopLevel(image) is not { } top) return;
        var bucket = ImageSizes.Bucket(GetDecodeWidth(image), top.RenderScaling);

        if (loader.TryAcquireCached(source, bucket, out var cached))
        {
            Show(image, cached);
            return;
        }

        var cts = new CancellationTokenSource();
        image.SetValue(LoadProperty, cts);
        image.Opacity = 0;
        LoadAsync(image, loader, source, bucket, cts).Forget();
    }

    private static async Task LoadAsync(Image image, ImageLoader loader, ImageRef source, int bucket, CancellationTokenSource cts)
    {
        try
        {
            var bitmap = await loader.AcquireAsync(source, bucket, cts.Token).ConfigureAwait(false);
            if (bitmap is null) return;
            Dispatcher.UIThread.Post(() =>
            {
                if (cts.IsCancellationRequested || GetSource(image) != source) loader.Release(bitmap);
                else Show(image, bitmap);
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            // An image failing to load is normal on a flaky network: the card's placeholder stays.
        }
    }

    private static void Show(Image image, Bitmap bitmap)
    {
        image.SetValue(ShownProperty, bitmap);
        image.Source = bitmap;
        image.Opacity = 1; // fades in via the Image.remote transition when the load started at 0
    }

    /// <summary>Cancels any load and gives the displayed bitmap back to the cache.</summary>
    private static void Clear(Image image)
    {
        if (image.GetValue(LoadProperty) is { } load)
        {
            load.Cancel();
            load.Dispose();
        }
        image.SetValue(LoadProperty, null);
        image.Source = null;
        if (image.GetValue(ShownProperty) is { } shown)
        {
            image.SetValue(ShownProperty, null);
            Loader?.Release(shown);
        }
    }

    private static void Hook(Image image)
    {
        if (image.GetValue(HookedProperty)) return;
        image.SetValue(HookedProperty, true);
        // The bucket depends on the window's render scaling: reload when it changes (moved to a monitor with
        // different DPI), or the poster stays decoded for the old scale and looks blurry.
        TopLevel? top = null;
        void OnScalingChanged(object? sender, EventArgs e) => Refresh(image);
        image.AttachedToVisualTree += (_, _) =>
        {
            top = TopLevel.GetTopLevel(image);
            if (top is not null) top.ScalingChanged += OnScalingChanged;
            Refresh(image);
        };
        image.DetachedFromVisualTree += (_, _) =>
        {
            if (top is not null) top.ScalingChanged -= OnScalingChanged;
            top = null;
            Clear(image);
        };
        if (TopLevel.GetTopLevel(image) is { } attached)
        {
            top = attached;
            top.ScalingChanged += OnScalingChanged;
        }
    }
}
