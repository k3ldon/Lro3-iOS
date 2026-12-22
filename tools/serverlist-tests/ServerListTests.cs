using System.Text.Json;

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
        Assert.Equal("official-140104", e.Version);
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
    public void AllEntriesHaveValidIdsHostsAndPorts()
    {
        using var doc = LoadBuiltin();
        foreach (var s in doc.RootElement.GetProperty("servers").EnumerateArray())
        {
            var e = Parse(s);
            Assert.False(string.IsNullOrWhiteSpace(e.Id));
            Assert.False(string.IsNullOrWhiteSpace(e.Name));
            Assert.StartsWith("https://", e.WebBase);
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
}
