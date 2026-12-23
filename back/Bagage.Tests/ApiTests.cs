using System.Net;
using System.Net.Http.Json;
using Bagage.Api;
using Npgsql;
using static Bagage.Tests.ApiFixture;

namespace Bagage.Tests;

[Collection("api")]
[Trait("Category", "Integration")]
public class ComptesTests(ApiFixture api)
{
    [Fact]
    public async Task Desactiver_coupe_la_session_et_la_connexion_puis_reactiver_les_rend()
    {
        var agent = await api.Compte(Roles.Tri);
        var admin = api.Client(await api.Admin());
        Assert.Equal(HttpStatusCode.OK, (await api.Client(agent.Token).GetAsync("/api/vols")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsJsonAsync($"/api/users/{agent.Id}", new { actif = false })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Client(agent.Token).GetAsync("/api/vols")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Client().PostAsJsonAsync("/api/auth/login", new { login = agent.Login, password = agent.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsJsonAsync($"/api/users/{agent.Id}", new { actif = true })).StatusCode);
        // L'ancien jeton ne revient pas à la vie ; une nouvelle connexion est nécessaire.
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Client(agent.Token).GetAsync("/api/vols")).StatusCode);
        await api.Login(agent.Login, agent.Password);
    }

    [Fact]
    public async Task Changer_le_role_change_les_droits()
    {
        var agent = await api.Compte(Roles.Tri);
        var admin = api.Client(await api.Admin());
        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsJsonAsync($"/api/users/{agent.Id}", new { role = Roles.Superviseur })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Client(agent.Token).GetAsync("/api/vols")).StatusCode);
        await api.Vol(await api.Login(agent.Login, agent.Password));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PatchAsJsonAsync($"/api/users/{agent.Id}", new { role = "Pirate" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PatchAsJsonAsync($"/api/users/{agent.Id}", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PatchAsJsonAsync($"/api/users/{Guid.NewGuid()}", new { actif = false })).StatusCode);
    }

    [Fact]
    public async Task Reinitialiser_le_mot_de_passe_remplace_l_ancien()
    {
        var agent = await api.Compte(Roles.Tri);
        var admin = api.Client(await api.Admin());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/users/{agent.Id}/mot-de-passe", new { password = "faible" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"/api/users/{agent.Id}/mot-de-passe", new { password = "Nouveau-Secret-9" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Client(agent.Token).GetAsync("/api/vols")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Client().PostAsJsonAsync("/api/auth/login", new { login = agent.Login, password = agent.Password })).StatusCode);
        await api.Login(agent.Login, "Nouveau-Secret-9");
    }

    [Fact]
    public async Task Chacun_change_son_mot_de_passe_avec_l_ancien()
    {
        var agent = await api.Compte(Roles.Enregistrement);
        var client = api.Client(agent.Token);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/auth/mot-de-passe", new { ancien = "faux", nouveau = "Nouveau-Secret-9" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync("/api/auth/mot-de-passe", new { ancien = agent.Password, nouveau = "Nouveau-Secret-9" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/vols")).StatusCode);
        await api.Login(agent.Login, "Nouveau-Secret-9");
    }

    [Fact]
    public async Task Un_administrateur_actif_reste_toujours()
    {
        var premier = await api.Compte(Roles.Admin);
        var second = await api.Compte(Roles.Admin);
        Assert.Equal(HttpStatusCode.Conflict, (await api.Client(premier.Token).PatchAsJsonAsync($"/api/users/{premier.Id}", new { actif = false })).StatusCode);
        // Tous les autres administrateurs sont désactivés, puis les deux restants tentent de se désactiver ensemble.
        await api.Sql($"UPDATE users SET \"Actif\"=false WHERE \"Role\"='Administrateur' AND \"Id\" NOT IN ('{premier.Id}','{second.Id}')");
        try
        {
            var reponses = await Task.WhenAll(
                api.Client(premier.Token).PatchAsJsonAsync($"/api/users/{second.Id}", new { actif = false }),
                api.Client(second.Token).PatchAsJsonAsync($"/api/users/{premier.Id}", new { role = Roles.Tri }));
            Assert.Single(reponses, x => x.StatusCode == HttpStatusCode.OK);
        }
        finally { await api.Sql("UPDATE users SET \"Actif\"=true WHERE \"Login\"='admin.test'"); }
    }

    [Fact]
    public async Task Gestion_des_comptes_reservee_a_l_administrateur()
    {
        var cible = await api.Compte(Roles.Tri);
        foreach (var role in new[] { Roles.Enregistrement, Roles.Tri, Roles.Superviseur })
        {
            var client = api.Client((await api.Compte(role)).Token);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/users")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync($"/api/users/{cible.Id}", new { actif = false })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/users/{cible.Id}/mot-de-passe", new { password = "Nouveau-Secret-9" })).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Client().GetAsync("/api/users")).StatusCode);
    }

    [Fact]
    public async Task Liste_paginee_et_recherche_de_compte()
    {
        var agent = await api.Compte(Roles.Tri);
        await api.Sql("INSERT INTO users (\"Id\",\"Login\",\"PasswordHash\",\"Role\",\"Actif\",\"VersionSession\",\"CreeLe\") SELECT gen_random_uuid(), 'zz.liste.'||g, 'x', 'AgentTri', false, 0, now() FROM generate_series(1,105) g");
        var admin = api.Client(await api.Admin());
        var page1 = await admin.GetAsync("/api/users?recherche=zz.liste");
        Assert.Equal("105", page1.Headers.GetValues("X-Total-Count").Single());
        Assert.Equal(100, (await Json(page1)).GetArrayLength());
        Assert.Equal(5, (await Json(await admin.GetAsync("/api/users?recherche=zz.liste&page=2"))).GetArrayLength());
        Assert.Equal(1, (await Json(await admin.GetAsync($"/api/users?recherche={agent.Login}"))).GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/users?page=0")).StatusCode);
    }
}

