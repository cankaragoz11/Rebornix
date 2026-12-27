using System.Net.Http;
using System.Text.Json;

namespace Rebornix.Services;

/// <summary>
/// "Yeni sürüm var mı?" Yalnızca Ayarlar'daki düğmeye basınca sorulur; istek dışında hiçbir bilgi gönderilmez.
/// Program kendini değiştirmez, indirme sayfasını açar.
/// </summary>
public static class UpdateService
{
    private const string Api = "https://api.github.com/repos/cankaragoz11/Rebornix/releases/latest";
    public const string ReleasePage = "https://github.com/cankaragoz11/Rebornix/releases/latest";

    /// <summary>Daha yeni sürüm; bu sürüm en yenisiyse null. GitHub'a ulaşılamazsa hata fırlatır.</summary>
    public static async Task<Version?> FindAsync(Version current, CancellationToken ct = default)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Rebornix"); // GitHub bu başlık olmadan yanıt vermez
        return Newer(current, await http.GetStringAsync(Api, ct));
    }

    /// <summary>GitHub'ın yanıtını okur. Yanıt beklenen biçimde değilse <see cref="JsonException"/> fırlatır.</summary>
    public static Version? Newer(Version current, string json)
    {
        using var doc = JsonDocument.Parse(json);
        var tag = doc.RootElement.ValueKind == JsonValueKind.Object
                  && doc.RootElement.TryGetProperty("tag_name", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()! : "";
        if (!Version.TryParse(tag.TrimStart('v'), out var latest) || latest.Build < 0)
            throw new JsonException("yanıtta sürüm yok");
        var here = new Version(current.Major, current.Minor, Math.Max(0, current.Build));
        latest = new Version(latest.Major, latest.Minor, latest.Build);
        return latest > here ? latest : null;
    }
}
