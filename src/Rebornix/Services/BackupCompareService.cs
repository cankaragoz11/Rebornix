using System.Text.RegularExpressions;
using Rebornix.Helpers;
using Rebornix.Models;

namespace Rebornix.Services;

/// <param name="Missing">Diğer yedekte olup bu yedekte olmayanlar (ya da azalanlar).</param>
/// <param name="Added">Yalnızca bu yedekte olanlar.</param>
/// <param name="NotHere">Bu bölüm bu yedeğe hiç alınmamış.</param>
/// <param name="NotThere">Bu bölüm diğer yedekte hiç yok; karşılaştırılamaz.</param>
public sealed record CompareSection(string Title, IReadOnlyList<string> Missing, IReadOnlyList<string> Added, bool NotHere = false, bool NotThere = false)
{
    public bool Same => Missing.Count == 0 && Added.Count == 0 && !NotHere && !NotThere;
}

/// <summary>
/// "Geçen ayki yedekte olup bu yedekte olmayan ne var?" İki yedeğin listelerini okur; dosya içeriğine bakmaz,
/// hiçbir şeyi değiştirmez. Wi-Fi listesi şifreli olduğu için yalnızca ağ sayısı karşılaştırılır.
/// </summary>
public static partial class BackupCompareService
{
    /// <summary>İki yedekte de olmayan bölümler sonuçta yer almaz.</summary>
    public static List<CompareSection> Compare(BackupLayout here, BackupLayout other)
    {
        var a = Manifest(here);
        var b = Manifest(other);
        var list = new List<CompareSection?>
        {
            Section("Step_Apps", Programs(here), Programs(other), ProgramKey),
            Section("Step_Saves", Games(here), Games(other)),
            Folders(here, other),
            Section("Step_Drivers", Drivers(here), Drivers(other)),
            Section("Step_Settings", Settings(here), Settings(other)),
            Wifi(here, other, a, b)
        };
        return list.OfType<CompareSection>().ToList();
    }

    private static CompareSection? Section(string titleKey, List<string>? here, List<string>? other, Func<string, string>? key = null)
    {
        if (here is null && other is null) return null;
        var title = Loc.Get(titleKey);
        if (here is null) return new CompareSection(title, [], [], NotHere: true);
        if (other is null) return new CompareSection(title, [], [], NotThere: true);
        return new CompareSection(title, Except(other, here, key), Except(here, other, key));
    }

    private static List<string> Except(IEnumerable<string> from, IEnumerable<string> what, Func<string, string>? key)
    {
        key ??= s => s.Trim();
        var known = what.Select(key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return from.Where(s => !string.IsNullOrWhiteSpace(s) && known.Add(key(s)))
            .OrderBy(s => s, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>"7-Zip 24.09 (x64)" ile "7-Zip 25.01 (x64)" aynı programdır: sürüm ve mimari atılır.</summary>
    internal static string ProgramKey(string name)
    {
        var key = VersionPart().Replace(name, " ");
        key = Spaces().Replace(key, " ").Trim(' ', '-');
        return key.Length > 0 ? key : name.Trim();
    }

    [GeneratedRegex(@"\((x64|x86|64-bit|32-bit|x64 [^)]*|x86 [^)]*)\)|\b(64-bit|32-bit|x64|x86)\b|(?<=\s|\()v?\d+(\.\d+)+\S*", RegexOptions.IgnoreCase)]
    private static partial Regex VersionPart();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    // ───────────── Bölümler (null: yedekte bu bölüm yok) ─────────────

    /// <summary>Kurulu bütün programlar; o liste yoksa winget kimlikleri ve elle kurulacaklar.</summary>
    private static List<string>? Programs(BackupLayout l)
    {
        if (File.Exists(l.AllProgramsFile)) return Read<List<ManualApp>>(l.AllProgramsFile).Select(p => p.Name).ToList();
        if (!File.Exists(l.AppsFile)) return null;
        var names = Guard(l.AppsFile, () => WingetService.ParseExportFile(l.AppsFile)).Select(p => p.Id).ToList();
        if (File.Exists(l.ManualAppsFile)) names.AddRange(Read<List<ManualApp>>(l.ManualAppsFile).Select(m => m.Name));
        return names;
    }

    private static List<string>? Games(BackupLayout l) =>
        File.Exists(l.LudusaviInfoFile) ? Read<LudusaviBackupInfo>(l.LudusaviInfoFile).Games : null;

    private static List<string>? Drivers(BackupLayout l) =>
        File.Exists(l.DriversManifest) ? Read<List<DriverManifestEntry>>(l.DriversManifest).Select(d => d.DisplayName).ToList() : null;

    private static List<string>? Settings(BackupLayout l) => File.Exists(l.WindowsSettingsFile)
        ? Read<SettingsBackup>(l.WindowsSettingsFile).Items
            .Select(i => WindowsSettingsService.Definitions.FirstOrDefault(d => d.Id == i.Id)?.Title ?? i.Id).ToList()
        : null;

    private static CompareSection? Folders(BackupLayout here, BackupLayout other)
    {
        var a = Entries(here);
        var b = Entries(other);
        var s = Section("Compare_Folders", a?.Select(e => e.TokenPath).ToList(), b?.Select(e => e.TokenPath).ToList());
        if (s is null || a is null || b is null) return s;
        // Klasör ikisinde de var ama dosyaları azalmış
        var fewer = from x in b
                    join y in a on x.TokenPath.ToUpperInvariant() equals y.TokenPath.ToUpperInvariant()
                    where y.FileCount < x.FileCount
                    select Loc.F("Compare_FewerFiles", x.TokenPath, x.FileCount, y.FileCount);
        return s with { Missing = [.. s.Missing, .. fewer] };

        static List<CustomFolderEntry>? Entries(BackupLayout l) =>
            File.Exists(l.CustomManifest) ? Read<CustomFolderManifest>(l.CustomManifest).Entries : null;
    }

    private static CompareSection? Wifi(BackupLayout here, BackupLayout other, BackupManifest? a, BackupManifest? b)
    {
        var inHere = File.Exists(here.WifiFile);
        var inOther = File.Exists(other.WifiFile);
        if (!inHere && !inOther) return null;
        var title = Loc.Get("Step_Wifi");
        if (!inHere || !inOther) return new CompareSection(title, [], [], NotHere: !inHere, NotThere: !inOther);
        if (a is null || b is null || a.WifiCount == b.WifiCount) return new CompareSection(title, [], []);
        var line = Loc.F("Compare_WifiCount", b.WifiCount, a.WifiCount);
        return a.WifiCount < b.WifiCount ? new CompareSection(title, [line], []) : new CompareSection(title, [], [line]);
    }

    private static BackupManifest? Manifest(BackupLayout l) => File.Exists(l.ManifestFile) ? Read<BackupManifest>(l.ManifestFile) : null;

    private static T Read<T>(string file) where T : class =>
        Guard(file, () => Json.Read<T>(file) ?? throw new InvalidDataException());

    /// <summary>Bozuk bir liste "hiçbir şey yok" gibi görünmemeli: hangi dosyanın okunamadığı söylenir.</summary>
    private static T Guard<T>(string file, Func<T> read)
    {
        try { return read(); }
        catch (Exception ex) { throw new InvalidDataException(Loc.F("Verify_Unreadable", file, ex.Message), ex); }
    }
}
