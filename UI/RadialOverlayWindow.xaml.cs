using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using RadialMenu.Models;
using RadialMenu.Native;
using RadialMenu.Services;

namespace RadialMenu.UI;

public partial class RadialOverlayWindow : Window
{
    private const double WheelSize = 700, Origin = WheelSize / 2, HubRadius = 50.0;
    private const double Gap = 6.0, RingThickness = 84.0, CornerRadius = 6.0;
    private static readonly Geometry Chevron = Geometry.Parse(FluentIcons.ChevronRight);

    private sealed record Palette(Color Fill, Color Highlight, Brush Border, Brush Hub, Brush Accent, Brush Text, Brush HoverText)
    {
        internal static Palette For(MenuColors colors)
        {
            Color fill = ColorOf(colors.Background), highlight = ColorOf(colors.Accent);
            double luminance = 0.2126 * highlight.ScR + 0.7152 * highlight.ScG + 0.0722 * highlight.ScB;
            return new(fill, highlight, Brush(colors.Border), Brush(colors.Background), Brush(colors.Accent),
                Brush(colors.Text), luminance > 0.18 ? Brushes.Black : Brushes.White);
        }
    }

    private sealed record Slice(RadialMenuItem Item, double Angle, Geometry Shape,
        SolidColorBrush Fill, Path Icon, TextBlock Label, Path? Arrow);

    private readonly List<Slice>[] rings = [[], [], []];
    private readonly Canvas[] panels;
    private readonly DispatcherTimer submenuDelay;
    private Palette palette = Palette.For(MenuColors.For(AppTheme.DarkSlate));
    private Slice? hovered, secondParent, thirdParent;
    private TextBlock? nativeLabel, dismissLabel;

    internal event Action<RadialMenuItem>? ActionSelected;
    internal event Action? NativeRequested;
    internal event Action? DismissRequested;

    public RadialOverlayWindow()
    {
        InitializeComponent();
        panels = [RingOne, RingTwo, RingThree];
        submenuDelay = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(110) };
        submenuDelay.Tick += (_, _) =>
        {
            submenuDelay.Stop();
            if (IsVisible && hovered != null)
                OpenSubmenu(hovered);
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Win32Interop.MakeNonActivating(new WindowInteropHelper(this).Handle);
    }

    internal void Open(RadialContextMenu menu, AppSettings settings, Win32Interop.ScreenPoint point)
    {
        palette = Palette.For(settings.Colors);
        SetHover(null);
        secondParent = thirdParent = null;
        ClearRing(1);
        ClearRing(2);
        MakeRing(0, menu.Items, -90);
        MakeHub(menu.Label);
        Win32Interop.PlaceOverlay(this, point, WheelSize);
        Show();
        Win32Interop.PlaceOverlay(this, point, WheelSize);
        Animate(OpenScale, ScaleTransform.ScaleXProperty, 0.82, 1, 140);
        Animate(OpenScale, ScaleTransform.ScaleYProperty, 0.82, 1, 140);
        Animate(Wheel, OpacityProperty, 0, settings.MenuOpacity, 140);
    }

    internal bool ContainsScreenPoint(Win32Interop.ScreenPoint point)
    {
        if (!IsVisible)
            return false;
        Point position = Wheel.PointFromScreen(new Point(point.X, point.Y));
        return IsHub(position) || HitSlice(position) != null;
    }

    private void MakeHub(string label)
    {
        Hub.Children.Clear();
        var disk = new Ellipse
        {
            Width = HubRadius * 2, Height = HubRadius * 2,
            Fill = palette.Hub, Stroke = palette.Border, StrokeThickness = 1.5,
            Effect = Shadow(13)
        };
        Place(Hub, disk, Origin - HubRadius, Origin - HubRadius);

        var badge = new Ellipse { Width = 5, Height = 5, Fill = palette.Accent };
        Place(Hub, badge, Origin - 2.5, Origin - 36);
        Place(Hub, Text(label, 13, palette.Text, FontWeights.SemiBold, 90), Origin - 45, Origin - 25);
        nativeLabel = Text("Native", 11, palette.Accent, FontWeights.SemiBold, 90);
        Place(Hub, nativeLabel, Origin - 45, Origin - 3);
        dismissLabel = Text("×  Dismiss", 10, palette.Text, FontWeights.Normal, 90);
        Place(Hub, dismissLabel, Origin - 45, Origin + 16);
    }

