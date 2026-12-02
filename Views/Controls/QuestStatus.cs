using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Kokiri_Save_Manager.Views.Controls;

/// <summary>
/// The quest status of a slot: the three spiritual stones in a row and – as soon as at least one medallion is
/// owned – the six medallion sockets around them in a hexagon (clockwise from the top: Light, Forest, Fire,
/// Water, Spirit, Shadow). Missing stones are drawn as silhouettes, missing medallions as empty sockets.
/// Everything is original vector art, drawn in code after the item designs.
/// </summary>
public sealed class QuestStatus : Control
{
    /// <summary>Kokiri's Emerald, Goron's Ruby, Zora's Sapphire.</summary>
    public static readonly StyledProperty<IReadOnlyList<bool>?> StonesProperty =
        AvaloniaProperty.Register<QuestStatus, IReadOnlyList<bool>?>(nameof(Stones));

    /// <summary>Forest, Fire, Water, Shadow, Spirit, Light (order of SaveKeys.Progress.Medallions).</summary>
    public static readonly StyledProperty<IReadOnlyList<bool>?> MedallionsProperty =
        AvaloniaProperty.Register<QuestStatus, IReadOnlyList<bool>?>(nameof(Medallions));

    public static readonly StyledProperty<double> ScaleProperty =
        AvaloniaProperty.Register<QuestStatus, double>(nameof(Scale), 1.0);

    /// <summary>Colour of missing stones and of empty medallion sockets.</summary>
    public static readonly StyledProperty<IBrush?> EmptyProperty =
        AvaloniaProperty.Register<QuestStatus, IBrush?>(nameof(Empty), Brushes.DimGray);

    /// <summary>Colour of the thin hexagon that connects the medallion sockets.</summary>
    public static readonly StyledProperty<IBrush?> FrameProperty =
        AvaloniaProperty.Register<QuestStatus, IBrush?>(nameof(Frame), Brushes.Gray);

    static QuestStatus()
    {
        AffectsRender<QuestStatus>(StonesProperty, MedallionsProperty, ScaleProperty, EmptyProperty, FrameProperty);
        AffectsMeasure<QuestStatus>(MedallionsProperty, ScaleProperty);
    }

    public IReadOnlyList<bool>? Stones { get => GetValue(StonesProperty); set => SetValue(StonesProperty, value); }
    public IReadOnlyList<bool>? Medallions { get => GetValue(MedallionsProperty); set => SetValue(MedallionsProperty, value); }
    public double Scale { get => GetValue(ScaleProperty); set => SetValue(ScaleProperty, value); }
    public IBrush? Empty { get => GetValue(EmptyProperty); set => SetValue(EmptyProperty, value); }
    public IBrush? Frame { get => GetValue(FrameProperty); set => SetValue(FrameProperty, value); }

    // ---- Layout (unscaled units) ----
    private const double StoneSpacing = 21;     // distance between the stone centres when they are on their own
    private const double RingStoneScale = 0.85; // inside the hexagon the stones are a bit smaller …
    private const double RingStoneSpacing = 14.5; // … and closer together
    private const double MedallionRadius = 8;
    private const double RingRadius = 30.5;     // regular hexagon: centre → socket
    private const double RingX = RingRadius * 0.866, RingY = RingRadius;
    private static readonly Size StonesOnly = new(2 * StoneSpacing + 19, 20);
    private static readonly Size WithMedallions = new(2 * RingX + 2 * MedallionRadius + 2, 2 * RingY + 2 * MedallionRadius + 2);

    /// <summary>Without medallions the stones have the space to themselves and are drawn larger.</summary>
    private const double StonesOnlyBoost = 1.3;

    // Fixed places, clockwise from the top: Light, Forest (upper right), Fire (lower right), Water (bottom),
    // Spirit (lower left), Shadow (upper left). Index into Medallions (Forest 0, Fire 1, Water 2, Shadow 3, Spirit 4, Light 5).
    private static readonly (int Index, double X, double Y)[] Sockets =
    [
        (5, 0, -RingY), (0, RingX, -RingY / 2), (1, RingX, RingY / 2),
        (2, 0, RingY), (4, -RingX, RingY / 2), (3, -RingX, -RingY / 2),
    ];

    // ---- Colours ----
    private static readonly Color GoldLight = Color.Parse("#FFFFE58A"), Gold = Color.Parse("#FFE0A92E"), GoldDark = Color.Parse("#FF8A5A0E");

