using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Kokiri_Save_Manager.Views.Controls;

/// <summary>
/// Header scenery inspired by a forest village: rolling ground, a dense forest of round-crowned trees in three
/// depths, a giant old tree in the middle surrounded by a small village of tree houses and floating lights, plus
/// sun or moon. <see cref="Night"/> blends between day (0, light theme) and night (1, dark theme); a theme
/// change animates it, so the sun sets behind the trees while the moon rises. Everything is generated
/// from fixed seeds, so the scene never stretches and stays identical when the window is resized.
/// </summary>
public sealed class ForestHeader : Control
{
    public static readonly StyledProperty<double> NightProperty =
        AvaloniaProperty.Register<ForestHeader, double>(nameof(Night));

    // Day / night palette.
    private static readonly Color DaySkyTop = Color.Parse("#FF8DC9E8"), DaySkyBottom = Color.Parse("#FFD6EED9");
    private static readonly Color NightSkyTop = Color.Parse("#FF0A1626"), NightSkyBottom = Color.Parse("#FF16392B");
    private static readonly Color DayFar = Color.Parse("#FF6AA779"), NightFar = Color.Parse("#FF1C4532");
    private static readonly Color DayGiant = Color.Parse("#FF4C9058"), NightGiant = Color.Parse("#FF285E40");
    private static readonly Color DayNear = Color.Parse("#FF2B663B"), NightNear = Color.Parse("#FF0D2317");
    private static readonly Color SunColor = Color.Parse("#FFFFD45E"), MoonColor = Color.Parse("#FFF3EFD6");
    private static readonly Color LightColor = Color.Parse("#FFFFC65A");

    private const double SunRadius = 18, MoonRadius = 15;
    private const double ClearingHalfWidth = 64;

    private static readonly Geometry Crescent = new CombinedGeometry(GeometryCombineMode.Exclude,
        new EllipseGeometry(new Rect(-MoonRadius, -MoonRadius, 2 * MoonRadius, 2 * MoonRadius)),
        new EllipseGeometry(new Rect(-MoonRadius * 0.45, -MoonRadius * 1.25, 2 * MoonRadius, 2 * MoonRadius)));

    // The village around the giant tree (x offset from the centre, height).
    private static readonly (double X, double Height)[] Houses = [(-64, 31), (-43, 24), (42, 26), (64, 32)];
    private static readonly (double X, double Height)[] VillageTrees = [(-88, 27), (-26, 17), (25, 16), (88, 28)];

    // A few small trees right in front of the giant tree's trunk.
    private static readonly (double X, double Height)[] FrontTrees = [(-15, 12), (-3, 9), (12, 11)];

    private Size _sceneSize;
    private double _center;
    private Geometry? _giant;
    private Geometry? _ground;
    private Geometry? _undergrowth;
    private List<Geometry> _farTrees = [];
    private List<Geometry> _midTrees = [];
    private List<Geometry> _nearTrees = [];
    private List<Geometry> _village = [];
    private List<(Point Center, double Size)> _lights = [];
    private List<(Point Center, double Radius, double Alpha)> _stars = [];

    static ForestHeader()
    {
        AffectsRender<ForestHeader>(NightProperty);
    }

    public ForestHeader()
    {
        ActualThemeVariantChanged += (_, _) => Night = TargetNight;
    }

    /// <summary>0 = day, 1 = night. Animated whenever the theme changes.</summary>
    public double Night
    {
        get => GetValue(NightProperty);
        set => SetValue(NightProperty, value);
    }

