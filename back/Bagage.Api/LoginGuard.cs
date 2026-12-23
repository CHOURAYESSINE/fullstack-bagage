using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagage.Api;

/// <summary>Verrouillage de 15 minutes après 5 échecs, par couple identifiant + adresse du client.</summary>
public static class LoginGuard
{
    public const int EchecsMax = 5;
    public static readonly TimeSpan Duree = TimeSpan.FromMinutes(15);

    // Compte inexistant, avec un hachage de même coût que les vrais comptes.
    public static readonly Agent Leurre = CreerLeurre();

    private static Agent CreerLeurre()
    {
        var agent = new Agent { Login = "leurre", Actif = false };
        agent.PasswordHash = new PasswordHasher<Agent>(Options.Create(new PasswordHasherOptions { IterationCount = Iterations }))
            .HashPassword(agent, Guid.NewGuid().ToString());
        return agent;
    }
    public const int Iterations = 210_000;

    public static Task<bool> EstVerrouille(BagageDb db, string login, string adresse)
    {
        var maintenant = DateTimeOffset.UtcNow;
        return db.Tentatives.AnyAsync(x => x.Login == login && x.Adresse == adresse && x.VerrouilleJusqua > maintenant);
    }

    /// <summary>Compte un échec de façon atomique. Retourne vrai si cet échec déclenche le verrouillage.</summary>
    public static async Task<bool> EnregistrerEchec(BagageDb db, string login, string adresse)
    {
        var maintenant = DateTimeOffset.UtcNow;
        var fenetre = maintenant - Duree;
        var fin = maintenant + Duree;
        // Les adresses ne sont pas conservées au-delà d'une journée.
        var ancien = maintenant.AddDays(-1);
        await db.Tentatives.Where(x => x.DernierEchec < ancien).ExecuteDeleteAsync();
        // Le compteur repart de 1 si le dernier échec date de plus de 15 minutes.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO tentatives_connexion ("Login", "Adresse", "Echecs", "DernierEchec")
            VALUES ({login}, {adresse}, 1, {maintenant})
            ON CONFLICT ("Login", "Adresse") DO UPDATE SET
                "Echecs" = CASE WHEN tentatives_connexion."DernierEchec" < {fenetre} THEN 1 ELSE tentatives_connexion."Echecs" + 1 END,
                "DernierEchec" = {maintenant}
            """);
        return await db.Tentatives.Where(x => x.Login == login && x.Adresse == adresse && x.Echecs >= EchecsMax)
            .ExecuteUpdateAsync(x => x.SetProperty(t => t.VerrouilleJusqua, fin).SetProperty(t => t.Echecs, 0)) > 0;
    }
}