[Collection("api")]
[Trait("Category", "Integration")]
public class ConnexionTests(ApiFixture api)
{
    private Task<HttpResponseMessage> Essai(string login, string password, string address) =>
        api.Client(address: address).PostAsJsonAsync("/api/auth/login", new { login, password });

    [Fact]
    public async Task Le_verrouillage_ne_bloque_pas_un_collegue_sur_un_autre_poste()
    {
        var agent = await api.Compte(Roles.Tri);
        var attaquant = api.NewAddress();
        for (var i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.Unauthorized, (await Essai(agent.Login, "incorrect", attaquant)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Essai(agent.Login, agent.Password, attaquant)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Essai(agent.Login, agent.Password, api.NewAddress())).StatusCode);
        // La connexion du titulaire ne lève pas le verrou de l'attaquant.
        Assert.Equal(HttpStatusCode.Unauthorized, (await Essai(agent.Login, agent.Password, attaquant)).StatusCode);
        await api.Sql($"UPDATE tentatives_connexion SET \"VerrouilleJusqua\"=now()-interval '1 second' WHERE \"Login\"='{agent.Login}'");
        Assert.Equal(HttpStatusCode.OK, (await Essai(agent.Login, agent.Password, attaquant)).StatusCode);
    }

    [Fact]
    public async Task Une_reussite_remet_le_compteur_a_zero()
    {
        var agent = await api.Compte(Roles.Tri);
        var poste = api.NewAddress();
        for (var i = 0; i < 4; i++) await Essai(agent.Login, "incorrect", poste);
        Assert.Equal(HttpStatusCode.OK, (await Essai(agent.Login, agent.Password, poste)).StatusCode);
        for (var i = 0; i < 4; i++) await Essai(agent.Login, "incorrect", poste);
        Assert.Equal(HttpStatusCode.OK, (await Essai(agent.Login, agent.Password, poste)).StatusCode);
    }

    [Fact]
    public async Task Chaque_client_derriere_le_proxy_a_son_quota()
    {
        async Task<HttpStatusCode> Suivi(string client) =>
            (await api.Client(address: ApiFixture.Proxy, forwardedFor: client).GetAsync("/api/track/" + new string('0', 48))).StatusCode;
        var premier = api.NewAddress();
        for (var i = 0; i < 60; i++) Assert.Equal(HttpStatusCode.NotFound, await Suivi(premier));
        Assert.Equal(HttpStatusCode.TooManyRequests, await Suivi(premier));
        Assert.Equal(HttpStatusCode.NotFound, await Suivi(api.NewAddress()));
    }

