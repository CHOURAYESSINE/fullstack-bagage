using System.Net;
using System.Net.Sockets;

namespace Bagage.Api;

public static class ClientAddress
{
    /// <summary>Clé stable d'un client : IPv4 complète, ou préfixe /64 en IPv6 (un poste y change facilement d'adresse).</summary>
    public static string Key(IPAddress? address)
    {
        if (address is null) return "inconnue";
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (address.AddressFamily != AddressFamily.InterNetworkV6) return address.ToString();
        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes) + "/64";
    }

    public static string Key(HttpContext context) => Key(context.Connection.RemoteIpAddress);

    /// <summary>Lit une liste « 172.26.42.2, 10.42.0.0/16 ». Une valeur invalide arrête le démarrage.</summary>
    public static IReadOnlyList<IPNetwork> ParseProxies(string? value) =>
        (value ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(entry =>
        {
            var parts = entry.Split('/');
            if (parts.Length > 2 || !IPAddress.TryParse(parts[0], out var address))
                throw new InvalidOperationException($"Proxies__Connus contient une adresse invalide : {entry}");
            var max = address.AddressFamily == AddressFamily.InterNetworkV6 ? 128 : 32;
            var prefix = max;
            if (parts.Length == 2 && (!int.TryParse(parts[1], out prefix) || prefix < 8 || prefix > max))
                throw new InvalidOperationException($"Proxies__Connus contient un préfixe invalide : {entry}");
            // .NET refuse un réseau dont l'adresse dépasse le préfixe (10.0.0.5/8) : ces bits sont mis à zéro.
            var octets = address.GetAddressBytes();
            for (var bit = prefix; bit < max; bit++) octets[bit / 8] &= (byte)~(0x80 >> bit % 8);
            return new IPNetwork(new IPAddress(octets), prefix);
        }).ToList();
}
