using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace Ro3Ios.Hooks
{
    /// <summary>
    /// Pure endpoint resolution helpers shared between Ro3Ios.Hooks and Ro3Ios.ServerList.Tests.
    /// Converts a selected server's webBase and port overrides into concrete HTTP, MicroGate, and GameGate targets.
    /// </summary>
    public static class ServerEndpoints
    {
        public const int DefaultHttpPort = 5380;
        public const int DefaultMicroGatePort = 20000;
        public const int DefaultGameGatePort = 33100;
        public const string DefaultWebBase = "https://lagnarok.online";
        public const string ServerListPathAndQuery = "/serverlist/v2/168/serverlist.json?inline=true&force_refresh=true";
        public const string GiftCardPath = "/gift-card/use/v2";
        private static readonly Regex StateVersionRegex = new Regex("\"version\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);

        public static string ResolveWebBase(string rawWebBase, int httpPort)
        {
            string trimmed = (rawWebBase ?? string.Empty).Trim().TrimEnd('/');
            if (string.IsNullOrEmpty(trimmed))
                return DefaultWebBase;

            if (!trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = "https://" + trimmed;
            }

            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
                return trimmed;

            bool hasExplicitPort = AuthorityHasExplicitPort(trimmed);
            if (!hasExplicitPort && httpPort >= 1 && httpPort <= 65535)
            {
                bool applyHttpPort =
                    (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) && httpPort != 80) ||
                    (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) && httpPort != DefaultHttpPort && httpPort != 443);

                if (applyHttpPort)
                {
                    return InsertPortIntoAuthority(trimmed, httpPort);
                }
            }

            return trimmed;
        }

        private static string InsertPortIntoAuthority(string url, int port)
        {
            int schemeSep = url.IndexOf("://", StringComparison.Ordinal);
            if (schemeSep < 0) return url;
            int authStart = schemeSep + 3;
            int authEnd = url.IndexOf('/', authStart);
            if (authEnd < 0) return url + ":" + port;
            return url.Substring(0, authEnd) + ":" + port + url.Substring(authEnd);
        }

        public static string ExtractHost(string webBase)
        {
            string resolved = ResolveWebBase(webBase, DefaultHttpPort);
            return Uri.TryCreate(resolved, UriKind.Absolute, out var uri) ? (uri.Host ?? string.Empty) : string.Empty;
        }

        public static string ServerListUrl(string webBase)
        {
            return ResolveWebBase(webBase, DefaultHttpPort).TrimEnd('/') + ServerListPathAndQuery;
        }

        public static string StoreUrl(string webBase)
        {
            return ResolveWebBase(webBase, DefaultHttpPort).TrimEnd('/') + "/#tienda";
        }

        public static bool IsAllowedHttpGet(string webBase, string url)
        {
            if (!HasSafeUrlCharacters(url))
                return false;

            string resolvedBase = ResolveWebBase(webBase, DefaultHttpPort);
            if (string.Equals(url, resolvedBase + ServerListPathAndQuery, StringComparison.Ordinal))
                return true;

            if (!Uri.TryCreate(resolvedBase, UriKind.Absolute, out var baseUri) ||
                !Uri.TryCreate(url, UriKind.Absolute, out var targetUri) ||
                !targetUri.IsWellFormedOriginalString())
            {
                return false;
            }

            if (!string.Equals(baseUri.Scheme, targetUri.Scheme, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(baseUri.Host, targetUri.Host, StringComparison.OrdinalIgnoreCase) ||
                baseUri.Port != targetUri.Port ||
                !string.IsNullOrEmpty(targetUri.UserInfo) ||
                !string.IsNullOrEmpty(targetUri.Fragment))
            {
                return false;
            }

            string path = targetUri.AbsolutePath;
            return string.Equals(path, "/notice-list", StringComparison.Ordinal) ||
                   string.Equals(path, "/notice-detail", StringComparison.Ordinal);
        }

        public static bool IsAllowedRedemptionPost(string webBase, string url)
        {
            if (string.IsNullOrEmpty(url))
                return false;

            string resolvedBase = ResolveWebBase(webBase, DefaultHttpPort);
            return string.Equals(url, resolvedBase + GiftCardPath, StringComparison.Ordinal);
        }

        public static string[] ResolveGateEndpoints(string[] endpoints, string webHost, int configuredPort, int defaultPort)
        {
            int effectiveDefault = (configuredPort >= 1 && configuredPort <= 65535) ? configuredPort : defaultPort;
            bool forceCustomPort = configuredPort >= 1 && configuredPort <= 65535 && configuredPort != defaultPort;

            if (endpoints == null || endpoints.Length == 0)
            {
                return string.IsNullOrWhiteSpace(webHost)
                    ? endpoints
                    : new[] { FormatEndpoint(webHost, effectiveDefault) };
            }

            var result = new string[endpoints.Length];
            for (int i = 0; i < endpoints.Length; i++)
            {
                string raw = (endpoints[i] ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(raw))
                {
                    result[i] = string.IsNullOrWhiteSpace(webHost) ? raw : FormatEndpoint(webHost, effectiveDefault);
                    continue;
                }

                TrySplitHostPort(raw, out string host, out int port);
                if ((string.IsNullOrEmpty(host) || IsLoopbackOrUnspecified(host)) &&
                    !string.IsNullOrWhiteSpace(webHost) &&
                    !IsLoopbackOrUnspecified(webHost))
                {
                    host = webHost;
                }

                if (forceCustomPort || port <= 0 || port > 65535)
                {
                    port = effectiveDefault;
                }

                result[i] = FormatEndpoint(host, port);
            }
            return result;
        }

        public static bool IsLoopbackOrUnspecified(string host)
        {
            if (string.IsNullOrWhiteSpace(host))
                return true;

            string h = host.Trim().Trim('[', ']');
            if (IPAddress.TryParse(h, out var ip))
                return IPAddress.IsLoopback(ip) || IPAddress.Any.Equals(ip) || IPAddress.IPv6Any.Equals(ip);

            return string.Equals(h, string.Concat("local", "host"), StringComparison.OrdinalIgnoreCase);
        }

        public static bool TrySplitHostPort(string endpoint, out string host, out int port)
        {
            host = string.Empty;
            port = 0;
            if (string.IsNullOrWhiteSpace(endpoint))
                return false;

            string s = endpoint.Trim();
            if (s.StartsWith("[", StringComparison.Ordinal))
            {
                int close = s.IndexOf(']');
                if (close > 0)
                {
                    host = s.Substring(1, close - 1);
                    if (close + 2 <= s.Length && s[close + 1] == ':')
                        int.TryParse(s.Substring(close + 2), out port);
                    return true;
                }
            }

            int colon = s.LastIndexOf(':');
            if (colon > 0 && s.IndexOf(':') == colon)
            {
                host = s.Substring(0, colon);
                int.TryParse(s.Substring(colon + 1), out port);
                return true;
            }

            host = s;
            return true;
        }

        public static IPAddress ResolveIpAddress(string hostOrIp)
        {
            if (string.IsNullOrWhiteSpace(hostOrIp))
                throw new ArgumentException("Host cannot be empty", nameof(hostOrIp));

            string clean = hostOrIp.Trim().Trim('[', ']');
            if (IPAddress.TryParse(clean, out var parsed))
                return parsed;

            var addresses = Dns.GetHostAddresses(clean);
            if (addresses == null || addresses.Length == 0)
                throw new SocketException((int)SocketError.HostNotFound);

            for (int i = 0; i < addresses.Length; i++)
            {
                if (addresses[i].AddressFamily == AddressFamily.InterNetwork)
                    return addresses[i];
            }
            return addresses[0];
        }

        private static string FormatEndpoint(string host, int port)
        {
            string h = (host ?? string.Empty).Trim();
            if (h.Contains(":") && !h.StartsWith("[", StringComparison.Ordinal))
                h = "[" + h + "]";
            return h + ":" + port;
        }

        private static bool AuthorityHasExplicitPort(string url)
        {
            int schemeSep = url.IndexOf("://", StringComparison.Ordinal);
            if (schemeSep < 0)
                return false;

            int authStart = schemeSep + 3;
            int authEnd = url.IndexOf('/', authStart);
            string authority = authEnd < 0 ? url.Substring(authStart) : url.Substring(authStart, authEnd - authStart);
            if (authority.StartsWith("[", StringComparison.Ordinal))
            {
                int close = authority.IndexOf(']');
                return close >= 0 && close + 1 < authority.Length && authority[close + 1] == ':';
            }
            return authority.IndexOf(':') >= 0;
        }

        public static int? ParseClientRelease(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return null;

            string s = raw.Trim();
            int dash = s.LastIndexOf('-');
            if (dash >= 0 && dash + 1 < s.Length)
                s = s.Substring(dash + 1);

            return int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out int rel) && rel > 0
                ? rel
                : (int?)null;
        }

        public static string ExtractStateJsonVersion(string jsonPrefix)
        {
            if (string.IsNullOrEmpty(jsonPrefix))
                return string.Empty;

            var m = StateVersionRegex.Match(jsonPrefix);
            return m.Success ? m.Groups[1].Value.Trim() : string.Empty;
        }

        public static string ReadStateJsonVersion(string statePath)
        {
            if (string.IsNullOrEmpty(statePath))
                return string.Empty;

            try
            {
                if (!File.Exists(statePath))
                    return string.Empty;

                using var reader = new StreamReader(statePath);
                char[] buf = new char[4096];
                int n = reader.Read(buf, 0, buf.Length);
                return n > 0 ? ExtractStateJsonVersion(new string(buf, 0, n)) : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        public static string ResolveClientVersion(IEnumerable<string> statePaths, string serverVersionFallback)
        {
            if (statePaths != null)
            {
                foreach (string path in statePaths)
                {
                    string v = ReadStateJsonVersion(path);
                    if (!string.IsNullOrEmpty(v))
                        return v;
                }
            }

            return ParseClientRelease(serverVersionFallback).HasValue
                ? serverVersionFallback.Trim()
                : string.Empty;
        }

        private static bool HasSafeUrlCharacters(string value)
        {
            if (string.IsNullOrEmpty(value))
                return false;

            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (char.IsControl(c) || char.IsWhiteSpace(c) || c == '\\' || c == '#')
                    return false;
            }
            return true;
        }
    }
}
