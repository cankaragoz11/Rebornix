using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Rebornix.Helpers;

namespace Rebornix.Services;

/// <summary>Dosyaların geri döneceği dört kök klasör. Testler buraya sahte klasör verir.</summary>
public sealed record UserFolders(string Profile, string Roaming, string Local, string Documents)
{
    public static UserFolders Current => new(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));

    public IEnumerable<(string Name, string Path)> All =>
        [(nameof(Profile), Profile), (nameof(Roaming), Roaming), (nameof(Local), Local), (nameof(Documents), Documents)];
}

/// <param name="Root">UserFolders içindeki ad (Profile, Roaming…); yedekte alt klasör olur.</param>
public sealed record DevFile(string Root, string Relative, string Source);

public sealed record DevBackup(int Files, int Extensions, IReadOnlyList<string> WithSecrets);

/// <param name="Kept">Bilgisayarda farklı bir dosya vardı; eskisi yanında saklandı.</param>
public sealed record DevRestore(int Copied, int Same, IReadOnlyList<string> Kept);

/// <summary>
/// Program yazanların ayarları: git, VS Code (ve VSCodium, Cursor), Windows Terminal, PowerShell profili.
/// Yalnızca aşağıdaki listede yazan dosyalar alınır ve yalnızca onlar geri konur; yedeğe sonradan eklenmiş
/// başka bir dosya görmezden gelinir. SSH anahtarları şifre gibi olduğu için bilerek alınmaz.
/// </summary>
public static partial class DeveloperService
{
    public const string OldSuffix = ".rebornix-old";

    /// <summary>Ayar klasörü, uzantı klasörü ve komut adı.</summary>
    private static readonly (string Name, string Settings, string Extensions, string Command)[] Editors =
    [
        ("VS Code", @"Code\User", @".vscode\extensions", "code"),
        ("VSCodium", @"VSCodium\User", @".vscode-oss\extensions", "codium"),
        ("Cursor", @"Cursor\User", @".cursor\extensions", "cursor")
    ];

    private static readonly (string Root, string Relative)[] Single =
    [
        (nameof(UserFolders.Profile), ".gitconfig"),
        (nameof(UserFolders.Profile), ".gitignore_global"),
        .. Editors.SelectMany(e => new[] { "settings.json", "keybindings.json", "tasks.json" }
            .Select(f => (nameof(UserFolders.Roaming), $@"{e.Settings}\{f}"))),
        (nameof(UserFolders.Local), @"Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json"),
        (nameof(UserFolders.Documents), @"WindowsPowerShell\profile.ps1"),
        (nameof(UserFolders.Documents), @"WindowsPowerShell\Microsoft.PowerShell_profile.ps1"),
        (nameof(UserFolders.Documents), @"PowerShell\profile.ps1"),
        (nameof(UserFolders.Documents), @"PowerShell\Microsoft.PowerShell_profile.ps1")
    ];

    /// <summary>Klasördeki bilinen dosyalar; hem bilgisayara hem yedeğe aynı liste uygulanır.</summary>
    private static List<DevFile> Find(Func<string, string> rootPath)
    {
        var list = Single.Select(s => new DevFile(s.Root, s.Relative, Path.Combine(rootPath(s.Root), s.Relative)))
            .Where(f => File.Exists(f.Source)).ToList();
        foreach (var e in Editors)
        {
            const string root = nameof(UserFolders.Roaming);
            var dir = Path.Combine(rootPath(root), e.Settings, "snippets");
            if (!Directory.Exists(dir)) continue;
            list.AddRange(new DirectoryInfo(dir).EnumerateFiles()
                .Where(f => f.Extension.ToLowerInvariant() is ".json" or ".code-snippets").OrderBy(f => f.Name)
                .Select(f => new DevFile(root, $@"{e.Settings}\snippets\{f.Name}", f.FullName)));
        }
        return list;
    }

    public static List<DevFile> Find(UserFolders from) => Find(root => from.All.First(r => r.Name == root).Path);

    private static string FilesDir(string backupDir) => Path.Combine(backupDir, "Files");

    public static List<DevFile> InBackup(string backupDir) => Find(root => Path.Combine(FilesDir(backupDir), root));

