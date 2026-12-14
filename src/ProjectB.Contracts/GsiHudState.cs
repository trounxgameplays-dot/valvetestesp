using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace ProjectB.Contracts;

/// <summary>
/// Safe subset of Counter-Strike 2 Game State Integration data used by the desktop HUD.
/// No allplayers_* blocks are requested or projected into this model.
/// </summary>
public sealed record GsiHudSnapshot
{
    public DateTimeOffset UpdatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public string? ProviderSteamId { get; init; }
    public string? MapName { get; init; }
    public string? MapPhase { get; init; }
    public string? RoundPhase { get; init; }
    public int? RoundNumber { get; init; }
    public int? CtScore { get; init; }
    public int? TScore { get; init; }
    public string? PlayerName { get; init; }
    public int? Health { get; init; }
    public int? Armor { get; init; }
    public int? Money { get; init; }
    public int? Kills { get; init; }
    public int? Assists { get; init; }
    public int? Deaths { get; init; }
    public int? Mvps { get; init; }
    public int? Score { get; init; }
    public bool? Helmet { get; init; }
    public bool? DefuseKit { get; init; }
    public string? ActiveWeapon { get; init; }
    public int? AmmoClip { get; init; }
    public int? AmmoReserve { get; init; }
    public bool HasPlayerData => Health.HasValue || PlayerName is not null || ActiveWeapon is not null;
    public bool IsAlive => Health.GetValueOrDefault() > 0;
}

public sealed class GsiStateAccumulator
{
    private readonly object _gate = new();
    private JsonObject _state = new();

    public bool TryApply(
        string json,
        string expectedToken,
        out GsiHudSnapshot snapshot,
        out string error)
    {
        snapshot = new GsiHudSnapshot();
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(json) || json.Length > 256_000)
        {
            error = "invalid_or_oversized_payload";
            return false;
        }

        JsonObject incoming;
        try
        {
            incoming = JsonNode.Parse(json) as JsonObject
                ?? throw new FormatException("GSI root must be a JSON object.");
        }
        catch (Exception exception) when (exception is System.Text.Json.JsonException or FormatException)
        {
            error = "invalid_json";
            return false;
        }

        var suppliedToken = ReadString(Child(Child(incoming, "auth"), "token")) ?? string.Empty;
        if (!TokenMatches(suppliedToken, expectedToken))
        {
            error = "invalid_gsi_token";
            return false;
        }

        lock (_gate)
        {
            // CS2 sends delta updates. Merge only current and newly-added values;
            // "previously" contains old values and must never overwrite the current state.
            Merge(_state, incoming);
            if (incoming["added"] is JsonObject added)
                Merge(_state, added);
            snapshot = Project(_state);
        }

        return true;
    }

    private static void Merge(JsonObject target, JsonObject source)
    {
        foreach (var pair in source)
        {
            if (pair.Key is "auth" or "previously" or "added")
                continue;

            if (pair.Value is JsonObject sourceObject)
            {
                if (target[pair.Key] is not JsonObject targetObject)
                {
                    targetObject = new JsonObject();
                    target[pair.Key] = targetObject;
                }

                Merge(targetObject, sourceObject);
            }
            else
            {
                target[pair.Key] = pair.Value?.DeepClone();
            }
        }
    }

    private static GsiHudSnapshot Project(JsonObject state)
    {
        var provider = Child(state, "provider");
        var map = Child(state, "map");
        var round = Child(state, "round");
        var player = Child(state, "player");
        var playerState = Child(player, "state");
        var matchStats = Child(player, "match_stats");
        var weapons = Child(player, "weapons");

        string? activeWeapon = null;
        int? clip = null;
        int? reserve = null;

        if (weapons is JsonObject weaponObject)
        {
            foreach (var weapon in weaponObject)
            {
                if (!string.Equals(ReadString(Child(weapon.Value, "state")), "active", StringComparison.OrdinalIgnoreCase))
                    continue;

                activeWeapon = ReadString(Child(weapon.Value, "name"));
                if (string.IsNullOrWhiteSpace(activeWeapon))
                    activeWeapon = weapon.Key.StartsWith("weapon_", StringComparison.OrdinalIgnoreCase)
                        ? weapon.Key[7..]
                        : weapon.Key;
                clip = ReadInt(Child(weapon.Value, "ammo_clip"));
                reserve = ReadInt(Child(weapon.Value, "ammo_reserve"));
                break;
            }
        }

        return new GsiHudSnapshot
        {
            UpdatedAtUtc = DateTimeOffset.UtcNow,
            ProviderSteamId = ReadString(Child(provider, "steamid")),
            MapName = ReadString(Child(map, "name")),
            MapPhase = ReadString(Child(map, "phase")),
            RoundPhase = ReadString(Child(round, "phase")),
            RoundNumber = ReadInt(Child(map, "round")),
            CtScore = ReadInt(Child(Child(map, "team_ct"), "score")),
            TScore = ReadInt(Child(Child(map, "team_t"), "score")),
            PlayerName = ReadString(Child(player, "name")),
            Health = ReadInt(Child(playerState, "health")),
            Armor = ReadInt(Child(playerState, "armor")),
            Money = ReadInt(Child(playerState, "money")),
            Helmet = ReadBool(Child(playerState, "helmet")),
            DefuseKit = ReadBool(Child(playerState, "defusekit")),
            Kills = ReadInt(Child(matchStats, "kills")),
            Assists = ReadInt(Child(matchStats, "assists")),
            Deaths = ReadInt(Child(matchStats, "deaths")),
            Mvps = ReadInt(Child(matchStats, "mvps")),
            Score = ReadInt(Child(matchStats, "score")),
            ActiveWeapon = activeWeapon,
            AmmoClip = clip,
            AmmoReserve = reserve
        };
    }

    private static JsonNode? Child(JsonNode? parent, string key) =>
        parent is JsonObject obj && obj.TryGetPropertyValue(key, out var value) ? value : null;

    private static bool TokenMatches(string supplied, string expected)
    {
        if (string.IsNullOrWhiteSpace(supplied) || string.IsNullOrWhiteSpace(expected))
            return false;

        var suppliedBytes = Encoding.UTF8.GetBytes(supplied);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        return suppliedBytes.Length == expectedBytes.Length &&
               CryptographicOperations.FixedTimeEquals(suppliedBytes, expectedBytes);
    }

    private static string? ReadString(JsonNode? node)
    {
        if (node is null)
            return null;
        var value = node.ToString();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static int? ReadInt(JsonNode? node)
    {
        if (node is null)
            return null;
        if (node is JsonValue value && value.TryGetValue<int>(out var parsed))
            return parsed;
        return int.TryParse(node.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result)
            ? result
            : null;
    }

    private static bool? ReadBool(JsonNode? node)
    {
        if (node is null)
            return null;
        if (node is JsonValue value && value.TryGetValue<bool>(out var parsed))
            return parsed;
        return bool.TryParse(node.ToString(), out var result) ? result : null;
    }
}
