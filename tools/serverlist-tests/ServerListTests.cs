using System.Net;
using System.Text.Json;
using Ro3Ios.Hooks;

namespace Ro3Ios.ServerList.Tests;

public sealed class ServerListTests
{
    static string RepoRoot()
    {
        // test bin -> tools/serverlist-tests/bin/... -> repo root
        var dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "unity-template", "Assets", "Shell", "Resources", "Ro3Servers.json")))
            dir = Path.GetDirectoryName(dir);
        return dir ?? throw new InvalidOperationException("repo root not found");
    }

    static JsonDocument LoadBuiltin()
    {
        var path = Path.Combine(RepoRoot(), "unity-template", "Assets", "Shell", "Resources", "Ro3Servers.json");
        return JsonDocument.Parse(File.ReadAllText(path));
    }

    static bool PortIsValid(int port) => port is >= 1 and <= 65535;

    (string Id, string Name, string WebBase, int Http, int Micro, int Game, string Version, bool Editable) Parse(JsonElement e)
    {
        return (
            e.GetProperty("id").GetString()!,
            e.GetProperty("name").GetString()!,
            e.GetProperty("webBase").GetString()!,
            e.GetProperty("httpPort").GetInt32(),
            e.GetProperty("microGatePort").GetInt32(),
            e.GetProperty("gameGatePort").GetInt32(),
            e.GetProperty("version").GetString()!,
            e.GetProperty("editable").GetBoolean()
        );
    }

    [Fact]
    public void BuiltinServersJsonParses()
    {
        using var doc = LoadBuiltin();
        var servers = doc.RootElement.GetProperty("servers");
        Assert.True(servers.GetArrayLength() >= 2, "expected at least the Lro3 and DawnRO3 entries");
    }

    [Fact]
    public void Lro3EntryIsCompleteAndDefault()
    {
        using var doc = LoadBuiltin();
        var lro3 = doc.RootElement.GetProperty("servers").EnumerateArray().First(s => s.GetProperty("id").GetString() == "lro3");
        var e = Parse(lro3);
        Assert.Equal("Lro3 — Lagnarok Online", e.Name);
        Assert.Equal("https://lagnarok.online", e.WebBase);
        Assert.Equal(5380, e.Http);
        Assert.Equal(20000, e.Micro);
        Assert.Equal(33100, e.Game);
        Assert.Equal("official-140105", e.Version);
        Assert.False(e.Editable);
    }

    [Fact]
    public void DawnRo3EntryHasEditablePorts()
    {
        using var doc = LoadBuiltin();
        var dawn = doc.RootElement.GetProperty("servers").EnumerateArray().First(s => s.GetProperty("id").GetString() == "dawnro3");
        var e = Parse(dawn);
        Assert.Equal("https://dawnro3.com", e.WebBase);
        Assert.All(new[] { e.Http, e.Micro, e.Game }, p => Assert.True(PortIsValid(p)));
        Assert.True(e.Editable);
    }

    [Fact]
    public void ChroniclesEntryIsCompleteAndResolvesHttpPort()
    {
        using var doc = LoadBuiltin();
        var chronicles = doc.RootElement.GetProperty("servers").EnumerateArray().First(s => s.GetProperty("id").GetString() == "chronicles");
        var e = Parse(chronicles);
        Assert.Equal("Chronicles RO", e.Name);
        Assert.Equal("http://89.117.75.68", e.WebBase);
        Assert.Equal("http://89.117.75.68:5380", ServerEndpoints.ResolveWebBase(e.WebBase, e.Http));
        Assert.All(new[] { e.Http, e.Micro, e.Game }, p => Assert.True(PortIsValid(p)));
        Assert.True(e.Editable);
    }

    [Fact]
    public void AllEntriesHaveValidIdsHostsAndPorts()
    {
        using var doc = LoadBuiltin();
        foreach (var s in doc.RootElement.GetProperty("servers").EnumerateArray())
        {
            var e = Parse(s);
            Assert.False(string.IsNullOrWhiteSpace(e.Id));
            Assert.False(string.IsNullOrWhiteSpace(e.Name));
            Assert.True(Uri.TryCreate(e.WebBase, UriKind.Absolute, out var uri) &&
                        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp),
                        $"unexpected scheme for {e.Id}: {e.WebBase}");
            Assert.All(new[] { e.Http, e.Micro, e.Game }, p => Assert.True(PortIsValid(p)));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(65536)]
    [InlineData(100000)]
    public void InvalidPortsAreRejected(int port)
    {
        Assert.False(PortIsValid(port));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5380)]
    [InlineData(20000)]
    [InlineData(33100)]
    [InlineData(65535)]
    public void ValidPortsAreAccepted(int port)
    {
        Assert.True(PortIsValid(port));
    }

    [Fact]
    public void CustomServersJsonRoundTrips()
    {
        // Mirrors the runtime shape of Documents/custom-servers.json written by
        // both the native store and Servers.cs ({ "servers": [ ... ] }) so
        // UnityEngine.JsonUtility.FromJson<ServerList> reads it identically.
        var payload = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["servers"] = new[]
            {
                new Dictionary<string, object>
                {
                    ["id"] = "custom-1",
                    ["name"] = "Mi servidor",
                    ["webBase"] = "https://mi-ro3.example",
                    ["httpPort"] = 5380,
                    ["microGatePort"] = 20001,
                    ["gameGatePort"] = 33101,
                    ["version"] = "RO3Emu",
                    ["editable"] = true,
                    ["custom"] = true
                }
            }
        });

        using var doc = JsonDocument.Parse(payload);
        var servers = doc.RootElement.GetProperty("servers");
        Assert.Equal(1, servers.GetArrayLength());
        var first = servers[0];
        Assert.Equal("custom-1", first.GetProperty("id").GetString());
        Assert.Equal(33101, first.GetProperty("gameGatePort").GetInt32());
        Assert.True(first.GetProperty("custom").GetBoolean());
    }

    [Fact]
    public void ServerEntryShapeMatchesUnityJsonUtilityFields()
    {
        // JsonUtility maps public fields only; ServerEntry declares exactly these.
        var expected = new[]
        {
            "id", "name", "webBase", "httpPort", "microGatePort", "gameGatePort", "version", "editable", "custom"
        };
        using var doc = LoadBuiltin();
        var first = doc.RootElement.GetProperty("servers")[0];
        foreach (var field in expected)
        {
            Assert.True(first.TryGetProperty(field, out _), $"builtin json missing field '{field}' expected by ServerEntry");
        }
    }

    [Theory]
    [InlineData("https://lagnarok.online", 5380, "https://lagnarok.online")]
    [InlineData("https://dawnro3.com/", 5380, "https://dawnro3.com")]
    [InlineData("https://dawnro3.com", 8443, "https://dawnro3.com:8443")]
    [InlineData("https://dawnro3.com:9443", 8443, "https://dawnro3.com:9443")]
    [InlineData("http://192.168.1.50", 5380, "http://192.168.1.50:5380")]
    [InlineData("http://192.168.1.50", 80, "http://192.168.1.50")]
    [InlineData("custom.ro3.example", 5380, "https://custom.ro3.example")]
    public void ResolveWebBaseHandlesTlsDefaultVsCustomHttpPorts(string raw, int httpPort, string expected)
    {
        Assert.Equal(expected, ServerEndpoints.ResolveWebBase(raw, httpPort));
    }

    [Fact]
    public void AllowedHttpUrlsFollowSelectedServer()
    {
        const string dawn = "https://dawnro3.com";
        Assert.True(ServerEndpoints.IsAllowedHttpGet(dawn, ServerEndpoints.ServerListUrl(dawn)));
        Assert.True(ServerEndpoints.IsAllowedHttpGet(dawn, "https://dawnro3.com/notice-list?notice_type=3&language=en"));
        Assert.True(ServerEndpoints.IsAllowedHttpGet(dawn, "https://dawnro3.com/notice-detail?id=1"));
        Assert.False(ServerEndpoints.IsAllowedHttpGet(dawn, "https://lagnarok.online/notice-list?notice_type=3"));
        Assert.False(ServerEndpoints.IsAllowedHttpGet(dawn, "https://dawnro3.com/notice-list#frag"));
        Assert.False(ServerEndpoints.IsAllowedHttpGet(dawn, "https://dawnro3.com/other-endpoint"));

        Assert.True(ServerEndpoints.IsAllowedRedemptionPost(dawn, "https://dawnro3.com/gift-card/use/v2"));
        Assert.False(ServerEndpoints.IsAllowedRedemptionPost(dawn, "https://lagnarok.online/gift-card/use/v2"));
    }

    [Fact]
    public void ResolveGateEndpointsAppliesCustomPortsAndRewritesLoopbackHost()
    {
        // Standard ports stay as server returned them (even if server uses non-default port) when configured port is default.
        Assert.Equal(
            new[] { "203.0.113.10:20555" },
            ServerEndpoints.ResolveGateEndpoints(new[] { "203.0.113.10:20555" }, "dawnro3.com", 20000, 20000));

        // Explicit custom port overrides server-returned port.
        Assert.Equal(
            new[] { "203.0.113.10:20001" },
            ServerEndpoints.ResolveGateEndpoints(new[] { "203.0.113.10:20000" }, "dawnro3.com", 20001, 20000));

        // Loopback host returned behind reverse proxy is rescued using selected WebHost.
        string loopbackGate = IPAddress.Loopback + ":33100";
        Assert.Equal(
            new[] { "dawnro3.com:33101" },
            ServerEndpoints.ResolveGateEndpoints(new[] { loopbackGate }, "dawnro3.com", 33101, 33100));

        // Empty list falls back to WebHost + configured port.
        Assert.Equal(
            new[] { "dawnro3.com:33100" },
            ServerEndpoints.ResolveGateEndpoints(Array.Empty<string>(), "dawnro3.com", 33100, 33100));
    }

    [Fact]
    public void TrySplitHostPortHandlesIpv4HostnameAndIpv6()
    {
        Assert.True(ServerEndpoints.TrySplitHostPort("192.168.1.2:33100", out var h1, out var p1));
        Assert.Equal("192.168.1.2", h1);
        Assert.Equal(33100, p1);

        Assert.True(ServerEndpoints.TrySplitHostPort("dawnro3.com:20000", out var h2, out var p2));
        Assert.Equal("dawnro3.com", h2);
        Assert.Equal(20000, p2);

        Assert.True(ServerEndpoints.TrySplitHostPort("[2001:db8::1]:33100", out var h3, out var p3));
        Assert.Equal("2001:db8::1", h3);
        Assert.Equal(33100, p3);
    }

    [Theory]
    [InlineData("official-140104", 140104)]
    [InlineData("140105", 140105)]
    [InlineData("Genesis (RO3Emu)", null)]
    [InlineData("RO3Emu", null)]
    [InlineData("", null)]
    public void ParseClientReleaseExtractsNumericSequence(string raw, int? expected)
    {
        Assert.Equal(expected, ServerEndpoints.ParseClientRelease(raw));
    }

    [Fact]
    public void ResolveClientVersionPrefersInstalledStateThenNumericServerFallback()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "ro3ios-ver-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string patchState = Path.Combine(tempDir, "patch-state.json");
            string launcherState = Path.Combine(tempDir, "launcher-state.json");
            File.WriteAllText(patchState, "{\"version\":\"official-140105\",\"complete\":true,\"files\":{}}");
            File.WriteAllText(launcherState, "{\"version\":\"official-140104\"}");

            Assert.Equal(
                "official-140105",
                ServerEndpoints.ResolveClientVersion(new[] { patchState, launcherState }, "official-140104"));

            File.Delete(patchState);
            Assert.Equal(
                "official-140104",
                ServerEndpoints.ResolveClientVersion(new[] { patchState, launcherState }, "official-140103"));

            File.Delete(launcherState);
            Assert.Equal(
                "official-140104",
                ServerEndpoints.ResolveClientVersion(new[] { patchState, launcherState }, "official-140104"));

            Assert.Equal(
                string.Empty,
                ServerEndpoints.ResolveClientVersion(new[] { patchState, launcherState }, "RO3Emu"));
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }
}
