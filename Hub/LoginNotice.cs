using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

internal static class LoginNotice
{
    const string DefaultFormat = """
        Login: guest
        Source IP: {0}
        Approximate location: {1} · Network provider: {2}
        Method: HTTPS
        Client: {3}
        Time: {4:yyyy-MM-dd HH:mm:ss} (Dubai, UTC+4)
        """;

    public static string Format(IPAddress ip, IHeaderDictionary headers, IConfiguration settings, DateTimeOffset now)
    {
        string Field(string key)
        {
            var value = Uri.UnescapeDataString(headers["X-Arm-" + key].ToString());
            return value.Length is > 0 and <= 180 && !Regex.IsMatch(value, @"[\p{C}\p{Zl}\p{Zp}]")
                ? value.Trim() : "";
        }

        var country = Field(settings["Locale"] == "ru" ? "Country-ru" : "Country-en");
        var city = Field("City");
        foreach (var entry in (settings["CityNames"] ?? "").Split('|'))
        {
            var pair = entry.Split('=',2);
            if (pair.Length == 2 && pair[0].Equals(city,StringComparison.OrdinalIgnoreCase))
            {
                city = pair[1];
                break;
            }
        }
        var location = string.Join(", ", new[] { country,city }.Where(s => s.Length > 0));
        var provider = Field("Network");
        var template = settings["Format"]?.Replace(@"\n","\n");
        object[] fields = [ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip,
            location.Length == 0 ? "—" : location, provider.Length == 0 ? "—" : provider,
            Client(headers.UserAgent.ToString()), now.ToOffset(TimeSpan.FromHours(4))];
        if (!string.IsNullOrWhiteSpace(template))
        {
            try { return string.Format(CultureInfo.InvariantCulture,template,fields); }
            catch (FormatException) { /* Keep delivery working with a malformed local template. */ }
        }
        return string.Format(CultureInfo.InvariantCulture,DefaultFormat,fields);
    }

    // Only report recognized client families. Never forward a visitor-controlled User-Agent verbatim.
    static string Client(string agent)
    {
        bool Has(string s) => agent.Contains(s,StringComparison.OrdinalIgnoreCase);
        var browser = Has("Edg/") || Has("EdgiOS/") || Has("EdgA/") ? "Edge" :
            Has("OPR/") ? "Opera" : Has("Firefox/") || Has("FxiOS/") ? "Firefox" :
            Has("Chrome/") || Has("CriOS/") ? "Chrome" : Has("Safari/") ? "Safari" :
            Has("curl/") ? "curl" : "Web";
        var os = Has("Android") ? "Android" : Has("iPhone") || Has("iPad") ? "iOS" :
            Has("Windows") ? "Windows" : Has("Macintosh") ? "macOS" : Has("Linux") ? "Linux" : "";
        return os.Length == 0 ? browser : $"{browser} ({os})";
    }
}
