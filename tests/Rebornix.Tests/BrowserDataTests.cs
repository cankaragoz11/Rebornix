using System.Text;
using System.Text.Json;
using Rebornix.Services;
using Xunit;

namespace Rebornix.Tests;

/// <summary>Yer imleri ve yazı tipleri: hepsi sahte profillerle; gerçek tarayıcı klasörlerine bakılmaz.</summary>
public class BrowserDataTests
{
    private const string ChromeBookmarks = """
        {"checksum":"x","roots":{
          "bookmark_bar":{"type":"folder","name":"Yer işareti çubuğu","date_added":"13350000000000000","children":[
            {"type":"url","name":"Ders <notları> & \"ödev\"","url":"https://example.com/?a=1&b=\"2\"","date_added":"13350000000000000"},
            {"type":"folder","name":"Klasör","children":[{"type":"url","name":"","url":"https://example.org/"}]},
            {"type":"folder","name":"Boş","children":[]}]},
          "other":{"type":"folder","name":"Diğer","children":[]},
          "sync_transaction_version":"1"},"version":1}
        """;

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private static string ChromeProfile(string local, string folder = "Default")
    {
        var root = Path.Combine(local, @"Google\Chrome\User Data");
        Write(Path.Combine(root, "Local State"), """{"profile":{"info_cache":{"Default":{"name":"Okul"},"Profile 1":{"name":"Okul"}}}}""");
        var dir = Path.Combine(root, folder);
        Write(Path.Combine(dir, "Bookmarks"), ChromeBookmarks);
        return dir;
    }

    private static void Extension(string profile, string id, string manifest, string? messages = null)
    {
        var dir = Path.Combine(profile, "Extensions", id, "1.0_0");
        Write(Path.Combine(dir, "manifest.json"), manifest);
        if (messages is not null) Write(Path.Combine(dir, @"_locales\en\messages.json"), messages);
    }

    /// <summary>Yalnızca düz baytlardan oluşan LZ4 bloğu.</summary>
    private static byte[] Pack(string json)
    {
        var raw = Encoding.UTF8.GetBytes(json);
        var b = new List<byte>(Encoding.ASCII.GetBytes("mozLz40\0"));
        b.AddRange(BitConverter.GetBytes((uint)raw.Length));
        if (raw.Length < 15) b.Add((byte)(raw.Length << 4));
        else
        {
            b.Add(0xF0);
            var rest = raw.Length - 15;
            for (; rest >= 255; rest -= 255) b.Add(255);
            b.Add((byte)rest);
        }
        b.AddRange(raw);
        return [.. b];
    }

    [Fact]
    public void Chrome_BookmarksBecomeAnImportableFile()
    {
        var (html, count) = BrowserDataService.ChromiumBookmarks(ChromeProfile(TestSetup.NewDir("br")));
        Assert.Equal(2, count);
        Assert.StartsWith("<!DOCTYPE NETSCAPE-Bookmark-file-1>", html);
        Assert.Contains("PERSONAL_TOOLBAR_FOLDER=\"true\">Yer işareti &#231;ubuğu", html);
        Assert.Contains("HREF=\"https://example.com/?a=1&amp;b=&quot;2&quot;\" ADD_DATE=\"1705526400\"", html);
        Assert.Contains("Ders &lt;notları&gt; &amp; &quot;&#246;dev&quot;", html);
        Assert.Contains(">https://example.org/</A>", html); // adsız yer iminde adres görünür
        Assert.DoesNotContain("Boş", html);
        Assert.Equal(html.Split("<DL><p>").Length, html.Split("</DL><p>").Length);
    }

    [Fact]
    public void Chrome_AccountBookmarksAreIncluded()
    {
        var dir = ChromeProfile(TestSetup.NewDir("br"));
        Write(Path.Combine(dir, "AccountBookmarks"), """{"roots":{"bookmark_bar":{"type":"folder","name":"Hesap","children":[{"type":"url","name":"A","url":"https://a.example/"}]}}}""");
        var (html, count) = BrowserDataService.ChromiumBookmarks(dir);
        Assert.Equal(3, count);
        Assert.Contains("https://a.example/", html);
    }