    [Fact]
    public async Task X_Forwarded_For_ignore_hors_proxy_connu()
    {
        var pair = api.NewAddress();
        HttpStatusCode dernier = default;
        for (var i = 0; i < 11; i++)
            dernier = (await api.Client(address: pair, forwardedFor: api.NewAddress()).PostAsJsonAsync("/api/auth/login", new { login = "absent", password = "x" })).StatusCode;
        Assert.Equal(HttpStatusCode.TooManyRequests, dernier);
    }

    [Fact]
    public async Task Le_temps_de_reponse_ne_distingue_pas_un_compte_inconnu()
    {
        var agent = await api.Compte(Roles.Tri);
        async Task<double> Mediane(string login)
        {
            var mesures = new List<double>();
            for (var i = 0; i < 9; i++)
            {
                var poste = api.NewAddress();
                var client = api.Client(address: poste);
                var debut = System.Diagnostics.Stopwatch.GetTimestamp();
                await client.PostAsJsonAsync("/api/auth/login", new { login, password = "incorrect" });
                mesures.Add(System.Diagnostics.Stopwatch.GetElapsedTime(debut).TotalMilliseconds);
            }
            return mesures.Order().ElementAt(4);
        }
        await Mediane("chauffe");
        var connu = await Mediane(agent.Login);
        var inconnu = await Mediane("inconnu." + Guid.NewGuid().ToString("N"));
        // Avant la correction, un identifiant inconnu répondait sans calculer le hachage.
        Assert.InRange(inconnu / connu, 0.5, 2.0);
    }
}

[Collection("api")]
[Trait("Category", "Integration")]
public class VolsTests(ApiFixture api)
{
    private static object Corps(string numero, int heures) =>
        new { numero, origine = "SFA", destination = "ORY", departPrevu = DateTimeOffset.UtcNow.AddHours(heures) };