    private double TargetNight => ActualThemeVariant == ThemeVariant.Dark ? 1 : 0;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // Start in the right state without animating, then animate later changes.
        Transitions = null;
        Night = TargetNight;
        Transitions =
        [
            new DoubleTransition { Property = NightProperty, Duration = TimeSpan.FromSeconds(1.6), Easing = new SineEaseInOut() },
        ];
    }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
            return;
        EnsureScene(size);
        var t = Math.Clamp(Night, 0, 1);
        var w = size.Width;
        var h = size.Height;

        // Sky
        context.FillRectangle(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Lerp(DaySkyTop, NightSkyTop, t), 0), new GradientStop(Lerp(DaySkyBottom, NightSkyBottom, t), 1) },
        }, new Rect(size));

        // Stars appear as it gets dark.
        if (t > 0.02)
        {
            foreach (var (center, radius, alpha) in _stars)
                context.DrawEllipse(new SolidColorBrush(Colors.White, alpha * t), null, center, radius, radius);
        }

        // The sun sets and the moon rises; both pass behind the trees. Soft radial halo like the fairy lights.
        var sun = new Point(w - 196, Lerp(44, h + 2 * SunRadius, t));
        DrawGlow(context, sun, SunRadius * 2.6, SunColor, 0.32 * (1 - t));
        context.DrawEllipse(new SolidColorBrush(SunColor), null, sun, SunRadius, SunRadius);

        var moon = new Point(w - 150, Lerp(h + 2 * MoonRadius, 42, t));
        DrawGlow(context, moon, MoonRadius * 2.6, MoonColor, 0.22 * t);
        using (context.PushTransform(Matrix.CreateTranslation(moon.X, moon.Y)))
            context.DrawGeometry(new SolidColorBrush(MoonColor), null, Crescent);

        // Forest: far trees, undergrowth, the giant tree, near trees and the village on the rolling ground.
        var far = new SolidColorBrush(Lerp(DayFar, NightFar, t));
        foreach (var tree in _farTrees)
            context.DrawGeometry(far, null, tree);
        // Middle row between the trees: a shade between far and near, partly hidden by the undergrowth – looks further back.
        var mid = new SolidColorBrush(Lerp(Lerp(DayFar, DayNear, 0.28), Lerp(NightFar, NightNear, 0.28), t));
        foreach (var tree in _midTrees)
            context.DrawGeometry(mid, null, tree);
        context.DrawGeometry(new SolidColorBrush(Lerp(Lerp(DayFar, DayNear, 0.45), Lerp(NightFar, NightNear, 0.45), t)), null, _undergrowth!);
        context.DrawGeometry(new SolidColorBrush(Lerp(DayGiant, NightGiant, t)), null, _giant!);

        var near = new SolidColorBrush(Lerp(DayNear, NightNear, t));
        foreach (var tree in _nearTrees.Concat(_village))
            context.DrawGeometry(near, null, tree);
        context.DrawGeometry(near, null, _ground!);

        // Floating lights around the giant tree – bright at night, only a hint by day.
        foreach (var (light, lightSize) in _lights)
        {
            DrawGlow(context, light, 6 * lightSize, LightColor, 0.1 + 0.55 * t);
            context.DrawEllipse(new SolidColorBrush(LightColor, 0.25 + 0.75 * t), null, light, 1.25 * lightSize, 1.25 * lightSize);
        }
    }

    /// <summary>Rolling ground line (y of the ground at x), with a gentle rise under the giant tree.</summary>
    private double Ground(double x, double height) =>
        height - 7
        - 2.6 * Math.Sin(x / 97.0) - 2.0 * Math.Sin(x / 41.0 + 1.3) - 1.6 * Math.Sin(x / 173.0 + 0.5)
        - 5 * Math.Exp(-Math.Pow((x - _center) / 110.0, 2));

    private void EnsureScene(Size size)
    {
        if (size == _sceneSize)
            return;
        _sceneSize = size;
        var w = size.Width;
        var h = size.Height;
        _center = Math.Round(w / 2);

        _farTrees = BuildForest(w, x => Ground(x + 37, h) - 7, minHeight: 34, maxHeight: 62,
            minGap: 8, maxGap: 15, seed: 7, skipHalfWidth: 0, dipHalfWidth: 130);
        _midTrees = BuildForest(w, x => Ground(x + 11, h) - 2, minHeight: 26, maxHeight: 50,
            minGap: 10, maxGap: 19, seed: 33, skipHalfWidth: ClearingHalfWidth + 14, dipHalfWidth: 0);
        _nearTrees = BuildForest(w, x => Ground(x, h) + 1, minHeight: 22, maxHeight: 46,
            minGap: 9, maxGap: 18, seed: 21, skipHalfWidth: ClearingHalfWidth, dipHalfWidth: 0);
        _giant = GiantTree(_center, Ground(_center, h) + 1);
        _ground = GroundShape(w, h, 0, 2.2);
        _undergrowth = GroundShape(w, h, 15, 3);

        _village = [];
        foreach (var (dx, height) in VillageTrees)
            _village.Add(RoundTree(_center + dx, Ground(_center + dx, h) + 1, height, 0.6));
        foreach (var (dx, height) in Houses)
            _village.Add(HouseTree(_center + dx, Ground(_center + dx, h) + 1, height));
        foreach (var (dx, height) in FrontTrees)
            _village.Add(RoundTree(_center + dx, Ground(_center + dx, h) + 2, height, 0.3 + 0.2 * Math.Abs(dx) / 15));

        // Lights scattered irregularly around the giant tree and between the houses (fixed seed: always the same).
        var scatter = new Random(5);
        _lights = Enumerable.Range(0, 8).Select(i =>
        {
            var dx = (i - 3.5) * 19 + (scatter.NextDouble() - 0.5) * 16;
            var lift = 5 + scatter.NextDouble() * 20 + (Math.Abs(dx) < 30 ? 6 : 0);
            return (new Point(_center + dx, Ground(_center + dx, h) - lift), 0.75 + scatter.NextDouble() * 0.5);
        }).ToList();

        var random = new Random(3);
        _stars = Enumerable.Range(0, (int)(w / 22))
            .Select(_ => (new Point(random.NextDouble() * w, 6 + random.NextDouble() * h * 0.5),
                          0.5 + random.NextDouble() * 0.9, 0.35 + random.NextDouble() * 0.55))
            .ToList();
    }

    /// <summary>Generated from the left with a fixed seed: a wider window only reveals more trees.</summary>
    private List<Geometry> BuildForest(double width, Func<double, double> baseAt, double minHeight, double maxHeight,
        double minGap, double maxGap, int seed, double skipHalfWidth, double dipHalfWidth)
    {
        var random = new Random(seed);
        var trees = new List<Geometry>();
        for (var x = -12.0; x < width + 30; x += minGap + random.NextDouble() * (maxGap - minGap))
        {
            var height = minHeight + random.NextDouble() * (maxHeight - minHeight);
            var variant = random.NextDouble();
            // Keep the clearing around the giant tree free; trees next to it get smaller.
            var distance = Math.Abs(x - _center);
            if (skipHalfWidth > 0 && distance < skipHalfWidth)
                continue;
            if (skipHalfWidth > 0 && distance < skipHalfWidth * 2)
                height *= 0.65 + 0.35 * (distance - skipHalfWidth) / skipHalfWidth;
            // Lower background forest around the clearing, so the giant tree stands out against the sky.
            if (dipHalfWidth > 0 && distance < dipHalfWidth)
                height *= 0.5 + 0.5 * distance / dipHalfWidth;
            trees.Add(RoundTree(x, baseAt(x), height, variant));
        }
        return trees;
    }

    /// <summary>Round-crowned tree: a visible trunk and a full crown of overlapping circles.</summary>
    private static Geometry RoundTree(double cx, double baseY, double height, double variant)
    {
        var crown = height * (0.29 + 0.06 * variant);
        var crownY = baseY - height + crown;
        var trunkHalf = Math.Max(1.3, height * 0.05);
        var group = new GeometryGroup { FillRule = FillRule.NonZero };
        group.Children.Add(new RectangleGeometry(new Rect(cx - trunkHalf, crownY, 2 * trunkHalf, baseY - crownY)));
        group.Children.Add(Circle(cx, crownY, crown));
        group.Children.Add(Circle(cx - crown * 0.66, crownY + crown * 0.36, crown * 0.7));
        group.Children.Add(Circle(cx + crown * 0.66, crownY + crown * 0.30, crown * 0.74));
        if (variant > 0.45)
            group.Children.Add(Circle(cx + crown * (variant - 0.7) * 0.8, crownY - crown * 0.55, crown * 0.62));
        return group;
    }

    /// <summary>Tree house of the village: a small round crown on a thick trunk.</summary>
    private static Geometry HouseTree(double cx, double baseY, double height)
    {
        var crown = height * 0.33;
        var crownY = baseY - height + crown;
        var trunkHalf = Math.Max(3.5, height * 0.15);
        var group = new GeometryGroup { FillRule = FillRule.NonZero };
        group.Children.Add(new RectangleGeometry(new Rect(cx - trunkHalf, crownY, 2 * trunkHalf, baseY - crownY)));
        group.Children.Add(Circle(cx, crownY, crown));
        group.Children.Add(Circle(cx - crown * 0.7, crownY + crown * 0.35, crown * 0.68));
        group.Children.Add(Circle(cx + crown * 0.7, crownY + crown * 0.3, crown * 0.7));
        return group;
    }

    /// <summary>
    /// The giant old tree: flared roots, a thick trunk splitting into two main branches and a broad, natural canopy
    /// made of irregular leaf clusters – fuller on top, hanging a little at the edges and underneath.
    /// </summary>
    private static Geometry GiantTree(double cx, double baseY)
    {
        var group = new GeometryGroup { FillRule = FillRule.NonZero };
        var trunk = new StreamGeometry();
        using (var g = trunk.Open())
        {
            g.BeginFigure(new Point(cx - 30, baseY), true);
            g.QuadraticBezierTo(new Point(cx - 15, baseY - 4), new Point(cx - 12, baseY - 14));
            g.LineTo(new Point(cx - 10, baseY - 40));
            g.LineTo(new Point(cx - 28, baseY - 50));
            g.LineTo(new Point(cx - 24, baseY - 53));
            g.LineTo(new Point(cx - 4, baseY - 44));
            g.LineTo(new Point(cx + 4, baseY - 44));
            g.LineTo(new Point(cx + 25, baseY - 54));
            g.LineTo(new Point(cx + 29, baseY - 51));
            g.LineTo(new Point(cx + 10, baseY - 40));
            g.LineTo(new Point(cx + 12, baseY - 14));
            g.QuadraticBezierTo(new Point(cx + 15, baseY - 4), new Point(cx + 30, baseY));
            g.EndFigure(true);
        }
        group.Children.Add(trunk);

        // Canopy: a round crown built from rows of irregular leaf clusters (widest in the middle, narrower on top).
        foreach (var (x, y, r) in CanopyClusters(cx, baseY))
            group.Children.Add(Circle(x, y, r));
        return group;
    }

    /// <summary>Leaf clusters of the giant tree's crown; deterministic, slightly irregular.</summary>
    private static IEnumerable<(double X, double Y, double R)> CanopyClusters(double cx, double baseY)
    {
        var random = new Random(11);
        var centerY = baseY - 46;
        // (row y offset, half width, number of clusters, cluster radius) – about 122 px wide and 60 px high
        (double Y, double HalfWidth, int Count, double Radius)[] rows =
            [(10, 42, 7, 9), (2, 50, 9, 11), (-7, 47, 8, 12), (-16, 38, 6, 12), (-24, 24, 4, 11), (-31, 8, 2, 9)];
        foreach (var (rowY, halfWidth, count, radius) in rows)
        {
            for (var i = 0; i < count; i++)
            {
                var x = cx - halfWidth + 2 * halfWidth * i / (count - 1) + (random.NextDouble() - 0.5) * 7;
                var y = centerY + rowY + (random.NextDouble() - 0.5) * 4;
                yield return (x, y, radius * (0.85 + random.NextDouble() * 0.3));
            }
        }
    }

    /// <summary>
    /// Irregular bushes along the ground: a slowly changing envelope makes some stretches flat and others
    /// lumpy, so the vegetation does not repeat evenly.
    /// </summary>
    private static double Bushes(double x, double amount)
    {
        if (amount <= 0)
            return 0;
        var envelope = Math.Max(0, Math.Sin(x / 61.0 + 0.7)) + 0.6 * Math.Max(0, Math.Sin(x / 23.0 + 2.1));
        var lumps = Math.Abs(Math.Sin(x / 9.0)) + 0.7 * Math.Abs(Math.Sin(x / 5.3 + 1.1));
        return amount * (0.35 + envelope) * lumps;
    }

    /// <summary>Area below the rolling ground line, optionally raised (with small bumps) for the undergrowth.</summary>
    private StreamGeometry GroundShape(double width, double height, double raise, double bumps)
    {
        var geometry = new StreamGeometry();
        using var g = geometry.Open();
        g.BeginFigure(new Point(0, height), true);
        for (var x = 0.0; x <= width + 4; x += 4)
        {
            // The undergrowth rises a little around the clearing to fill the space between the giant tree and the houses.
            var clearing = raise > 0 ? 14 * Math.Exp(-Math.Pow((x - _center) / 55.0, 2)) : 0;
            g.LineTo(new Point(x, Ground(x, height) - raise - clearing - Bushes(x, bumps)));
        }
        g.LineTo(new Point(width + 4, height));
        g.EndFigure(true);
        return geometry;
    }

    private static EllipseGeometry Circle(double x, double y, double r) => new(new Rect(x - r, y - r, 2 * r, 2 * r));

    /// <summary>Soft halo: a radial gradient that fades smoothly to transparent.</summary>
    private static void DrawGlow(DrawingContext context, Point center, double radius, Color color, double strength)
    {
        if (strength <= 0.005)
            return;
        var brush = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(WithAlpha(color, strength), 0),
                new GradientStop(WithAlpha(color, strength * 0.45), 0.35),
                new GradientStop(WithAlpha(color, strength * 0.12), 0.7),
                new GradientStop(WithAlpha(color, 0), 1),
            },
        };
        context.DrawEllipse(brush, null, center, radius, radius);
    }

    private static Color WithAlpha(Color color, double alpha) =>
        Color.FromArgb((byte)Math.Clamp(alpha * 255, 0, 255), color.R, color.G, color.B);

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static Color Lerp(Color a, Color b, double t) => Color.FromArgb(
        (byte)Lerp(a.A, b.A, t), (byte)Lerp(a.R, b.R, t), (byte)Lerp(a.G, b.G, t), (byte)Lerp(a.B, b.B, t));
}