    [Fact]
    public void Chrome_ExtensionsGetNamesAndStoreLinks()
    {
        var dir = ChromeProfile(TestSetup.NewDir("br"));
        string a = new('a', 32), b = new('b', 32), c = new('c', 32), d = new('d', 32);
        Extension(dir, a, """{"name":"__MSG_appName__","default_locale":"en","update_url":"https://clients2.google.com/service/update2/crx"}""", """{"appname":{"message":"Zed blocker"}}""");
        Extension(dir, b, """{"name":"Edge thing","update_url":"https://edge.microsoft.com/extensionwebstorebase/v1/crx"}""");
        Extension(dir, c, """{"name":"Koyu tema","theme":{}}""");
        Extension(dir, d, "{ bozuk");
        Extension(dir, "ghbmnnjooekpmoecnnnilnnbdlolhkhi", """{"name":"Google Docs Offline"}""");
        Extension(dir, "Temp", """{"name":"Temp"}""");
        var list = BrowserDataService.ChromiumExtensions(dir);
        Assert.Equal([d, "Edge thing", "Zed blocker"], list.Select(x => x.Name));
        Assert.Equal("https://microsoftedge.microsoft.com/addons/detail/" + b, list[1].Url);
        Assert.Equal("https://chromewebstore.google.com/detail/" + a, list[2].Url);
    }

    [Fact]
    public void Firefox_ReadsItsNewestBackupAndUserAddons()
    {
        var dir = Path.Combine(TestSetup.NewDir("ff"), "ab12.default-release");
        var backups = Path.Combine(dir, "bookmarkbackups");
        Directory.CreateDirectory(backups);
        var old = Path.Combine(backups, "bookmarks-2026-01-01_1_x.jsonlz4");
        File.WriteAllBytes(old, Pack("""{"children":[]}"""));
        File.SetLastWriteTimeUtc(old, new DateTime(2026, 1, 1));
        File.WriteAllBytes(Path.Combine(backups, "bookmarks-2026-12-01_9_y.jsonlz4"), Pack("""
            {"root":"placesRoot","children":[{"root":"toolbarFolder","title":"toolbar","type":"text/x-moz-place-container","children":[
              {"type":"text/x-moz-place","title":"Şiir","uri":"https://example.net/","dateAdded":1700000000000000},
              {"type":"text/x-moz-place","title":"En son","uri":"place:sort=8"},{"type":"text/x-moz-place-separator","title":""}]}]}
            """));
        var (html, count) = BrowserDataService.FirefoxBookmarks(dir);
        Assert.Equal(1, count);
        Assert.Contains("HREF=\"https://example.net/\" ADD_DATE=\"1700000000\">Şiir</A>", html);
        Assert.DoesNotContain("place:", html);

        Write(Path.Combine(dir, "extensions.json"), """
            {"addons":[{"id":"{aa-bb}","type":"extension","location":"app-profile","defaultLocale":{"name":"Benim eklentim"}},
              {"id":"x@mozilla.org","type":"extension","location":"app-builtin","defaultLocale":{"name":"Yerleşik"}},
              {"id":"t@x","type":"theme","location":"app-profile"}]}
            """);
        var ext = Assert.Single(BrowserDataService.FirefoxExtensions(dir));
        Assert.Equal("Benim eklentim", ext.Name);
        Assert.Equal("https://addons.mozilla.org/firefox/addon/%7Baa-bb%7D/", ext.Url);
    }

