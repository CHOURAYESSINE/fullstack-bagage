using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Bagage.Api;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Bagage.Tests;

/// <summary>
/// Démarre l'API réelle sur une base PostgreSQL neuve, avec le compte applicatif limité.
/// BAGAGE_TEST_DB : connexion d'un compte autorisé à créer une base et un rôle.
/// La base de test porte un nom aléatoire et elle est supprimée à la fin.
/// </summary>
public class ApiFixture : IAsyncLifetime
{
    public const string AdminPassword = "Admin-Test-12345";
    public const string Proxy = "192.0.2.10";
    private readonly string id = Guid.NewGuid().ToString("N")[..12];
    private string Base => $"bagage_test_{id}";
    private string server = "", owner = "", application = "";
    private WebApplicationFactory<Program> factory = null!;
    private int clientNumber;

    public async Task InitializeAsync()
    {
        server = Environment.GetEnvironmentVariable("BAGAGE_TEST_DB") ?? throw new InvalidOperationException(
            "Définir BAGAGE_TEST_DB, par exemple « Host=127.0.0.1;Port=55432;Username=postgres;Password=... ».");
        // Mot de passe aléatoire, valable pour ce seul rôle de test.
        var password = Guid.NewGuid().ToString("N");
        await Sql(server, $"CREATE DATABASE {Base}");
        await Sql(server, $"CREATE ROLE {Base}_app LOGIN PASSWORD '{password}' NOSUPERUSER NOCREATEDB NOCREATEROLE");
        owner = new NpgsqlConnectionStringBuilder(server) { Database = Base }.ConnectionString;
        await using (var db = new BagageDb(new DbContextOptionsBuilder<BagageDb>().UseNpgsql(owner).Options))
            await db.Database.MigrateAsync();
        // Le vrai script de droits est appliqué, avec les noms de la base et du rôle de test.
        var droits = (await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "permissions.sql")))
            .Replace("DATABASE bagage ", $"DATABASE {Base} ").Replace("bagage_app", $"{Base}_app");
        await Sql(owner, droits);
        var admin = new Agent { Login = "admin.test", Role = Roles.Admin };
        admin.PasswordHash = new PasswordHasher<Agent>(Microsoft.Extensions.Options.Options.Create(new PasswordHasherOptions { IterationCount = LoginGuard.Iterations })).HashPassword(admin, AdminPassword);
        await using (var db = new BagageDb(new DbContextOptionsBuilder<BagageDb>().UseNpgsql(owner).Options))
        {
            db.Agents.Add(admin);
            await db.SaveChangesAsync();
        }
        application = new NpgsqlConnectionStringBuilder(owner) { Username = $"{Base}_app", Password = password }.ConnectionString;
        factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Bagage", application);
            b.UseSetting("Jwt:Key", Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"));
            b.UseSetting("Proxies:Connus", Proxy);
            b.UseSetting("Logging:LogLevel:Default", "Error");
            b.ConfigureServices(s => s.AddSingleton<IStartupFilter, PeerAddressFilter>());
        });
    }

    public async Task DisposeAsync()
    {
        await factory.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await Sql(server, $"DROP DATABASE {Base} WITH (FORCE)");
        await Sql(server, $"DROP ROLE {Base}_app");
    }

    /// <summary>Client vu par l'API à l'adresse donnée ; par défaut une adresse neuve, donc un quota neuf.</summary>
    public HttpClient Client(string? token = null, string? address = null, string? forwardedFor = null)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Peer", address ?? NewAddress());
        if (forwardedFor is not null) client.DefaultRequestHeaders.Add("X-Forwarded-For", forwardedFor);
        if (token is not null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
    public string NewAddress() { var n = Interlocked.Increment(ref clientNumber); return $"198.18.{n / 250}.{n % 250 + 1}"; }

    public async Task<string> Login(string login, string password)
    {
        var response = await Client().PostAsJsonAsync("/api/auth/login", new { login, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await Json(response)).GetProperty("accessToken").GetString()!;
    }
    public Task<string> Admin() => Login("admin.test", AdminPassword);

    public async Task<Compte> Compte(string role)
    {
        var login = $"{role.ToLowerInvariant()}.{Guid.NewGuid():N}";
        const string password = "Compte-Test-12345";
        var response = await Client(await Admin()).PostAsJsonAsync("/api/users", new { login, password, role });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var id = (await Json(response)).GetProperty("id").GetGuid();
        return new Compte(id, login, password, await Login(login, password));
    }

    public async Task<Guid> Vol(string superviseur, int heures = 24, string? numero = null)
    {
        var response = await Client(superviseur).PostAsJsonAsync("/api/vols", new
        { numero = numero ?? "T" + Guid.NewGuid().ToString("N")[..8], origine = "SFA", destination = "TUN", departPrevu = DateTimeOffset.UtcNow.AddHours(heures) });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await Json(response)).GetProperty("id").GetGuid();
    }

    public async Task<JsonElement> Bagage(string token, Guid vol, string passager = "Passager Fictif")
    {
        var response = await Client(token).PostAsJsonAsync("/api/bagages", new { volId = vol, nomPassager = passager, poidsKg = 18.5 });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await Json(response);
    }

    public Task Sql(string commande) => Sql(owner, commande);
    public Task SqlApplication(string commande) => Sql(application, commande);
    public static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task Sql(string connection, string commande)
    {
        await using var c = new NpgsqlConnection(connection);
        await c.OpenAsync();
        await using var command = new NpgsqlCommand(commande, c);
        await command.ExecuteNonQueryAsync();
    }

    // Le serveur de test n'a pas de vraie connexion TCP : l'adresse du pair est fournie par cet en-tête.
    private class PeerAddressFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, suite) =>
            {
                if (IPAddress.TryParse(context.Request.Headers["X-Test-Peer"], out var address)) context.Connection.RemoteIpAddress = address;
                return suite();
            });
            next(app);
        };
    }
}
public record Compte(Guid Id, string Login, string Password, string Token);

[CollectionDefinition("api")]
public class ApiCollection : ICollectionFixture<ApiFixture>;
