using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using OpenHabitTracker.Blazor.Web.ApiClient;
using OpenHabitTracker.Blazor.Web.Controllers;
using OpenHabitTracker.Data;
using OpenHabitTracker.Dto;

namespace OpenHabitTracker.UnitTests.Web;

// The theme API through the HTTP calls of the generated client, over the server's file store.
[TestFixture]
public class ThemeControllerTests
{
    private string _folder = null!;
    private InProcessServer _server = null!;
    private HttpClient _httpClient = null!;
    private ThemeClient _client = null!;

    [SetUp]
    public async Task SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "oht-theme-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);

        _server = await InProcessServer.Start(services => services.AddSingleton<ICustomThemeStore>(new CustomThemeFileStore(_folder)));

        _httpClient = new HttpClient();
        _client = new ThemeClient(_httpClient, new ApiClientOptions { BaseUrl = _server.BaseUrl });
    }

    [TearDown]
    public async Task TearDown()
    {
        _httpClient.Dispose();
        await _server.DisposeAsync();
        Directory.Delete(_folder, recursive: true);
    }

    private Task<string?> Stored() => new CustomThemeFileStore(_folder).Load();

    [Test]
    public async Task Get_NoTheme_AnswersANullCss()
    {
        Assert.That((await _client.GetThemeAsync()).Css, Is.Null);
    }

    [Test]
    public async Task Put_ThenGet_AnswersTheExactTheme()
    {
        await _client.SaveThemeAsync(new CustomThemeDto { Css = ".oht-row { color: red; } /* ✓ */" });

        Assert.That((await _client.GetThemeAsync()).Css, Is.EqualTo(".oht-row { color: red; } /* ✓ */"));
    }

    // Nothing in the app deletes a theme, so the API offers no way to.
    [Test]
    public async Task Delete_IsNotAllowed_AndKeepsTheTheme()
    {
        await _client.SaveThemeAsync(new CustomThemeDto { Css = ".oht-row { color: red; }" });

        using HttpResponseMessage response = await _httpClient.DeleteAsync($"{_server.BaseUrl.TrimEnd('/')}/api/theme");

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(System.Net.HttpStatusCode.MethodNotAllowed));
            Assert.That(await Stored(), Is.EqualTo(".oht-row { color: red; }"));
        });
    }

    [TestCase(null)]
    [TestCase("")]
    public async Task Put_EmptyTheme_IsABadRequestAndKeepsTheThemeItHad(string? css)
    {
        await _client.SaveThemeAsync(new CustomThemeDto { Css = ".oht-row { color: red; }" });

        ApiException? exception = await Assert.ThrowsAsync<ApiException>(() => _client.SaveThemeAsync(new CustomThemeDto { Css = css }));

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(exception!.StatusCode, Is.EqualTo(400));
            Assert.That(await Stored(), Is.EqualTo(".oht-row { color: red; }"));
        });
    }

    // Counted in UTF-8 bytes, so a check mark counts three.
    [TestCase(1_048_576, 1, true)]
    [TestCase(1_048_577, 1, false)]
    [TestCase(349_525, 3, true)]
    [TestCase(349_526, 3, false)]
    public async Task Put_ThemeAtAndOverOneMegabyte_IsSavedUpToTheLimit(int length, int bytesEach, bool saved)
    {
        string css = new(bytesEach == 1 ? 'a' : '✓', length);

        if (saved)
        {
            await _client.SaveThemeAsync(new CustomThemeDto { Css = css });

            Assert.That(await Stored(), Is.EqualTo(css));
        }
        else
        {
            ApiException? exception = await Assert.ThrowsAsync<ApiException>(() => _client.SaveThemeAsync(new CustomThemeDto { Css = css }));

            await Assert.MultipleAsync(async () =>
            {
                Assert.That(exception!.StatusCode, Is.EqualTo(400));
                Assert.That(await Stored(), Is.Null);
            });
        }
    }

    // InProcessServer signs every request in, so the sign-in the API asks for is read from the attributes it
    // shares with DataAccessController.
    [Test]
    public void Attributes_AreThoseOfDataAccessController()
    {
        AuthorizeAttribute theme = typeof(ThemeController).GetCustomAttribute<AuthorizeAttribute>()!;
        AuthorizeAttribute dataAccess = typeof(DataAccessController).GetCustomAttribute<AuthorizeAttribute>()!;

        Assert.Multiple(() =>
        {
            Assert.That((theme.AuthenticationSchemes, theme.Roles, theme.Policy), Is.EqualTo((dataAccess.AuthenticationSchemes, dataAccess.Roles, dataAccess.Policy)));
            Assert.That(theme.AuthenticationSchemes, Is.EqualTo("Bearer"));
            Assert.That(typeof(ThemeController).GetCustomAttribute<ApiControllerAttribute>(), Is.Not.Null);
            Assert.That(typeof(ThemeController).GetCustomAttribute<IgnoreAntiforgeryTokenAttribute>(), Is.Not.Null);
            Assert.That(typeof(ThemeController).GetCustomAttribute<RouteAttribute>()!.Template, Is.EqualTo("api/[controller]"));
            Assert.That(typeof(ThemeController).GetMethods().SelectMany(x => x.GetCustomAttributes<AllowAnonymousAttribute>()), Is.Empty);
        });
    }
}
