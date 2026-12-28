using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using Rebornix.Controls;
using Rebornix.Models;
using Rebornix.Services;

namespace Rebornix;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => UseDarkTitleBar();
        // Küçük pencerede içerik alanına daha çok yer kalsın
        SizeChanged += (_, _) => LogList.Height = ActualHeight < 760 ? 76 : 130;
        Log.EntryAdded += OnLogAdded;
        Closed += (_, _) => Log.EntryAdded -= OnLogAdded;
        Loaded += (_, _) => Dispatcher.BeginInvoke(GroupMenu, System.Windows.Threading.DispatcherPriority.Loaded);
        NavList.SelectionChanged += (_, _) => MoveNavPill(true);
        NavList.SizeChanged += (_, _) => MoveNavPill(false);
        NavList.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => MoveNavPill(false)));
    }

    /// <summary>Menü öğelerini bölümlerine göre gruplar ("Formattan önce", "Araçlar"...).</summary>
    private void GroupMenu()
    {
        var view = CollectionViewSource.GetDefaultView(NavList.ItemsSource);
        if (view is not null && view.GroupDescriptions.Count == 0)
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ViewModels.NavItem.Section)));
        Dispatcher.BeginInvoke(() => MoveNavPill(false), System.Windows.Threading.DispatcherPriority.ContextIdle);
    }

    private double _pillTarget = double.NaN;

    /// <summary>Seçili menü öğesinin zeminini o öğenin arkasına götürür.</summary>
    private void MoveNavPill(bool glide)
    {
        if (NavList.SelectedItem is null || NavList.ItemContainerGenerator.ContainerFromItem(NavList.SelectedItem) is not ListBoxItem { IsVisible: true } item) return;
        var y = item.TranslatePoint(new Point(0, 0), NavHost).Y;
        if (y == _pillTarget) return;
        // İlk yerleşimde kaymadan yerinde belirir
        Ui.Glide(NavPillShift, TranslateTransform.YProperty, y, glide && !double.IsNaN(_pillTarget) ? 320 : 0);
        _pillTarget = y;
        NavPill.Opacity = 1;
    }

    private void OnPageShown(object? sender, DataTransferEventArgs e) => Ui.Play(PageHost, 0, 10);

    /// <summary>Canlı log paneli en son satıra kayar.</summary>
    private void OnLogAdded(LogEntry entry)
    {
        if (!LogList.IsVisible || LogList.Items.Count == 0) return;
        LogList.ScrollIntoView(LogList.Items[^1]);
    }

    private void UseDarkTitleBar()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var on = ThemeManager.IsDark ? 1 : 0;
            // DWMWA_USE_IMMERSIVE_DARK_MODE (Windows 10 20H1+ = 20, eski sürümler = 19)
            if (DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int)) != 0)
                DwmSetWindowAttribute(hwnd, 19, ref on, sizeof(int));
            // Windows 11: başlık çubuğu menüyle aynı renkte olur (DWMWA_CAPTION_COLOR = 35); eski sürümler bunu yok sayar
            var side = ((SolidColorBrush)FindResource("SidebarBrush")).Color;
            var bgr = side.R | side.G << 8 | side.B << 16;
            DwmSetWindowAttribute(hwnd, 35, ref bgr, sizeof(int));
        }
        catch
        {
            // Eski Windows: varsayılan başlık çubuğu
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}
