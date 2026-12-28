using System.Windows;
using System.Windows.Controls;

namespace Rebornix.Controls;

/// <summary>
/// Ayar listelerindeki tek satır: solda simge (ya da adım numarası), ortada başlık + açıklama, sağda eylem (anahtar, düğme),
/// altta isteğe bağlı ayrıntı (Content). Görünümü Themes/Styles.xaml içinde.
/// </summary>
public sealed class RowItem : ContentControl
{
    static RowItem()
    {
        FocusableProperty.OverrideMetadata(typeof(RowItem), new FrameworkPropertyMetadata(false));
        IsTabStopProperty.OverrideMetadata(typeof(RowItem), new FrameworkPropertyMetadata(false));
    }

    public static readonly DependencyProperty GlyphProperty = Register<string>(nameof(Glyph));
    public static readonly DependencyProperty StepProperty = Register<string>(nameof(Step));
    public static readonly DependencyProperty TitleProperty = Register<string>(nameof(Title));
    public static readonly DependencyProperty DescriptionProperty = Register<string>(nameof(Description));
    public static readonly DependencyProperty TitleExtraProperty = Register<object>(nameof(TitleExtra));
    public static readonly DependencyProperty ActionProperty = Register<object>(nameof(Action));
    public static readonly DependencyProperty IsFirstProperty = Register<bool>(nameof(IsFirst));
    public static readonly DependencyProperty IsLastProperty = Register<bool>(nameof(IsLast));

    public string? Glyph { get => (string?)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }
    /// <summary>Doluysa simge yerine numaralı daire çizilir ve satırlar dikey bir çizgiyle birbirine bağlanır.</summary>
    public string? Step { get => (string?)GetValue(StepProperty); set => SetValue(StepProperty, value); }
    public string? Title { get => (string?)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string? Description { get => (string?)GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }
    public object? TitleExtra { get => GetValue(TitleExtraProperty); set => SetValue(TitleExtraProperty, value); }
    public object? Action { get => GetValue(ActionProperty); set => SetValue(ActionProperty, value); }
    public bool IsFirst { get => (bool)GetValue(IsFirstProperty); set => SetValue(IsFirstProperty, value); }
    public bool IsLast { get => (bool)GetValue(IsLastProperty); set => SetValue(IsLastProperty, value); }

    private static DependencyProperty Register<T>(string name) =>
        DependencyProperty.Register(name, typeof(T), typeof(RowItem), new FrameworkPropertyMetadata(default(T)));
}