    [Fact]
    public async Task Modifier_annuler_et_retablir_un_vol()
    {
        var superviseur = (await api.Compte(Roles.Superviseur)).Token;
        var client = api.Client(superviseur);
        var id = await api.Vol(superviseur);
        var numero = "M" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var modifie = await client.PutAsJsonAsync($"/api/vols/{id}", Corps(numero, 48));
        Assert.Equal(HttpStatusCode.OK, modifie.StatusCode);
        Assert.Equal(numero, (await Json(modifie)).GetProperty("numero").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/vols/{id}", Corps(numero, -1))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync($"/api/vols/{Guid.NewGuid()}", Corps(numero, 48))).StatusCode);
        Assert.True((await Json(await client.PatchAsJsonAsync($"/api/vols/{id}/annulation", new { annule = true }))).GetProperty("annule").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/vols/{id}", Corps(numero, 72))).StatusCode);
        Assert.False((await Json(await client.PatchAsJsonAsync($"/api/vols/{id}/annulation", new { annule = false }))).GetProperty("annule").GetBoolean());
        await api.Bagage(superviseur, id);
    }

    [Fact]
    public async Task Vol_annule_ou_parti_refuse_l_enregistrement()
    {
        var superviseur = (await api.Compte(Roles.Superviseur)).Token;
        var client = api.Client(superviseur);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/vols", Corps("PASSE", -1))).StatusCode);
        var annule = await api.Vol(superviseur);
        var bagage = await api.Bagage(superviseur, annule);
        await client.PatchAsJsonAsync($"/api/vols/{annule}/annulation", new { annule = true });
        object Demande(Guid vol) => new { volId = vol, nomPassager = "Fictif", poidsKg = 10 };
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/bagages", Demande(annule))).StatusCode);
        var route = $"/api/bagages/{bagage.GetProperty("id").GetGuid()}/statut";
        Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync(route, new { statut = "trie" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PatchAsJsonAsync(route, new { statut = "charge" })).StatusCode);
        var parti = await api.Vol(superviseur);
        await api.Sql($"UPDATE vols SET \"DepartPrevu\"=now()-interval '1 minute' WHERE \"Id\"='{parti}'");
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/bagages", Demande(parti))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/bagages", Demande(Guid.NewGuid()))).StatusCode);
        var ouverts = await (await client.GetAsync("/api/vols?ouverts=true")).Content.ReadAsStringAsync();
        Assert.DoesNotContain(annule.ToString(), ouverts);
        Assert.DoesNotContain(parti.ToString(), ouverts);
    }

    [Fact]
    public async Task Vol_avec_bagage_en_vol_non_modifiable()
    {
        var superviseur = (await api.Compte(Roles.Superviseur)).Token;
        var client = api.Client(superviseur);
        var vol = await api.Vol(superviseur);
        var bagage = (await api.Bagage(superviseur, vol)).GetProperty("id").GetGuid();
        foreach (var statut in new[] { "trie", "charge", "en_vol" })
            Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync($"/api/bagages/{bagage}/statut", new { statut })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/vols/{vol}", Corps("X1", 48))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PatchAsJsonAsync($"/api/vols/{vol}/annulation", new { annule = true })).StatusCode);
    }

    [Fact]
    public async Task Reaffecter_les_bagages_d_un_vol_annule()
    {
        var superviseur = await api.Compte(Roles.Superviseur);
        var client = api.Client(superviseur.Token);
        var source = await api.Vol(superviseur.Token);
        var cible = await api.Vol(superviseur.Token, heures: 30, numero: "C" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant());
        var parcours = new[] { Array.Empty<string>(), ["trie"], ["trie", "charge"], ["perdu"] };
        var bagages = new List<(Guid Id, string Code)>();
        foreach (var etapes in parcours)
        {
            var bagage = await api.Bagage(superviseur.Token, source);
            var id = bagage.GetProperty("id").GetGuid();
            bagages.Add((id, bagage.GetProperty("trackingId").GetString()!));
            foreach (var statut in etapes) Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync($"/api/bagages/{id}/statut", new { statut })).StatusCode);
        }
        var route = $"/api/vols/{source}/reaffectation";
        // Le vol n'est pas encore annulé.
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(route, new { volCible = cible })).StatusCode);
        await client.PatchAsJsonAsync($"/api/vols/{source}/annulation", new { annule = true });
        var reponse = await client.PostAsJsonAsync(route, new { volCible = cible });
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        Assert.Equal(4, (await Json(reponse)).GetProperty("nombre").GetInt32());
        Assert.Equal(0, (await Json(await client.GetAsync($"/api/bagages?volId={source}"))).GetArrayLength());
        var statuts = (await Json(await client.GetAsync($"/api/bagages?volId={cible}"))).EnumerateArray().ToDictionary(x => x.GetProperty("id").GetGuid(), x => x.GetProperty("statut").GetString());
        Assert.Equal(["enregistre", "trie", "trie", "perdu"], bagages.Select(x => statuts[x.Id]!));
        // Trace interne avec l'auteur et le motif ; aucune étape en double ni numéro de vol dans le suivi public.
        var trace = (await Json(await client.GetAsync($"/api/bagages/{bagages[1].Id}/historique"))).EnumerateArray().Last();
        Assert.Equal(superviseur.Login, trace.GetProperty("agentLogin").GetString());
        Assert.StartsWith("Changement de vol", trace.GetProperty("motif").GetString());
        var suivi = await Json(await api.Client().GetAsync($"/api/track/{bagages[1].Code}"));
        Assert.Equal(2, suivi.GetProperty("historique").GetArrayLength());
        Assert.DoesNotContain("Changement", suivi.ToString());
        Assert.Equal(4, (await Json(await api.Client().GetAsync($"/api/track/{bagages[2].Code}"))).GetProperty("historique").GetArrayLength());
        // Le bagage déplacé reprend son parcours normal sur le nouveau vol.
        Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync($"/api/bagages/{bagages[1].Id}/statut", new { statut = "charge" })).StatusCode);
    }

    [Fact]
    public async Task Reaffectation_refusee_vers_un_mauvais_vol()
    {
        var superviseur = (await api.Compte(Roles.Superviseur)).Token;
        var client = api.Client(superviseur);
        var source = await api.Vol(superviseur);
        var bagage = (await api.Bagage(superviseur, source)).GetProperty("id").GetGuid();
        await client.PatchAsJsonAsync($"/api/vols/{source}/annulation", new { annule = true });
        async Task<HttpStatusCode> Essai(Guid vol, HttpClient? qui = null) =>
            (await (qui ?? client).PostAsJsonAsync($"/api/vols/{source}/reaffectation", new { volCible = vol })).StatusCode;
        var autreDestination = (await Json(await client.PostAsJsonAsync("/api/vols", Corps("D" + Guid.NewGuid().ToString("N")[..8], 24)))).GetProperty("id").GetGuid();
        var annule = await api.Vol(superviseur);
        await client.PatchAsJsonAsync($"/api/vols/{annule}/annulation", new { annule = true });
        var parti = await api.Vol(superviseur);
        await api.Sql($"UPDATE vols SET \"DepartPrevu\"=now()-interval '1 minute' WHERE \"Id\"='{parti}'");
        foreach (var vol in new[] { autreDestination, annule, parti }) Assert.Equal(HttpStatusCode.Conflict, await Essai(vol));
        Assert.Equal(HttpStatusCode.BadRequest, await Essai(source));
        Assert.Equal(HttpStatusCode.BadRequest, await Essai(Guid.NewGuid()));
        var bon = await api.Vol(superviseur);
        foreach (var role in new[] { Roles.Tri, Roles.Enregistrement, Roles.Admin })
            Assert.Equal(HttpStatusCode.Forbidden, await Essai(bon, api.Client((await api.Compte(role)).Token)));
        Assert.Equal(1, (await Json(await client.GetAsync($"/api/bagages?volId={source}"))).GetArrayLength());
        Assert.Equal(HttpStatusCode.OK, await Essai(bon));
        Assert.Equal(1, (await Json(await client.GetAsync($"/api/bagages/{bagage}/historique"))).EnumerateArray().Count(x => x.GetProperty("motif").ValueKind != System.Text.Json.JsonValueKind.Null));
    }

    [Fact]
    public async Task Annulation_et_chargement_simultanes_restent_coherents()
    {
        var superviseur = (await api.Compte(Roles.Superviseur)).Token;
        var client = api.Client(superviseur);
        for (var i = 0; i < 10; i++)
        {
            var vol = await api.Vol(superviseur);
            var bagage = (await api.Bagage(superviseur, vol)).GetProperty("id").GetGuid();
            foreach (var statut in new[] { "trie", "charge" }) await client.PatchAsJsonAsync($"/api/bagages/{bagage}/statut", new { statut });
            var reponses = await Task.WhenAll(
                client.PatchAsJsonAsync($"/api/bagages/{bagage}/statut", new { statut = "en_vol" }),
                client.PatchAsJsonAsync($"/api/vols/{vol}/annulation", new { annule = true }));
            // Jamais un vol annulé avec un bagage en vol : une seule des deux demandes est acceptée.
            Assert.Single(reponses, x => x.StatusCode == HttpStatusCode.OK);
            Assert.Single(reponses, x => x.StatusCode == HttpStatusCode.Conflict);
        }
    }

    [Fact]
    public async Task Modification_reservee_au_superviseur_et_liste_paginee()
    {
        var superviseur = (await api.Compte(Roles.Superviseur)).Token;
        var id = await api.Vol(superviseur);
        foreach (var role in new[] { Roles.Tri, Roles.Enregistrement, Roles.Admin })
        {
            var client = api.Client((await api.Compte(role)).Token);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/vols/{id}", Corps("X2", 48))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync($"/api/vols/{id}/annulation", new { annule = true })).StatusCode);
        }
        await api.Sql("INSERT INTO vols (\"Id\",\"Numero\",\"Origine\",\"Destination\",\"DepartPrevu\") SELECT gen_random_uuid(),'PG'||g,'SFA','NCE',now()-interval '30 days' FROM generate_series(1,103) g");
        var lecture = api.Client(superviseur);
        var page = await lecture.GetAsync("/api/vols?recherche=nce&page=2");
        Assert.Equal("103", page.Headers.GetValues("X-Total-Count").Single());
        Assert.Equal(3, (await Json(page)).GetArrayLength());
    }
}

