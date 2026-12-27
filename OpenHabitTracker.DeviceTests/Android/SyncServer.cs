using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace OpenHabitTracker.DeviceTests.Android;

// The self-hosted server, published by Scripts/build-sync-server.ps1, run on this machine with an empty database
// and reached from the emulator through adb reverse on the same port.
// The port is a free one picked for each run, so only the server started here can answer on it.
public sealed class SyncServer : IDisposable
{
    public static readonly int Port = FreePort();

    // What the app on the device types as the address: adb reverse maps the device's port to this machine's.
    public static readonly string DeviceAddress = $"http://127.0.0.1:{Port}";

    public const string AdminName = "devicetests";
    public const string AdminPassword = "Device-Tests-1";

    private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenHabitTracker.DeviceTests", "server");

    // Its own executable, not dotnet with the dll, so a server left running can be told by its path.
    private static readonly string Executable = Path.Combine(Folder, "OpenHT.exe");

    private readonly HttpClient _http = new() { BaseAddress = new Uri($"http://127.0.0.1:{Port}") };

    private Process? _process;

    public void Start(bool emptyDatabase)
    {
        Assert.That(File.Exists(Executable), Is.True, $"The server is not published in {Folder}; run Scripts/build-sync-server.ps1");

        BuildRecord.AssertCurrent(Folder, "OpenHabitTracker.Blazor.Web", "build-sync-server.ps1");

        StopLeftServers();

        if (emptyDatabase)
            DeleteDatabase();

        ProcessStartInfo start = new(Executable)
        {
            WorkingDirectory = Folder,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        start.Environment["ASPNETCORE_URLS"] = $"http://127.0.0.1:{Port}";
        start.Environment["AppSettings__UserName"] = AdminName;
        start.Environment["AppSettings__Email"] = "devicetests@localhost";
        start.Environment["AppSettings__Password"] = AdminPassword;
        start.Environment["AppSettings__JwtSecret"] = "device-tests-secret-that-is-long-enough-for-hmac";

        _process = Process.Start(start)!;
        _process.OutputDataReceived += (_, _) => { };
        _process.ErrorDataReceived += (_, _) => { };
        _process.BeginOutputReadLine();
        _process.BeginErrorReadLine();

        DateTime deadline = DateTime.Now.AddMinutes(2);
        while (DateTime.Now < deadline)
        {
            Assert.That(_process.HasExited, Is.False, "The server exited during startup");

            try
            {
                if (_http.GetAsync("/").GetAwaiter().GetResult().IsSuccessStatusCode)
                    return;
            }
            catch (HttpRequestException)
            {
            }

            // The interval between polls; a refused connection returns at once.
            Thread.Sleep(500);
        }

        Assert.Fail("The server did not answer within two minutes");
    }

    // The server keeps its database beside its binaries.
    private static void DeleteDatabase()
    {
        string database = Path.Combine(Folder, ".OpenHabitTracker");

        if (Directory.Exists(database))
            Directory.Delete(database, recursive: true);
    }

    // A killed run leaves its server running, and it keeps the database open.
    private static void StopLeftServers()
    {
        foreach (Process process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Executable)))
        {
            using (process)
            {
                if (!string.Equals(process.MainModule?.FileName, Executable, StringComparison.OrdinalIgnoreCase))
                    continue;

                process.Kill(entireProcessTree: true);
                process.WaitForExit();
            }
        }
    }

    private static int FreePort()
    {
        using System.Net.Sockets.TcpListener listener = new(System.Net.IPAddress.Loopback, 0);
        listener.Start();

        return ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
    }

    public void Stop()
    {
        if (_process is null || _process.HasExited)
            return;

        _process.Kill(entireProcessTree: true);
        _process.WaitForExit();
    }

    public string Token(string username, string password)
    {
        HttpResponseMessage response = _http.PostAsJsonAsync("/api/auth/jwt-token", new { username, password }).GetAwaiter().GetResult();
        Assert.That(response.IsSuccessStatusCode, Is.True, $"The server refused {username}: {response.StatusCode}");

        return Property(response.Content.ReadFromJsonAsync<JsonElement>().GetAwaiter().GetResult(), "jwtToken").GetString()!;
    }

    public void FailLogin(string username)
    {
        HttpResponseMessage response = _http.PostAsJsonAsync("/api/auth/jwt-token", new { username, password = "Not-The-Password-1" }).GetAwaiter().GetResult();
        Assert.That(response.IsSuccessStatusCode, Is.False, $"A wrong password logged {username} in");
    }

    // An account of its own per test keeps one test's data and lockout away from the next.
    public void CreateAccount(string username, string password)
    {
        HttpRequestMessage request = new(HttpMethod.Post, "/api/account/accounts")
        {
            Content = JsonContent.Create(new { username, email = $"{username}@localhost", password })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(AdminName, AdminPassword));

        HttpResponseMessage response = _http.SendAsync(request).GetAwaiter().GetResult();
        Assert.That(response.IsSuccessStatusCode, Is.True, $"The server did not create {username}: {response.Content.ReadAsStringAsync().GetAwaiter().GetResult()}");
    }

    public List<string> NoteTitles(string username, string password)
    {
        HttpRequestMessage request = new(HttpMethod.Get, "/api/dataaccess/notes");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(username, password));

        HttpResponseMessage response = _http.SendAsync(request).GetAwaiter().GetResult();
        Assert.That(response.IsSuccessStatusCode, Is.True, $"The server did not list the notes: {response.StatusCode}");

        return response.Content.ReadFromJsonAsync<JsonElement>().GetAwaiter().GetResult()
            .EnumerateArray()
            .Select(note => Property(note, "title").GetString() ?? "")
            .ToList();
    }

    // The server's JSON casing is its own configuration, so names are matched without case.
    private static JsonElement Property(JsonElement element, string name)
    {
        return element.EnumerateObject().First(property => string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)).Value;
    }

    public void Dispose()
    {
        Stop();
        _http.Dispose();
        DeleteDatabase();
    }
}
