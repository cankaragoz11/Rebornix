using Rebornix.Services;

namespace Rebornix.ViewModels;

/// <summary>Uygulama genelinde tek örnek servisler (basit bileşim kökü).</summary>
public sealed class AppServices
{
    public AppServices()
    {
        Settings = new SettingsService();
        Dialogs = new DialogService();
        Operation = new OperationService(Dialogs);
    }

    public SettingsService Settings { get; }
    public DialogService Dialogs { get; }
    public OperationService Operation { get; }
    public WingetService Winget { get; } = new();
    public DriverService Drivers { get; } = new();
    public WifiService Wifi { get; } = new();
    public LudusaviService Ludusavi { get; } = new();
    public CustomFolderService CustomFolders { get; } = new();
    public WindowsSettingsService WindowsSettings { get; } = new();

    public bool DryRun => Settings.Current.DryRun;

    /// <summary>Bu oturumda geri yükleme noktası zaten soruldu/oluşturuldu mu?</summary>
    public bool RestorePointHandled { get; set; }

    /// <summary>İlerlemeyi yalnızca yüzde değişince bildirir (binlerce küçük dosyada arayüzü yormaz).</summary>
    public Action<double, string> PercentReporter(string statusKey)
    {
        var last = -1;
        return (percent, file) =>
        {
            if ((int)percent == last) return;
            last = (int)percent;
            Operation.Report(percent, Helpers.Loc.F(statusKey, file));
        };
    }

    /// <summary>Yedeği baştan sona okuyup sonucu gösterir. Hiçbir şeyi değiştirmez, Deneme Modunda da gerçekten çalışır.</summary>
    public Task VerifyBackupAsync(BackupLayout layout) =>
        Operation.RunAsync(Helpers.Loc.Get("Verify_Title"), async ct =>
        {
            var r = await BackupVerifyService.VerifyAsync(layout, PercentReporter("Verify_Reading"), ct);
            foreach (var p in r.Problems) Log.Warn(p);

            const int shown = 10;
            var lines = new List<string>();
            var size = Helpers.SafePath.FormatBytes(r.Bytes);
            if (r.Ok) lines.Add(Helpers.Loc.F(r.HasChecksums ? "Verify_Ok" : "Verify_OkOld", r.Files, size));
            else
            {
                lines.Add(Helpers.Loc.F("Verify_Bad", r.Problems.Count));
                lines.AddRange(r.Problems.Take(shown).Select(p => "  • " + p));
                if (r.Problems.Count > shown) lines.Add(Helpers.Loc.F("Verify_More", r.Problems.Count - shown));
                lines.Add(Helpers.Loc.Get("Verify_BadAdvice"));
            }
            if (File.Exists(layout.WifiFile)) lines.Add(Helpers.Loc.Get("Verify_WifiNote"));
            if (r.Ok) Log.Success(lines[0]);
            Dialogs.Show(r.Ok ? DialogKind.Info : DialogKind.Warning, Helpers.Loc.Get("Verify_Title"),
                string.Join("\n\n", r.Ok ? lines : [string.Join("\n", lines)]), Helpers.Loc.Get("Btn_Ok"));
        });

    /// <summary>
    /// Önemli sistem değişikliğinden önce geri yükleme noktası önerir (oturum başına bir kez).
    /// </summary>
    public async Task OfferRestorePointAsync(CancellationToken ct)
    {
        if (RestorePointHandled || !Settings.Current.OfferRestorePoint) return;
        RestorePointHandled = true;
        if (!Dialogs.Confirm(Helpers.Loc.Get("RestorePoint_Title"), Helpers.Loc.Get("RestorePoint_Question"),
                Helpers.Loc.Get("Btn_Create"), Helpers.Loc.Get("Btn_Skip")))
        {
            Log.Info(Helpers.Loc.Get("RestorePoint_SkippedByUser"));
            return;
        }
        Operation.Report(null, Helpers.Loc.Get("RestorePoint_Creating"));
        var (ok, msg) = await RestorePointService.CreateAsync("Rebornix", DryRun, ct);
        if (ok) Log.Success(msg.Length > 0 ? msg : Helpers.Loc.Get("RestorePoint_Created"));
        else
        {
            Log.Warn(msg);
            if (!Dialogs.Confirm(Helpers.Loc.Get("RestorePoint_Title"), msg + "\n\n" + Helpers.Loc.Get("RestorePoint_ContinueAnyway")))
                throw new OperationCanceledException();
        }
    }
}
