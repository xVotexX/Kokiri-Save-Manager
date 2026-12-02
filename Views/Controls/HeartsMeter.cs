using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Kokiri_Save_Manager.Views.Controls;

/// <summary>
/// Draws a row of hearts: <see cref="MaxHearts"/> containers, filled up to <see cref="Hearts"/>
/// in quarter steps (the save stores hearts in quarters). Wraps after <see cref="PerRow"/> hearts.
/// </summary>
public sealed class HeartsMeter : Control
{
    // Original heart shape in a 24×24 box.
    private static readonly Geometry HeartShape = StreamGeometry.Parse(
        "M12,21.4 C12,21.4 2.6,15.6 1.6,9.6 C0.9,5.6 3.6,2.6 7,2.6 C9.2,2.6 10.8,3.8 12,5.6 C13.2,3.8 14.8,2.6 17,2.6 C20.4,2.6 23.1,5.6 22.4,9.6 C21.4,15.6 12,21.4 12,21.4 Z");

    // Lower part of the heart, drawn darker for a rounded look.
    private static readonly Geometry HeartShade = StreamGeometry.Parse(
        "M12,21.4 C12,21.4 2.6,15.6 1.6,9.6 C4,13.6 8,15.6 12,15.6 C16,15.6 20,13.6 22.4,9.6 C21.4,15.6 12,21.4 12,21.4 Z");

    private static readonly IBrush ShineBrush = new SolidColorBrush(Colors.White, 0.55);
    private static readonly IBrush ShadeBrush = new SolidColorBrush(Colors.Black, 0.16);

    public static readonly StyledProperty<double> HeartsProperty =
        AvaloniaProperty.Register<HeartsMeter, double>(nameof(Hearts));

    public static readonly StyledProperty<double> MaxHeartsProperty =
        AvaloniaProperty.Register<HeartsMeter, double>(nameof(MaxHearts));

    public static readonly StyledProperty<double> HeartSizeProperty =
        AvaloniaProperty.Register<HeartsMeter, double>(nameof(HeartSize), 14);

    public static readonly StyledProperty<int> PerRowProperty =
        AvaloniaProperty.Register<HeartsMeter, int>(nameof(PerRow), 10);

    public static readonly StyledProperty<IBrush?> FillProperty =
        AvaloniaProperty.Register<HeartsMeter, IBrush?>(nameof(Fill), Brushes.Crimson);

    public static readonly StyledProperty<IBrush?> EmptyProperty =
        AvaloniaProperty.Register<HeartsMeter, IBrush?>(nameof(Empty), Brushes.DimGray);

    public static readonly StyledProperty<IBrush?> OutlineProperty =
        AvaloniaProperty.Register<HeartsMeter, IBrush?>(nameof(Outline), Brushes.Black);

    static HeartsMeter()
    {
        AffectsRender<HeartsMeter>(HeartsProperty, MaxHeartsProperty, FillProperty, EmptyProperty, OutlineProperty);
        AffectsMeasure<HeartsMeter>(MaxHeartsProperty, HeartSizeProperty, PerRowProperty);
    }

    public double Hearts { get => GetValue(HeartsProperty); set => SetValue(HeartsProperty, value); }
    public double MaxHearts { get => GetValue(MaxHeartsProperty); set => SetValue(MaxHeartsProperty, value); }
    public double HeartSize { get => GetValue(HeartSizeProperty); set => SetValue(HeartSizeProperty, value); }
    public int PerRow { get => GetValue(PerRowProperty); set => SetValue(PerRowProperty, value); }
    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public IBrush? Empty { get => GetValue(EmptyProperty); set => SetValue(EmptyProperty, value); }
    public IBrush? Outline { get => GetValue(OutlineProperty); set => SetValue(OutlineProperty, value); }

    private int Count => double.IsFinite(MaxHearts) && MaxHearts > 0 ? (int)Math.Ceiling(Math.Min(MaxHearts, 40)) : 0;
    private double Step => HeartSize + 3;

    protected override Size MeasureOverride(Size availableSize)
    {
        var count = Count;
        if (count == 0)
            return default;
        var perRow = Math.Max(1, PerRow);
        var columns = Math.Min(count, perRow);
        var rows = (int)Math.Ceiling(count / (double)perRow);
        return new Size(columns * Step - 3, rows * Step - 3);
    }

    public override void Render(DrawingContext context)
    {
        var count = Count;
        var perRow = Math.Max(1, PerRow);
        var scale = HeartSize / 24.0;
        var pen = Outline is null ? null : new Pen(Outline, 1.2 / scale);

        for (var i = 0; i < count; i++)
        {
            var x = (i % perRow) * Step;
            var y = (i / perRow) * Step;
            // Quarter steps like the game: 0, .25, .5, .75, 1.
            var fill = Math.Clamp(Math.Floor((Hearts - i) * 4) / 4, 0, 1);

            using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, y)))
                context.DrawGeometry(Empty, pen, HeartShape);

            if (fill <= 0)
                continue;
            using (context.PushClip(new Rect(x, y, HeartSize * fill, HeartSize)))
            using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, y)))
            {
                context.DrawGeometry(Fill, pen, HeartShape);
                // a little shine on the left lobe and a darker bottom, so the hearts look rounded
                context.DrawGeometry(ShadeBrush, null, HeartShade);
                context.DrawEllipse(ShineBrush, null, new Point(7.4, 7.2), 2.6, 1.8);
            }
        }
    }
}