    private void MakeRing(int level, IReadOnlyList<RadialMenuItem> items, double middle)
    {
        ClearRing(level);
        if (items.Count == 0)
            return;

        double inner = InnerRadius(level), outer = inner + RingThickness;
        double step = level == 0 ? 360d / items.Count : Degrees(85 / (inner + RingThickness / 2));
        double first = level == 0 ? middle : middle - (items.Count - 1) * step / 2;

        for (int i = 0; i < items.Count; i++)
            AddSlice(level, items[i], first + step * i, step, inner, outer);

        if (level != 0)
        {
            var rotate = new RotateTransform(0, Origin, Origin);
            panels[level].RenderTransform = rotate;
            Animate(rotate, RotateTransform.AngleProperty, -8, 0, 120);
            Animate(panels[level], OpacityProperty, 0, 1, 120);
        }
    }

    private void AddSlice(int level, RadialMenuItem item, double angle, double sweep, double inner, double outer)
    {
        var layer = new Canvas { Width = WheelSize, Height = WheelSize };
        var fill = new SolidColorBrush(palette.Fill);
        var shape = Wedge(angle, sweep, inner, outer);
        layer.Children.Add(new Path
        {
            Data = shape, Fill = fill, Stroke = palette.Border, StrokeThickness = 2, Clip = shape
        });

        var content = new Canvas { Width = WheelSize, Height = WheelSize, IsHitTestVisible = false };
        const double iconSize = 21, labelGap = 4;
        var icon = new Path { Data = Geometry.Parse(item.IconPath), Fill = palette.Text };
        var iconView = new Canvas { Width = 24, Height = 24 };
        iconView.Children.Add(icon);
        var iconBox = new Viewbox { Width = iconSize, Height = iconSize, Child = iconView };
        var text = new TextBlock
        {
            Text = item.Label, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = palette.Text,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis
        };
        text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double textHeight = text.DesiredSize.Height;
        bool submenu = item.Children is { Count: > 0 };
        double radius = (inner + outer) / 2 - (submenu ? 3 : 0);
        Point anchor = Polar(radius, angle);
        Point arrowCenter = Polar(outer - 12, angle);
        Rect arrowClearance = submenu ? CenteredAt(arrowCenter, new Size(16, 16)) : Rect.Empty;
        double labelOffset = (iconSize + labelGap) / 2;
        double iconOffset = (textHeight + labelGap) / 2;
        Point labelCenter = anchor + new Vector(0, labelOffset);
        Point iconCenter = anchor - new Vector(0, iconOffset);
        Vector radial = (anchor - new Point(Origin, Origin)) / radius;
        double textWidth = AvailableWidth(labelCenter);
        if (textWidth < text.DesiredSize.Width)
        {
            Vector shift = new Vector(radial.Y, -radial.X) * (labelOffset * radial.X / 2);
            Point alternate = labelCenter + shift;
            Rect movedIcon = CenteredAt(iconCenter + shift, new Size(iconSize, iconSize));
            double alternateWidth = AvailableWidth(alternate);
            if (alternateWidth > textWidth && !movedIcon.IntersectsWith(arrowClearance)
                && shape.FillContainsWithDetail(new RectangleGeometry(movedIcon)) == IntersectionDetail.FullyContains)
            {
                iconCenter += shift;
                labelCenter = alternate;
                textWidth = alternateWidth;
            }
        }
        text.MaxWidth = textWidth;
        text.Measure(new Size(textWidth, double.PositiveInfinity));
        Rect iconBounds = CenteredAt(iconCenter, new Size(iconSize, iconSize));
        Rect textBounds = CenteredAt(labelCenter, text.DesiredSize);
        Place(content, iconBox, iconBounds.X, iconBounds.Y);
        Place(content, text, textBounds.X, textBounds.Y);
        layer.Children.Add(content);

        double AvailableWidth(Point center)
        {
            double width = SafeTextWidth(center.X - Origin, center.Y - Origin, textHeight,
                angle - sweep / 2, angle + sweep / 2, inner, outer);
            if (!arrowClearance.IsEmpty && CenteredAt(center, new Size(width, textHeight)).IntersectsWith(arrowClearance))
                width = Math.Min(width, 2 * Math.Max(0, Math.Abs(center.X - arrowCenter.X) - arrowClearance.Width / 2 - 1));
            return width;
        }

        Path? arrow = null;
        if (submenu)
        {
            arrow = new Path
            {
                Data = Chevron, Fill = palette.Text, Width = 10, Height = 10, Stretch = Stretch.Uniform,
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(angle), IsHitTestVisible = false
            };
            Place(layer, arrow, arrowCenter.X - arrow.Width / 2, arrowCenter.Y - arrow.Height / 2);
        }
        panels[level].Children.Add(layer);
        rings[level].Add(new(item, angle, shape, fill, icon, text, arrow));
    }

