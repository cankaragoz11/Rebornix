using Rebornix.Helpers;
using Rebornix.Models;

namespace Rebornix.Services;

/// <summary>
/// Kullanıcının kendisi için kurduğu yazı tiplerini kopyalar. Windows'la gelen ve programların bütün kullanıcılara
/// kurduğu yazı tipleri alınmaz. Geri yüklemede kurulum yapılmaz: klasör açılır, kullanıcı sağ tıkla kurar.
/// </summary>
public static class FontService
{
    private static readonly string[] Extensions = [".ttf", ".otf", ".ttc", ".otc"];

    public static string UserFontsDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Fonts");

    public static List<FileInfo> Find(string dir) => !Directory.Exists(dir) ? [] :
        [.. new DirectoryInfo(dir).EnumerateFiles().Where(f => Extensions.Contains(f.Extension.ToLowerInvariant())).OrderBy(f => f.Name)];

    public static (int Files, long Bytes) Backup(IReadOnlyList<FileInfo> fonts, string targetDir, ICollection<string> problems, CancellationToken ct)
    {
        int n = 0;
        long bytes = 0;
        if (fonts.Count > 0) Directory.CreateDirectory(targetDir);
        foreach (var f in fonts)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                f.CopyTo(SafePath.Combine(targetDir, f.Name), overwrite: true);
                n++;
                bytes += f.Length;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { problems.Add($"{f.Name}: {ex.Message}"); }
        }
        return (n, bytes);
    }
}
