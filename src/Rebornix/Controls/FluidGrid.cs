using System.Windows;
using System.Windows.Controls;

namespace Rebornix.Controls;

/// <summary>
/// Kart ızgarası: sığdığı kadar sütun açar ve kartları satırı tam dolduracak biçimde esnetir (sağda boşluk kalmaz).
/// Aynı satırdaki kartlar aynı yükseklikte olur.
/// </summary>
public sealed class FluidGrid : Panel
{
    public static readonly DependencyProperty MinItemWidthProperty = DependencyProperty.Register(
        nameof(MinItemWidth), typeof(double), typeof(FluidGrid), new FrameworkPropertyMetadata(240d, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(
        nameof(Gap), typeof(double), typeof(FluidGrid), new FrameworkPropertyMetadata(12d, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double MinItemWidth { get => (double)GetValue(MinItemWidthProperty); set => SetValue(MinItemWidthProperty, value); }
    public double Gap { get => (double)GetValue(GapProperty); set => SetValue(GapProperty, value); }

    /// <summary>Verilen genişliğe kaç sütun sığar (en az 1).</summary>
    public static int Columns(double width, double minItem, double gap) =>
        double.IsInfinity(width) || width <= 0 ? 1 : Math.Max(1, (int)Math.Floor((width + gap) / (minItem + gap)));

    protected override Size MeasureOverride(Size available)
    {
        var cols = Columns(available.Width, MinItemWidth, Gap);
        var width = double.IsInfinity(available.Width) ? MinItemWidth : available.Width;
        var item = Math.Max(0, (width - Gap * (cols - 1)) / cols);
        double total = 0;
        for (var i = 0; i < InternalChildren.Count; i += cols)
        {
            double row = 0;
            for (var k = i; k < Math.Min(i + cols, InternalChildren.Count); k++)
            {
                InternalChildren[k].Measure(new Size(item, double.PositiveInfinity));
                row = Math.Max(row, InternalChildren[k].DesiredSize.Height);
            }
            total += row + (i > 0 ? Gap : 0);
        }
        return new Size(width, total);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var cols = Columns(final.Width, MinItemWidth, Gap);
        var item = Math.Max(0, (final.Width - Gap * (cols - 1)) / cols);
        double y = 0;
        for (var i = 0; i < InternalChildren.Count; i += cols)
        {
            double row = 0;
            var end = Math.Min(i + cols, InternalChildren.Count);
            for (var k = i; k < end; k++) row = Math.Max(row, InternalChildren[k].DesiredSize.Height);
            for (var k = i; k < end; k++) InternalChildren[k].Arrange(new Rect((k - i) * (item + Gap), y, item, row));
            y += row + Gap;
        }
        return final;
    }
}