    public static DevBackup Backup(UserFolders from, string targetDir, ICollection<string> problems, CancellationToken ct)
    {
        var secrets = new List<string>();
        int n = 0, extensions = 0;
        foreach (var f in Find(from))
        {
            ct.ThrowIfCancellationRequested();
            Guard(f.Relative, problems, () =>
            {
                var target = SafePath.Combine(Path.Combine(FilesDir(targetDir), f.Root), f.Relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(f.Source, target, overwrite: true);
                n++;
                if (LooksSecret(File.ReadAllText(target))) secrets.Add(f.Relative);
            });
        }
        foreach (var e in Editors)
        {
            ct.ThrowIfCancellationRequested();
            Guard(e.Name, problems, () =>
            {
                var ids = ExtensionIds(Path.Combine(from.Profile, e.Extensions));
                if (ids.Count == 0) return;
                Directory.CreateDirectory(targetDir);
                File.WriteAllText(Path.Combine(targetDir, $"{e.Name} extensions.cmd"), InstallScript(e.Command, ids), new UTF8Encoding(false));
                extensions += ids.Count;
            });
        }
        return new DevBackup(n, extensions, secrets);
    }

    /// <summary>Aynı olan dosyaya dokunulmaz; farklı olanın eskisi "…rebornix-old" adıyla yanında kalır.</summary>
    public static DevRestore Restore(string backupDir, UserFolders to, bool dryRun, ICollection<string> problems, CancellationToken ct)
    {
        int copied = 0, same = 0;
        var kept = new List<string>();
        foreach (var f in InBackup(backupDir))
        {
            ct.ThrowIfCancellationRequested();
            Guard(f.Relative, problems, () =>
            {
                var target = SafePath.Combine(to.All.First(r => r.Name == f.Root).Path, f.Relative);
                var exists = File.Exists(target);
                if (exists && File.ReadAllBytes(target).AsSpan().SequenceEqual(File.ReadAllBytes(f.Source))) { same++; return; }
                if (!dryRun)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    // İlk eski dosya korunur: ikinci geri yükleme onun üstüne yazmaz
                    if (exists && !File.Exists(target + OldSuffix)) File.Copy(target, target + OldSuffix);
                    File.Copy(f.Source, target, overwrite: true);
                }
                if (exists) kept.Add(f.Relative);
                copied++;
            });
        }
        return new DevRestore(copied, same, kept);
    }

    /// <summary>Kurulu uzantıların kimlikleri (yayıncı.ad); komut dosyasına yazılacağı için biçimi denetlenir.</summary>
    internal static List<string> ExtensionIds(string extensionsDir)
    {
        var file = Path.Combine(extensionsDir, "extensions.json");
        if (!File.Exists(file)) return [];
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return [];
        return doc.RootElement.EnumerateArray()
            .Select(x => x.ValueKind == JsonValueKind.Object && x.TryGetProperty("identifier", out var i) && i.ValueKind == JsonValueKind.Object &&
                         i.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String ? id.GetString()! : "")
            .Where(id => ExtensionId().IsMatch(id))
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string InstallScript(string command, List<string> ids)
    {
        var sb = new StringBuilder("@echo off\r\n");
        foreach (var id in ids) sb.Append($"call {command} --install-extension {id}\r\n");
        return sb.Append("pause\r\n").ToString();
    }

    /// <summary>Adresin içine yazılmış şifre ya da bilinen erişim anahtarı biçimleri.</summary>
    internal static bool LooksSecret(string text) => Secret().IsMatch(text);

    private static void Guard(string name, ICollection<string> problems, Action run)
    {
        try { run(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            problems.Add($"{name}: {ex.Message}");
        }
    }

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9-]*\.[A-Za-z0-9][A-Za-z0-9._-]*\z")]
    private static partial Regex ExtensionId();

    [GeneratedRegex(@"://[^\s/:@""]*:[^\s/@""]+@|\bgh[pousr]_[A-Za-z0-9]{20,}|\bgithub_pat_\w{20,}|\bglpat-[\w-]{16,}|\bsk-[A-Za-z0-9_-]{20,}|\bAKIA[A-Z0-9]{16}\b")]
    private static partial Regex Secret();
}
