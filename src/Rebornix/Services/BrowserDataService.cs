using System.Buffers.Binary;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Rebornix.Helpers;

namespace Rebornix.Services;

/// <param name="Kind">Chromium tabanlı mı (Bookmarks dosyası JSON), Firefox mu (bookmarkbackups).</param>
public sealed record BrowserProfile(string Browser, string Name, string Dir, bool Firefox);

public sealed record BrowserExtension(string Name, string Url);

public sealed record BrowserBackupResult(int Profiles, int Bookmarks, int Extensions);

/// <summary>
/// Tarayıcı yer imlerini her tarayıcının içe aktarabildiği HTML dosyasına, uzantıları da mağaza bağlantıları
/// listesine çevirir. Yalnızca okur; tarayıcı profiline hiçbir zaman yazmaz. Şifre, çerez ve geçmiş dosyalarına bakmaz.
/// </summary>
public static partial class BrowserDataService
{
    public const string ExtensionsFileName = "Extensions.html";

    /// <summary>Kullanıcının kurmadığı, Chrome'un kendisiyle gelen uzantılar.</summary>
    private static readonly HashSet<string> BuiltIn =
    [
        "ghbmnnjooekpmoecnnnilnnbdlolhkhi", // Google Dokümanlar Çevrimdışı
        "nmmhkkegccagdldgiimedpiccmgmieda", // Web Mağazası Ödemeleri
        "jmjflgjpcpepeafmmgdpfkogkghcpiha", // Edge ilgili metin değişiklikleri
    ];

    private static (string Name, string Dir)[] ChromiumRoots(string local, string roaming) =>
    [
        ("Chrome", Path.Combine(local, @"Google\Chrome\User Data")),
        ("Edge", Path.Combine(local, @"Microsoft\Edge\User Data")),
        ("Brave", Path.Combine(local, @"BraveSoftware\Brave-Browser\User Data")),
        ("Vivaldi", Path.Combine(local, @"Vivaldi\User Data")),
        ("Yandex", Path.Combine(local, @"Yandex\YandexBrowser\User Data")),
        ("Opera", Path.Combine(roaming, @"Opera Software\Opera Stable")),
        ("Opera GX", Path.Combine(roaming, @"Opera Software\Opera GX Stable")),
    ];

