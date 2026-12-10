using System.Net;
using System.Text.RegularExpressions;
using Cems.Data;
using Cems.Models;
using Cems.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Cems.Tests;

/// <summary>Hosts the real CEMS application (real middleware, Identity, anti-forgery) against an isolated database.</summary>
public static partial class TestHost
{
    public const string Password = "CampusTest1";

    public static WebApplicationFactory<Program> Create(IsolatedSqlServerDatabase database, FakeTimeProvider clock)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseContentRoot(FindAppContentRoot());
            builder.UseSetting("ConnectionStrings:DefaultConnection", database.ConnectionString);
            builder.UseSetting("Database:MigrateOnStartup", "false");
            builder.UseSetting("Seed:Enabled", "false");
            builder.UseSetting("RateLimiting:AccountPermitLimit", "1000");
            builder.UseSetting("Application:TimeZone", "SA Western Standard Time");

            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
                services.RemoveAll<ApplicationDbContext>();
                services.AddDbContext<ApplicationDbContext>(options => options.UseSqlServer(database.ConnectionString));

                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
            });
        });
    }

    /// <summary>Walks up from the test output folder until it finds src/Cems.</summary>
    private static string FindAppContentRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "src", "Cems");
            if (File.Exists(Path.Combine(candidate, "Cems.csproj")))
            {
                return candidate;
            }
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate src/Cems from the test output directory.");
    }

    public static HttpClient CreateClient(WebApplicationFactory<Program> host)
    {
        return host.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });
    }

    /// <summary>Creates an Identity account (with password) and optional roles through UserManager.</summary>
    public static async Task<string> CreateUserAsync(WebApplicationFactory<Program> host, string email,
        string displayName, params string[] roles)
    {
        using var scope = host.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

        foreach (var role in new[] { RoleNames.Organizer, RoleNames.Administrator })
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole(role));
            }
        }

        var user = new ApplicationUser { UserName = email, Email = email, DisplayName = displayName };
        var result = await userManager.CreateAsync(user, Password);
        Assert.True(result.Succeeded, string.Join(", ", result.Errors.Select(error => error.Code)));

        foreach (var role in roles)
        {
            await userManager.AddToRoleAsync(user, role);
        }

        return user.Id;
    }

    /// <summary>Signs in through the real Login form (GET for token, POST with anti-forgery).</summary>
    public static async Task SignInAsync(HttpClient client, string email)
    {
        var token = await GetAntiforgeryTokenAsync(client, "/Account/Login");
        var response = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = email,
            ["Password"] = Password,
            ["__RequestVerificationToken"] = token
        }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    public static async Task<HttpResponseMessage> PostFormAsync(HttpClient client, string formPageUrl, string postUrl,
        Dictionary<string, string>? fields = null)
    {
        var token = await GetAntiforgeryTokenAsync(client, formPageUrl);
        var values = new Dictionary<string, string>(fields ?? new Dictionary<string, string>())
        {
            ["__RequestVerificationToken"] = token
        };
        return await client.PostAsync(postUrl, new FormUrlEncodedContent(values));
    }

    public static async Task<string> GetAntiforgeryTokenAsync(HttpClient client, string url)
    {
        var html = await client.GetStringAsync(url);
        var match = TokenRegex().Match(html);
        Assert.True(match.Success, $"No anti-forgery token found on {url}.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex TokenRegex();
}
