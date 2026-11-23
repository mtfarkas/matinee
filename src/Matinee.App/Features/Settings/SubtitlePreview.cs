using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Matinee.Core.Settings;

namespace Matinee.App.Features.Settings;

/// <summary>
/// A sample subtitle line on a dark 16:9 frame, drawn roughly the way libass draws mpv's style: the font at
/// <c>sub-font-size</c> 38 × <see cref="Scale"/> per 720 lines of the frame, the outline stroked around the glyphs, the
/// shadow offset down-right, the box behind, and <c>sub-pos</c> placing the line. An approximation, not mpv's output.
/// </summary>
public sealed class SubtitlePreview : Control
{
    public const string Sample = "The quick brown fox jumps over the lazy dog.";

    private const double MpvFontSize = 38, MpvMarginY = 22, ReferenceHeight = 720;
    private static readonly Color BackColor = Color.Parse("#AF000000"); // mpv's sub-back-color: shadow and box

    public static readonly StyledProperty<SubtitleStyle> SubtitleStyleProperty =
        AvaloniaProperty.Register<SubtitlePreview, SubtitleStyle>(nameof(SubtitleStyle), SubtitleStyle.Default);

    public static readonly StyledProperty<double> ScaleProperty =
        AvaloniaProperty.Register<SubtitlePreview, double>(nameof(Scale), 1.0);

    static SubtitlePreview() => AffectsRender<SubtitlePreview>(SubtitleStyleProperty, ScaleProperty);

    public SubtitleStyle SubtitleStyle
    {
        get => GetValue(SubtitleStyleProperty);
        set => SetValue(SubtitleStyleProperty, value);
    }

    public double Scale
    {
        get => GetValue(ScaleProperty);
        set => SetValue(ScaleProperty, value);
    }

    /// <summary>Where the line was last drawn (tests check the position follows <c>sub-pos</c>).</summary>
    internal Rect TextBounds { get; private set; }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.Parse("#3A4150"), 0), new GradientStop(Color.Parse("#14161C"), 1) },
        }, bounds);
        if (bounds.Height <= 0 || bounds.Width <= 0) return;

        var style = SubtitleStyle.Normalize();
        var k = bounds.Height / ReferenceHeight;
        var text = new FormattedText(Sample, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily(style.Font == SubtitleStyle.Default.Font ? "Segoe UI, Arial" : style.Font)),
            Math.Max(1, MpvFontSize * Math.Max(0.1, Scale) * k), Brushes.White)
        {
            MaxTextWidth = Math.Max(1, bounds.Width - 24),
            TextAlignment = TextAlignment.Center,
        };
        // sub-pos 100 puts the line's bottom at the bottom margin, 0 its top at the top margin.
        var margin = MpvMarginY * k;
        var free = Math.Max(0, bounds.Height - 2 * margin - text.Height);
        var origin = new Point((bounds.Width - text.MaxTextWidth) / 2, margin + free * style.Position / 100);
        TextBounds = new Rect(origin.X + (text.MaxTextWidth - text.Width) / 2, origin.Y, text.Width, text.Height);

        var outline = style.OutlineSize * k;
        if (style.BackgroundBox)
            context.FillRectangle(new SolidColorBrush(BackColor), TextBounds.Inflate(Math.Max(outline, 2 * k)));
        if (text.BuildGeometry(origin) is not { } glyphs) return;

        var pen = outline > 0
            ? new Pen(new SolidColorBrush(Color.Parse(style.OutlineColor)), 2 * outline, lineJoin: PenLineJoin.Round)
            : null;
        if (style.ShadowOffset > 0)
        {
            var offset = style.ShadowOffset * k;
            using (context.PushTransform(Matrix.CreateTranslation(offset, offset)))
                context.DrawGeometry(new SolidColorBrush(BackColor), pen is null ? null : new Pen(new SolidColorBrush(BackColor), pen.Thickness, lineJoin: PenLineJoin.Round), glyphs);
        }
        if (pen is not null) context.DrawGeometry(null, pen, glyphs);
        context.DrawGeometry(new SolidColorBrush(Color.Parse(style.TextColor)), null, glyphs);
    }
}
