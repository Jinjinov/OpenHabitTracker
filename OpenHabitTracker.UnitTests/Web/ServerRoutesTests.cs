using Bunit;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NSubstitute;
using OpenHabitTracker.Blazor;
using AssemblyProvider = OpenHabitTracker.Blazor.Web.Components.AssemblyProvider;
using Routes = OpenHabitTracker.Blazor.Web.Components.Routes;

namespace OpenHabitTracker.UnitTests.Web;

[TestFixture]
public class ServerRoutesTests
{
    private BunitContext _ctx = null!;
    private BunitAuthorizationContext _authorization = null!;

    [SetUp]
    public void SetUp()
    {
        _ctx = new BunitContext();

        // Each key gets a text of its own, so a text carried in the markup itself does not pass.
        IStringLocalizer loc = Substitute.For<IStringLocalizer>();
        loc[Arg.Any<string>()].Returns(callInfo => new LocalizedString(callInfo.RequiredArg<string>(), $"translated {callInfo.RequiredArg<string>()}"));
        _ctx.Services.AddSingleton(loc);

        _ctx.Services.AddSingleton<IAssemblyProvider>(new AssemblyProvider());

        _authorization = _ctx.AddAuthorization();
    }

    [TearDown]
    public void TearDown()
    {
        _ctx.Dispose();
    }

    [Test]
    public void AnAddressWithNoPage_SaysSoInTheTextOfTheLanguageFile()
    {
        _authorization.SetAuthorized("bea");
        _ctx.Services.GetRequiredService<NavigationManager>().NavigateTo("/no-such-page");

        IRenderedComponent<Routes> cut = _ctx.Render<Routes>();

        Assert.That(cut.Find("p[role='alert']").TextContent, Is.EqualTo("translated Sorry, there's nothing at this address."));
    }
}
