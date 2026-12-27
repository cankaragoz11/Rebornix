using Rebornix.Services;
using Xunit;

namespace Rebornix.Tests;

/// <summary>Programcı ayarları: hepsi sahte klasörlerle; gerçek kullanıcı klasörlerine yazılmaz.</summary>
public class DeveloperTests
{
    private static UserFolders Pc(string name)
    {
        var d = TestSetup.NewDir(name);
        return new UserFolders(Path.Combine(d, "user"), Path.Combine(d, "roaming"), Path.Combine(d, "local"), Path.Combine(d, "docs"));
    }

    private static string Put(string root, string relative, string text)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private static UserFolders Filled()
    {
        var pc = Pc("dev-old");
        Put(pc.Profile, ".gitconfig", "[user]\n\tname = Örnek");
        Put(pc.Profile, @".ssh\id_ed25519", "PRIVATE");
        Put(pc.Roaming, @"Code\User\settings.json", "{\"a\":1}");
        Put(pc.Roaming, @"Code\User\snippets\js.json", "{}");
        Put(pc.Roaming, @"Code\User\globalStorage\state.vscdb", "x");
        Put(pc.Documents, @"PowerShell\Microsoft.PowerShell_profile.ps1", "Set-Alias g git");
        Put(pc.Profile, @".vscode\extensions\extensions.json",
            """[{"identifier":{"id":"ms-python.python"}},{"identifier":{"id":"evil.x & del *"}},{"identifier":{"id":"Dbaeumer.vscode-eslint"}},{"identifier":{"id":"ms-python.python"}},{"other":1}]""");
        return pc;
    }

    [Fact]
    public void BackupAndRestore_BringTheKnownFilesBack()
    {
        var dir = TestSetup.NewDir("dev-backup");
        var problems = new List<string>();
        var r = DeveloperService.Backup(Filled(), dir, problems, default);
        Assert.Empty(problems);
        Assert.Equal(4, r.Files);
        Assert.Equal(2, r.Extensions);
        Assert.Empty(r.WithSecrets);
        Assert.DoesNotContain(Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories), f => f.Contains("ssh") || f.EndsWith("vscdb"));
        Assert.Equal("@echo off\r\ncall code --install-extension Dbaeumer.vscode-eslint\r\ncall code --install-extension ms-python.python\r\npause\r\n",
            File.ReadAllText(Path.Combine(dir, "VS Code extensions.cmd")));

        var pc = Pc("dev-new");
        var back = DeveloperService.Restore(dir, pc, dryRun: false, problems, default);
        Assert.Equal((4, 0), (back.Copied, back.Same));
        Assert.Empty(back.Kept);
        Assert.Contains("Örnek", File.ReadAllText(Path.Combine(pc.Profile, ".gitconfig")));
        Assert.True(File.Exists(Path.Combine(pc.Roaming, @"Code\User\snippets\js.json")));

        var again = DeveloperService.Restore(dir, pc, dryRun: false, problems, default);
        Assert.Equal((0, 4), (again.Copied, again.Same));
        Assert.Empty(problems);
    }

    [Fact]
    public void ADifferentFile_IsKeptNextToTheRestoredOne()
    {
        var dir = TestSetup.NewDir("dev-keep");
        DeveloperService.Backup(Filled(), dir, [], default);
        var pc = Pc("dev-used");
        var git = Put(pc.Profile, ".gitconfig", "yeni");
        Assert.Equal([".gitconfig"], DeveloperService.Restore(dir, pc, dryRun: false, [], default).Kept);
        Assert.Equal("yeni", File.ReadAllText(git + DeveloperService.OldSuffix));

        File.WriteAllText(git, "sonra");
        DeveloperService.Restore(dir, pc, dryRun: false, [], default);
        Assert.Equal("yeni", File.ReadAllText(git + DeveloperService.OldSuffix));
        Assert.Contains("Örnek", File.ReadAllText(git));
    }

    [Fact]
    public void DryRun_WritesNothing()
    {
        var dir = TestSetup.NewDir("dev-dry");
        DeveloperService.Backup(Filled(), dir, [], default);
        var pc = Pc("dev-dry-pc");
        Assert.Equal(4, DeveloperService.Restore(dir, pc, dryRun: true, [], default).Copied);
        Assert.False(Directory.Exists(pc.Profile));
    }

    [Fact]
    public void AFileAddedToTheBackupLater_IsIgnored()
    {
        var dir = TestSetup.NewDir("dev-extra");
        Put(dir, @"Files\Roaming\Microsoft\Windows\Start Menu\Programs\Startup\x.cmd", "calc");
        Put(dir, @"Files\Profile\.ssh\authorized_keys", "x");
        Assert.Empty(DeveloperService.InBackup(dir));
    }

    [Fact]
    public void EmptyPc_MakesNoFolder()
    {
        var dir = Path.Combine(TestSetup.NewDir("dev-empty"), "Developer");
        var r = DeveloperService.Backup(Pc("dev-none"), dir, [], default);
        Assert.Equal((0, 0), (r.Files, r.Extensions));
        Assert.False(Directory.Exists(dir));
    }

    [Theory]
    [InlineData("url = https://user:token123@example.com/x.git", true)]
    [InlineData("\"key\": \"ghp_abcdefghijklmnopqrstuvwxyz\"", true)]
    [InlineData("url = https://github.com/a/b.git", false)]
    [InlineData("proxy = http://127.0.0.1:8080", false)]
    [InlineData("email = a@example.com", false)]
    public void PasswordsInAFile_AreNoticed(string text, bool expected) => Assert.Equal(expected, DeveloperService.LooksSecret(text));
}
