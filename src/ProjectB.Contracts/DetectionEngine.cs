using System.Security.Cryptography;
using System.Text;

namespace ProjectB.Contracts;

public sealed class DetectionOptions
{
    public int KillBurstMinimum { get; init; } = 3;
    public ulong KillBurstWindowTicks { get; init; } = 160;
    public int DamageBurstMinimum { get; init; } = 8;
    public ulong DamageBurstWindowTicks { get; init; } = 64;
    public int HeadshotSampleMinimum { get; init; } = 8;
    public double HeadshotRatioMinimum { get; init; } = 0.875;

    public static DetectionOptions FromEnvironment()
    {
        static int ReadInt(string name, int fallback, int minimum, int maximum) =>
            int.TryParse(Environment.GetEnvironmentVariable(name), out var value)
                ? Math.Clamp(value, minimum, maximum)
                : fallback;

        static ulong ReadUInt64(string name, ulong fallback, ulong minimum, ulong maximum) =>
            ulong.TryParse(Environment.GetEnvironmentVariable(name), out var value)
                ? Math.Clamp(value, minimum, maximum)
                : fallback;

        static double ReadRatio(string name, double fallback) =>
            double.TryParse(Environment.GetEnvironmentVariable(name), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var value) && double.IsFinite(value)
                ? Math.Clamp(value, 0.5, 1.0)
                : fallback;

        return new DetectionOptions
        {
            KillBurstMinimum = ReadInt("PROJECTB_DETECTION_KILL_MINIMUM", 3, 2, 10),
            KillBurstWindowTicks = ReadUInt64("PROJECTB_DETECTION_KILL_WINDOW_TICKS", 160, 32, 2048),
            DamageBurstMinimum = ReadInt("PROJECTB_DETECTION_DAMAGE_MINIMUM", 8, 3, 30),
            DamageBurstWindowTicks = ReadUInt64("PROJECTB_DETECTION_DAMAGE_WINDOW_TICKS", 64, 16, 1024),
            HeadshotSampleMinimum = ReadInt("PROJECTB_DETECTION_HEADSHOT_SAMPLE", 8, 5, 30),
            HeadshotRatioMinimum = ReadRatio("PROJECTB_DETECTION_HEADSHOT_RATIO", 0.875)
        };
    }
}

/// <summary>
/// Produces review candidates from authenticated dedicated-server events. A signal is not a cheating verdict.
/// </summary>
public sealed class DetectionEngine
{
    public const string EvidenceLimitations =
        "Indicador estatístico, não prova uso de trapaça. Considere demo, POV, contexto da rodada, tickrate e latência antes de qualquer conclusão.";

    private readonly object _gate = new();
    private readonly DetectionOptions _options;
    private readonly Dictionary<(string ServerId, string MatchId), List<MatchEvent>> _history = new();
    private readonly HashSet<string> _seenEventIds = new(StringComparer.Ordinal);
    private readonly Queue<string> _seenOrder = new();
    private readonly HashSet<string> _emittedSignalIds = new(StringComparer.Ordinal);

    public DetectionEngine(DetectionOptions? options = null)
    {
        _options = options ?? DetectionOptions.FromEnvironment();
    }

    public IReadOnlyList<DetectionRuleDescription> GetRules() =>
        new[]
        {
            new DetectionRuleDescription(
                "rapid_kill_cluster",
                "Eliminações em sequência curta",
                "Eliminações do mesmo jogador na mesma rodada dentro de uma janela de ticks.",
                $"{_options.KillBurstMinimum} eliminações / {_options.KillBurstWindowTicks} ticks",
                "Destaca sequências concentradas para revisão com a demo e o contexto da partida.",
                EvidenceLimitations),
            new DetectionRuleDescription(
                "damage_cadence",
                "Volume de dano concentrado",
                "Eventos de dano do mesmo jogador na mesma rodada dentro de uma janela curta.",
                $"{_options.DamageBurstMinimum} eventos / {_options.DamageBurstWindowTicks} ticks",
                "Mostra uma concentração incomum de registros de dano do servidor.",
                "Rajadas, spray, múltiplos alvos, tickrate e latência podem explicar o padrão. Não é um veredito."),
            new DetectionRuleDescription(
                "headshot_concentration",
                "Concentração de headshots",
                "Proporção de headshots na amostra recente de eliminações do jogador na partida.",
                $"{_options.HeadshotSampleMinimum} eliminações · {_options.HeadshotRatioMinimum:P0} ou mais",
                "Aponta uma amostra com concentração elevada de headshots registrada pelo servidor.",
                "Amostras pequenas, estilo de jogo, arma, nível da partida e acaso alteram a proporção. Não é um veredito.")
        };