    private static Rect CenteredAt(Point center, Size size) =>
        new(center.X - size.Width / 2, center.Y - size.Height / 2, size.Width, size.Height);

    private static double SafeTextWidth(double centerX, double centerY, double height, double startAngle, double endAngle,
        double inner, double outer, double edgePadding = 13)
    {
        double top = centerY - height / 2, bottom = centerY + height / 2;
        Vector start = Polar(1, startAngle) - new Point(Origin, Origin);
        Vector end = Polar(1, endAngle) - new Point(Origin, Origin);
        double sidePadding = edgePadding + Gap / 2;

        bool Fits(double halfWidth)
        {
            double left = centerX - halfWidth, right = centerX + halfWidth;
            double nearestX = Math.Clamp(0, left, right), nearestY = Math.Clamp(0, top, bottom);
            double farthestX = Math.Abs(centerX) + halfWidth, farthestY = Math.Abs(centerY) + height / 2;
            return nearestX * nearestX + nearestY * nearestY >= (inner + edgePadding) * (inner + edgePadding)
                && farthestX * farthestX + farthestY * farthestY <= (outer - edgePadding) * (outer - edgePadding)
                && Math.Min(start.X * top, start.X * bottom) - Math.Max(start.Y * left, start.Y * right) >= sidePadding
                && Math.Min(end.Y * left, end.Y * right) - Math.Max(end.X * top, end.X * bottom) >= sidePadding;
        }

        double low = 0, high = 70;
        for (int i = 0; i < 12; i++)
        {
            double mid = (low + high) / 2;
            if (Fits(mid))
                low = mid;
            else
                high = mid;
        }
        return 2 * low;
    }

    private void ClearRing(int level)
    {
        panels[level].Children.Clear();
        rings[level].Clear();
    }

    private static Geometry Wedge(double angle, double sweep, double inner, double outer)
    {
        double start = angle - sweep / 2, end = angle + sweep / 2;
        double innerGap = Degrees(Math.Asin(Gap / (2 * inner)));
        double outerGap = Degrees(Math.Asin(Gap / (2 * outer)));
        double innerCorner = Degrees(CornerRadius / inner), outerCorner = Degrees(CornerRadius / outer);
        Point innerStart = Polar(inner, start + innerGap), outerStart = Polar(outer, start + outerGap);
        Point innerEnd = Polar(inner, end - innerGap), outerEnd = Polar(outer, end - outerGap);
        Vector startEdge = AlongEdge(innerStart, outerStart), endEdge = AlongEdge(innerEnd, outerEnd);
        Point innerArcStart = Polar(inner, start + innerGap + innerCorner);
        var geometry = new StreamGeometry();
        using (var outline = geometry.Open())
        {
            outline.BeginFigure(innerArcStart, true, true);
            outline.QuadraticBezierTo(innerStart, innerStart + startEdge, true, false);
            outline.LineTo(outerStart - startEdge, true, false);
            outline.QuadraticBezierTo(outerStart, Polar(outer, start + outerGap + outerCorner), true, false);
            outline.ArcTo(Polar(outer, end - outerGap - outerCorner), new Size(outer, outer), 0, false, SweepDirection.Clockwise, true, false);
            outline.QuadraticBezierTo(outerEnd, outerEnd - endEdge, true, false);
            outline.LineTo(innerEnd + endEdge, true, false);
            outline.QuadraticBezierTo(innerEnd, Polar(inner, end - innerGap - innerCorner), true, false);
            outline.ArcTo(innerArcStart, new Size(inner, inner), 0, false, SweepDirection.Counterclockwise, true, false);
        }
        geometry.Freeze();
        return geometry;
    }

    private static Vector AlongEdge(Point inner, Point outer)
    {
        Vector edge = outer - inner;
        edge.Normalize();
        return edge * CornerRadius;
    }

    private static double Degrees(double radians) => radians * 180 / Math.PI;

    private static double InnerRadius(int level) => HubRadius + Gap + level * (RingThickness + Gap);

    private Slice? HitSlice(Point point)
    {
        double x = point.X - Origin, y = point.Y - Origin;
        double radius = Math.Sqrt(x * x + y * y);
        for (int level = rings.Length - 1; level >= 0; level--)
        {
            double inner = InnerRadius(level);
            if (radius < inner || radius > inner + RingThickness)
                continue;
            Point local = panels[level].RenderTransform.Inverse?.Transform(point) ?? point;
            foreach (var slice in rings[level])
            {
                if (slice.Shape.FillContains(local))
                    return slice;
            }
        }
        return null;
    }