    private static readonly (Color Face, Color Rim, Color Emblem)[] MedallionColors =
    [
        (Color.Parse("#FF3E9E35"), Color.Parse("#FF1B4F18"), Color.Parse("#FF9EE06A")), // Forest
        (Color.Parse("#FFB8502E"), Color.Parse("#FF5E2414"), Color.Parse("#FFF0946A")), // Fire
        (Color.Parse("#FF1F7895"), Color.Parse("#FF0C3A4C"), Color.Parse("#FF8FE0F2")), // Water
        (Color.Parse("#FF7A4E8C"), Color.Parse("#FF3A2347"), Color.Parse("#FFE7B8EE")), // Shadow
        (Color.Parse("#FFC88C2A"), Color.Parse("#FF603A0C"), Color.Parse("#FF4C2C08")), // Spirit (dark emblem)
        (Color.Parse("#FFC4BE2A"), Color.Parse("#FF5E5A0C"), Color.Parse("#FFFFF59C")), // Light
    ];

    private bool HasMedallions => Medallions?.Any(m => m) == true;

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = HasMedallions ? WithMedallions : StonesOnly * StonesOnlyBoost;
        return new Size(size.Width * Scale, size.Height * Scale);
    }

    public override void Render(DrawingContext context)
    {
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var scale = HasMedallions ? Scale : Scale * StonesOnlyBoost;
        using var transform = context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(center.X, center.Y));

        if (HasMedallions)
        {
            if (Frame is { } frame)
            {
                var hexagon = Polygon(Sockets.Select(s => (s.X, s.Y)).ToArray());
                context.DrawGeometry(null, new Pen(frame, 1.2), hexagon);
            }
            foreach (var (index, x, y) in Sockets)
            {
                var owned = Medallions is { } m && index < m.Count && m[index];
                using (context.PushTransform(Matrix.CreateTranslation(x, y)))
                {
                    if (owned) DrawMedallion(context, index);
                    else DrawSocket(context);
                }
            }
        }

        var stones = Stones ?? [false, false, false];
        var spacing = HasMedallions ? RingStoneSpacing : StoneSpacing;
        using (context.PushTransform(HasMedallions ? Matrix.CreateScale(RingStoneScale, RingStoneScale) : Matrix.Identity))
        {
            var step = spacing / (HasMedallions ? RingStoneScale : 1);
            At(context, -step, 0, c => DrawEmerald(c, Owned(stones, 0)));
            At(context, 0, 0, c => DrawRuby(c, Owned(stones, 1)));
            At(context, step, 0, c => DrawSapphire(c, Owned(stones, 2)));
        }
    }

    private static bool Owned(IReadOnlyList<bool> list, int index) => index < list.Count && list[index];

    private static void At(DrawingContext context, double x, double y, Action<DrawingContext> draw)
    {
        using (context.PushTransform(Matrix.CreateTranslation(x, y)))
            draw(context);
    }

    // =====================================================================================
    // Spiritual stones (each about 16 × 18 units around its centre)
    // =====================================================================================

    /// <summary>Polished gold: light from the upper left.</summary>
    private static IBrush GoldBrush() => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(GoldLight, 0), new GradientStop(Gold, 0.45), new GradientStop(GoldDark, 1) },
    };

    private static Pen GoldEdge => new(new SolidColorBrush(GoldDark, 0.9), 0.5, lineJoin: PenLineJoin.Round);

    /// <summary>
    /// Kokiri's Emerald: a large, round lime-green gem in a thin golden rim; a broad band holds it on the right and
    /// at the bottom and rolls up into a scroll that lies on the gem's upper right; a thick tail sweeps from the
    /// bottom to the lower left and ends in a leaf tip – together shaped like a "9".
    /// </summary>
    private void DrawEmerald(DrawingContext context, bool owned)
    {
        var gem = new Point(-0.4, -2.0);
        const double gemRadius = 5.3;
        var gold = owned ? GoldBrush() : Empty!;
        var edge = owned ? GoldEdge : null;

        // Tail: thick at the root below the gem, tapering into a leaf tip on the lower left.
        var tail = Path(g =>
        {
            g.BeginFigure(new Point(1.8, 3.0), true);
            g.CubicBezierTo(new Point(2.4, 6.4), new Point(-2.0, 7.6), new Point(-6.6, 9.8));
            g.CubicBezierTo(new Point(-5.6, 7.4), new Point(-4.6, 5.6), new Point(-2.8, 4.6));
            g.QuadraticBezierTo(new Point(-1.6, 4.0), new Point(-2.2, 2.6));
        });
        context.DrawGeometry(gold, edge, tail);
        if (owned)
            context.DrawGeometry(null, new Pen(new SolidColorBrush(GoldDark, 0.75), 0.45, lineCap: PenLineCap.Round),
                Path(g => { g.BeginFigure(new Point(0.6, 5.0), false); g.QuadraticBezierTo(new Point(-2.0, 7.4), new Point(-5.6, 8.9)); }, closed: false));

        // Thin rim all around the gem …
        context.DrawEllipse(gold, edge, gem, gemRadius + 0.9, gemRadius + 0.9);
        // … the gem …
        context.DrawEllipse(owned ? GemBrush("#FFF2FFA8", "#FF9EDC3C", "#FF3E8A12") : Empty,
            owned ? new Pen(new SolidColorBrush(Color.Parse("#FF2E6A10")), 0.45) : null, gem, gemRadius, gemRadius);
        if (owned)
        {
            context.DrawGeometry(null, new Pen(new SolidColorBrush(Colors.White, 0.5), 0.8, lineCap: PenLineCap.Round),
                Path(g => { g.BeginFigure(new Point(-4.0, -1.4), false); g.QuadraticBezierTo(new Point(-3.8, -5.2), new Point(-0.6, -6.2)); }, closed: false));
            context.DrawEllipse(new SolidColorBrush(Colors.White, 0.85), null, new Point(-2.6, -4.6), 1.0, 0.7);
        }

        // … and the broad band on the right / bottom that rolls into a scroll on top of the gem.
        var band = Path(g =>
        {
            var first = true;
            for (var a = 125.0; a >= -45; a -= 10)
            {
                var p = Polar(gemRadius + 0.6, a, gem.X, gem.Y);
                if (first) { g.BeginFigure(p, false); first = false; }
                else g.LineTo(p);
            }
            g.CubicBezierTo(new Point(4.6, -8.6), new Point(0.6, -7.8), new Point(1.0, -5.4));
            g.CubicBezierTo(new Point(1.2, -3.8), new Point(3.4, -3.6), new Point(3.4, -5.2));
        }, closed: false);
        context.DrawGeometry(null, new Pen(owned ? new SolidColorBrush(GoldDark) : Empty, 2.9, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), band);
        context.DrawGeometry(null, new Pen(gold, 2.1, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), band);
    }
    /// <summary>
    /// Goron's Ruby: a faceted red gem, pointed at the bottom, sitting in a golden, crown-like setting with two
    /// wings sweeping up to the sides and a point at the bottom.
    /// </summary>
    private void DrawRuby(DrawingContext context, bool owned)
    {
        // Broad wings with curved edges sweeping up and out, a solid body and a point at the bottom.
        var setting = Path(g =>
        {
            g.BeginFigure(new Point(0, 9.2), true);
            g.LineTo(new Point(-2.2, 6.2));
            g.QuadraticBezierTo(new Point(-6.4, 2.4), new Point(-7.4, -2.6));
            g.QuadraticBezierTo(new Point(-8.2, -6.0), new Point(-9.0, -8.6));     // outer edge of the left wing
            g.QuadraticBezierTo(new Point(-5.6, -7.4), new Point(-4.2, -4.6));     // inner, concave edge
            g.LineTo(new Point(-3.2, -3.4));
            g.LineTo(new Point(3.2, -3.4));
            g.LineTo(new Point(4.2, -4.6));
            g.QuadraticBezierTo(new Point(5.6, -7.4), new Point(9.0, -8.6));
            g.QuadraticBezierTo(new Point(8.2, -6.0), new Point(7.4, -2.6));
            g.QuadraticBezierTo(new Point(6.4, 2.4), new Point(2.2, 6.2));
        });
        context.DrawGeometry(owned ? GoldBrush() : Empty, owned ? GoldEdge : null, setting);
        if (owned)
        {
            // engraved grooves along the wings and a lighter tip
            var groove = new Pen(new SolidColorBrush(GoldDark, 0.85), 0.55, lineCap: PenLineCap.Round);
            context.DrawGeometry(null, groove, Path(g => { g.BeginFigure(new Point(-8.0, -7.4), false); g.QuadraticBezierTo(new Point(-6.4, -0.6), new Point(-2.4, 4.6)); }, closed: false));
            context.DrawGeometry(null, groove, Path(g => { g.BeginFigure(new Point(8.0, -7.4), false); g.QuadraticBezierTo(new Point(6.4, -0.6), new Point(2.4, 4.6)); }, closed: false));
            context.DrawGeometry(new SolidColorBrush(GoldLight, 0.8), null, Polygon((-1.5, 5.6), (1.5, 5.6), (0, 8.4)));
        }

        // Faceted gem: base colour, lighter left facets, dark right facets, highlight.
        (double, double)[] gem = [(-3.6, -6.4), (0, -8.6), (3.6, -6.4), (3.0, 0.4), (0, 4.0), (-3.0, 0.4)];
        context.DrawGeometry(owned ? new SolidColorBrush(Color.Parse("#FFD8172C")) : Empty,
            owned ? new Pen(new SolidColorBrush(Color.Parse("#FF5E0610")), 0.5, lineJoin: PenLineJoin.Round) : null, Polygon(gem));
        if (owned)
        {
            context.DrawGeometry(new SolidColorBrush(Color.Parse("#FFFF5468")), null, Polygon((-3.7, -6.0), (0, -8.2), (0, -3.4), (-1.6, -2.0)));
            context.DrawGeometry(new SolidColorBrush(Color.Parse("#FFF0303F")), null, Polygon((-3.7, -6.0), (-1.6, -2.0), (0, 3.6), (-2.9, 0.6)));
            context.DrawGeometry(new SolidColorBrush(Color.Parse("#FF9C0C1C")), null, Polygon((3.7, -6.0), (2.9, 0.6), (0, 3.6), (1.6, -2.0)));
            context.DrawGeometry(new SolidColorBrush(Colors.White, 0.75), null, Polygon((-1.0, -6.6), (-2.6, -5.6), (-1.6, -4.2)));
        }
    }

    /// <summary>
    /// Zora's Sapphire: three faceted blue gems, each in a golden bezel, arranged in a triangle on a golden
    /// mount whose three spikes point outwards between the gems.
    /// </summary>
    private void DrawSapphire(DrawingContext context, bool owned)
    {
        (double X, double Y)[] gems = [(0, -3.9), (-4.0, 3.0), (4.0, 3.0)];
        const double gemRadius = 3.2;
        var gold = owned ? GoldBrush() : Empty!;

        // Mount: triangle between the gems plus three outward spikes.
        context.DrawGeometry(gold, owned ? GoldEdge : null, Polygon(gems));
        (double X, double Y, double Dx, double Dy)[] spikes = [(-2.0, -0.45, -0.87, -0.5), (2.0, -0.45, 0.87, -0.5), (0, 3.0, 0, 1)];
        foreach (var (mx, my, dx, dy) in spikes)
        {
            var (px, py) = (-dy, dx); // perpendicular
            context.DrawGeometry(gold, owned ? GoldEdge : null,
                Polygon((mx + px * 2.0, my + py * 2.0), (mx + dx * 5.4, my + dy * 5.4), (mx - px * 2.0, my - py * 2.0)));
        }

        foreach (var (x, y) in gems)
        {
            var c = new Point(x, y);
            // golden bezel
            context.DrawEllipse(gold, owned ? GoldEdge : null, c, gemRadius + 0.75, gemRadius + 0.75);
            // faceted gem
            context.DrawEllipse(owned ? GemBrush("#FFD6EEFF", "#FF4A86F4", "#FF0F2C8C") : Empty,
                owned ? new Pen(new SolidColorBrush(Color.Parse("#FF0A1F66")), 0.4) : null, c, gemRadius, gemRadius);
            if (!owned)
                continue;
            var facet = new Pen(new SolidColorBrush(Color.Parse("#FF0D2A86"), 0.45), 0.3);
            for (var k = 0; k < 6; k++)
                context.DrawLine(facet, Polar(gemRadius * 0.45, k * 60 + 30, x, y), Polar(gemRadius * 0.95, k * 60 + 30, x, y));
            context.DrawEllipse(null, facet, c, gemRadius * 0.45, gemRadius * 0.45);
            context.DrawEllipse(new SolidColorBrush(Colors.White, 0.8), null, new Point(x - 1.1, y - 1.2), 0.85, 0.6);
        }
    }

    /// <summary>A round gem: bright spot at the upper left, saturated middle, dark edge.</summary>
    private static IBrush GemBrush(string light, string mid, string dark) => new RadialGradientBrush
    {
        Center = new RelativePoint(0.38, 0.32, RelativeUnit.Relative),
        GradientOrigin = new RelativePoint(0.32, 0.25, RelativeUnit.Relative),
        RadiusX = new RelativeScalar(0.72, RelativeUnit.Relative),
        RadiusY = new RelativeScalar(0.72, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse(light), 0), new GradientStop(Color.Parse(mid), 0.45), new GradientStop(Color.Parse(dark), 1) },
    };

    // =====================================================================================
    // Medallions (radius 8 around the socket centre)
    // =====================================================================================

    private void DrawSocket(DrawingContext context)
    {
        var r = MedallionRadius * 0.82;
        context.DrawEllipse(Empty, null, default, r, r);
        context.DrawEllipse(null, new Pen(new SolidColorBrush(Colors.Black, 0.2), 1), default, r - 0.5, r - 0.5);
    }

    private static void DrawMedallion(DrawingContext context, int index)
    {
        var (face, rim, emblem) = MedallionColors[index];
        var r = MedallionRadius;

        // Worn, slightly irregular coin: dark rim, a light bevel, a shaded face.
        context.DrawGeometry(new SolidColorBrush(rim), null, Coin(r, index, 0.06));
        context.DrawGeometry(new RadialGradientBrush
        {
            GradientOrigin = new RelativePoint(0.42, 0.38, RelativeUnit.Relative),
            Center = new RelativePoint(0.46, 0.44, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Lighten(face, 0.18), 0), new GradientStop(face, 0.7), new GradientStop(Darken(face, 0.22), 1) },
        }, null, Coin(r * 0.9, index, 0.05));

        // Grainy surface: fixed speckles, slightly lighter and darker than the face.
        var grain = new Random(17 + index);
        for (var i = 0; i < 46; i++)
        {
            var p = Polar(Math.Sqrt(grain.NextDouble()) * r * 0.84, grain.NextDouble() * 360);
            var light = grain.NextDouble() < 0.5;
            context.DrawEllipse(new SolidColorBrush(light ? Lighten(face, 0.3) : Darken(face, 0.3), 0.35), null, p, 0.32, 0.32);
        }

        var e = r * 0.7; // emblem radius
        var brush = new SolidColorBrush(emblem);
        switch (index)
        {
            case 0: // Forest: three thick commas (round head outside, tail curling towards the centre)
                for (var k = 0; k < 3; k++)
                    using (context.PushTransform(Matrix.CreateRotation(Math.PI * 2 * k / 3)))
                        context.DrawGeometry(brush, null, Path(g =>
                        {
                            g.BeginFigure(new Point(-0.4 * e, -0.5 * e), true);
                            g.ArcTo(new Point(0.36 * e, -0.62 * e), new Size(0.39 * e, 0.39 * e), 0, false, SweepDirection.Clockwise);
                            g.CubicBezierTo(new Point(0.42 * e, -0.2 * e), new Point(0.28 * e, 0.02 * e), new Point(0.02 * e, 0.1 * e));
                            g.CubicBezierTo(new Point(0.08 * e, -0.12 * e), new Point(-0.06 * e, -0.3 * e), new Point(-0.4 * e, -0.5 * e));
                        }));
                break;
            case 1: // Fire: a thick crescent opening to the upper right with a flame tongue inside
                context.DrawGeometry(brush, null, new CombinedGeometry(GeometryCombineMode.Exclude,
                    new EllipseGeometry(new Rect(-1.0 * e, -0.9 * e, 1.96 * e, 1.96 * e)),
                    new EllipseGeometry(new Rect(-0.18 * e, -1.16 * e, 1.3 * e, 1.3 * e))));
                context.DrawGeometry(brush, null, Path(g =>
                {
                    g.BeginFigure(new Point(-0.18 * e, 0.22 * e), true);
                    g.QuadraticBezierTo(new Point(0.3 * e, -0.15 * e), new Point(0.72 * e, -0.95 * e));
                    g.QuadraticBezierTo(new Point(0.56 * e, -0.2 * e), new Point(0.12 * e, 0.34 * e));
                }));
                break;

            case 2: // Water: six petals with rounded ends
                for (var k = 0; k < 6; k++)
                    using (context.PushTransform(Matrix.CreateRotation(Math.PI * k / 3)))
                        context.DrawGeometry(brush, null, Path(g =>
                        {
                            g.BeginFigure(new Point(0, -0.2 * e), true);
                            g.QuadraticBezierTo(new Point(0.38 * e, -0.48 * e), new Point(0.26 * e, -0.86 * e));
                            g.QuadraticBezierTo(new Point(0, -1.04 * e), new Point(-0.26 * e, -0.86 * e));
                            g.QuadraticBezierTo(new Point(-0.38 * e, -0.48 * e), new Point(0, -0.16 * e));
                        }));
                break;

            case 3: // Shadow: an inverted triangle with three dots around it
                context.DrawGeometry(brush, null, Polygon((-0.62 * e, -0.34 * e), (0.62 * e, -0.34 * e), (0, 0.64 * e)));
                foreach (var (x, y) in new[] { (0.0, -0.8), (-0.7, 0.36), (0.7, 0.36) })
                    context.DrawEllipse(brush, null, new Point(x * e, y * e), 0.21 * e, 0.21 * e);
                break;

            case 4: // Spirit: an S-curve dividing a ringed circle into a light and a darker half
                context.DrawGeometry(new SolidColorBrush(Darken(face, 0.18)), null, Path(g =>
                {
                    g.BeginFigure(new Point(0, -0.9 * e), true);
                    g.CubicBezierTo(new Point(-0.95 * e, -0.45 * e), new Point(0.95 * e, 0.45 * e), new Point(0, 0.9 * e));
                    g.ArcTo(new Point(0, -0.9 * e), new Size(0.9 * e, 0.9 * e), 0, false, SweepDirection.Clockwise);
                }));
                var pen = new Pen(brush, 0.2 * e, lineCap: PenLineCap.Round);
                context.DrawEllipse(null, pen, default, 0.92 * e, 0.92 * e);
                context.DrawGeometry(null, pen, Path(g =>
                {
                    g.BeginFigure(new Point(0, -0.92 * e), false);
                    g.CubicBezierTo(new Point(-0.95 * e, -0.45 * e), new Point(0.95 * e, 0.45 * e), new Point(0, 0.92 * e));
                }, closed: false));
                break;

            case 5: // Light: triangles and circles alternating around the centre
                (double Angle, bool Triangle)[] marks = [(-150, true), (-90, false), (-30, true), (30, false), (90, true), (150, false)];
                foreach (var (angle, triangle) in marks)
                {
                    var p = Polar(0.66 * e, angle);
                    if (triangle)
                    {
                        var s = 0.36 * e;
                        context.DrawGeometry(brush, null, Polygon((p.X, p.Y - s), (p.X + s * 0.95, p.Y + s * 0.65), (p.X - s * 0.95, p.Y + s * 0.65)));
                    }
                    else
                    {
                        context.DrawEllipse(brush, null, p, 0.25 * e, 0.25 * e);
                    }
                }
                break;
        }
    }

    /// <summary>A roughly octagonal, slightly irregular coin outline (fixed per medallion).</summary>
    private static Geometry Coin(double radius, int seed, double roughness)
    {
        var points = new (double, double)[16];
        for (var i = 0; i < points.Length; i++)
        {
            // octagon-ish: corners every 45° are a bit further out, plus a fixed wobble
            var corner = i % 2 == 0 ? 1.0 : 0.965;
            var wobble = 1 - roughness * Math.Abs(Math.Sin(i * 2.7 + seed * 1.3));
            var p = Polar(radius * corner * wobble, i * 22.5 + 11.25);
            points[i] = (p.X, p.Y);
        }
        return Polygon(points);
    }

    // ---------- helpers ----------

    /// <summary>Point at <paramref name="radius"/> and <paramref name="degrees"/> (0° = right, 90° = down).</summary>
    private static Point Polar(double radius, double degrees, double cx = 0, double cy = 0)
    {
        var a = degrees * Math.PI / 180;
        return new Point(cx + radius * Math.Cos(a), cy + radius * Math.Sin(a));
    }

    private static Geometry Polygon(params (double X, double Y)[] points) => Path(g =>
    {
        g.BeginFigure(new Point(points[0].X, points[0].Y), true);
        foreach (var (x, y) in points.Skip(1))
            g.LineTo(new Point(x, y));
    });

    private static Geometry Path(Action<StreamGeometryContext> build, bool closed = true)
    {
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            build(g);
            g.EndFigure(closed);
        }
        return geometry;
    }

    private static Color Lighten(Color c, double amount) => Color.FromRgb(
        (byte)(c.R + (255 - c.R) * amount), (byte)(c.G + (255 - c.G) * amount), (byte)(c.B + (255 - c.B) * amount));

    private static Color Darken(Color c, double amount) => Color.FromRgb(
        (byte)(c.R * (1 - amount)), (byte)(c.G * (1 - amount)), (byte)(c.B * (1 - amount)));
}
