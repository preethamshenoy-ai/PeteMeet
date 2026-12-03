using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace QuietLog.Controls;

/// <summary>
/// Lays children out left to right and starts a new line when the next child does not fit,
/// so toolbars keep every control visible at any window width and in longer languages.
/// Children on a line are centred vertically.
/// </summary>
public sealed class WrapPanel : Panel
{
    public static readonly DependencyProperty HorizontalSpacingProperty = DependencyProperty.Register(
        nameof(HorizontalSpacing), typeof(double), typeof(WrapPanel), new PropertyMetadata(8d, OnSpacingChanged));

    public static readonly DependencyProperty VerticalSpacingProperty = DependencyProperty.Register(
        nameof(VerticalSpacing), typeof(double), typeof(WrapPanel), new PropertyMetadata(8d, OnSpacingChanged));

    public double HorizontalSpacing
    {
        get => (double)GetValue(HorizontalSpacingProperty);
        set => SetValue(HorizontalSpacingProperty, value);
    }

    public double VerticalSpacing
    {
        get => (double)GetValue(VerticalSpacingProperty);
        set => SetValue(VerticalSpacingProperty, value);
    }

    private static void OnSpacingChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((WrapPanel)d).InvalidateMeasure();

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children)
            child.Measure(new Size(availableSize.Width, double.PositiveInfinity));

        double width = 0, height = 0;
        foreach (var line in BuildLines(availableSize.Width))
        {
            width = Math.Max(width, line.Width);
            height += line.Height + (height > 0 ? VerticalSpacing : 0);
        }
        return new Size(double.IsInfinity(availableSize.Width) ? width : Math.Min(width, availableSize.Width), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double y = 0;
        foreach (var line in BuildLines(finalSize.Width))
        {
            double x = 0;
            foreach (var child in line.Children)
            {
                var size = child.DesiredSize;
                child.Arrange(new Rect(x, y + (line.Height - size.Height) / 2, size.Width, size.Height));
                x += size.Width + HorizontalSpacing;
            }
            y += line.Height + VerticalSpacing;
        }
        return finalSize;
    }

    private List<Line> BuildLines(double maxWidth)
    {
        var lines = new List<Line>();
        var current = new Line();
        foreach (var child in Children)
        {
            var size = child.DesiredSize;
            if (child.Visibility == Visibility.Collapsed || size.Width <= 0) continue;
            var needed = current.Children.Count == 0 ? size.Width : current.Width + HorizontalSpacing + size.Width;
            if (current.Children.Count > 0 && needed > maxWidth)
            {
                lines.Add(current);
                current = new Line();
                needed = size.Width;
            }
            current.Children.Add(child);
            current.Width = needed;
            current.Height = Math.Max(current.Height, size.Height);
        }
        if (current.Children.Count > 0) lines.Add(current);
        return lines;
    }

    private sealed class Line
    {
        public List<UIElement> Children { get; } = new();
        public double Width { get; set; }
        public double Height { get; set; }
    }
}