[Collection("api")]
[Trait("Category", "Integration")]
public class BagagesTests(ApiFixture api)
{
    [Fact]
    public async Task Nom_du_passager_visible_du_superviseur_seulement()
    {
        var superviseur = (await api.Compte(Roles.Superviseur)).Token;
        var tri = (await api.Compte(Roles.Tri)).Token;
        var nom = "Passager" + Guid.NewGuid().ToString("N")[..10];
        var bagage = await api.Bagage(superviseur, await api.Vol(superviseur), nom);
        var code = bagage.GetProperty("trackingId").GetString()!;
        var vue = await Json(await api.Client(superviseur).GetAsync($"/api/bagages?recherche={nom.ToLowerInvariant()}"));
        Assert.Equal(nom, vue[0].GetProperty("nomPassager").GetString());
        Assert.Equal(0, (await Json(await api.Client(tri).GetAsync($"/api/bagages?recherche={nom}"))).GetArrayLength());
        foreach (var route in new[] { $"/api/bagages?recherche={code}", $"/api/bagages/code/{code}", $"/api/track/{code}" })
        {
            var reponse = await api.Client(tri).GetAsync(route);
            Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
            Assert.DoesNotContain(nom, await reponse.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task Recherche_par_code_et_par_numero_de_vol()
    {
        var superviseur = (await api.Compte(Roles.Superviseur)).Token;
        var numero = "R" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var vol = await api.Vol(superviseur, numero: numero);
        var code = (await api.Bagage(superviseur, vol)).GetProperty("trackingId").GetString()!;
        await api.Bagage(superviseur, vol);
        var client = api.Client(superviseur);
        Assert.Equal(1, (await Json(await client.GetAsync($"/api/bagages?recherche={code[..12].ToLowerInvariant()}"))).GetArrayLength());
        var parVol = await client.GetAsync($"/api/bagages?recherche={numero}");
        Assert.Equal("2", parVol.Headers.GetValues("X-Total-Count").Single());
        Assert.Equal(0, (await Json(await client.GetAsync("/api/bagages?recherche=%25"))).GetArrayLength());
        var agent = api.Client((await api.Compte(Roles.Enregistrement)).Token);
        Assert.Equal(HttpStatusCode.OK, (await agent.GetAsync($"/api/bagages/code/{code}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await agent.GetAsync($"/api/bagages/code/{new string('A', 48)}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.GetAsync("/api/bagages")).StatusCode);
    }

    [Fact]
    public async Task Cycle_complet_historique_avec_identifiant_et_suivi_anonyme()
    {
        var superviseur = await api.Compte(Roles.Superviseur);
        var tri = await api.Compte(Roles.Tri);
        var bagage = await api.Bagage(superviseur.Token, await api.Vol(superviseur.Token));
        var id = bagage.GetProperty("id").GetGuid();
        var client = api.Client(tri.Token);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PatchAsJsonAsync($"/api/bagages/{id}/statut", new { statut = "livre" })).StatusCode);
        foreach (var statut in new[] { "trie", "charge", "en_vol", "livre" })
            Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync($"/api/bagages/{id}/statut", new { statut })).StatusCode);
        var historique = await Json(await client.GetAsync($"/api/bagages/{id}/historique"));
        Assert.Equal(5, historique.GetArrayLength());
        Assert.Equal(superviseur.Login, historique[0].GetProperty("agentLogin").GetString());
        Assert.Equal(tri.Login, historique[4].GetProperty("agentLogin").GetString());
        var suivi = await (await api.Client().GetAsync($"/api/track/{bagage.GetProperty("trackingId").GetString()}")).Content.ReadAsStringAsync();
        foreach (var interdit in new[] { "agent", "motif", "numeroVol", "volId", "Passager", tri.Login }) Assert.DoesNotContain(interdit, suivi);
        var compteurs = await Json(await client.GetAsync("/api/bagages/compteurs"));
        Assert.Contains(compteurs.EnumerateArray(), x => x.GetProperty("statut").GetString() == "livre" && x.GetProperty("nombre").GetInt32() >= 1);
    }

