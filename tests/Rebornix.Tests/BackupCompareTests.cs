using Rebornix.Models;
using Rebornix.Services;
using Rebornix.ViewModels;
using Xunit;

namespace Rebornix.Tests;

/// <summary>"Başka yedekle karşılaştır": geçici klasörlerdeki sahte yedeklerle; sistemden hiçbir şey okunmaz.</summary>
public class BackupCompareTests
{
    private static BackupLayout Backup(string[]? programs = null, string[]? games = null, (string Path, int Files)[]? folders = null,
        string[]? drivers = null, int wifi = 0)
    {
        var l = new BackupLayout(TestSetup.NewDir("compare"));
        if (programs is not null) Json.Write(l.AllProgramsFile, programs.Select(p => new ManualApp { Name = p }).ToList());
        if (games is not null) Json.Write(l.LudusaviInfoFile, new LudusaviBackupInfo { Games = [.. games] });
        if (folders is not null)
            Json.Write(l.CustomManifest, new CustomFolderManifest { Entries = folders.Select(f => new CustomFolderEntry { TokenPath = f.Path, FileCount = f.Files }).ToList() });
        if (drivers is not null) Json.Write(l.DriversManifest, drivers.Select(d => new DriverManifestEntry { DisplayName = d }).ToList());
        if (wifi > 0)
        {
            Directory.CreateDirectory(l.WifiDir);
            File.WriteAllText(l.WifiFile, "şifreli");
        }
        Json.Write(l.ManifestFile, new BackupManifest { WifiCount = wifi });
        return l;
    }

    [Fact]
    public void ShowsWhatOnlyOneBackupHas()
    {
        var now = Backup(["7-Zip 25.01 (x64)", "Discord"], ["Celeste"]);
        var old = Backup(["7-Zip 24.09 (x64)", "Discord", "VLC media player"], ["Celeste", "Hades"]);
        var r = BackupCompareService.Compare(now, old);
        Assert.Equal(2, r.Count);
        Assert.Equal(["VLC media player"], r[0].Missing);
        Assert.Empty(r[0].Added);
        Assert.Equal(["Hades"], r[1].Missing);

        var back = BackupCompareService.Compare(old, now);
        Assert.Empty(back[0].Missing);
        Assert.Equal(["VLC media player"], back[0].Added);
    }

    [Theory]
    [InlineData("7-Zip 24.09 (x64)", "7-Zip 25.01 (x64)", true)]
    [InlineData("Mozilla Firefox (x64 tr)", "Mozilla Firefox (x64 en-US)", true)]
    [InlineData("Node.js", "node.js", true)]
    [InlineData("Python 3.12.4 (64-bit)", "Python 3.13.0 (64-bit)", true)]
    [InlineData("Counter-Strike 2", "Counter-Strike", false)]
    [InlineData("Visual Studio 2022", "Visual Studio 2026", false)]
    [InlineData("1.1.1.1", "8.8.8.8", false)]
    public void ProgramUpdates_AreNotDifferences(string a, string b, bool same)
    {
        var r = Assert.Single(BackupCompareService.Compare(Backup([a]), Backup([b])));
        Assert.Equal(same, r.Same);
    }

    [Fact]
    public void FolderWithFewerFiles_AndFewerNetworks_AreListed()
    {
        var now = Backup(folders: [(@"%USERPROFILE%\Belgeler", 40)], wifi: 3);
        var old = Backup(folders: [(@"%userprofile%\belgeler", 120), (@"D:\Foto", 9)], wifi: 5);
        var r = BackupCompareService.Compare(now, old);
        Assert.Equal(2, r[0].Missing.Count);
        Assert.Contains("120", r[0].Missing[1]);
        Assert.Contains("5", Assert.Single(r[1].Missing));
    }

    [Fact]
    public void SectionLeftOut_IsNotCalledTheSame()
    {
        var r = BackupCompareService.Compare(Backup(["Discord"]), Backup(["Discord"], ["Hades"], drivers: ["Ağ"], wifi: 2));
        Assert.True(r[0].Same);
        Assert.All(r.Skip(1), s => Assert.True(s.NotHere));
        Assert.Equal(4, r.Count);
        Assert.True(BackupCompareService.Compare(Backup(["Discord"], ["Hades"]), Backup(["Discord"]))[1].NotThere);
    }

    [Fact]
    public void OldBackup_WithoutProgramList_UsesWingetIds()
    {
        BackupLayout Old(params string[] ids)
        {
            var l = Backup();
            var packages = string.Join(",", ids.Select(i => $$"""{"PackageIdentifier":"{{i}}"}"""));
            File.WriteAllText(l.AppsFile, $$"""{"Sources":[{"SourceDetails":{"Name":"winget"},"Packages":[{{packages}}]}]}""");
            Json.Write(l.ManualAppsFile, new List<ManualApp> { new() { Name = "Elle kurulan" } });
            return l;
        }
        var r = Assert.Single(BackupCompareService.Compare(Old("Discord.Discord"), Old("Discord.Discord", "VideoLAN.VLC")));
        Assert.Equal(["VideoLAN.VLC"], r.Missing);
    }

    [Theory]
    [InlineData("bozuk {")]
    [InlineData("null")]
    public void DamagedList_IsAnError_NotAnEmptyList(string text)
    {
        var bad = Backup(["Discord"]);
        File.WriteAllText(bad.AllProgramsFile, text);
        var ex = Assert.Throws<InvalidDataException>(() => BackupCompareService.Compare(bad, Backup(["Discord"])));
        Assert.Contains("all_programs.json", ex.Message);
    }

    [Fact]
    public void Text_IsShortInTheWindow_AndCompleteInTheLog()
    {
        var now = Backup(["Discord"], ["Hades"]);
        var old = Backup(["Discord", .. Enumerable.Range(1, 30).Select(i => $"Program {i:00}")], ["Hades"]);
        var r = BackupCompareService.Compare(now, old);
        var shown = AppServices.CompareText(r, now, old, 12);
        Assert.Contains("Program 12", shown);
        Assert.DoesNotContain("Program 13", shown);
        Assert.Contains("18", shown);
        Assert.Contains("Program 30", AppServices.CompareText(r, now, old, int.MaxValue));
        Assert.DoesNotContain("[Compare", shown);
    }

    [Fact]
    public async Task RestorePage_ComparesTheSelectedBackup_AndRefusesTheSameFolder()
    {
        var now = Backup(["Discord"]);
        var app = new AppServices();
        app.Dialogs.AutoMode = true;
        var vm = new RestoreViewModel(app) { SelectedCandidate = new BackupCandidate(now.Root, null) };
        await vm.CompareWithAsync(Backup(["VLC"]).Root);
        await vm.CompareWithAsync(now.Root);
        await vm.CompareWithAsync(TestSetup.NewDir("bos"));
        Assert.False(app.Operation.IsBusy);
    }
}
