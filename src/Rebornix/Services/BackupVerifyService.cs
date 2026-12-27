using System.Security.Cryptography;
using Rebornix.Helpers;
using Rebornix.Models;

namespace Rebornix.Services;

/// <summary>Yedekteki bir dosyanın yedek alındığı andaki boyutu ve SHA-256 özeti (Data\checksums.json).</summary>
public sealed class FileChecksum
{
    /// <summary>Yedek köküne göre yol, "/" ile.</summary>
    public string Path { get; set; } = "";
    public long Bytes { get; set; }
    public string Sha256 { get; set; } = "";
}

/// <param name="HasChecksums">false: yedek eski sürümle alınmış; yalnızca eksik ve boş olanlara bakıldı.</param>
/// <param name="Problems">Kullanıcıya gösterilecek satırlar (eksik, değişmiş ya da okunamayan dosyalar).</param>
public sealed record VerifyReport(bool HasChecksums, int Files, long Bytes, IReadOnlyList<string> Problems)
{
    public bool Ok => Problems.Count == 0;
}

/// <summary>
/// Format atmadan önceki son kontrol: yedekteki dosyalar yerinde ve bozulmamış mı?
/// Yalnızca okur; yedekte ya da bilgisayarda hiçbir şeyi değiştirmez.
/// </summary>
public static class BackupVerifyService
{
    private const int BufferSize = 1 << 20;

