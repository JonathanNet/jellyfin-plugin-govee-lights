using System.Globalization;
using System.Net;

namespace Jellyfin.Plugin.GoveeLights.Govee;

/// <summary>
/// Helpers for validating Govee device IPv4 addresses.
/// </summary>
public static class GoveeIp
{
    /// <summary>
    /// Tries to normalize an IPv4 address to its canonical string form.
    /// </summary>
    /// <param name="value">The user-supplied address.</param>
    /// <param name="normalized">The normalized address when valid.</param>
    /// <returns><c>true</c> when the value is a usable unicast IPv4 address.</returns>
    public static bool TryNormalize(string? value, out string normalized)
    {
        normalized = string.Empty;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var parts = value.Trim().Split('.');
        if (parts.Length != 4)
        {
            return false;
        }

        var bytes = new byte[4];

        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0
                || parts[i].Length > 3
                || !byte.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out bytes[i]))
            {
                return false;
            }
        }

        // Reject "this network" (0.0.0.0/8) and multicast/reserved ranges (224.0.0.0 and up).
        if (bytes[0] == 0 || bytes[0] >= 224)
        {
            return false;
        }

        normalized = new IPAddress(bytes).ToString();
        return true;
    }
}
