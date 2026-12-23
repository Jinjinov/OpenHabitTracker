namespace OpenHabitTracker.Blazor.Web;

public static class WatchDogBlacklist
{
    // WatchDog stores request and response bodies as plain text, so nothing that carries a password or a
    // token may reach it: the login form, the account pages, the auth API and the account endpoints.
    // The theme API is kept out too, because its bodies can be a megabyte each.
    public const string Pattern = @"(?i)^/?(login|accounts?(/|$)|api/(auth|account|theme)(/|$)|api/dataaccess/users?(/|$))";
}
