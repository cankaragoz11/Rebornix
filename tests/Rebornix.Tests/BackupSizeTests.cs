using Rebornix.Helpers;
using Rebornix.Services;
using Xunit;

namespace Rebornix.Tests;

public class BackupSizeTests
{
    private const long Gb = 1024L * 1024 * 1024;

    private static string Folder(params (string Path, int Bytes)[] files)
    {
        var root = TestSetup.NewDir("size");
        foreach (var (path, bytes) in files)
        {
            var full = Path.Combine(root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, new byte[bytes]);
        }
        return root;
    }

    [Fact]
    public void Measure_AddsUpSubfoldersAndFindsTheLargestFile()
    {
        var root = Folder(("a.txt", 100), (@"x\b.bin", 5000), (@"x\y\c.bin", 40));
        File.SetAttributes(Path.Combine(root, "a.txt"), FileAttributes.Hidden | FileAttributes.System);
        var r = BackupSizeService.Measure(root);
        Assert.Equal(5140, r.Bytes); // gizli dosyalar da yedeğe girer
        Assert.Equal(5000, r.LargestBytes);
        Assert.EndsWith(@"x\b.bin", r.LargestFile);
    }

    [Fact]
    public void Measure_MatchesWhatTheBackupCopies()
    {
        var root = Folder(("a", 10), (@"b\c", 2000), (@"b\d\e", 1));
        var copied = CustomFolderService.CopyTree(root, TestSetup.NewDir("sizecopy"), Rebornix.Models.ConflictPolicy.UseBackup, default);
        Assert.Equal(copied.Bytes, BackupSizeService.Measure(root).Bytes);
    }

    [Fact]
    public void Measure_MissingFolder_IsZero() =>
        Assert.Equal(FolderSize.Empty, BackupSizeService.Measure(Path.Combine(TestSetup.Root, "yok")));

    [Fact]
    public void Measure_CanBeCancelled()
    {
        var root = Folder(("a", 1));
        Assert.Throws<OperationCanceledException>(() => BackupSizeService.Measure(root, new CancellationToken(true)));
    }

    [Fact]
    public void Plus_KeepsTheLargestFileOfBoth()
    {
        var sum = new FolderSize(10, 7, "a").Plus(new FolderSize(20, 9, "b")).Plus(new FolderSize(5, 1, "c"));
        Assert.Equal(new FolderSize(35, 9, "b"), sum);
    }

    [Theory]
    [InlineData(5, 6, true)]
    [InlineData(5, 5, false)] // tam sığıyor görünse de pay kalmıyor
    [InlineData(5, 1, false)]
    public void Fits_LeavesSomeRoom(long needGb, long freeGb, bool fits) =>
        Assert.Equal(fits, BackupSizeService.Fits(new FolderSize(needGb * Gb, 0, ""), new TargetSpace(freeGb * Gb, "NTFS")));

    [Fact]
    public void Fits_UnknownSpace_DoesNotWarn() =>
        Assert.True(BackupSizeService.Fits(new FolderSize(900 * Gb, 0, ""), new TargetSpace(null, "")));

    [Theory]
    [InlineData("FAT32", 4 * Gb, true)]
    [InlineData("FAT32", 4 * Gb - 1, false)]
    [InlineData("NTFS", 40 * Gb, false)]
    [InlineData("exFAT", 40 * Gb, false)]
    public void TooBigFile_OnlyOnFat32(string format, long largest, bool tooBig) =>
        Assert.Equal(tooBig, BackupSizeService.HasTooBigFile(new FolderSize(largest, largest, "f"), new TargetSpace(Gb, format)));

    [Fact]
    public void ReadTarget_WorksForAFolderThatIsNotThereYet()
    {
        var t = BackupSizeService.ReadTarget(Path.Combine(TestSetup.Root, "ileride", "olacak"));
        Assert.True(t.FreeBytes > 0);
        Assert.NotEqual("", t.Format);
        Assert.Null(BackupSizeService.ReadTarget(@"\\olmayan-sunucu\paylasim\x").FreeBytes);
    }

    [Fact]
    public void Describe_NamesWhatIsNotCounted()
    {
        var need = new FolderSize(3 * Gb, 0, "");
        var text = BackupSizeService.Describe(need, new TargetSpace(10 * Gb, "NTFS"), [Loc.Get("Size_GamesNotScanned")]);
        Assert.Contains("3 GB", text);
        Assert.Contains("10 GB", text);
        Assert.Contains(Loc.Get("Size_GamesNotScanned"), text);
        Assert.StartsWith(Loc.F("Size_OnlyFree", "10 GB"),
            BackupSizeService.Describe(FolderSize.Empty, new TargetSpace(10 * Gb, "NTFS"), [Loc.Get("Size_GamesNotScanned")]));
        Assert.Equal(Loc.F("Size_LineNoFree", "3 GB"), BackupSizeService.Describe(need, new TargetSpace(null, ""), []));
    }
}