    public IReadOnlyList<DetectionSignal> Evaluate(IEnumerable<MatchEvent> incoming)
    {
        var generated = new List<DetectionSignal>();
        lock (_gate)
        {
            foreach (var item in incoming.OrderBy(item => item.OccurredAtUtc).ThenBy(item => item.Sequence))
            {
                if (string.IsNullOrWhiteSpace(item.EventId))
                    continue;

                var seenKey = $"{item.ServerId}:{item.EventId}";
                if (!_seenEventIds.Add(seenKey))
                    continue;

                _seenOrder.Enqueue(seenKey);
                while (_seenOrder.Count > 5000)
                    _seenEventIds.Remove(_seenOrder.Dequeue());

                var key = (item.ServerId, item.MatchId);
                if (!_history.TryGetValue(key, out var history))
                {
                    history = new List<MatchEvent>();
                    _history[key] = history;
                }

                history.Add(item);
                if (history.Count > 2500)
                    history.RemoveRange(0, history.Count - 2500);

                if (item.Type == MatchEventTypes.PlayerDied && !string.IsNullOrWhiteSpace(item.ActorPlayerId))
                {
                    EvaluateKillBurst(history, item, generated);
                    EvaluateHeadshotConcentration(history, item, generated);
                }
                else if (item.Type == MatchEventTypes.PlayerDamaged && !string.IsNullOrWhiteSpace(item.ActorPlayerId))
                {
                    EvaluateDamageBurst(history, item, generated);
                }
            }
        }
        return generated;
    }

