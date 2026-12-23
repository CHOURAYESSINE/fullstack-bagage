using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace Bagage.Api;

public static class Endpoints
{
    public static bool StrongPassword(string? s) => s is { Length: >= 12 and <= 256 }
        && s.Any(char.IsUpper) && s.Any(char.IsLower) && s.Any(char.IsDigit);
    // Mots de passe devinables : un mot courant complété par des chiffres, ou l'identifiant lui-même.
    private static readonly string[] Courants = ["password", "passwd", "motdepasse", "azerty", "azertyuiop", "qwerty", "qwertyuiop",
        "admin", "administrateur", "administrator", "superviseur", "bienvenue", "welcome", "bonjour", "bagage", "bagages", "aeroport", "airport", "changeme"];
    public static bool GuessablePassword(string s, string? login)
    {
        var lettres = string.Concat(s.Where(char.IsLetter)).ToLowerInvariant().Normalize(NormalizationForm.FormD);
        lettres = string.Concat(lettres.Where(c => c is >= 'a' and <= 'z'));
        var nom = login?.Trim() ?? "";
        return Courants.Contains(lettres) || (nom.Length >= 4 && s.Contains(nom, StringComparison.OrdinalIgnoreCase));
    }
    private const string PasswordRule = "Mot de passe différent et fort requis : 12 à 256 caractères, avec majuscule, minuscule et chiffre.";
    private const string PasswordGuess = "Mot de passe trop facile à deviner : évitez un mot courant ou l'identifiant du compte.";
    private const string VolParti = "Des bagages de ce vol sont déjà en vol ou livrés : modification impossible.";
    private static Guid AgentId(ClaimsPrincipal p) => Guid.Parse(p.FindFirstValue("sub")!);
    private static bool ValidPage(int? page) => page is null or (>= 1 and <= 100_000);
    // Lettres latines sans accent : deux identifiants ne peuvent pas se ressembler à l'œil.
    private static bool LoginFormat(string? login) => Regex.IsMatch(login?.Trim() ?? "", @"^[A-Za-z0-9][A-Za-z0-9._@-]{0,119}\z");
    private static bool TrackingFormat(string code) => Regex.IsMatch(code, @"^[A-Fa-f0-9]{48}\z");

    // Le corps des listes reste un tableau JSON ; le nombre total est donné dans un en-tête.
    private static async Task SetTotal<T>(HttpContext http, IQueryable<T> q) =>
        http.Response.Headers["X-Total-Count"] = (await q.CountAsync()).ToString();