    [Fact]
    public async Task Correction_reservee_au_superviseur_avec_motif()
    {
        var superviseur = (await api.Compte(Roles.Superviseur)).Token;
        var id = (await api.Bagage(superviseur, await api.Vol(superviseur))).GetProperty("id").GetGuid();
        var client = api.Client(superviseur);
        await client.PatchAsJsonAsync($"/api/bagages/{id}/statut", new { statut = "perdu" });
        Assert.Equal(HttpStatusCode.Conflict, (await client.PatchAsJsonAsync($"/api/bagages/{id}/statut", new { statut = "trie" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync($"/api/bagages/{id}/statut", new { statut = "trie", motif = "Retrouvé" })).StatusCode);
        var historique = await Json(await client.GetAsync($"/api/bagages/{id}/historique"));
        Assert.True(historique[2].GetProperty("anomalie").GetBoolean());
    }

    [Fact]
    public async Task L_historique_ne_peut_pas_etre_modifie_par_le_compte_applicatif()
    {
        var superviseur = (await api.Compte(Roles.Superviseur)).Token;
        await api.Bagage(superviseur, await api.Vol(superviseur));
        foreach (var commande in new[] { "UPDATE historique_statuts SET \"Motif\"='x'", "DELETE FROM historique_statuts", "DELETE FROM users", "CREATE TABLE t(i int)" })
            Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => api.SqlApplication(commande))).SqlState);
    }
}

