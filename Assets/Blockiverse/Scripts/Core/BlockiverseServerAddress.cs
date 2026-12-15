using System;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Blockiverse.Core
{
    // Parses what a player types into the join field.
    //
    // One field carrying "host" or "host:port" rather than two inputs, because every extra field is
    // another pass with the system keyboard in a headset, and a dedicated server on a non-default
    // port is the whole reason the port needs entering at all.
    //
    // Pure and engine-free so the parsing rules are testable without a scene.
    public readonly struct BlockiverseServerAddress
    {
        public const ushort DefaultPort = 7777;

        public string Host { get; }
        public ushort Port { get; }
        public bool HasExplicitPort { get; }

        // Preserve how the player typed a bookmark for display, but compare actual
        // endpoints. A fully qualified DNS name with a final dot can resolve differently
        // from a relative name on a network with a search suffix.
        public string EndpointKey
        {
            get
            {
                if (string.IsNullOrEmpty(Host))
                    return string.Empty;

                string name = IPAddress.TryParse(Host, out var ip) ? ip.ToString() : Host.ToLowerInvariant();
                return name + "/" + Port.ToString(CultureInfo.InvariantCulture);
            }
        }

        public bool Matches(string text) =>
            TryParse(text, out var other) && other.Port == Port && other.EndpointKey == EndpointKey;

        public BlockiverseServerAddress(string host, ushort port, bool hasExplicitPort)
        {
            Host = host;
            Port = port;
            HasExplicitPort = hasExplicitPort;
        }

        // "host", "host:port", "[v6]:port" or "[v6]". Returns false on anything it cannot read,
        // rather than silently falling back to a default that would connect somewhere unintended.
        public static bool TryParse(string text, out BlockiverseServerAddress address)
        {
            address = default;

            if (string.IsNullOrWhiteSpace(text))
                return false;

            string trimmed = text.Trim();
            if (trimmed.Length > 262)
                return false;
            foreach (char c in trimmed)
            {
                if (char.IsControl(c) || char.IsWhiteSpace(c))
                    return false;
            }

            // Bracketed IPv6 keeps its own colons out of the host/port split.
            if (trimmed.StartsWith("[", StringComparison.Ordinal))
            {
                int closing = trimmed.IndexOf(']');
                if (closing < 0)
                    return false;

                string v6Host = trimmed.Substring(1, closing - 1);
                if (!IsIpv6(v6Host))
                    return false;

                string v6Rest = trimmed.Substring(closing + 1);
                if (v6Rest.Length == 0)
                {
                    address = new BlockiverseServerAddress(v6Host, DefaultPort, hasExplicitPort: false);
                    return true;
                }

                if (!v6Rest.StartsWith(":", StringComparison.Ordinal))
                    return false;

                if (!TryParsePort(v6Rest.Substring(1), out ushort v6Port))
                    return false;

                address = new BlockiverseServerAddress(v6Host, v6Port, hasExplicitPort: true);
                return true;
            }

            int separator = trimmed.LastIndexOf(':');

            // More than one colon and no brackets is a bare IPv6 literal. Accept it as a host
            // rather than mangling its last group into a port.
            if (separator < 0 || trimmed.IndexOf(':') != separator)
            {
                if (separator < 0 ? !IsHost(trimmed) : !IsIpv6(trimmed))
                    return false;

                address = new BlockiverseServerAddress(trimmed, DefaultPort, hasExplicitPort: false);
                return true;
            }

            string host = trimmed.Substring(0, separator);
            if (!IsHost(host))
                return false;

            if (!TryParsePort(trimmed.Substring(separator + 1), out ushort port))
                return false;

            address = new BlockiverseServerAddress(host, port, hasExplicitPort: true);
            return true;
        }

        static bool IsHost(string host)
        {
            // Refuse shorthand, octal and integer IP forms. A headset typo
            // should never silently send a join attempt to another machine.
            if (host.Length == 0 || host.Length > 254)
                return false;
            if (IPAddress.TryParse(host, out IPAddress ip))
                return ip.AddressFamily == AddressFamily.InterNetwork && ip.ToString() == host;

            if (Uri.CheckHostName(host) != UriHostNameType.Dns)
                return false;
            foreach (char c in host)
            {
                if (c != '.' && !char.IsDigit(c))
                    return true;
            }
            return false;
        }

        static bool IsIpv6(string host) =>
            host.IndexOf('[') < 0 && host.IndexOf(']') < 0 &&
            IPAddress.TryParse(host, out IPAddress ip) && ip.AddressFamily == AddressFamily.InterNetworkV6;

        static bool TryParsePort(string text, out ushort port) =>
            ushort.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out port) && port > 0;

        public string DisplayHost => Host != null && Host.IndexOf(':') >= 0 ? "[" + Host + "]" : Host;

        // Preserve explicit ports and omit the implicit default on a bare host.
        public override string ToString()
        {
            return Port == DefaultPort && !HasExplicitPort
                ? DisplayHost
                : DisplayHost + ":" + Port.ToString(CultureInfo.InvariantCulture);
        }
    }
}
