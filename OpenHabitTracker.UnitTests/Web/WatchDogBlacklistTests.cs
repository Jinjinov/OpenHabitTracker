using System.Text.RegularExpressions;
using OpenHabitTracker.Blazor.Web;

namespace OpenHabitTracker.UnitTests.Web;

[TestFixture]
public class WatchDogBlacklistTests
{
    [TestCase("/login")]
    [TestCase("login")]
    [TestCase("/account")]
    [TestCase("/accounts")]
    [TestCase("/accounts/7")]
    [TestCase("/api/auth/token")]
    [TestCase("/api/account")]
    [TestCase("/api/account/password")]
    [TestCase("/api/theme")]
    [TestCase("/api/Theme")]
    [TestCase("/api/theme/")]
    [TestCase("/api/dataaccess/user")]
    [TestCase("/api/dataaccess/users")]
    public void Pattern_PathThatCarriesASecretOrALargeBody_IsKeptOutOfTheLog(string path)
    {
        Assert.That(Regex.IsMatch(path, WatchDogBlacklist.Pattern), Is.True);
    }

    [TestCase("/")]
    [TestCase("/habits")]
    [TestCase("/api/themes")]
    [TestCase("/api/dataaccess/habit")]
    [TestCase("/api/dataaccess/settings")]
    [TestCase("/api/query/habits")]
    public void Pattern_OtherPath_IsLogged(string path)
    {
        Assert.That(Regex.IsMatch(path, WatchDogBlacklist.Pattern), Is.False);
    }
}