    private void EvaluateKillBurst(List<MatchEvent> history, MatchEvent current, ICollection<DetectionSignal> generated)
    {
        var kills = history
            .Where(item => item.Type == MatchEventTypes.PlayerDied &&
                           item.RoundNumber == current.RoundNumber &&
                           string.Equals(item.ActorPlayerId, current.ActorPlayerId, StringComparison.Ordinal) &&
                           item.Tick <= current.Tick &&
                           current.Tick - item.Tick <= _options.KillBurstWindowTicks)
            .OrderBy(item => item.Tick)
            .ThenBy(item => item.Sequence)
            .ToArray();

        if (kills.Length < _options.KillBurstMinimum)
            return;

        var evidence = kills.TakeLast(_options.KillBurstMinimum).ToArray();
        var id = BuildSignalId(
            "rapid_kill_cluster",
            current.ServerId,
            current.MatchId,
            current.ActorPlayerId!,
            current.RoundNumber.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (!_emittedSignalIds.Add(id))
            return;

        generated.Add(CreateSignal(
            id,
            "rapid_kill_cluster",
            "Eliminações em sequência curta",
            current,
            evidence,
            $"{current.ActorDisplayName ?? "Jogador"} registrou {evidence.Length} eliminações em uma janela de {current.Tick - evidence[0].Tick} ticks.",
            $"{_options.KillBurstMinimum} eliminações em até {_options.KillBurstWindowTicks} ticks."));
    }

    private void EvaluateDamageBurst(List<MatchEvent> history, MatchEvent current, ICollection<DetectionSignal> generated)
    {
        var damage = history
            .Where(item => item.Type == MatchEventTypes.PlayerDamaged &&
                           item.RoundNumber == current.RoundNumber &&
                           string.Equals(item.ActorPlayerId, current.ActorPlayerId, StringComparison.Ordinal) &&
                           item.Tick <= current.Tick &&
                           current.Tick - item.Tick <= _options.DamageBurstWindowTicks)
            .OrderBy(item => item.Tick)
            .ThenBy(item => item.Sequence)
            .ToArray();

        if (damage.Length < _options.DamageBurstMinimum)
            return;

        var evidence = damage.TakeLast(_options.DamageBurstMinimum).ToArray();
        var id = BuildSignalId(
            "damage_cadence",
            current.ServerId,
            current.MatchId,
            current.ActorPlayerId!,
            current.RoundNumber.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (!_emittedSignalIds.Add(id))
            return;

        generated.Add(CreateSignal(
            id,
            "damage_cadence",
            "Volume de dano concentrado",
            current,
            evidence,
            $"{current.ActorDisplayName ?? "Jogador"} gerou {evidence.Length} eventos de dano em uma janela de {current.Tick - evidence[0].Tick} ticks.",
            $"{_options.DamageBurstMinimum} eventos de dano em até {_options.DamageBurstWindowTicks} ticks."));
    }

    private void EvaluateHeadshotConcentration(List<MatchEvent> history, MatchEvent current, ICollection<DetectionSignal> generated)
    {
        var kills = history
            .Where(item => item.Type == MatchEventTypes.PlayerDied &&
                           string.Equals(item.ActorPlayerId, current.ActorPlayerId, StringComparison.Ordinal) &&
                           item.Tick <= current.Tick)
            .OrderBy(item => item.Tick)
            .ThenBy(item => item.Sequence)
            .TakeLast(_options.HeadshotSampleMinimum)
            .ToArray();

        if (kills.Length < _options.HeadshotSampleMinimum)
            return;

        var headshots = kills.Count(item => item.Headshot == true);
        var ratio = (double)headshots / kills.Length;
        if (ratio < _options.HeadshotRatioMinimum)
            return;

        var id = BuildSignalId(
            "headshot_concentration",
            current.ServerId,
            current.MatchId,
            current.ActorPlayerId!);
        if (!_emittedSignalIds.Add(id))
            return;

        generated.Add(CreateSignal(
            id,
            "headshot_concentration",
            "Concentração de headshots",
            current,
            kills,
            $"{current.ActorDisplayName ?? "Jogador"} registrou {headshots}/{kills.Length} headshots ({ratio:P0}) na amostra recente de eliminações.",
            $"Amostra mínima de {_options.HeadshotSampleMinimum} eliminações e proporção mínima de {_options.HeadshotRatioMinimum:P0}."));
    }

    private static DetectionSignal CreateSignal(
        string id,
        string ruleId,
        string title,
        MatchEvent current,
        IReadOnlyList<MatchEvent> evidence,
        string explanation,
        string threshold)
    {
        return new DetectionSignal
        {
            SignalId = id,
            ServerId = current.ServerId,
            MatchId = current.MatchId,
            MapName = current.MapName,
            RuleId = ruleId,
            Title = title,
            Severity = "review",
            Explanation = explanation,
            ThresholdSummary = threshold,
            Limitations = EvidenceLimitations,
            CreatedAtUtc = current.OccurredAtUtc,
            RoundNumber = current.RoundNumber,
            FirstTick = evidence.Min(item => item.Tick),
            LastTick = evidence.Max(item => item.Tick),
            ActorPlayerId = current.ActorPlayerId,
            ActorDisplayName = current.ActorDisplayName,
            Evidence = evidence.Select(item => new DetectionEvidence
            {
                EventId = item.EventId,
                Tick = item.Tick,
                EventType = item.Type,
                OccurredAtUtc = item.OccurredAtUtc,
                Description = item.Description
            }).ToArray()
        };
    }

    private static string BuildSignalId(string rule, params string[] parts)
    {
        var source = rule + ":" + string.Join(":", parts);
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(source));
        return Convert.ToHexString(digest.AsSpan(0, 12)).ToLowerInvariant();
    }
}
