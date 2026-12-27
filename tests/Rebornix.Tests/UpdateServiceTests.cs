using System.Text.Json;
using Rebornix.Services;
using Xunit;

namespace Rebornix.Tests;

public class UpdateServiceTests
{
    [Theory]
    [InlineData("v1.8.0", "1.8.0")]
    [InlineData("v1.10.0", "1.10.0")]
    [InlineData("v1.7.0", null)]
    [InlineData("v1.6.9", null)]
    public void Yalnizca_daha_yeni_surumu_soyler(string tag, string? beklenen) =>
        Assert.Equal(beklenen, UpdateService.Newer(new Version(1, 7, 0, 0), $$"""{"tag_name":"{{tag}}"}""")?.ToString());

    [Theory]
    [InlineData("""{"message":"Not Found"}""")]
    [InlineData("""{"tag_name":"nightly"}""")]
    [InlineData("[]")]
    [InlineData("<html>Wi-Fi giris sayfasi</html>")]
    public void Baska_yanit_hatadir_guncel_sayilmaz(string json) =>
        Assert.ThrowsAny<JsonException>(() => UpdateService.Newer(new Version(1, 7, 0), json));
}
