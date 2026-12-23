using System.Net;
using Bagage.Api;

namespace Bagage.Tests;

public class UnitTests
{
    [Theory]
    [InlineData("enregistre", "trie", true)]
    [InlineData("trie", "charge", true)]
    [InlineData("charge", "en_vol", true)]
    [InlineData("en_vol", "livre", true)]
    [InlineData("enregistre", "perdu", true)]
    [InlineData("livre", "perdu", true)]
    [InlineData("enregistre", "charge", false)]
    [InlineData("trie", "enregistre", false)]
    [InlineData("perdu", "trie", false)]
    [InlineData("perdu", "perdu", false)]
    [InlineData("livre", "en_vol", false)]
    public void Cycle_du_bagage(string avant, string apres, bool attendu) =>
        Assert.Equal(attendu, Statuts.Normal(avant, apres));

    [Theory]
    [InlineData(null, false)]
    [InlineData("Court1Aa", false)]
    [InlineData("sansmajuscule1", false)]
    [InlineData("SANSMINUSCULE1", false)]
    [InlineData("SansChiffreIci", false)]
    [InlineData("Correct12345", true)]
    public void Mot_de_passe_fort(string? valeur, bool attendu) =>
        Assert.Equal(attendu, Endpoints.StrongPassword(valeur));

    [Theory]
    [InlineData("10.77.0.3", "10.77.0.3")]
    [InlineData("::ffff:10.77.0.3", "10.77.0.3")]
    [InlineData("2001:db8:1:2:aaaa::1", "2001:db8:1:2::/64")]
    public void Cle_de_client(string adresse, string attendu) =>
        Assert.Equal(attendu, ClientAddress.Key(IPAddress.Parse(adresse)));

    [Fact]
    public void Deux_postes_ipv6_du_meme_reseau_partagent_la_cle() =>
        Assert.Equal(ClientAddress.Key(IPAddress.Parse("2001:db8::1")), ClientAddress.Key(IPAddress.Parse("2001:db8::ffff")));

    [Fact]
    public void Proxies_connus()
    {
        Assert.Empty(ClientAddress.ParseProxies(null));
        var liste = ClientAddress.ParseProxies("172.26.42.2, 10.42.0.0/16");
        Assert.True(liste[0].Contains(IPAddress.Parse("172.26.42.2")));
        Assert.False(liste[0].Contains(IPAddress.Parse("172.26.42.3")));
        Assert.True(liste[1].Contains(IPAddress.Parse("10.42.7.9")));
    }

    [Theory]
    [InlineData("proxy")]
    [InlineData("10.0.0.0/99")]
    [InlineData("0.0.0.0/0")]
    public void Proxy_invalide_refuse_au_demarrage(string valeur) =>
        Assert.Throws<InvalidOperationException>(() => ClientAddress.ParseProxies(valeur));
}
