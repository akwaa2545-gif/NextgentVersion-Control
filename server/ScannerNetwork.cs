using System.Net;

internal static class ScannerNetwork {
    public static readonly string Range =
        new IPAddress(new byte[]{ServerSite.First, ServerSite.Second, ServerSite.Third, 0}) + "/22";

    public static bool Allows(string ip) {
        IPAddress address;
        if (!IPAddress.TryParse(ip, out address) || address.ToString() != ip) return false;
        var b = address.GetAddressBytes();
        if (b.Length != 4 || b[0] != ServerSite.First || b[1] != ServerSite.Second || (b[2] & 252) != ServerSite.Third)
            return false;
        int host = ((b[2] & 3) << 8) | b[3];
        return host > 0 && host < 1023;
    }
}