[Collection("api")]
[Trait("Category", "Integration")]
public class EntreesHostilesTests(ApiFixture api)
{
    [Fact]
    public async Task Une_donnee_illisible_est_refusee_sans_erreur_interne()
    {
        var admin = api.Client(await api.Admin());
        var superviseur = await api.Compte(Roles.Superviseur);
        var client = api.Client(superviseur.Token);
        var vol = await api.Vol(superviseur.Token);
        var bagage = (await api.Bagage(superviseur.Token, vol)).GetProperty("id").GetGuid();
        var depart = DateTimeOffset.UtcNow.AddDays(1);
        HttpResponseMessage[] reponses =
        [
            await api.Client().PostAsJsonAsync("/api/auth/login", new { login = "a\0b", password = "x" }),
            await admin.PostAsJsonAsync("/api/users", new { login = "a\0b", password = "Compte-Test-12345", role = Roles.Tri }),
            await admin.GetAsync("/api/users?recherche=a%00b"),
            await client.GetAsync("/api/vols?recherche=a%00b"),
            await client.GetAsync("/api/bagages?recherche=a%00b"),
            await client.PostAsJsonAsync("/api/vols", new { numero = "A\0", origine = "SFA", destination = "TUN", departPrevu = depart }),
            await client.PostAsJsonAsync("/api/bagages", new { volId = vol, nomPassager = "a\0b", poidsKg = 3 }),
            await client.PostAsJsonAsync("/api/bagages", new { volId = vol, nomPassager = "Passager", poidsKg = 0.0001 }),
            await client.PatchAsJsonAsync($"/api/bagages/{bagage}/statut", new { statut = "livre", motif = "a\0b" })
        ];
        Assert.All(reponses, r => Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode));
    }

    [Theory]
    [InlineData("Password1234")]
    [InlineData("Motdepasse2026!")]
    [InlineData("Aéroport-2026")]
    [InlineData("Agent.Devine-1234")]
    public async Task Un_mot_de_passe_devinable_est_refuse(string password)
    {
        var admin = api.Client(await api.Admin());
        var reponse = await admin.PostAsJsonAsync("/api/users", new { login = "agent.devine", password, role = Roles.Tri });
        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
        var agent = await api.Compte(Roles.Tri);
        if (!password.Contains("Devine"))
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/users/{agent.Id}/mot-de-passe", new { password })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await api.Client(agent.Token).PutAsJsonAsync("/api/auth/mot-de-passe", new { ancien = agent.Password, nouveau = password })).StatusCode);
        }
    }
}