    private static bool IsHub(Point point) =>
        (point.X - Origin) * (point.X - Origin) + (point.Y - Origin) * (point.Y - Origin) <= HubRadius * HubRadius;

    private void OnPointerMove(object sender, MouseEventArgs e)
    {
        Point point = e.GetPosition(Wheel);
        SetHover(HitSlice(point));
        bool hub = IsHub(point);
        if (nativeLabel != null)
            nativeLabel.Foreground = hub && point.Y < Origin + 14 ? palette.Text : palette.Accent;
        if (dismissLabel != null)
            dismissLabel.Foreground = hub && point.Y >= Origin + 14 ? palette.Accent : palette.Text;
    }

    private void OnPointerLeave(object sender, MouseEventArgs e) => SetHover(null);

    private void OnPointerUp(object sender, MouseButtonEventArgs e)
    {
        Point point = e.GetPosition(Wheel);
        var slice = HitSlice(point);
        if (IsHub(point))
        {
            if (point.Y >= Origin + 14)
                DismissRequested?.Invoke();
            else
                NativeRequested?.Invoke();
        }
        else if (slice != null)
        {
            if (slice.Item.Children is { Count: > 0 })
                OpenSubmenu(slice);
            else
                ActionSelected?.Invoke(slice.Item);
        }
        else
        {
            DismissRequested?.Invoke();
        }
        e.Handled = true;
    }

    private void OpenSubmenu(Slice slice)
    {
        if (slice.Item.Children is not { Count: > 0 } children)
            return;

        if (rings[0].Contains(slice) && secondParent != slice)
        {
            ClearRing(2);
            thirdParent = null;
            secondParent = slice;
            MakeRing(1, children, slice.Angle);
        }
        else if (rings[1].Contains(slice) && thirdParent != slice)
        {
            thirdParent = slice;
            MakeRing(2, children, slice.Angle);
        }
    }

    private void SetHover(Slice? slice)
    {
        if (hovered == slice)
            return;
        submenuDelay.Stop();
        if (hovered != null)
            PaintHover(hovered, false);
        hovered = slice;
        if (hovered != null)
        {
            PaintHover(hovered, true);
            if (hovered.Item.Children is { Count: > 0 })
                submenuDelay.Start();
        }
    }

    private void PaintHover(Slice slice, bool active)
    {
        var color = new ColorAnimation(active ? palette.Highlight : palette.Fill, TimeSpan.FromMilliseconds(95));
        slice.Fill.BeginAnimation(SolidColorBrush.ColorProperty, color);
        var ink = active ? palette.HoverText : palette.Text;
        slice.Icon.Fill = slice.Label.Foreground = ink;
        if (slice.Arrow != null)
            slice.Arrow.Fill = ink;
    }

    private static void Animate(Animatable target, DependencyProperty property, double? from, double to, int milliseconds)
    {
        var animation = new DoubleAnimation
        {
            From = from, To = to, Duration = TimeSpan.FromMilliseconds(milliseconds),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        target.BeginAnimation(property, animation);
    }

    private static void Animate(UIElement target, DependencyProperty property, double from, double to, int milliseconds) =>
        target.BeginAnimation(property, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });

    private static DropShadowEffect Shadow(double radius) =>
        new() { Color = Colors.Black, BlurRadius = radius, ShadowDepth = 2, Opacity = 0.6 };

    private static Point Polar(double radius, double angle)
    {
        double radians = angle * Math.PI / 180;
        return new(Origin + radius * Math.Cos(radians), Origin + radius * Math.Sin(radians));
    }

    private static TextBlock Text(string value, double size, Brush brush, FontWeight weight, double width) =>
        new()
        {
            Text = value, FontSize = size, FontWeight = weight, Foreground = brush,
            Width = width, TextAlignment = TextAlignment.Center
        };

    private static void Place(Canvas parent, UIElement child, double left, double top)
    {
        Canvas.SetLeft(child, left);
        Canvas.SetTop(child, top);
        parent.Children.Add(child);
    }

    private static Color ColorOf(string color) => (Color)ColorConverter.ConvertFromString(color);

    private static Brush Brush(string color)
    {
        var brush = new SolidColorBrush(ColorOf(color));
        brush.Freeze();
        return brush;
    }
}
