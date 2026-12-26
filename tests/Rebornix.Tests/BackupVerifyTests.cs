using Rebornix.Models;
using Rebornix.Services;
using Rebornix.ViewModels;
using Xunit;

namespace Rebornix.Tests;

/// <summary>"Yedeği kontrol et": geçici klasördeki sahte yedekle; sistemden hiçbir şey okunmaz.</summary>
public class BackupVerifyTests
{
    private static async Task<BackupLayout> FakeBackup(bool checksums = true)
    {
        var l = new BackupLayout(TestSetup.NewDir("verify"));
        Put(l.WifiFile, "şifreli içerik");
        var pkg = Path.Combine(l.DriversDir, "01_Network", "net.inf_amd64");
        Put(Path.Combine(pkg, "net.inf"), "inf");
        Json.Write(l.DriversManifest, new List<DriverManifestEntry> { new() { DisplayName = "Ağ", RelativePath = @"01_Network\net.inf_amd64" } });
        Put(Path.Combine(l.CustomDir, "Oyun_1", "alt", "kayıt.sav"), new string('x', 3_000_000));
        Put(Path.Combine(l.CustomDir, "Oyun_1", "boş.cfg"), "");
        Json.Write(l.CustomManifest, new CustomFolderManifest { Entries = [new() { TokenPath = "%USERPROFILE%\\Oyun", BackupFolder = "Oyun_1", FileCount = 2 }] });
        Put(l.AppsFile, "{}");
        Put(Path.Combine(l.SnapshotsDir, "eski", "x.json"), "{}");
        Json.Write(l.ManifestFile, new BackupManifest { DriverCount = 1, WifiCount = 1, AppCount = 1, CustomFolderCount = 1 });
        if (checksums) await BackupVerifyService.WriteChecksumsAsync(l, null, default);
        return l;
    }

    private static void Put(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    private static string Save(BackupLayout l) => Path.Combine(l.CustomDir, "Oyun_1", "alt", "kayıt.sav");

    [Fact]
    public async Task IntactBackup_IsOk_AndIgnoresFilesThatChangeLater()
    {
        var l = await FakeBackup();
        Put(l.ProgressFile, "{}");
        Put(Path.Combine(l.SnapshotsDir, "yeni.json"), "{}");
        double last = 0;
        var r = await BackupVerifyService.VerifyAsync(l, (p, _) => { Assert.True(p >= last); last = p; }, default);
        Assert.True(r.Ok, string.Join("\n", r.Problems));
        Assert.True(r.HasChecksums);
        Assert.Equal(8, r.Files);
        Assert.Equal(100, last);
    }

    [Fact]
    public async Task OneFlippedByte_IsFound_EvenWithSameSizeAndDate()
    {
        var l = await FakeBackup();
        var date = File.GetLastWriteTimeUtc(Save(l));
        using (var fs = File.OpenWrite(Save(l))) { fs.Position = 2_500_000; fs.WriteByte((byte)'y'); }
        File.SetLastWriteTimeUtc(Save(l), date);
        var r = await BackupVerifyService.VerifyAsync(l, null, default);
        Assert.Contains("kayıt.sav", Assert.Single(r.Problems));
    }

    [Fact]
    public async Task MissingAndTruncatedFiles_AreFound()
    {
        var l = await FakeBackup();
        File.Delete(l.WifiFile);
        File.WriteAllText(Save(l), "kısa");
        var r = await BackupVerifyService.VerifyAsync(l, null, default);
        Assert.Equal(2, r.Problems.Count);
    }

    [Fact]
    public async Task LockedFile_IsReported_NotThrown()
    {
        var l = await FakeBackup();
        using var locked = new FileStream(l.AppsFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Contains("winget_apps.json", Assert.Single((await BackupVerifyService.VerifyAsync(l, null, default)).Problems));
    }

    [Theory]
    [InlineData("bozuk {")]
    [InlineData("null")]
    [InlineData("[null]")]
    public async Task DamagedList_IsAProblem_NotAPass(string text)
    {
        var l = await FakeBackup();
        File.WriteAllText(l.ChecksumsFile, text);
        Assert.False((await BackupVerifyService.VerifyAsync(l, null, default)).Ok);
    }

    [Fact]
    public async Task ListCannotPointOutsideTheBackup()
    {
        var l = await FakeBackup();
        Json.Write(l.ChecksumsFile, new List<FileChecksum> { new() { Path = "../../gizli.txt", Bytes = 1 }, new() { Path = @"C:\Windows\win.ini", Bytes = 1 } });
        Assert.Equal(2, (await BackupVerifyService.VerifyAsync(l, null, default)).Problems.Count);
    }

    [Fact]
    public async Task OldBackup_WithoutChecksums_FindsWhatIsMissing()
    {
        var l = await FakeBackup(checksums: false);
        var ok = await BackupVerifyService.VerifyAsync(l, null, default);
        Assert.True(ok.Ok, string.Join("\n", ok.Problems));
        Assert.False(ok.HasChecksums);

        File.Delete(Save(l));
        File.Delete(l.WifiFile);
        File.Delete(l.AppsFile);
        Directory.Delete(Path.Combine(l.DriversDir, "01_Network"), true);
        Assert.Equal(4, (await BackupVerifyService.VerifyAsync(l, null, default)).Problems.Count);
    }

    [Fact]
    public async Task Cancel_Stops()
    {
        var l = await FakeBackup();
        using var cts = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            BackupVerifyService.VerifyAsync(l, (_, _) => cts.Cancel(), cts.Token));
    }

    [Fact]
    public async Task RestorePage_ChecksTheSelectedBackup()
    {
        var l = await FakeBackup();
        var app = new AppServices();
        app.Dialogs.AutoMode = true;
        var vm = new RestoreViewModel(app) { SelectedCandidate = new BackupCandidate(l.Root, null) };
        await vm.VerifyBackupCommand.ExecuteAsync(null);
        Assert.False(app.Operation.IsBusy);
    }
}
