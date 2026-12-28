using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Rebornix.Controls;

/// <summary>
/// Arayüzün ortak küçük parçaları: düğme katmanı rengi, köşe yuvarlaklığı, giriş animasyonu ve akıcı ilerleme çubuğu.
/// Windows'ta animasyonlar kapalıysa (Erişilebilirlik > Görsel efektler) hareketlerin hepsi anında biter.
/// </summary>
public static class Ui
{
    /// <summary>Kullanıcı Windows'ta animasyonları açık bırakmış mı?</summary>
    public static bool MotionOn => SystemParameters.ClientAreaAnimation;

    /// <summary>Stillerdeki süreler: ThemeManager bunları kaynaklara koyar.</summary>
    public static Duration Time(int ms) => new(TimeSpan.FromMilliseconds(MotionOn ? ms : 0));

    private static readonly IEasingFunction Out = Frozen(new ExponentialEase { Exponent = 5, EasingMode = EasingMode.EaseOut });

    private static IEasingFunction Frozen(EasingFunctionBase e)
    {
        e.Freeze();
        return e;
    }

    // ── Düğmenin üzerine gelince beliren katman ──
    public static readonly DependencyProperty HoverBrushProperty = DependencyProperty.RegisterAttached(
        "HoverBrush", typeof(Brush), typeof(Ui), new FrameworkPropertyMetadata(null));
    public static Brush? GetHoverBrush(DependencyObject o) => (Brush?)o.GetValue(HoverBrushProperty);
    public static void SetHoverBrush(DependencyObject o, Brush? v) => o.SetValue(HoverBrushProperty, v);

    // ── Köşe yuvarlaklığı ──
    public static readonly DependencyProperty CornerProperty = DependencyProperty.RegisterAttached(
        "Corner", typeof(CornerRadius), typeof(Ui), new FrameworkPropertyMetadata(new CornerRadius(8)));
    public static CornerRadius GetCorner(DependencyObject o) => (CornerRadius)o.GetValue(CornerProperty);
    public static void SetCorner(DependencyObject o, CornerRadius v) => o.SetValue(CornerProperty, v);

    // ── Metin kutusunun boşken gösterdiği ipucu ──
    public static readonly DependencyProperty HintProperty = DependencyProperty.RegisterAttached(
        "Hint", typeof(string), typeof(Ui), new FrameworkPropertyMetadata(null));
    public static string? GetHint(DependencyObject o) => (string?)o.GetValue(HintProperty);
    public static void SetHint(DependencyObject o, string? v) => o.SetValue(HintProperty, v);

    // ── Giriş: görünür olunca verilen gecikmeyle (ms) belirir ve yerine oturur ──
    public static readonly DependencyProperty EnterProperty = DependencyProperty.RegisterAttached(
        "Enter", typeof(int), typeof(Ui), new PropertyMetadata(-1, (o, e) =>
        {
            if (o is not FrameworkElement el || (int)e.NewValue < 0) return;
            el.IsVisibleChanged -= OnEnter;
            el.IsVisibleChanged += OnEnter;
        }));
    public static int GetEnter(DependencyObject o) => (int)o.GetValue(EnterProperty);
    public static void SetEnter(DependencyObject o, int v) => o.SetValue(EnterProperty, v);

    private static void OnEnter(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true || !MotionOn) return;
        Play((FrameworkElement)sender, GetEnter((FrameworkElement)sender), 14);
    }

    /// <summary>Öğeyi aşağıdan yerine oturtur. Animasyon bitince değerler serbest kalır; öğe hep görünür durumdadır.</summary>
    public static void Play(FrameworkElement el, int delay, double distance)
    {
        if (!MotionOn) return;
        if (el.RenderTransform is not TranslateTransform move || move.IsFrozen) el.RenderTransform = move = new TranslateTransform();
        var begin = TimeSpan.FromMilliseconds(delay);
        el.BeginAnimation(UIElement.OpacityProperty, Track(0, 1, begin, 260));
        move.BeginAnimation(TranslateTransform.YProperty, Track(distance, 0, begin, 420));
    }

    private static DoubleAnimationUsingKeyFrames Track(double from, double to, TimeSpan begin, int ms)
    {
        var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(begin)));
        a.KeyFrames.Add(new EasingDoubleKeyFrame(to, KeyTime.FromTimeSpan(begin + TimeSpan.FromMilliseconds(ms)), Out));
        return a;
    }

    /// <summary>Bir sayıyı bulunduğu yerden hedefe yumuşakça götürür.</summary>
    public static void Glide(IAnimatable target, DependencyProperty property, double to, int ms) =>
        target.BeginAnimation(property, new DoubleAnimation(to, Time(ms)) { EasingFunction = Out });

    // ── İlerleme çubuğu zıplamadan ilerler ──
    public static readonly DependencyProperty ProgressProperty = DependencyProperty.RegisterAttached(
        "Progress", typeof(double), typeof(Ui), new PropertyMetadata(0d, (o, e) =>
        {
            if (o is not RangeBase bar) return;
            var to = (double)e.NewValue;
            // Geriye gidiyorsa yeni iş başlamıştır: baştan başlasın
            Glide(bar, RangeBase.ValueProperty, to, to < (double)e.OldValue ? 0 : 350);
        }));
    public static double GetProgress(DependencyObject o) => (double)o.GetValue(ProgressProperty);
    public static void SetProgress(DependencyObject o, double v) => o.SetValue(ProgressProperty, v);
}
