// Fictional site for offline builds. Coordinate these values with the client,
// Android build, HTTPS binding, firewall rules and deployment configuration.
internal static class ServerSite {
    public const string Address = "10.20.10.10";
    public const string Origin = "https://" + Address + ":8443";
    public const string Admin = "10.20.5.52";
    public const string Device = "10.20.5.94";
    public const string Approved = @"C:\TokinOTA\approved";

    // First three octets of the scanner WLAN's /22 network address.
    public const byte First = 10;
    public const byte Second = 20;
    public const byte Third = 4;
}