    /// <summary>Yedeğin geri yükleme için gereken bütün dosyaları (exe, araçlar, ilerleme ve geri alma kayıtları hariç).</summary>
    private static IEnumerable<string> BackupFiles(BackupLayout layout)
    {
        foreach (var dir in new[] { layout.DriversDir, layout.WifiDir, layout.BackupsDir, layout.WindowsSettingsDir, layout.BrowsersDir, layout.FontsDir, layout.DeveloperDir })
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                if (!SafePath.IsUnder(f, layout.SnapshotsDir)) yield return f;
        }
        foreach (var f in new[] { layout.ManifestFile, layout.AppsFile, layout.ManualAppsFile, layout.AllProgramsFile, layout.PcInfoFile })
            if (File.Exists(f)) yield return f;
    }

    /// <summary>Yedek bittikten sonra her dosyanın özetini Data\checksums.json'a yazar.</summary>
    public static async Task<int> WriteChecksumsAsync(BackupLayout layout, Action<double, string>? onProgress, CancellationToken ct)
    {
        var files = BackupFiles(layout).Select(f => new FileInfo(f)).ToList();
        var total = files.Sum(f => f.Length);
        long done = 0;
        var list = new List<FileChecksum>(files.Count);
        foreach (var f in files)
        {
            var name = Path.GetRelativePath(layout.Root, f.FullName).Replace('\\', '/');
            list.Add(new FileChecksum
            {
                Path = name,
                Bytes = f.Length,
                Sha256 = await HashAsync(f.FullName, n => onProgress?.Invoke(Percent(done += n, total), name), ct)
            });
        }
        Json.Write(layout.ChecksumsFile, list);
        return list.Count;
    }

    public static async Task<VerifyReport> VerifyAsync(BackupLayout layout, Action<double, string>? onProgress, CancellationToken ct)
    {
        List<FileChecksum>? list = null;
        var problems = new List<string>();
        if (File.Exists(layout.ChecksumsFile))
        {
            try { list = Json.Read<List<FileChecksum>>(layout.ChecksumsFile); }
            catch (Exception ex) when (ex is not OperationCanceledException) { Log.Warn(ex.Message); }
            if (list is null || list.Any(e => e is null)) return new VerifyReport(true, 0, 0, [Loc.Get("Verify_ListDamaged")]);
        }
        if (list is null) return await Task.Run(() => CheckWithoutChecksums(layout), ct);

        var total = list.Sum(e => e.Bytes);
        long done = 0, bytes = 0;
        foreach (var e in list)
        {
            ct.ThrowIfCancellationRequested();
            var before = done;
            try
            {
                var file = new FileInfo(SafePath.Combine(layout.Root, e.Path));
                if (!file.Exists) problems.Add(Loc.F("Verify_Missing", e.Path));
                else if (file.Length != e.Bytes) problems.Add(Loc.F("Verify_Changed", e.Path));
                else
                {
                    var hash = await HashAsync(file.FullName, n => onProgress?.Invoke(Percent(done += n, total), e.Path), ct);
                    if (!hash.Equals(e.Sha256, StringComparison.OrdinalIgnoreCase)) problems.Add(Loc.F("Verify_Changed", e.Path));
                    bytes += file.Length;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                problems.Add(Loc.F("Verify_Unreadable", e.Path, ex.Message));
            }
            done = before + e.Bytes;
            onProgress?.Invoke(Percent(done, total), e.Path);
        }
        return new VerifyReport(true, list.Count, bytes, problems);
    }

    /// <summary>Eski sürümle alınmış yedek: özet yok, içindekiler listesiyle klasörler karşılaştırılır.</summary>
    private static VerifyReport CheckWithoutChecksums(BackupLayout layout)
    {
        var problems = new List<string>();
        var m = TryRead<BackupManifest>(layout, layout.ManifestFile, problems);
        TryRead<List<ManualApp>>(layout, layout.ManualAppsFile, problems);

        if (File.Exists(layout.DriversManifest))
        {
            var entries = TryRead<List<DriverManifestEntry>>(layout, layout.DriversManifest, problems) ?? [];
            problems.AddRange(DriverService.Verify(layout.DriversDir, entries));
        }
        else if (m?.DriverCount > 0) Missing(layout.DriversDir);

        if (File.Exists(layout.WifiFile) ? new FileInfo(layout.WifiFile).Length == 0 : m?.WifiCount > 0) Missing(layout.WifiFile);
        if (m?.AppCount > 0 && !File.Exists(layout.AppsFile)) Missing(layout.AppsFile);
        if (m?.GameCount > 0 && !Directory.Exists(layout.LudusaviDir)) Missing(layout.LudusaviDir);
        if (m?.SettingsItems.Count > 0 && !File.Exists(layout.WindowsSettingsFile)) Missing(layout.WindowsSettingsFile);

        var custom = TryRead<CustomFolderManifest>(layout, layout.CustomManifest, problems);
        if (custom is null && m?.CustomFolderCount > 0 && !File.Exists(layout.CustomManifest)) Missing(layout.CustomManifest);
        foreach (var e in custom?.Entries ?? [])
        {
            var dir = Path.Combine(layout.CustomDir, SafePath.SanitizeFileName(e.BackupFolder, 120));
            var count = Directory.Exists(dir) ? Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Count() : 0;
            if (!Directory.Exists(dir)) Missing(dir);
            else if (count < e.FileCount) problems.Add(Loc.F("Verify_FewerFiles", e.TokenPath, count, e.FileCount));
        }

        var files = BackupFiles(layout).Select(f => new FileInfo(f)).ToList();
        return new VerifyReport(false, files.Count, files.Sum(f => f.Length), problems);

        void Missing(string path) => problems.Add(Loc.F("Verify_Missing", Path.GetRelativePath(layout.Root, path).Replace('\\', '/')));
    }

    private static T? TryRead<T>(BackupLayout layout, string file, List<string> problems) where T : class
    {
        if (!File.Exists(file)) return null;
        try { return Json.Read<T>(file); }
        catch (Exception ex)
        {
            problems.Add(Loc.F("Verify_Unreadable", Path.GetRelativePath(layout.Root, file).Replace('\\', '/'), ex.Message));
            return null;
        }
    }

    private static double Percent(long done, long total) => total <= 0 ? 100 : done * 100.0 / total;

    private static async Task<string> HashAsync(string file, Action<int> onRead, CancellationToken ct)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var buffer = new byte[(int)Math.Clamp(fs.Length, 1, BufferSize)];
        int n;
        while ((n = await fs.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            sha.AppendData(buffer, 0, n);
            onRead(n);
        }
        return Convert.ToHexString(sha.GetHashAndReset());
    }
}
