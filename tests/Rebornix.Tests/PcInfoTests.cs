using System.Globalization;
using Rebornix.Helpers;
using Rebornix.Services;
using Xunit;

namespace Rebornix.Tests;

/// <summary>Bilgisayar bilgisi: metin sahte donanımla denenir; gerçek okuma yalnızca okur ve sonucu yazdırmaz.</summary>
public class PcInfoTests
{
    private const string Sample = """
        {"Maker":"To Be Filled By O.E.M.","Model":"System Product Name","BoardMaker":"Acme","Board":"Acme Z1000","Bios":"1.20","BiosDate":"2025-03-04",
         "Processors":["Fast CPU   9000 "],"Memory":[{"Bytes":17179869184,"Speed":5600},{"Bytes":17179869184,"Speed":5600}],
         "Graphics":[{"Name":"Big GPU","Id":"PCI\\VEN_1234&DEV_5678"}],
         "Disks":[{"Name":"Quick SSD","Bytes":1000202273280},{"Name":"Old SSD","Bytes":240054796800}],
         "Network":[{"Name":"Net Card","Id":"PCI\\VEN_8086&DEV_15F3"}],"Sound":[],
         "Printers":[{"Name":"Ev yazıcısı","Driver":"Print Co 200","Address":"192.0.2.7","Default":true},{"Name":"Print Co 5","Driver":"Print Co 5","Address":"","Default":false}],
         "Windows":"Microsoft Windows 11 Pro","Build":"26300","Language":1055,"KeyInBoard":false}
        """;

    private static string Text(string json = Sample)
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try { return PcInfoService.Format(PcInfoService.Parse(json)!, new DateTime(2026, 12, 27)); }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    [Fact]
    public void Text_HasWhatYouNeedToFindADriver()
    {
        var t = Text();
        Assert.Contains("Acme Z1000", t);
        Assert.DoesNotContain("Acme Acme", t);
        Assert.Contains("1.20 (2025-03-04)", t);
        Assert.Contains("Fast CPU 9000", t);
        Assert.Contains("32 GB (2 × 16 GB, 5600 MT/s)", t);
        Assert.Contains("Quick SSD, 1 TB", t);
        Assert.Contains("Old SSD, 240 GB", t);
        Assert.Contains(@"Net Card [PCI\VEN_8086&DEV_15F3]", t);
        Assert.Contains("Microsoft Windows 11 Pro (26300)", t);
        Assert.Contains("Türkçe", t);
    }

    [Fact]
    public void Printers_ShowTheAddressYouNeedToAddThemAgain()
    {
        var t = Text();
        Assert.Contains($"Ev yazıcısı, Print Co 200, 192.0.2.7, {Loc.Get("Pc_PrinterDefault")}", t);
        Assert.Contains(": Print Co 5" + Environment.NewLine, t);
    }

    [Fact]
    public void EmptyAndFillerFields_LeaveNoRow()
    {
        var t = Text();
        Assert.DoesNotContain("O.E.M.", t);
        Assert.DoesNotContain("System Product Name", t);
        Assert.DoesNotContain(Loc.Get("Pc_Sound") + ":", t);
        Assert.Contains(Loc.Get("Pc_NoSecrets"), Text("{}"));
    }

    [Fact]
    public void KeyInTheBoard_ChangesTheAdvice()
    {
        Assert.Contains(Loc.Get("Pc_KeyNotInBoard"), Text());
        Assert.Contains(Loc.Get("Pc_KeyInBoard"), Text(Sample.Replace("\"KeyInBoard\":false", "\"KeyInBoard\":true")));
    }

    [Fact]
    public void BrokenOutput_IsNoResult() => Assert.Null(PcInfoService.Parse("CIM error"));

    [Fact]
    public async Task ThisPc_CanBeRead_WithoutAnythingThatIdentifiesIt()
    {
        var info = await PcInfoService.ReadAsync(default);
        Assert.NotEmpty(info.Processors);
        Assert.NotEmpty(info.Windows);
        var text = PcInfoService.Format(info, DateTime.Now);
        Assert.False(text.Contains(Environment.MachineName, StringComparison.OrdinalIgnoreCase), "computer name");
        // Donanım kimliğinin üçüncü parçası (seri numarası olabilir) alınmaz
        Assert.All(info.Network.Concat(info.Graphics).Concat(info.Sound), d => Assert.True(d.Id.Count(c => c == '\\') <= 1, "device id"));
        // 5x5 harfli ürün anahtarı
        Assert.False(System.Text.RegularExpressions.Regex.IsMatch(text, "([A-Z0-9]{5}-){4}[A-Z0-9]{5}"), "product key");
    }

    [Fact]
    public async Task File_IsInTheRoot_AndCheckedWithTheRestOfTheBackup()
    {
        var l = new BackupLayout(TestSetup.NewDir("pc"));
        PcInfoService.Write(l, "satır\nşğı");
        Assert.Equal("satır\r\nşğı", File.ReadAllText(Path.Combine(l.Root, "PC-Info.txt")));
        Assert.Equal(1, await BackupVerifyService.WriteChecksumsAsync(l, null, default));
        File.Delete(l.PcInfoFile);
        Assert.Contains("PC-Info.txt", Assert.Single((await BackupVerifyService.VerifyAsync(l, null, default)).Problems));
    }
}
