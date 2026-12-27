using Rebornix.Helpers;

namespace Rebornix.Services;

/// <summary>Bir ya da birkaç klasörün boyutu ve içindeki en büyük dosya.</summary>
public sealed record FolderSize(long Bytes, long LargestBytes, string LargestFile)
{
    public static readonly FolderSize Empty = new(0, 0, "");

    public FolderSize Plus(FolderSize other) => new(Bytes + other.Bytes, Math.Max(LargestBytes, other.LargestBytes),
        other.LargestBytes > LargestBytes ? other.LargestFile : LargestFile);
}

/// <summary>Hedef diskin boş yeri ve dosya sistemi. Okunamıyorsa (ağ klasörü, çıkarılmış disk) FreeBytes null.</summary>
public sealed record TargetSpace(long? FreeBytes, string Format);

/// <summary>Yedek başlamadan önce ne kadar yer gerektiğini hesaplar. Yalnızca okur.</summary>
public static class BackupSizeService
{
    /// <summary>FAT32'de bir dosya en çok 4 GB eksi 1 bayt olabilir; USB belleklerin çoğu bu biçimde gelir.</summary>
    public const long Fat32Limit = uint.MaxValue;

    /// <summary>Boyut bir tahmindir, disk de tam dolmamalı: bu kadar pay bırakılır.</summary>
    private const long Margin = 200L * 1024 * 1024;

    /// <summary>CustomFolderService.CopyTree ile aynı kural: bağlantılar izlenmez, okunamayan yer atlanır.</summary>
    public static FolderSize Measure(string folder, CancellationToken ct = default)
    {
        long bytes = 0, largest = 0;
        var name = "";
        if (!Directory.Exists(folder)) return FolderSize.Empty;
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint
        };
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", options))
        {
            ct.ThrowIfCancellationRequested();
            long length;
            try { length = file.Length; }
            catch (IOException) { continue; } // sayarken silinen dosya
            bytes += length;
            if (length <= largest) continue;
            largest = length;
            name = file.FullName;
        }
        return new FolderSize(bytes, largest, name);
    }

    public static TargetSpace ReadTarget(string root)
    {
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(root))!);
            return new TargetSpace(drive.AvailableFreeSpace, drive.DriveFormat);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new TargetSpace(null, "");
        }
    }

    public static bool Fits(FolderSize need, TargetSpace target) =>
        target.FreeBytes is not { } free || need.Bytes + Margin <= free;

    public static bool HasTooBigFile(FolderSize need, TargetSpace target) =>
        need.LargestBytes > Fat32Limit && target.Format.StartsWith("FAT", StringComparison.OrdinalIgnoreCase);

    /// <summary>"Yaklaşık 12 GB yer gerekiyor, seçtiğin diskte 200 GB boş." ve varsa hesaba katılamayanlar.</summary>
    public static string Describe(FolderSize need, TargetSpace target, IReadOnlyCollection<string> notCounted)
    {
        var size = SafePath.FormatBytes(need.Bytes);
        var line = target.FreeBytes is not { } free ? Loc.F("Size_LineNoFree", size)
            : need.Bytes == 0 && notCounted.Count > 0 ? Loc.F("Size_OnlyFree", SafePath.FormatBytes(free)) // "0 B gerekiyor" yanıltır
            : Loc.F("Size_Line", size, SafePath.FormatBytes(free));
        return notCounted.Count == 0 ? line : line + " " + Loc.F("Size_NotCounted", string.Join(", ", notCounted));
    }
}