    [Fact]
    public void MozLz4_UnpacksRealCompressedData()
    {
        // python: lz4.block.compress(json, store_size=False)
        var packed = Convert.FromHexString(
            "6D6F7A4C7A343000300D0000F12A7B22726F6F74223A2022706C61636573526F6F74222C20226368696C6472656E223A205B7B2274797065223A2022" +
            "746578742F782D6D6F7A2D2F0081222C20227469746C1D00FF1C53617966612030222C2022757269223A202268747470733A2F2F6578616D706C652E" +
            "636F6D2F30227D2C2052001A1F3152000C1F3152001E1F3252000C1F3252001E1F3352000C1F3352001E1F3452000C1F3452001E1F3552000C1F3552" +
            "001E1F3652000C1F3652001E1F3752000C1F3752001E1F3852000C1F3852001E1F3952000C1F3952001E1F3135030D1F313603200F37030E0F38031F" +
            "1F3139030D1F313A031F1F313B030D1F313C031F1F313D030D1F313E031F1F313F030D1F3140031F1F3141030D1F3142031F1F3143030D1F3144031F" +
            "1F3145030D1F3146031F1F3147030D1F3148031F1F3248030D1F3248031F1F3248030D1F3248031F1F3248030D1F3248031F1F3248030D1F3248031F" +
            "1F3248030D1F3248031F1F3248030D1F3248031F1F3248030D1F3248031F1F3248030D1F3248031F1F3248030D1F3248031F1F3248030D1F3248031F" +
            "1F3348030D1F3348031F1F3348030D1F3348031F1F3348030D1F3348031F1F3348030D1F3348031F1F3348030D1F3348031F1F3348030D1F3348031F" +
            "1F3348030D1F3348031F1F3348030D1F3348031F1F3348030D1F3348031F1F3348030D603339227D5D7D");
        var text = Encoding.UTF8.GetString(BrowserDataService.UnpackMozLz4(packed));
        using var doc = JsonDocument.Parse(text);
        var children = doc.RootElement.GetProperty("children");
        Assert.Equal(40, children.GetArrayLength());
        Assert.Equal("https://example.com/39", children[39].GetProperty("uri").GetString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("6d6f7a4c7a343000")]
    [InlineData("6d6f7a4c7a34300005000000F0")] // yarım kalmış uzunluk
    [InlineData("6d6f7a4c7a343000050000001061FFFF")] // başlangıçtan öncesine bakan eşleşme
    [InlineData("6d6f7a4c7a343000FFFFFFFF1061")] // saçma boyut
    [InlineData("6d6f7a4c7a343000090000001061")] // söylenenden kısa
    public void MozLz4_DamagedFileIsRejected(string hex) =>
        Assert.Throws<InvalidDataException>(() => BrowserDataService.UnpackMozLz4(Convert.FromHexString(hex)));

    [Fact]
    public void Backup_WritesOneFilePerProfileAndKeepsGoingAfterAProblem()
    {
        string local = TestSetup.NewDir("local"), roaming = TestSetup.NewDir("roaming"), target = Path.Combine(TestSetup.NewDir("out"), "Browsers");
        var first = ChromeProfile(local);
        ChromeProfile(local, "Profile 1"); // aynı görünen ad: üstüne yazılmamalı
        Extension(first, new string('e', 32), """{"name":"<b>Ad</b>"}""");
        var ff = Path.Combine(roaming, @"Mozilla\Firefox\Profiles\q.default");
        Directory.CreateDirectory(Path.Combine(ff, "bookmarkbackups"));
        File.WriteAllText(Path.Combine(ff, @"bookmarkbackups\bookmarks-1.jsonlz4"), "bozuk");

        var profiles = BrowserDataService.FindProfiles(local, roaming);
        Assert.Equal(["Chrome", "Chrome", "Firefox"], profiles.Select(p => p.Browser));
        var problems = new List<string>();
        var r = BrowserDataService.Backup(profiles, target, problems, default);

        Assert.Equal(new BrowserBackupResult(2, 4, 1), r);
        Assert.Equal(["Chrome - Okul (2).html", "Chrome - Okul.html", "Extensions.html"],
            Directory.GetFiles(target).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.StartsWith("Firefox - default", Assert.Single(problems));
        var page = File.ReadAllText(Path.Combine(target, "Extensions.html"));
        Assert.Contains("&lt;b&gt;Ad&lt;/b&gt;", page);
        Assert.DoesNotContain("<b>", page);
    }

    [Fact]
    public void Backup_WithoutBrowsersWritesNothing()
    {
        var target = Path.Combine(TestSetup.NewDir("out"), "Browsers");
        Assert.Empty(BrowserDataService.FindProfiles(TestSetup.NewDir("l"), TestSetup.NewDir("r")));
        Assert.Equal(new BrowserBackupResult(0, 0, 0), BrowserDataService.Backup([], target, [], default));
        Assert.False(Directory.Exists(target));
    }

    [Fact]
    public void Fonts_CopiesOnlyFontFiles()
    {
        var src = TestSetup.NewDir("fonts");
        foreach (var f in new[] { "A.ttf", "b.OTF", "c.ttc", "desktop.ini", "d.fon" }) File.WriteAllText(Path.Combine(src, f), "font");
        var target = Path.Combine(TestSetup.NewDir("out"), "Fonts");
        var fonts = FontService.Find(src);
        Assert.Equal((3, 12L), FontService.Backup(fonts, target, [], default));
        Assert.Equal(["A.ttf", "b.OTF", "c.ttc"], Directory.GetFiles(target).Select(Path.GetFileName));
        Assert.Empty(FontService.Find(Path.Combine(src, "yok")));
    }

    [Fact]
    public async Task Verify_NoticesADamagedBookmarkFile()
    {
        var layout = new BackupLayout(TestSetup.NewDir("verify"));
        Write(Path.Combine(layout.BrowsersDir, "Chrome.html"), "<DL>");
        Write(Path.Combine(layout.FontsDir, "A.ttf"), "font");
        Assert.Equal(2, await BackupVerifyService.WriteChecksumsAsync(layout, null, default));
        Assert.True((await BackupVerifyService.VerifyAsync(layout, null, default)).Ok);
        File.WriteAllText(Path.Combine(layout.BrowsersDir, "Chrome.html"), "<XX>");
        Assert.Contains("Browsers/Chrome.html", Assert.Single((await BackupVerifyService.VerifyAsync(layout, null, default)).Problems));
    }
}