    public static List<BrowserProfile> FindProfiles() => FindProfiles(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));

    public static List<BrowserProfile> FindProfiles(string local, string roaming)
    {
        var found = new List<BrowserProfile>();
        foreach (var (browser, root) in ChromiumRoots(local, roaming))
        {
            if (!Directory.Exists(root)) continue;
            var names = ProfileNames(Path.Combine(root, "Local State"));
            // Opera'nın eski sürümleri profili doğrudan kök klasörde tutar
            foreach (var dir in Directory.EnumerateDirectories(root).Prepend(root))
            {
                if (!File.Exists(Path.Combine(dir, "Bookmarks")) && !File.Exists(Path.Combine(dir, "AccountBookmarks")) &&
                    !(File.Exists(Path.Combine(dir, "Preferences")) && Directory.Exists(Path.Combine(dir, "Extensions")))) continue;
                var id = Path.GetFileName(dir);
                if (id is "System Profile" or "Guest Profile") continue;
                found.Add(new BrowserProfile(browser, names.GetValueOrDefault(id, dir == root ? "" : id), dir, Firefox: false));
            }
        }
        var profiles = Path.Combine(roaming, @"Mozilla\Firefox\Profiles");
        if (Directory.Exists(profiles))
            foreach (var dir in Directory.EnumerateDirectories(profiles))
                if (Directory.Exists(Path.Combine(dir, "bookmarkbackups")) || File.Exists(Path.Combine(dir, "extensions.json")))
                {
                    // "ab12cd34.default-release" → "default-release"
                    var name = Path.GetFileName(dir);
                    found.Add(new BrowserProfile("Firefox", name[(name.IndexOf('.') + 1)..], dir, Firefox: true));
                }
        return found;
    }

    /// <summary>Chrome'un profil seçicisinde görünen adlar ("Kişi 1", "Okul").</summary>
    private static Dictionary<string, string> ProfileNames(string localState)
    {
        var names = new Dictionary<string, string>();
        try
        {
            if (!File.Exists(localState)) return names;
            using var doc = JsonDocument.Parse(ReadShared(localState));
            if (!doc.RootElement.TryGetProperty("profile", out var p) || !p.TryGetProperty("info_cache", out var cache)) return names;
            foreach (var e in cache.EnumerateObject())
                if (Text(e.Value, "name") is { Length: > 0 } n) names[e.Name] = n;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { }
        return names;
    }

    /// <summary>Bulunan her profil için bir yer imi dosyası, hepsi için tek uzantı listesi yazar.</summary>
    public static BrowserBackupResult Backup(IReadOnlyList<BrowserProfile> profiles, string targetDir, ICollection<string> problems, CancellationToken ct)
    {
        int saved = 0, bookmarks = 0, extensions = 0;
        var lists = new List<(string Title, List<BrowserExtension> Items)>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ExtensionsFileName };
        foreach (var p in profiles)
        {
            ct.ThrowIfCancellationRequested();
            var title = p.Name.Length > 0 ? $"{p.Browser} - {p.Name}" : p.Browser;
            var any = false;
            try
            {
                var (html, count) = p.Firefox ? FirefoxBookmarks(p.Dir) : ChromiumBookmarks(p.Dir);
                if (count > 0)
                {
                    var name = SafePath.SanitizeFileName(title, 80);
                    var file = name + ".html";
                    for (var i = 2; !used.Add(file); i++) file = $"{name} ({i}).html";
                    Directory.CreateDirectory(targetDir);
                    File.WriteAllText(Path.Combine(targetDir, file), html, new UTF8Encoding(false));
                    bookmarks += count;
                    any = true;
                }
            }
            catch (Exception ex) when (IsReadProblem(ex)) { problems.Add($"{title}: {ex.Message}"); }
            try
            {
                var items = p.Firefox ? FirefoxExtensions(p.Dir) : ChromiumExtensions(p.Dir);
                if (items.Count > 0)
                {
                    lists.Add((title, items));
                    extensions += items.Count;
                    any = true;
                }
            }
            catch (Exception ex) when (IsReadProblem(ex)) { problems.Add($"{title}: {ex.Message}"); }
            if (any) saved++;
        }
        if (lists.Count > 0)
        {
            Directory.CreateDirectory(targetDir);
            File.WriteAllText(Path.Combine(targetDir, ExtensionsFileName), ExtensionsPage(lists), new UTF8Encoding(false));
        }
        return new BrowserBackupResult(saved, bookmarks, extensions);
    }

    private static bool IsReadProblem(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or InvalidOperationException;

    // ───────────── Yer imleri ─────────────

    internal static (string Html, int Count) ChromiumBookmarks(string profileDir)
    {
        var w = new BookmarkWriter();
        // AccountBookmarks: Google hesabına kayıtlı olanlar yeni Chrome sürümlerinde ayrı dosyada
        foreach (var name in new[] { "Bookmarks", "AccountBookmarks" })
        {
            var file = Path.Combine(profileDir, name);
            if (!File.Exists(file)) continue;
            using var doc = JsonDocument.Parse(ReadShared(file), new JsonDocumentOptions { MaxDepth = 512 });
            if (!doc.RootElement.TryGetProperty("roots", out var roots)) continue;
            foreach (var root in roots.EnumerateObject())
                if (root.Value.ValueKind == JsonValueKind.Object) Node(root.Value, root.Name == "bookmark_bar");
        }
        return w.Finish();

        void Node(JsonElement e, bool toolbar)
        {
            // 1601'den beri mikrosaniye
            var added = long.TryParse(Text(e, "date_added"), out var t) && t > 0 ? t / 1_000_000 - 11_644_473_600 : 0;
            if (Text(e, "type") == "url") w.Link(Text(e, "url"), Text(e, "name"), added);
            else if (e.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array && children.GetArrayLength() > 0)
            {
                w.Open(Text(e, "name"), added, toolbar);
                foreach (var c in children.EnumerateArray()) Node(c, false);
                w.Close();
            }
        }
    }

    internal static (string Html, int Count) FirefoxBookmarks(string profileDir)
    {
        var dir = new DirectoryInfo(Path.Combine(profileDir, "bookmarkbackups"));
        var newest = dir.Exists ? dir.EnumerateFiles("bookmarks-*.json*").MaxBy(f => f.LastWriteTimeUtc) : null;
        if (newest is null) return ("", 0);
        var bytes = ReadShared(newest.FullName);
        if (newest.Extension.Equals(".jsonlz4", StringComparison.OrdinalIgnoreCase)) bytes = UnpackMozLz4(bytes);
        var w = new BookmarkWriter();
        using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 512 });
        if (doc.RootElement.TryGetProperty("children", out var roots) && roots.ValueKind == JsonValueKind.Array)
            foreach (var root in roots.EnumerateArray()) Node(root, Text(root, "root") == "toolbarFolder");
        return w.Finish();

        void Node(JsonElement e, bool toolbar)
        {
            var added = e.TryGetProperty("dateAdded", out var d) && d.TryGetInt64(out var t) && t > 0 ? t / 1_000_000 : 0;
            if (Text(e, "type") == "text/x-moz-place") w.Link(Text(e, "uri"), Text(e, "title"), added);
            else if (e.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array && children.GetArrayLength() > 0)
            {
                w.Open(Text(e, "title"), added, toolbar);
                foreach (var c in children.EnumerateArray()) Node(c, false);
                w.Close();
            }
        }
    }

    /// <summary>Tarayıcıların ortak içe aktarma biçimi (NETSCAPE-Bookmark-file-1).</summary>
    private sealed class BookmarkWriter
    {
        private readonly StringBuilder _sb = new(
            "<!DOCTYPE NETSCAPE-Bookmark-file-1>\n<META HTTP-EQUIV=\"Content-Type\" CONTENT=\"text/html; charset=UTF-8\">\n" +
            "<TITLE>Bookmarks</TITLE>\n<H1>Bookmarks</H1>\n<DL><p>\n");
        private int _depth = 1, _count;

        public void Open(string title, long added, bool toolbar)
        {
            Line($"<DT><H3{Date(added)}{(toolbar ? " PERSONAL_TOOLBAR_FOLDER=\"true\"" : "")}>{WebUtility.HtmlEncode(title)}</H3>");
            Line("<DL><p>");
            _depth++;
        }

        public void Close()
        {
            _depth--;
            Line("</DL><p>");
        }

        public void Link(string url, string title, long added)
        {
            // place: Firefox'un kendi akıllı klasörleri, başka tarayıcıda bir anlamı yok
            if (url.Length == 0 || url.StartsWith("place:", StringComparison.OrdinalIgnoreCase)) return;
            Line($"<DT><A HREF=\"{WebUtility.HtmlEncode(url)}\"{Date(added)}>{WebUtility.HtmlEncode(title.Length > 0 ? title : url)}</A>");
            _count++;
        }

        public (string, int) Finish() => (_sb + "</DL><p>\n", _count);

        private static string Date(long unix) => unix > 0 ? $" ADD_DATE=\"{unix}\"" : "";
        private void Line(string s) => _sb.Append(' ', _depth * 4).Append(s.ReplaceLineEndings(" ")).Append('\n');
    }

    // ───────────── Uzantılar ─────────────

    [GeneratedRegex("^[a-p]{32}$")]
    private static partial Regex ChromiumId();

    internal static List<BrowserExtension> ChromiumExtensions(string profileDir)
    {
        var list = new List<BrowserExtension>();
        var root = Path.Combine(profileDir, "Extensions");
        if (!Directory.Exists(root)) return list;
        foreach (var dir in Directory.EnumerateDirectories(root))
        {
            var id = Path.GetFileName(dir);
            if (!ChromiumId().IsMatch(id) || BuiltIn.Contains(id)) continue;
            var version = Directory.EnumerateDirectories(dir).Where(d => File.Exists(Path.Combine(d, "manifest.json")))
                .MaxBy(Directory.GetLastWriteTimeUtc);
            if (version is null) continue;
            try
            {
                using var doc = JsonDocument.Parse(ReadShared(Path.Combine(version, "manifest.json")),
                    new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                var m = doc.RootElement;
                if (m.TryGetProperty("theme", out _)) continue;
                var store = Text(m, "update_url").Contains("edge.microsoft.com", StringComparison.OrdinalIgnoreCase)
                    ? "https://microsoftedge.microsoft.com/addons/detail/" : "https://chromewebstore.google.com/detail/";
                var name = Translate(Text(m, "name"), version, Text(m, "default_locale"));
                list.Add(new BrowserExtension(name.Length > 0 ? name : id, store + id));
            }
            catch (Exception ex) when (IsReadProblem(ex))
            {
                list.Add(new BrowserExtension(id, "https://chromewebstore.google.com/detail/" + id));
            }
        }
        return [.. list.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>"__MSG_appName__" → uzantının kendi çeviri dosyasındaki ad.</summary>
    private static string Translate(string name, string dir, string locale)
    {
        if (!name.StartsWith("__MSG_", StringComparison.Ordinal) || !name.EndsWith("__", StringComparison.Ordinal) || name.Length < 9) return name;
        var file = Path.Combine(dir, "_locales", SafePath.SanitizeFileName(locale, 20), "messages.json");
        if (locale.Length == 0 || !File.Exists(file)) return "";
        using var doc = JsonDocument.Parse(ReadShared(file), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        foreach (var e in doc.RootElement.EnumerateObject())
            if (e.Name.Equals(name[6..^2], StringComparison.OrdinalIgnoreCase)) return Text(e.Value, "message");
        return "";
    }

    internal static List<BrowserExtension> FirefoxExtensions(string profileDir)
    {
        var file = Path.Combine(profileDir, "extensions.json");
        if (!File.Exists(file)) return [];
        using var doc = JsonDocument.Parse(ReadShared(file));
        if (!doc.RootElement.TryGetProperty("addons", out var addons) || addons.ValueKind != JsonValueKind.Array) return [];
        var list = new List<BrowserExtension>();
        foreach (var a in addons.EnumerateArray())
        {
            // app-profile: kullanıcının kurdukları. Firefox'la gelenlerin yeri farklı.
            if (Text(a, "type") != "extension" || Text(a, "location") != "app-profile") continue;
            var id = Text(a, "id");
            var name = a.TryGetProperty("defaultLocale", out var l) ? Text(l, "name") : "";
            if (id.Length > 0) list.Add(new BrowserExtension(name.Length > 0 ? name : id, "https://addons.mozilla.org/firefox/addon/" + Uri.EscapeDataString(id) + "/"));
        }
        return [.. list.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static string ExtensionsPage(List<(string Title, List<BrowserExtension> Items)> lists)
    {
        var title = WebUtility.HtmlEncode(Loc.Get("Browser_ExtTitle"));
        var sb = new StringBuilder($"<!DOCTYPE html>\n<html lang=\"{Loc.Current}\">\n<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width\">\n<title>{title}</title>\n" +
                                   "<style>body{font:16px/1.6 'Segoe UI',sans-serif;max-width:720px;margin:40px auto;padding:0 20px;color:#222;background:#fff}h2{margin-top:32px}</style>\n" +
                                   $"<h1>{title}</h1>\n<p>{WebUtility.HtmlEncode(Loc.Get("Browser_ExtIntro"))}</p>\n");
        foreach (var (name, items) in lists)
        {
            sb.Append($"<h2>{WebUtility.HtmlEncode(name)}</h2>\n<ul>\n");
            foreach (var x in items) sb.Append($"<li><a href=\"{WebUtility.HtmlEncode(x.Url)}\">{WebUtility.HtmlEncode(x.Name)}</a></li>\n");
            sb.Append("</ul>\n");
        }
        return sb.Append("</html>\n").ToString();
    }

    // ───────────── Yardımcılar ─────────────

    private static string Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    /// <summary>Tarayıcı açıkken de okunabilsin diye dosya paylaşımlı açılır. UTF-8 imi (BOM) atlanır.</summary>
    private static byte[] ReadShared(string file)
    {
        using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var ms = new MemoryStream();
        fs.CopyTo(ms);
        var bytes = ms.ToArray();
        return bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? bytes[3..] : bytes;
    }

    /// <summary>Firefox'un sıkıştırması: "mozLz40\0", açılmış boyut (4 bayt), tek bir LZ4 bloğu.</summary>
    internal static byte[] UnpackMozLz4(ReadOnlySpan<byte> data)
    {
        const int maxSize = 256 * 1024 * 1024;
        if (data.Length < 12 || !data.StartsWith("mozLz40\0"u8)) throw new InvalidDataException("mozLz4");
        var size = BinaryPrimitives.ReadUInt32LittleEndian(data[8..]);
        if (size > maxSize) throw new InvalidDataException("mozLz4");
        var src = data[12..];
        var dst = new byte[size];
        int s = 0, d = 0;
        try
        {
            while (s < src.Length)
            {
                var token = src[s++];
                var literals = Length(src, ref s, token >> 4);
                src.Slice(s, literals).CopyTo(dst.AsSpan(d));
                s += literals;
                d += literals;
                if (s == src.Length) break; // son parçada eşleşme olmaz
                var offset = src[s] | src[s + 1] << 8;
                s += 2;
                var match = Length(src, ref s, token & 15) + 4;
                if (offset == 0 || offset > d || match > dst.Length - d) throw new InvalidDataException("mozLz4");
                // Kaynak ve hedef üst üste binebilir, bu yüzden bayt bayt
                for (var i = 0; i < match; i++, d++) dst[d] = dst[d - offset];
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException) { throw new InvalidDataException("mozLz4", ex); }
        if (d != dst.Length) throw new InvalidDataException("mozLz4");
        return dst;

        static int Length(ReadOnlySpan<byte> src, ref int s, int n)
        {
            if (n < 15) return n;
            byte b;
            do n = checked(n + (b = src[s++])); while (b == 255);
            return n;
        }
    }
}