    private static string? VolErreur(VolRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Numero) || r.Numero.Length > 12 ||
            !Regex.IsMatch(r.Origine ?? "", @"^[A-Z]{3}\z") || !Regex.IsMatch(r.Destination ?? "", @"^[A-Z]{3}\z") ||
            r.Origine == r.Destination || r.DepartPrevu == default)
            return "Numéro, codes IATA différents (3 lettres majuscules) et date requis.";
        return r.DepartPrevu <= DateTimeOffset.UtcNow ? "Le départ prévu doit être dans le futur." : null;
    }
    private static void Appliquer(Vol vol, VolRequest r)
    {
        vol.Numero = r.Numero.Trim().ToUpperInvariant();
        vol.Origine = r.Origine;
        vol.Destination = r.Destination;
        vol.DepartPrevu = r.DepartPrevu.ToUniversalTime();
    }
    private static object VolReponse(Vol v) => new { v.Id, v.Numero, v.Origine, v.Destination, v.DepartPrevu, v.Annule };
    private static Task<bool> BagagesPartis(BagageDb db, Guid volId) =>
        db.Bagages.AnyAsync(x => x.VolId == volId && (x.Statut == "en_vol" || x.Statut == "livre"));
    private static async Task<Vol?> VerrouillerVol(BagageDb db, Guid id, bool exclusif)
    {
        var lignes = exclusif
            ? db.Vols.FromSqlInterpolated($"SELECT *, xmin FROM vols WHERE \"Id\" = {id} FOR UPDATE")
            : db.Vols.FromSqlInterpolated($"SELECT *, xmin FROM vols WHERE \"Id\" = {id} FOR SHARE");
        return (await lignes.ToListAsync()).SingleOrDefault();
    }

    public static void MapBagageEndpoints(this WebApplication app, string jwtKey)
    {
        app.MapGet("/health/live", () => Results.Ok(new
        {
            service = "Bagage.Api", statut = "operationnel",
            execution = Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true" ? "conteneur" : "natif"
        }));
        app.MapGet("/health/ready", async (BagageDb db) =>
            await db.Database.CanConnectAsync() ? Results.Ok(new { statut = "pret", baseDeDonnees = "connectee" }) : Results.StatusCode(503));

        app.MapPost("/api/auth/login", async (LoginRequest r, HttpContext http, BagageDb db, IPasswordHasher<Agent> hasher, ILogger<BagageDb> log) =>
        {
            if (string.IsNullOrWhiteSpace(r.Login) || r.Login.Length > 120 || string.IsNullOrEmpty(r.Password) || r.Password.Length > 256)
                return Results.Unauthorized();
            var login = r.Login.Trim().ToLowerInvariant();
            var adresse = ClientAddress.Key(http);
            var user = await db.Agents.SingleOrDefaultAsync(x => x.Login == login);
            // Le hachage est toujours calculé, même pour un identifiant inconnu ou verrouillé :
            // le temps de réponse ne doit pas révéler quels comptes existent.
            var verified = hasher.VerifyHashedPassword(user ?? LoginGuard.Leurre, user?.PasswordHash ?? LoginGuard.Leurre.PasswordHash, r.Password);
            if (await LoginGuard.EstVerrouille(db, login, adresse)) return Results.Unauthorized();
            if (user is null || !user.Actif || verified == PasswordVerificationResult.Failed)
            {
                if (await LoginGuard.EnregistrerEchec(db, login, adresse))
                    log.LogWarning("Connexion verrouillée 15 minutes après 5 échecs depuis {Adresse}", adresse);
                return Results.Unauthorized();
            }
            if (verified == PasswordVerificationResult.SuccessRehashNeeded)
            {
                user.PasswordHash = hasher.HashPassword(user, r.Password);
                await db.SaveChangesAsync();
            }
            await db.Tentatives.Where(x => x.Login == login && x.Adresse == adresse).ExecuteDeleteAsync();
            var expires = DateTime.UtcNow.AddMinutes(15);
            var token = new JwtSecurityToken("bagage-api", "bagage-agents",
                [new Claim("sub", user.Id.ToString()), new Claim("role", user.Role), new Claim("ver", user.VersionSession.ToString()), new Claim("jti", Guid.NewGuid().ToString())],
                expires: expires, signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)), SecurityAlgorithms.HmacSha256));
            return Results.Ok(new { accessToken = new JwtSecurityTokenHandler().WriteToken(token), expiresAt = expires, role = user.Role });
        }).RequireRateLimiting("login");

        app.MapPut("/api/auth/mot-de-passe", async (PasswordChangeRequest r, ClaimsPrincipal principal, BagageDb db, IPasswordHasher<Agent> hasher) =>
        {
            if (string.IsNullOrEmpty(r.Ancien) || r.Ancien.Length > 256 || !StrongPassword(r.Nouveau) || r.Nouveau == r.Ancien)
                return Results.BadRequest(new { erreur = PasswordRule });
            var user = await db.Agents.SingleAsync(x => x.Id == AgentId(principal));
            if (hasher.VerifyHashedPassword(user, user.PasswordHash, r.Ancien) == PasswordVerificationResult.Failed)
                return Results.BadRequest(new { erreur = "Le mot de passe actuel est incorrect." });
            if (GuessablePassword(r.Nouveau, user.Login)) return Results.BadRequest(new { erreur = PasswordGuess });
            user.PasswordHash = hasher.HashPassword(user, r.Nouveau);
            user.VersionSession++;
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization().RequireRateLimiting("login");

        app.MapPost("/api/users", async (AgentRequest r, ClaimsPrincipal principal, BagageDb db, IPasswordHasher<Agent> hasher, ILogger<BagageDb> log) =>
        {
            if (!LoginFormat(r.Login) || !StrongPassword(r.Password) || !Roles.All.Contains(r.Role))
                return Results.BadRequest(new { erreur = "Identifiant (lettres sans accent, chiffres, point, tiret, @), mot de passe fort (12 à 256 caractères) et rôle valide requis." });
            if (GuessablePassword(r.Password, r.Login)) return Results.BadRequest(new { erreur = PasswordGuess });
            var user = new Agent { Login = r.Login.Trim().ToLowerInvariant(), Role = r.Role };
            user.PasswordHash = hasher.HashPassword(user, r.Password);
            db.Agents.Add(user);
            await db.SaveChangesAsync();
            log.LogWarning("Compte {CompteId} créé par {AdminId} : rôle {Role}", user.Id, AgentId(principal), user.Role);
            return Results.Created($"/api/users/{user.Id}", new { user.Id, user.Login, user.Role, user.Actif });
        }).RequireAuthorization(p => p.RequireRole(Roles.Admin));

        app.MapGet("/api/users", async (string? recherche, int? page, HttpContext http, BagageDb db) =>
        {
            if (!ValidPage(page) || recherche?.Length > 120) return Results.BadRequest(new { erreur = "Filtre ou page invalide." });
            var q = db.Agents.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(recherche)) { var texte = recherche.Trim().ToLowerInvariant(); q = q.Where(x => x.Login.Contains(texte)); }
            await SetTotal(http, q);
            return Results.Ok(await q.OrderBy(x => x.Login).Select(x => new { x.Id, x.Login, x.Role, x.Actif })
                .Skip(((page ?? 1) - 1) * 100).Take(100).ToListAsync());
        }).RequireAuthorization(p => p.RequireRole(Roles.Admin));

        app.MapPatch("/api/users/{id:guid}", async (Guid id, AgentUpdateRequest r, ClaimsPrincipal principal, BagageDb db, ILogger<BagageDb> log) =>
        {
            if ((r.Role is null && r.Actif is null) || (r.Role is not null && !Roles.All.Contains(r.Role)))
                return Results.BadRequest(new { erreur = "Rôle valide ou état requis." });
            if (id == AgentId(principal)) return Results.Conflict(new { erreur = "Vous ne pouvez pas modifier votre propre rôle ni désactiver votre compte." });
            await using var transaction = await db.Database.BeginTransactionAsync();
            // Verrou de transaction : deux administrateurs ne peuvent pas se retirer mutuellement au même instant.
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7300217)");
            var user = await db.Agents.FindAsync(id);
            if (user is null) return Results.NotFound();
            var role = r.Role ?? user.Role;
            var actif = r.Actif ?? user.Actif;
            if (user.Role == Roles.Admin && user.Actif && (role != Roles.Admin || !actif) &&
                !await db.Agents.AnyAsync(x => x.Id != id && x.Role == Roles.Admin && x.Actif))
                return Results.Conflict(new { erreur = "Au moins un administrateur actif est obligatoire." });
            if (role != user.Role || actif != user.Actif)
            {
                user.Role = role;
                user.Actif = actif;
                user.VersionSession++;
                await db.SaveChangesAsync();
                log.LogWarning("Compte {CompteId} modifié par {AdminId} : rôle {Role}, actif {Actif}", id, AgentId(principal), role, actif);
            }
            await transaction.CommitAsync();
            return Results.Ok(new { user.Id, user.Login, user.Role, user.Actif });
        }).RequireAuthorization(p => p.RequireRole(Roles.Admin));

        app.MapPut("/api/users/{id:guid}/mot-de-passe", async (Guid id, PasswordResetRequest r, ClaimsPrincipal principal, BagageDb db, IPasswordHasher<Agent> hasher, ILogger<BagageDb> log) =>
        {
            if (!StrongPassword(r.Password)) return Results.BadRequest(new { erreur = PasswordRule });
            if (id == AgentId(principal)) return Results.Conflict(new { erreur = "Utilisez la page Mon compte pour changer votre propre mot de passe." });
            var user = await db.Agents.FindAsync(id);
            if (user is null) return Results.NotFound();
            if (GuessablePassword(r.Password, user.Login)) return Results.BadRequest(new { erreur = PasswordGuess });
            user.PasswordHash = hasher.HashPassword(user, r.Password);
            user.VersionSession++;
            await db.SaveChangesAsync();
            await db.Tentatives.Where(x => x.Login == user.Login).ExecuteDeleteAsync();
            log.LogWarning("Mot de passe du compte {CompteId} réinitialisé par {AdminId}", id, AgentId(principal));
            return Results.NoContent();
        }).RequireAuthorization(p => p.RequireRole(Roles.Admin));

        app.MapPost("/api/vols", async (VolRequest r, BagageDb db) =>
        {
            if (VolErreur(r) is { } erreur) return Results.BadRequest(new { erreur });
            var vol = new Vol();
            Appliquer(vol, r);
            db.Vols.Add(vol);
            await db.SaveChangesAsync();
            return Results.Created($"/api/vols/{vol.Id}", VolReponse(vol));
        }).RequireAuthorization(p => p.RequireRole(Roles.Superviseur));

        app.MapGet("/api/vols", async (string? recherche, bool? ouverts, int? page, HttpContext http, BagageDb db) =>
        {
            if (!ValidPage(page) || recherche?.Length > 12) return Results.BadRequest(new { erreur = "Filtre ou page invalide." });
            var q = db.Vols.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(recherche)) { var texte = recherche.Trim().ToUpperInvariant(); q = q.Where(x => x.Numero.Contains(texte) || x.Origine == texte || x.Destination == texte); }
            var maintenant = DateTimeOffset.UtcNow;
            // Vols ouverts à l'enregistrement : prochain départ en premier.
            if (ouverts == true) q = q.Where(x => !x.Annule && x.DepartPrevu > maintenant);
            await SetTotal(http, q);
            q = ouverts == true ? q.OrderBy(x => x.DepartPrevu).ThenBy(x => x.Id) : q.OrderByDescending(x => x.DepartPrevu).ThenBy(x => x.Id);
            return Results.Ok((await q.Skip(((page ?? 1) - 1) * 100).Take(100).ToListAsync()).Select(VolReponse));
        }).RequireAuthorization();

        app.MapPut("/api/vols/{id:guid}", async (Guid id, VolRequest r, BagageDb db) =>
        {
            if (VolErreur(r) is { } erreur) return Results.BadRequest(new { erreur });
            await using var transaction = await db.Database.BeginTransactionAsync();
            var vol = await VerrouillerVol(db, id, exclusif: true);
            if (vol is null) return Results.NotFound();
            if (vol.Annule) return Results.Conflict(new { erreur = "Ce vol est annulé. Rétablissez-le avant de le modifier." });
            if (await BagagesPartis(db, id)) return Results.Conflict(new { erreur = VolParti });
            Appliquer(vol, r);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return Results.Ok(VolReponse(vol));
        }).RequireAuthorization(p => p.RequireRole(Roles.Superviseur));

        app.MapPatch("/api/vols/{id:guid}/annulation", async (Guid id, VolAnnulationRequest r, ClaimsPrincipal principal, BagageDb db, ILogger<BagageDb> log) =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            var vol = await VerrouillerVol(db, id, exclusif: true);
            if (vol is null) return Results.NotFound();
            if (r.Annule && await BagagesPartis(db, id)) return Results.Conflict(new { erreur = VolParti });
            if (vol.Annule != r.Annule)
            {
                vol.Annule = r.Annule;
                await db.SaveChangesAsync();
                log.LogWarning("Vol {VolId} : annulé = {Annule}, superviseur {AgentId}", id, r.Annule, AgentId(principal));
            }
            await transaction.CommitAsync();
            return Results.Ok(VolReponse(vol));
        }).RequireAuthorization(p => p.RequireRole(Roles.Superviseur));

        app.MapPost("/api/vols/{id:guid}/reaffectation", async (Guid id, ReaffectationRequest r, ClaimsPrincipal principal, BagageDb db, ILogger<BagageDb> log) =>
        {
            if (id == r.VolCible) return Results.BadRequest(new { erreur = "Choisissez un autre vol." });
            await using var transaction = await db.Database.BeginTransactionAsync();
            // Les deux vols sont verrouillés dans un ordre fixe : deux réaffectations croisées ne peuvent pas se bloquer.
            var vols = await db.Vols.FromSqlInterpolated($"SELECT *, xmin FROM vols WHERE \"Id\" IN ({id}, {r.VolCible}) ORDER BY \"Id\" FOR UPDATE").ToListAsync();
            var source = vols.SingleOrDefault(x => x.Id == id);
            var cible = vols.SingleOrDefault(x => x.Id == r.VolCible);
            if (source is null) return Results.NotFound();
            if (cible is null) return Results.BadRequest(new { erreur = "Vol de remplacement inconnu." });
            if (!source.Annule) return Results.Conflict(new { erreur = "Seuls les bagages d'un vol annulé peuvent changer de vol." });
            if (cible.Annule || cible.DepartPrevu <= DateTimeOffset.UtcNow) return Results.Conflict(new { erreur = "Le vol de remplacement est annulé ou déjà parti." });
            if (source.Origine != cible.Origine || source.Destination != cible.Destination)
                return Results.Conflict(new { erreur = "Le vol de remplacement doit avoir la même origine et la même destination." });
            var bagages = await db.Bagages.Where(x => x.VolId == id && x.Statut != "en_vol" && x.Statut != "livre").ToListAsync();
            var motif = $"Changement de vol : {source.Numero} vers {cible.Numero}";
            foreach (var bagage in bagages)
            {
                // Un bagage chargé doit être déchargé : il repasse à « trié » sur le nouveau vol.
                var statut = bagage.Statut == "charge" ? "trie" : bagage.Statut;
                db.Historique.Add(new HistoriqueStatut { BagageId = bagage.Id, AgentId = AgentId(principal), AncienStatut = bagage.Statut, NouveauStatut = statut, Motif = motif });
                bagage.Statut = statut;
                bagage.VolId = cible.Id;
            }
            await db.SaveChangesAsync(); // Tous les bagages changent de vol, ou aucun.
            await transaction.CommitAsync();
            log.LogWarning("{Nombre} bagage(s) du vol {VolId} réaffectés au vol {CibleId}, superviseur {AgentId}", bagages.Count, id, cible.Id, AgentId(principal));
            return Results.Ok(new { nombre = bagages.Count, numeroVol = cible.Numero });
        }).RequireAuthorization(p => p.RequireRole(Roles.Superviseur));

        app.MapPost("/api/bagages", async (BagageRequest r, ClaimsPrincipal principal, BagageDb db) =>
        {
            if (string.IsNullOrWhiteSpace(r.NomPassager) || r.NomPassager.Length > 150 || r.PoidsKg < 0.01m || r.PoidsKg > 100)
                return Results.BadRequest(new { erreur = "Nom du passager et poids entre 0 (exclu) et 100 kg requis." });
            await using var transaction = await db.Database.BeginTransactionAsync();
            // Verrou partagé : le vol ne peut pas être annulé pendant l'enregistrement.
            var vol = await VerrouillerVol(db, r.VolId, exclusif: false);
            if (vol is null) return Results.BadRequest(new { erreur = "Vol inconnu." });
            if (vol.Annule) return Results.Conflict(new { erreur = "Ce vol est annulé : enregistrement impossible." });
            if (vol.DepartPrevu <= DateTimeOffset.UtcNow) return Results.Conflict(new { erreur = "L'heure de départ de ce vol est passée : enregistrement impossible." });
            var bagage = new BagageRecord { VolId = r.VolId, NomPassager = r.NomPassager.Trim(), PoidsKg = r.PoidsKg,
                TrackingId = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)) };
            db.Bagages.Add(bagage);
            db.Historique.Add(new HistoriqueStatut { BagageId = bagage.Id, AgentId = AgentId(principal), NouveauStatut = bagage.Statut });
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return Results.Created($"/api/bagages/{bagage.Id}/historique", new { bagage.Id, bagage.TrackingId, bagage.Statut, bagage.VolId, numeroVol = vol.Numero, bagage.PoidsKg, bagage.CreeLe });
        }).RequireAuthorization(p => p.RequireRole(Roles.Enregistrement, Roles.Superviseur));

        app.MapGet("/api/bagages", async (Guid? volId, string? statut, string? recherche, int? page, HttpContext http, ClaimsPrincipal principal, BagageDb db) =>
        {
            if (!ValidPage(page) || (statut != null && !Statuts.All.Contains(statut)) || recherche?.Length > 150)
                return Results.BadRequest(new { erreur = "Filtre ou page invalide." });
            var superviseur = principal.IsInRole(Roles.Superviseur);
            var q = db.Bagages.AsNoTracking().AsQueryable();
            if (volId.HasValue) q = q.Where(x => x.VolId == volId);
            if (statut != null) q = q.Where(x => x.Statut == statut);
            if (!string.IsNullOrWhiteSpace(recherche))
            {
                // Début du code de suivi ou numéro de vol pour tous ; nom du passager pour le superviseur uniquement.
                var texte = recherche.Trim().ToUpperInvariant();
                var code = Regex.IsMatch(texte, "^[A-F0-9]{6,48}$");
                q = q.Where(x => (code && x.TrackingId.StartsWith(texte)) || x.Vol.Numero == texte ||
                    (superviseur && x.NomPassager.ToUpper().Contains(texte)));
            }
            await SetTotal(http, q);
            return Results.Ok(await q.OrderByDescending(x => x.CreeLe).ThenBy(x => x.Id).Skip(((page ?? 1) - 1) * 50).Take(50)
                .Select(x => new { x.Id, x.TrackingId, x.VolId, numeroVol = x.Vol.Numero, x.Statut, x.PoidsKg, x.CreeLe,
                    nomPassager = superviseur ? x.NomPassager : null }).ToListAsync());
        }).RequireAuthorization(p => p.RequireRole(Roles.Tri, Roles.Superviseur));

        app.MapGet("/api/bagages/compteurs", async (BagageDb db) => Results.Ok(await db.Bagages.AsNoTracking()
            .GroupBy(x => x.Statut).Select(x => new { statut = x.Key, nombre = x.Count() }).ToListAsync()))
            .RequireAuthorization(p => p.RequireRole(Roles.Tri, Roles.Superviseur));

        app.MapGet("/api/bagages/code/{trackingId}", async (string trackingId, BagageDb db) =>
        {
            if (!TrackingFormat(trackingId)) return Results.NotFound();
            var code = trackingId.ToUpperInvariant();
            var bagage = await db.Bagages.AsNoTracking().Where(x => x.TrackingId == code)
                .Select(x => new { x.Id, x.TrackingId, x.VolId, numeroVol = x.Vol.Numero, x.Statut, x.PoidsKg, x.CreeLe }).SingleOrDefaultAsync();
            return bagage is null ? Results.NotFound() : Results.Ok(bagage);
        }).RequireAuthorization(p => p.RequireRole(Roles.Enregistrement, Roles.Tri, Roles.Superviseur));

        app.MapPatch("/api/bagages/{id:guid}/statut", async (Guid id, StatutRequest r, ClaimsPrincipal principal, BagageDb db, ILogger<BagageDb> log) =>
        {
            if (!Statuts.All.Contains(r.Statut) || r.Motif?.Length > 500) return Results.BadRequest(new { erreur = "Statut ou motif invalide." });
            await using var transaction = await db.Database.BeginTransactionAsync();
            var bagage = await db.Bagages.FindAsync(id);
            if (bagage is null) return Results.NotFound();
            if (bagage.Statut == r.Statut) return Results.Conflict(new { erreur = "Le bagage possède déjà ce statut." });
            var anomalie = !Statuts.Normal(bagage.Statut, r.Statut);
            if (anomalie && (!principal.IsInRole(Roles.Superviseur) || string.IsNullOrWhiteSpace(r.Motif)))
            {
                log.LogWarning("Transition refusée pour {BagageId} : {Avant} -> {Apres}, agent {AgentId}", id, bagage.Statut, r.Statut, AgentId(principal));
                return Results.Conflict(new { erreur = "Transition anormale : superviseur et motif obligatoires." });
            }
            // Verrou partagé : le vol ne peut pas être annulé pendant le chargement.
            if (r.Statut is "charge" or "en_vol" && (await VerrouillerVol(db, bagage.VolId, exclusif: false))!.Annule)
                return Results.Conflict(new { erreur = "Le vol de ce bagage est annulé : chargement impossible." });
            var history = new HistoriqueStatut { BagageId = id, AgentId = AgentId(principal), AncienStatut = bagage.Statut,
                NouveauStatut = r.Statut, Anomalie = anomalie, Motif = r.Motif?.Trim() };
            bagage.Statut = r.Statut;
            db.Historique.Add(history);
            await db.SaveChangesAsync(); // xmin détecte une modification concurrente du bagage.
            await transaction.CommitAsync();
            if (anomalie) log.LogWarning("Transition anormale enregistrée, événement {EventId}, agent {AgentId}", history.Id, history.AgentId);
            return Results.Ok(new { bagage.Id, bagage.Statut, anomalie });
        }).RequireAuthorization(p => p.RequireRole(Roles.Tri, Roles.Superviseur));

        app.MapGet("/api/bagages/{id:guid}/historique", async (Guid id, BagageDb db) =>
        {
            if (!await db.Bagages.AnyAsync(x => x.Id == id)) return Results.NotFound();
            return Results.Ok(await (from h in db.Historique.AsNoTracking() join a in db.Agents.AsNoTracking() on h.AgentId equals a.Id
                where h.BagageId == id orderby h.Horodatage
                select new { h.Id, h.BagageId, h.AgentId, agentLogin = a.Login, h.AncienStatut, h.NouveauStatut, h.Horodatage, h.Anomalie, h.Motif }).ToListAsync());
        }).RequireAuthorization(p => p.RequireRole(Roles.Enregistrement, Roles.Tri, Roles.Superviseur));

        app.MapGet("/api/track/{trackingId}", async (string trackingId, BagageDb db) =>
        {
            if (!TrackingFormat(trackingId)) return Results.NotFound();
            var bagage = await db.Bagages.AsNoTracking().SingleOrDefaultAsync(x => x.TrackingId == trackingId.ToUpperInvariant());
            if (bagage is null) return Results.NotFound();
            // Aucun nom, agent, vol, motif ou identifiant interne dans la réponse publique.
            // Un changement de vol sans changement de statut n'est pas une étape pour le passager.
            var historique = await db.Historique.AsNoTracking().Where(x => x.BagageId == bagage.Id && x.AncienStatut != x.NouveauStatut)
                .OrderBy(x => x.Horodatage).Select(x => new { statut = x.NouveauStatut, x.Horodatage }).ToListAsync();
            return Results.Ok(new { bagage.TrackingId, bagage.Statut, historique });
        }).RequireRateLimiting("tracking");
    }
}
