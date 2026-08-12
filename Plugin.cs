using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Injection;
using ProjectM;
using ProjectM.Network;
using ProjectM.UI;
using SangrisInterface.Patches;
using System.Text.RegularExpressions;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BossRespawnOverlay;

internal sealed class BossDefinition
{
    internal BossDefinition(string displayName, int level, string? commandName = null)
    {
        var resolvedCommandName = commandName ?? displayName.ToLowerInvariant();
        if (resolvedCommandName.Equals("bar~ao", StringComparison.OrdinalIgnoreCase))
        {
            resolvedCommandName = "bar\u00e3o";
            displayName = "Bar\u00e3o";
        }

        DisplayName = displayName;
        Level = level;
        CommandName = resolvedCommandName;
    }

    internal string DisplayName { get; }
    internal int Level { get; }
    internal string CommandName { get; }
}

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
[BepInDependency("SangrisInterface", BepInDependency.DependencyFlags.HardDependency)]
public sealed class Plugin : BasePlugin
{
    public const string PluginGuid = "sangriafalls.vrising.bossrespawnoverlay";
    public const string PluginName = "Boss Respawn Overlay";
    public const string PluginVersion = "0.4.15";

    internal static readonly BossDefinition[] DefaultBosses =
    [
        new("Keely", 30),
        new("Errol", 30),
        new("Rufus", 30),
        new("Grayson", 37),
        new("Goreswine", 37),
        new("Lidia", 40),
        new("Clive", 40),
        new("Finn", 42),
        new("Polora", 45),
        new("Kodia", 45),
        new("Nicolau", 45),
        new("Quincey", 47),
        new("Beatrice", 50),
        new("Vincent", 54),
        new("Christina", 54),
        new("Tristan", 54),
        new("Erwin", 56),
        new("Kriig", 57),
        new("Leandra", 57),
        new("Maja", 57),
        new("Bane", 60),
        new("Grethel", 60),
        new("Meredith", 60),
        new("Terah", 63),
        new("Frostmaw", 63),
        new("Elena", 63),
        new("Gaius", 65),
        new("Cassius", 67),
        new("Jade", 67),
        new("Raziel", 67),
        new("Octavian", 68),
        new("Ziva", 70),
        new("Domina", 70),
        new("Angram", 71),
        new("Ungora", 73),
        new("Ben", 73),
        new("Foulrot", 73),
        new("Albert", 74),
        new("Willfred", 74),
        new("Cyril", 75),
        new("Magnus", 76),
        new("Barão", 80, "bar~ao"),
        new("Morian", 80),
        new("Mairwyn", 80),
        new("Henry", 84),
        new("Jakira", 85),
        new("Stavros", 85),
        new("Lucile", 86),
        new("Matka", 86),
        new("Terrorclaw", 86),
        new("Azariel", 89),
        new("Voltatia", 89),
        new("Simon", 90),
        new("Dantos", 92),
        new("Styx", 94),
        new("Gorecrusher", 94),
        new("Valencia", 94),
        new("Solarus", 96),
        new("Talzur", 96),
        new("Megara", 98),
        new("Adam", 98)
    ];

    internal static Plugin Instance { get; private set; } = null!;
    internal static BossRespawnOverlayBehaviour Behaviour { get; private set; } = null!;

    private Harmony _harmony = null!;
    private GameObject? _host;

    internal static ConfigEntry<bool> Enabled { get; private set; } = null!;
    internal static ConfigEntry<float> PollIntervalSeconds { get; private set; } = null!;
    internal static ConfigEntry<float> InitialDelaySeconds { get; private set; } = null!;
    internal static ConfigEntry<float> RightOffset { get; private set; } = null!;
    internal static ConfigEntry<float> TopOffset { get; private set; } = null!;
    internal static ConfigEntry<float> PanelWidth { get; private set; } = null!;
    internal static ConfigEntry<float> PanelHeight { get; private set; } = null!;
    internal static ConfigEntry<float> UiScale { get; private set; } = null!;
    internal static ConfigEntry<float> PositionX { get; private set; } = null!;
    internal static ConfigEntry<float> PositionY { get; private set; } = null!;
    internal static ConfigEntry<int> FontSize { get; private set; } = null!;
    internal static ConfigEntry<string> Bosses { get; private set; } = null!;
    internal static ConfigEntry<string> PinnedBosses { get; private set; } = null!;
    internal static ConfigEntry<string> ExpandedActs { get; private set; } = null!;
    internal static ConfigEntry<bool> PinnedOnly { get; private set; } = null!;
    internal static ConfigEntry<bool> SessionKillCounterEnabled { get; private set; } = null!;
    internal static ConfigEntry<bool> HighlightShortRespawnTimes { get; private set; } = null!;
    internal static ConfigEntry<bool> DoubleXpMonitorEnabled { get; private set; } = null!;
    internal static ConfigEntry<int> DoubleXpPreferredOrder { get; private set; } = null!;

    public override void Load()
    {
        Instance = this;
        Enabled = Config.Bind("General", "Enabled", true, "Exibe o contador no cliente.");
        PollIntervalSeconds = Config.Bind("General", "PollIntervalSeconds", 30f, "Intervalo entre ciclos completos de consulta.");
        InitialDelaySeconds = Config.Bind("General", "InitialDelaySeconds", 5f, "Atraso da primeira consulta depois de entrar no mundo.");
        Bosses = Config.Bind("Boss", "Bosses", string.Join(',', DefaultBosses.Select(boss => boss.CommandName)), "Bosses consultados, separados por vírgula e na ordem desejada.");
        RightOffset = Config.Bind("UI", "RightOffset", 28f, "Distância da borda direita em pixels.");
        TopOffset = Config.Bind("UI", "TopOffset", 28f, "Distância da borda superior em pixels.");
        PanelWidth = Config.Bind("UI", "PanelWidth", 420f, "Largura do painel em pixels.");
        PanelHeight = Config.Bind("UI", "PanelHeight", 650f, "Altura do painel em pixels; a lista rola quando necessário.");
        UiScale = Config.Bind("UI", "UiScale", 1f, "Escala visual; o botão alterna entre 60%, 75%, 85%, 100%, 115%, 125%, 150% e 175%.");
        PositionX = Config.Bind("UI", "PositionX", -1f, "Posição X salva; -1 usa o canto superior direito.");
        PositionY = Config.Bind("UI", "PositionY", -1f, "Posição Y salva; -1 usa o topo.");
        FontSize = Config.Bind("UI", "FontSize", 16, "Tamanho da fonte do contador.");
        ExpandedActs = Config.Bind("UI", "ExpandedActs", string.Empty, "Atos abertos na overlay, por exemplo: 1,3.");
        HighlightShortRespawnTimes = Config.Bind("UI", "HighlightShortRespawnTimes", false, "Destaca em amarelo os tempos de respawn menores que 1 minuto.");
        PinnedOnly = Config.Bind("UI", "PinnedOnly", false, "Quando ativo, esconde os atos e mostra somente os bosses fixados.");
        SessionKillCounterEnabled = Config.Bind("UI", "SessionKillCounterEnabled", false, "Mostra o contador opcional de bosses mortos nesta sessão no final do Ato 4.");
        DoubleXpMonitorEnabled = Config.Bind("UI", "DoubleXpMonitorEnabled", false, "Consulta e mostra o tempo restante de Dobro de XP no final do Ato 4.");
        DoubleXpPreferredOrder = Config.Bind("UI", "DoubleXpPreferredOrder", -1, "Posição do contador de DXP entre os preferenciais; -1 mantém o contador no final.");
        PinnedBosses = Config.Bind("Boss", "PinnedBosses", string.Empty, "Bosses preferenciais que aparecem no topo, separados por vírgula.");

        // Migra a lista curta usada pelo protótipo anterior para a lista completa.
        if (string.Equals(Bosses.Value.Trim(), "voltatia,ungora,albert,cyril", StringComparison.OrdinalIgnoreCase))
        {
            Bosses.Value = string.Join(',', DefaultBosses.Select(boss => boss.CommandName));
            Config.Save();
        }

        // Corrige o identificador antigo do Willfred e a grafia aproximada do Barão.
        var correctedBosses = string.Join(',', Bosses.Value
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(name => name.Trim().Equals("wilfred", StringComparison.OrdinalIgnoreCase)
                ? "willfred"
                : name.Trim().Equals("bar~ao", StringComparison.OrdinalIgnoreCase)
                    ? "bar\u00e3o"
                    : name.Trim()));
        if (!string.Equals(Bosses.Value, correctedBosses, StringComparison.Ordinal))
        {
            Bosses.Value = correctedBosses;
            Config.Save();
        }

        // A configuração anterior padrão tinha apenas os 30 bosses de nível 70+.
        // Se ela ainda estiver intacta, amplia para a lista completa nova sem
        // sobrescrever uma seleção personalizada do usuário.
        var previousDefault = DefaultBosses
            .Skip(DefaultBosses.Length - 30)
            .Select(boss => boss.CommandName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var configuredNames = Bosses.Value
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(name => name.Trim())
            .ToList();
        if (configuredNames.Count == previousDefault.Count &&
            configuredNames.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(previousDefault))
        {
            Bosses.Value = string.Join(',', DefaultBosses.Select(boss => boss.CommandName));
            Config.Save();
        }

        ClassInjector.RegisterTypeInIl2Cpp<BossRespawnOverlayBehaviour>();
        _harmony = new Harmony(PluginGuid);
        _harmony.PatchAll(typeof(Plugin).Assembly);

        _host = new GameObject("BossRespawnOverlayHost");
        _host.hideFlags = HideFlags.HideAndDontSave;
        Object.DontDestroyOnLoad(_host);
        Behaviour = _host.AddComponent<BossRespawnOverlayBehaviour>();

        Log.LogInfo($"{PluginName} {PluginVersion} carregado; bosses: {Bosses.Value}; polling: {PollIntervalSeconds.Value:0.#} s.");
    }

    public override bool Unload()
    {
        _harmony?.UnpatchSelf();
        if (_host != null)
        {
            Object.Destroy(_host);
            _host = null;
        }

        Behaviour = null!;
        return true;
    }

    internal static void LogUnknownMessage(string message)
    {
        Instance.Log.LogWarning($"Resposta de boss não reconhecida: {message}");
    }
}

internal sealed class BossRespawnOverlayBehaviour : MonoBehaviour
{
    private const float RequestTimeoutSeconds = 12f;
    private const string DoubleXpStatusCommand = ".dobroxp ver";
    private const float DoubleXpRetryDelaySeconds = 3f;
    private const int DoubleXpRowIndex = -2;
    // O servidor tolera a consulta individual, mas pode ignorar mensagens
    // quando várias chegam em sequência muito rápida. Um boss por segundo
    // completa a lista de 30 dentro de um ciclo de aproximadamente 30 s.
    private const float GapBetweenBossQueriesSeconds = 1f;
    private const float KillCountDedupSeconds = 2f;

    private static ComponentType[]? _networkEventComponents;

    private static ComponentType[] GetNetworkEventComponents()
    {
        return _networkEventComponents ??= new ComponentType[]
        {
            ComponentType.ReadOnly(Il2CppType.Of<FromCharacter>()),
            ComponentType.ReadOnly(Il2CppType.Of<NetworkEventType>()),
            ComponentType.ReadOnly(Il2CppType.Of<SendNetworkEventTag>()),
            ComponentType.ReadOnly(Il2CppType.Of<ChatMessageEvent>())
        };
    }

    private static readonly NetworkEventType ChatNetworkEventType = new()
    {
        IsAdminEvent = false,
        EventId = NetworkEvents.EventId_ChatMessageEvent,
        IsDebugEvent = false
    };

    internal static BossRespawnOverlayBehaviour? Instance { get; private set; }

    private sealed class BossState
    {
        internal BossState(int index, BossDefinition definition)
        {
            Index = index;
            Definition = definition;
            NormalOrder = index;
            PreferredOrder = index;
        }

        internal int Index { get; }
        internal BossDefinition Definition { get; }
        internal string CommandName => Definition.CommandName;
        internal string DisplayName => Definition.DisplayName;
        internal int Level => Definition.Level;
        internal bool HasResponse { get; set; }
        internal bool IsAlive { get; set; }
        internal bool HasError { get; set; }
        internal bool IsPinned { get; set; }
        internal float RemainingSeconds { get; set; }
        internal int SessionKillCount { get; set; }
        internal int NormalOrder { get; set; }
        internal int PreferredOrder { get; set; }
    }

    private readonly List<BossState> _bosses = new();
    private GUIStyle? _boxStyle;
    private GUIStyle? _labelStyle;
    private GUIStyle? _toggleStyle;
    private GUIStyle? _pinButtonStyle;
    private GUIStyle? _sectionStyle;
    private GUIStyle? _resizeStyle;
    private GUIStyle? _filterStyle;
    private GUIStyle? _lockStyle;
    private float _nextQueryAt;
    private float _requestSentAt = -1f;
    private int _activeBossIndex = -1;
    private bool _doubleXpQueryPending;
    private float _doubleXpRequestSentAt = -1f;
    private bool _doubleXpHasResponse;
    private bool _doubleXpIsActive;
    private bool _doubleXpHasError;
    private float _doubleXpRemainingSeconds;
    private int _nextBossIndex;
    private int _nextPinnedIndex;
    private int _forcedBossIndex = -1;
    private float _forcedQueryAt = -1f;
    private int _preferredSinceNormal;
    private int _sessionKillCount;
    private readonly Dictionary<int, float> _lastCountedKillAtByBoss = new();
    private bool _loggedUnknownResponse;
    private bool _overlayShown;
    private readonly bool[] _expandedActs = new bool[4];
    private World? _clientWorld;
    private Vector2 _panelPosition;
    private Vector2 _scrollPosition;
    private bool _panelPositionInitialized;
    private bool _draggingPanel;
    private Vector2 _dragOffset;
    private bool _interfaceUnlocked;
    private int _dragCandidateBossIndex = -1;
    private int _dragCandidateGroup;
    private bool _dragCandidatePreferred;
    private Vector2 _dragStartPosition;
    private bool _draggingBoss;
    private int _dragTargetBossIndex = -1;
    private bool _dragInsertAfterTarget;

    private int OverlayFontSize => Mathf.Clamp(Plugin.FontSize.Value, 12, 16);
    private float UiScale => Mathf.Clamp(Plugin.UiScale.Value, 0.6f, 1.75f);
    private static readonly float[] UiScalePresets = { 0.6f, 0.75f, 0.85f, 1f, 1.15f, 1.25f, 1.5f, 1.75f };

    private BossState? ActiveBoss => _activeBossIndex >= 0 && _activeBossIndex < _bosses.Count
        ? _bosses[_activeBossIndex]
        : null;

    private bool HasActiveRequest => ActiveBoss != null || _doubleXpQueryPending;

    private void Awake()
    {
        Instance = this;
        LoadBosses();
        foreach (var token in Plugin.ExpandedActs.Value.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(token.Trim(), out var act) && act >= 1 && act <= 4)
            {
                _expandedActs[act - 1] = true;
            }
        }

        Plugin.Instance.Log.LogInfo($"Lista de bosses consultada ({_bosses.Count}): {string.Join(" -> ", _bosses.Select(boss => $"{boss.DisplayName} ({boss.Level}) [.boss tempo {boss.CommandName}]"))}");
        _nextQueryAt = Time.unscaledTime + Mathf.Max(0.5f, Plugin.InitialDelaySeconds.Value);
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void LoadBosses()
    {
        _bosses.Clear();
        var configured = Plugin.Bosses.Value.Split(',', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < configured.Length; i++)
        {
            var commandName = configured[i].Trim().ToLowerInvariant();
            if (commandName.Length == 0)
            {
                continue;
            }

            var definition = Plugin.DefaultBosses.FirstOrDefault(
                boss => string.Equals(boss.CommandName, commandName, StringComparison.OrdinalIgnoreCase));
            if (definition == null)
            {
                definition = new BossDefinition(commandName, 0);
            }

            _bosses.Add(new BossState(_bosses.Count, definition));
        }

        if (_bosses.Count == 0)
        {
            _bosses.Add(new BossState(0, Plugin.DefaultBosses[20]));
        }

        var preferredOrder = 0;
        foreach (var commandName in Plugin.PinnedBosses.Value.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var boss = _bosses.FirstOrDefault(item =>
                string.Equals(item.CommandName, commandName.Trim(), StringComparison.OrdinalIgnoreCase));
            if (boss == null || boss.IsPinned)
            {
                continue;
            }

            boss.IsPinned = true;
            boss.PreferredOrder = preferredOrder++;
        }

        foreach (var boss in _bosses.Where(item => !item.IsPinned))
        {
            boss.PreferredOrder = preferredOrder + boss.NormalOrder;
        }
    }

    private static int GetActNumber(BossState boss)
    {
        return boss.Level <= 47 ? 1 :
               boss.Level <= 68 ? 2 :
               boss.Level <= 75 ? 3 : 4;
    }

    private static string GetActTitle(int act)
    {
        return act switch
        {
            1 => "Ato 1  (níveis 30–47)",
            2 => "Ato 2  (níveis 50–68)",
            3 => "Ato 3  (níveis 70–75)",
            _ => "Ato 4  (níveis 76+)",
        };
    }

    private List<BossState> GetActBosses(int act)
    {
        return _bosses
            .Where(boss => GetActNumber(boss) == act && !boss.IsPinned)
            .OrderBy(boss => boss.NormalOrder)
            .ToList();
    }

    private void ToggleAct(int act)
    {
        _expandedActs[act - 1] = !_expandedActs[act - 1];
        Plugin.ExpandedActs.Value = string.Join(',', Enumerable.Range(1, 4).Where(number => _expandedActs[number - 1]));
        Plugin.Instance.Config.Save();
    }

    private void DrawBossRow(
        BossState boss,
        float rowY,
        float rowWidth,
        float rowHeight,
        float pinButtonWidth,
        bool isPreferredGroup,
        int reorderGroup)
    {
        var labelWidth = rowWidth - pinButtonWidth - 8f;
        var colour = !boss.HasResponse ? "#D0D0D0" : boss.IsAlive ? "#55FF77" : "#FF5555";
        var status = GetBossStatusText(boss);
        if (ShouldHighlightShortRespawn(boss))
        {
            status = $"<color=#FFD84D>{status}</color>";
        }

        var label = $"<color={colour}><b><color=#FFD84D>[{boss.SessionKillCount}]</color>{boss.DisplayName} ({boss.Level})</b>: {status}</color>";
        HandlePreferredRowReordering(boss.Index, rowY, labelWidth, rowHeight, isPreferredGroup, reorderGroup);
        DrawBossDropIndicator(boss, rowY, rowWidth, rowHeight, isPreferredGroup, reorderGroup);
        GUI.Label(new Rect(4f, rowY, labelWidth, rowHeight), label, _labelStyle);

        if (GUI.Button(
                new Rect(rowWidth - pinButtonWidth, rowY + 1f, pinButtonWidth, rowHeight - 2f),
                boss.IsPinned ? "Topo" : "Fixar",
                _pinButtonStyle))
        {
            TogglePinned(boss);
        }
    }

    private void HandlePreferredRowReordering(
        int rowIndex,
        float rowY,
        float rowWidth,
        float rowHeight,
        bool isPreferredGroup,
        int reorderGroup)
    {
        if (!_interfaceUnlocked)
        {
            return;
        }

        var currentEvent = Event.current;
        if (currentEvent == null || currentEvent.button != 0)
        {
            return;
        }

        var rowRect = new Rect(4f, rowY, rowWidth, rowHeight);
        var mousePosition = currentEvent.mousePosition;
        var isSameGroup = _dragCandidatePreferred == isPreferredGroup && _dragCandidateGroup == reorderGroup;

        if (_draggingBoss)
        {
            if (isSameGroup && rowRect.Contains(mousePosition))
            {
                _dragTargetBossIndex = rowIndex;
                _dragInsertAfterTarget = mousePosition.y >= rowY + rowHeight / 2f;
            }

            return;
        }

        if (currentEvent.type == EventType.MouseDown &&
            rowRect.Contains(mousePosition) &&
            _dragCandidateBossIndex == -1)
        {
            _dragCandidateBossIndex = rowIndex;
            _dragCandidatePreferred = isPreferredGroup;
            _dragCandidateGroup = reorderGroup;
            _dragStartPosition = mousePosition;
            return;
        }

        if (_dragCandidateBossIndex != rowIndex || !isSameGroup)
        {
            return;
        }

        if (currentEvent.type == EventType.MouseDrag &&
            (mousePosition - _dragStartPosition).sqrMagnitude >= 16f)
        {
            _draggingBoss = true;
            _dragTargetBossIndex = rowIndex;
            _dragInsertAfterTarget = mousePosition.y >= rowY + rowHeight / 2f;
            currentEvent.Use();
        }
    }

    private void DrawBossDropIndicator(
        BossState boss,
        float rowY,
        float rowWidth,
        float rowHeight,
        bool isPreferredGroup,
        int reorderGroup)
    {
        if (!_draggingBoss ||
            _dragTargetBossIndex != boss.Index ||
            _dragCandidateBossIndex == boss.Index ||
            _dragCandidatePreferred != isPreferredGroup ||
            _dragCandidateGroup != reorderGroup)
        {
            return;
        }

        var indicatorY = _dragInsertAfterTarget ? rowY + rowHeight - 3f : rowY;
        var previousColor = GUI.color;
        GUI.color = new Color(1f, 0.82f, 0.2f, 1f);
        GUI.DrawTexture(new Rect(2f, indicatorY, rowWidth, 3f), Texture2D.whiteTexture);
        GUI.color = previousColor;
    }

    private void CompleteBossRowReordering()
    {
        var currentEvent = Event.current;
        if (currentEvent == null || currentEvent.type != EventType.MouseUp || currentEvent.button != 0)
        {
            if (currentEvent != null && currentEvent.type == EventType.MouseDrag && _draggingBoss)
            {
                currentEvent.Use();
            }

            return;
        }

        if (_draggingBoss && _dragTargetBossIndex != -1 && _dragTargetBossIndex != _dragCandidateBossIndex)
        {
            ReorderBosses(
                _dragCandidateBossIndex,
                _dragTargetBossIndex,
                _dragCandidatePreferred,
                _dragCandidateGroup,
                _dragInsertAfterTarget);
            currentEvent.Use();
        }

        _dragCandidateBossIndex = -1;
        _dragTargetBossIndex = -1;
        _draggingBoss = false;
        _dragInsertAfterTarget = false;
    }

    private void ReorderBosses(
        int sourceIndex,
        int targetIndex,
        bool isPreferredGroup,
        int reorderGroup,
        bool insertAfterTarget)
    {
        if (isPreferredGroup)
        {
            ReorderPreferredRows(sourceIndex, targetIndex, insertAfterTarget);
        }
        else
        {
            var source = _bosses.FirstOrDefault(boss => boss.Index == sourceIndex);
            var target = _bosses.FirstOrDefault(boss => boss.Index == targetIndex);
            if (source == null || target == null || source == target)
            {
                return;
            }

            if (GetActNumber(source) != reorderGroup || GetActNumber(target) != reorderGroup ||
                source.IsPinned || target.IsPinned)
            {
                return;
            }

            var actBosses = _bosses
                .Where(boss => !boss.IsPinned && GetActNumber(boss) == reorderGroup)
                .OrderBy(boss => boss.NormalOrder)
                .ToList();
            MoveBoss(actBosses, source, target, insertAfterTarget);

            var normalBosses = _bosses
                .Where(boss => !boss.IsPinned)
                .OrderBy(boss => boss.NormalOrder)
                .ToList();
            for (var i = 0; i < normalBosses.Count; i++)
            {
                normalBosses[i].NormalOrder = i;
            }

            var preferredBosses = _bosses
                .Where(boss => boss.IsPinned)
                .OrderBy(boss => boss.NormalOrder)
                .ToList();
            for (var i = 0; i < preferredBosses.Count; i++)
            {
                preferredBosses[i].NormalOrder = normalBosses.Count + i;
            }

            Plugin.Bosses.Value = string.Join(',', _bosses
                .OrderBy(boss => boss.NormalOrder)
                .ThenBy(boss => boss.Index)
                .Select(boss => boss.CommandName));
        }

        Plugin.Instance.Config.Save();
    }

    private void ReorderPreferredRows(int sourceIndex, int targetIndex, bool insertAfterTarget)
    {
        var pinnedBosses = _bosses
            .Where(boss => boss.IsPinned)
            .OrderBy(boss => boss.PreferredOrder)
            .ToList();
        var preferredRows = GetPreferredRowKeys(pinnedBosses, Plugin.DoubleXpMonitorEnabled.Value);
        var sourcePosition = preferredRows.IndexOf(sourceIndex);
        var targetPosition = preferredRows.IndexOf(targetIndex);
        if (sourcePosition < 0 || targetPosition < 0)
        {
            return;
        }

        preferredRows.RemoveAt(sourcePosition);
        if (sourcePosition < targetPosition)
        {
            targetPosition--;
        }

        var insertPosition = insertAfterTarget ? targetPosition + 1 : targetPosition;
        insertPosition = Mathf.Clamp(insertPosition, 0, preferredRows.Count);
        preferredRows.Insert(insertPosition, sourceIndex);

        var preferredBossCommands = new List<string>();
        var bossOrder = 0;
        for (var i = 0; i < preferredRows.Count; i++)
        {
            if (preferredRows[i] == DoubleXpRowIndex)
            {
                Plugin.DoubleXpPreferredOrder.Value = i;
                continue;
            }

            var boss = _bosses.FirstOrDefault(item => item.Index == preferredRows[i]);
            if (boss == null)
            {
                continue;
            }

            boss.PreferredOrder = bossOrder++;
            preferredBossCommands.Add(boss.CommandName);
        }

        Plugin.PinnedBosses.Value = string.Join(',', preferredBossCommands);
    }

    private static List<int> GetPreferredRowKeys(List<BossState> pinnedBosses, bool includeDoubleXp)
    {
        var preferredRows = pinnedBosses.Select(boss => boss.Index).ToList();
        if (includeDoubleXp)
        {
            var configuredOrder = Plugin.DoubleXpPreferredOrder.Value;
            var insertPosition = configuredOrder < 0
                ? preferredRows.Count
                : Mathf.Clamp(configuredOrder, 0, preferredRows.Count);
            preferredRows.Insert(insertPosition, DoubleXpRowIndex);
        }

        return preferredRows;
    }

    private static void MoveBoss(List<BossState> bosses, BossState source, BossState target, bool insertAfterTarget)
    {
        var sourcePosition = bosses.IndexOf(source);
        var targetPosition = bosses.IndexOf(target);
        if (sourcePosition < 0 || targetPosition < 0)
        {
            return;
        }

        bosses.RemoveAt(sourcePosition);
        if (sourcePosition < targetPosition)
        {
            targetPosition--;
        }

        var insertPosition = insertAfterTarget ? targetPosition + 1 : targetPosition;
        insertPosition = Mathf.Clamp(insertPosition, 0, bosses.Count);
        bosses.Insert(insertPosition, source);
    }

    private void DrawSessionCounterRow(float rowY, float rowWidth, float rowHeight)
    {
        const float counterButtonWidth = 84f;
        var isEnabled = Plugin.SessionKillCounterEnabled.Value;
        var labelWidth = rowWidth - counterButtonWidth - 8f;
        var label = isEnabled
            ? "<color=#FFD84D><b>Contador da sessão ativo</b></color>"
            : "<color=#FFD84D><b>Contador da sessão</b></color> <color=#D0D0D0>(opcional)</color>";
        GUI.Label(new Rect(4f, rowY, labelWidth, rowHeight), label, _labelStyle);

        if (GUI.Button(
                new Rect(rowWidth - counterButtonWidth, rowY + 1f, counterButtonWidth, rowHeight - 2f),
                isEnabled ? "Desativar" : "Ativar",
                _pinButtonStyle))
        {
            Plugin.SessionKillCounterEnabled.Value = !isEnabled;
            Plugin.Instance.Config.Save();
        }
    }

    private void DrawShortRespawnHighlightRow(float rowY, float rowWidth, float rowHeight)
    {
        const float toggleButtonWidth = 84f;
        var isEnabled = Plugin.HighlightShortRespawnTimes.Value;
        var labelWidth = rowWidth - toggleButtonWidth - 8f;
        var label = isEnabled
            ? "<color=#FFD84D><b>Tempos abaixo de 1 minuto em amarelo</b></color>"
            : "<color=#FFD84D><b>Destacar tempos abaixo de 1 minuto</b></color> <color=#D0D0D0>(opcional)</color>";
        GUI.Label(new Rect(4f, rowY, labelWidth, rowHeight), label, _labelStyle);

        if (GUI.Button(
                new Rect(rowWidth - toggleButtonWidth, rowY + 1f, toggleButtonWidth, rowHeight - 2f),
                isEnabled ? "Desativar" : "Ativar",
                _pinButtonStyle))
        {
            Plugin.HighlightShortRespawnTimes.Value = !isEnabled;
            Plugin.Instance.Config.Save();
        }
    }

    private void DrawDoubleXpRow(float rowY, float rowWidth, float rowHeight, bool allowReordering = false)
    {
        const float toggleButtonWidth = 84f;
        var isEnabled = Plugin.DoubleXpMonitorEnabled.Value;
        var labelWidth = rowWidth - toggleButtonWidth - 8f;
        if (allowReordering && isEnabled)
        {
            HandlePreferredRowReordering(DoubleXpRowIndex, rowY, labelWidth, rowHeight, true, 0);
            DrawDoubleXpDropIndicator(rowY, labelWidth, rowHeight, true, 0);
        }

        var label = isEnabled
            ? $"<color=#FFD84D><b>Tempo de DXP: {GetDoubleXpStatusText()}</b></color>"
            : "<color=#FFD84D><b>Mostrar tempo de DXP</b></color> <color=#D0D0D0>(opcional)</color>";
        GUI.Label(new Rect(4f, rowY, labelWidth, rowHeight), label, _labelStyle);

        if (GUI.Button(
                new Rect(rowWidth - toggleButtonWidth, rowY + 1f, toggleButtonWidth, rowHeight - 2f),
                isEnabled ? "Desativar" : "Ativar",
                _pinButtonStyle))
        {
            if (isEnabled)
            {
                Plugin.DoubleXpMonitorEnabled.Value = false;
                ResetDoubleXpStatus();
                _nextQueryAt = Time.unscaledTime + GapBetweenBossQueriesSeconds;
            }
            else
            {
                Plugin.DoubleXpMonitorEnabled.Value = true;
                ResetDoubleXpStatus();
                _nextQueryAt = Time.unscaledTime;
            }

            Plugin.Instance.Config.Save();
        }
    }

    private void DrawDoubleXpDropIndicator(
        float rowY,
        float rowWidth,
        float rowHeight,
        bool isPreferredGroup,
        int reorderGroup)
    {
        if (!_draggingBoss ||
            _dragTargetBossIndex != DoubleXpRowIndex ||
            _dragCandidateBossIndex == DoubleXpRowIndex ||
            _dragCandidatePreferred != isPreferredGroup ||
            _dragCandidateGroup != reorderGroup)
        {
            return;
        }

        var indicatorY = _dragInsertAfterTarget ? rowY + rowHeight - 3f : rowY;
        var previousColor = GUI.color;
        GUI.color = new Color(1f, 0.82f, 0.2f, 1f);
        GUI.DrawTexture(new Rect(2f, indicatorY, rowWidth, 3f), Texture2D.whiteTexture);
        GUI.color = previousColor;
    }

    private string GetDoubleXpStatusText()
    {
        if (_doubleXpQueryPending)
        {
            return "consultando...";
        }

        if (!_doubleXpHasResponse)
        {
            return "aguardando...";
        }

        if (_doubleXpHasError)
        {
            return "resposta inválida";
        }

        if (!_doubleXpIsActive || _doubleXpRemainingSeconds <= 0f)
        {
            return "nenhum ativo";
        }

        var remaining = TimeSpan.FromSeconds(Math.Ceiling(_doubleXpRemainingSeconds));
        return remaining.TotalHours >= 1
            ? $"{(int)remaining.TotalHours:00}:{remaining.Minutes:00}:{remaining.Seconds:00}"
            : $"{remaining.Minutes:00}:{remaining.Seconds:00}";
    }

    private void Update()
    {
        if (Plugin.DoubleXpMonitorEnabled.Value && _doubleXpIsActive)
        {
            _doubleXpRemainingSeconds = Mathf.Max(
                0f,
                _doubleXpRemainingSeconds - Time.unscaledDeltaTime);
            if (_doubleXpRemainingSeconds <= 0f)
            {
                _doubleXpIsActive = false;
            }
        }

        if (!Plugin.Enabled.Value)
        {
            return;
        }

        foreach (var boss in _bosses)
        {
            if (boss.HasResponse && !boss.IsAlive && !boss.HasError && boss.RemainingSeconds > 0f)
            {
                boss.RemainingSeconds = Mathf.Max(0f, boss.RemainingSeconds - Time.unscaledDeltaTime);
                if (boss.RemainingSeconds <= 0f)
                {
                    boss.RemainingSeconds = 0f;
                    boss.IsAlive = true;
                }
            }
        }

        var activeBoss = ActiveBoss;
        if (activeBoss != null && Time.unscaledTime - _requestSentAt > RequestTimeoutSeconds)
        {
            Plugin.Instance.Log.LogWarning($"O comando .boss tempo {activeBoss.CommandName} não respondeu dentro do timeout.");
            CompleteActiveRequest();
        }

        if (_doubleXpQueryPending &&
            Time.unscaledTime - _doubleXpRequestSentAt > RequestTimeoutSeconds)
        {
            Plugin.Instance.Log.LogWarning($"O comando {DoubleXpStatusCommand} não respondeu dentro do timeout.");
            CompleteDoubleXpRequest(retry: true);
        }

        var nextQueryAt = _forcedQueryAt >= 0f ? _forcedQueryAt : _nextQueryAt;
        if (!HasActiveRequest && Time.unscaledTime >= nextQueryAt)
        {
            TrySendScheduledQuery();
        }
    }

    internal void HandleChatUpdate(ClientChatSystem chatSystem)
    {
        // ClientChatPatch.LocalUser/LocalCharacter pertencem ao mundo do chat.
        // Uma Entity nunca pode ser consultada por outro EntityManager/world.
        if (_clientWorld != null && !ReferenceEquals(_clientWorld, chatSystem.World))
        {
            ResetSessionKillCounters();
            ResetDoubleXpStatus();
            _nextQueryAt = Time.unscaledTime + Mathf.Max(0.5f, Plugin.InitialDelaySeconds.Value);
        }

        _clientWorld = chatSystem.World;

        var activeBoss = ActiveBoss;

        NativeArray<Entity> entities = default;
        try
        {
            entities = chatSystem._ReceiveChatMessagesQuery.ToEntityArray(Allocator.Temp);
            var entityManager = chatSystem.World.EntityManager;
            var completedBossRequest = false;
            var completedDoubleXpRequest = false;

            foreach (var entity in entities)
            {
                if (!entityManager.Exists(entity) || !entityManager.HasComponent<ChatMessageServerEvent>(entity))
                {
                    continue;
                }

                var message = entityManager.GetComponentData<ChatMessageServerEvent>(entity);
                var text = message.MessageText.Value;
                ScheduleDefeatRefresh(text);
                if (activeBoss == null || !LooksLikeBossResponse(text, activeBoss))
                {
                    if (_doubleXpQueryPending && LooksLikeDoubleXpResponse(text))
                    {
                        if (TryApplyDoubleXpResponse(text))
                        {
                            completedDoubleXpRequest = true;
                            entityManager.DestroyEntity(entity);
                        }
                    }

                    continue;
                }

                if (TryApplyResponse(text, activeBoss, out var responseCompleted))
                {
                    completedBossRequest |= responseCompleted;
                    _loggedUnknownResponse = false;
                }
                else if (!_loggedUnknownResponse)
                {
                    _loggedUnknownResponse = true;
                    Plugin.LogUnknownMessage(text);
                }

                // A consulta e as linhas de resposta são mensagens do protocolo
                // de chat. Removê-las aqui impede que apareçam no chat do jogador.
                entityManager.DestroyEntity(entity);
            }

            if (completedBossRequest)
            {
                CompleteActiveRequest();
            }

            if (completedDoubleXpRequest)
            {
                CompleteDoubleXpRequest();
            }
        }
        catch (Exception ex)
        {
            Plugin.Instance.Log.LogError($"Falha ao ler resposta de boss: {ex}");
        }
        finally
        {
            if (entities.IsCreated)
            {
                entities.Dispose();
            }
        }
    }

    private void ScheduleDefeatRefresh(string rawText)
    {
        var text = StripRichText(rawText);
        if (!text.Contains("derrot", StringComparison.OrdinalIgnoreCase) &&
            !text.Contains("defeat", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var defeatedBoss = _bosses
            .OrderByDescending(boss => boss.DisplayName.Length)
            .FirstOrDefault(boss =>
                text.Contains(boss.DisplayName, StringComparison.OrdinalIgnoreCase) ||
                text.Contains(boss.CommandName, StringComparison.OrdinalIgnoreCase));
        if (defeatedBoss == null)
        {
            return;
        }

        RegisterBossKill(defeatedBoss, "mensagem de derrota");
        _forcedBossIndex = defeatedBoss.Index;
        _forcedQueryAt = Time.unscaledTime + 1f;
        _nextQueryAt = _forcedQueryAt;
        Plugin.Instance.Log.LogDebug($"Derrota detectada para {defeatedBoss.DisplayName}; consulta direta agendada para 1 segundo.");
    }

    internal void NotifyManualChatCommand(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var command = text.TrimStart();
        var isManualBossQuery = command.StartsWith(".boss tempo", StringComparison.OrdinalIgnoreCase);
        var isManualDoubleXpQuery = command.StartsWith(DoubleXpStatusCommand, StringComparison.OrdinalIgnoreCase);
        if (!isManualBossQuery && !isManualDoubleXpQuery)
        {
            return;
        }

        // Uma resposta manual nunca deve ser consumida pelo overlay. Se ela
        // acontecer durante uma consulta automática, cancelamos esta consulta;
        // sem um request-id no protocolo do servidor, as duas respostas seriam
        // indistinguíveis depois que chegassem ao cliente.
        if (isManualBossQuery && ActiveBoss != null)
        {
            Plugin.Instance.Log.LogDebug("Consulta automática cancelada para preservar resposta de comando manual.");
            CompleteActiveRequest();
        }

        if (isManualDoubleXpQuery && _doubleXpQueryPending)
        {
            Plugin.Instance.Log.LogDebug("Consulta automática de Dobro de XP cancelada para preservar resposta de comando manual.");
            CompleteDoubleXpRequest(retry: true);
        }
    }

    private static bool ShouldSkipScheduledBoss(BossState boss)
    {
        return boss.HasResponse && !boss.IsAlive && !boss.HasError && boss.RemainingSeconds > 10f;
    }

    private List<int> GetPinnedRowsForPolling()
    {
        var pinnedBosses = _bosses
            .Where(boss => boss.IsPinned)
            .OrderBy(boss => boss.PreferredOrder)
            .ToList();

        return GetPreferredRowKeys(pinnedBosses, Plugin.DoubleXpMonitorEnabled.Value)
            .Where(IsPollingPinnedRow)
            .ToList();
    }

    private bool IsPollingPinnedRow(int rowIndex)
    {
        if (rowIndex == DoubleXpRowIndex)
        {
            return true;
        }

        var boss = _bosses.FirstOrDefault(item => item.Index == rowIndex);
        return boss != null && !ShouldSkipScheduledBoss(boss);
    }

    private List<BossState> GetNormalBossesForPolling()
    {
        return _bosses
            .Where(boss => !boss.IsPinned && !ShouldSkipScheduledBoss(boss))
            .OrderBy(boss => boss.NormalOrder)
            .ToList();
    }

    private int? SelectNextScheduledRow(out bool isPreferred)
    {
        var pinnedRows = GetPinnedRowsForPolling();
        var normalBosses = GetNormalBossesForPolling();
        var hasNormalBoss = normalBosses.Count > 0;

        if (pinnedRows.Count > 0 && (_preferredSinceNormal < 2 || !hasNormalBoss))
        {
            isPreferred = true;
            return pinnedRows[_nextPinnedIndex % pinnedRows.Count];
        }

        if (normalBosses.Count > 0)
        {
            isPreferred = false;
            return normalBosses[_nextBossIndex % normalBosses.Count].Index;
        }

        isPreferred = true;
        return pinnedRows.Count > 0
            ? pinnedRows[_nextPinnedIndex % pinnedRows.Count]
            : null;
    }

    private void AdvanceScheduledRow(int rowIndex, bool wasPreferred)
    {
        if (wasPreferred)
        {
            var pinnedCount = GetPinnedRowsForPolling().Count;
            _nextPinnedIndex = pinnedCount == 0 ? 0 : (_nextPinnedIndex + 1) % pinnedCount;
            var hasNormalBoss = _bosses.Any(item => !item.IsPinned && !ShouldSkipScheduledBoss(item));
            // Havendo bosses normais, a próxima consulta deve alternar para a fila normal.
            if (hasNormalBoss)
            {
                _preferredSinceNormal = Mathf.Min(2, _preferredSinceNormal + 1);
            }
            return;
        }

        var normalBosses = _bosses
            .Where(item => !item.IsPinned)
            .OrderBy(item => item.NormalOrder)
            .ToList();
        var currentPosition = normalBosses.FindIndex(item => item.Index == rowIndex);
        _nextBossIndex = normalBosses.Count == 0 || currentPosition < 0
            ? 0
            : (currentPosition + 1) % normalBosses.Count;
        // Depois de um boss normal, volta para os preferenciais quando existirem.
        _preferredSinceNormal = 0;
    }

    private void TrySendScheduledQuery()
    {
        var isForced = _forcedBossIndex >= 0;
        var isPreferred = false;
        int? scheduledRow = isForced
            ? _forcedBossIndex
            : SelectNextScheduledRow(out isPreferred);
        if (!scheduledRow.HasValue)
        {
            _nextQueryAt = Time.unscaledTime + 2f;
            return;
        }

        if (!isForced && scheduledRow.Value == DoubleXpRowIndex)
        {
            TrySendDoubleXpQuery(isPreferred: true);
            return;
        }

        var boss = _bosses.FirstOrDefault(item => item.Index == scheduledRow.Value);
        if (boss == null)
        {
            _nextQueryAt = Time.unscaledTime + 2f;
            return;
        }

        var command = $".boss tempo {boss.CommandName}";
        if (!TrySendInternalChatCommand(command))
        {
            _nextQueryAt = Time.unscaledTime + 2f;
            return;
        }

        _activeBossIndex = boss.Index;
        _forcedBossIndex = -1;
        _forcedQueryAt = -1f;
        if (!isForced)
        {
            AdvanceScheduledRow(boss.Index, isPreferred);
        }
        _requestSentAt = Time.unscaledTime;
        _loggedUnknownResponse = false;
        Plugin.Instance.Log.LogDebug($"Consulta interna enviada: {command}");
    }

    private void TrySendDoubleXpQuery(bool isPreferred)
    {
        if (HasActiveRequest || !Plugin.DoubleXpMonitorEnabled.Value)
        {
            return;
        }

        if (!TrySendInternalChatCommand(DoubleXpStatusCommand))
        {
            _nextQueryAt = Time.unscaledTime + DoubleXpRetryDelaySeconds;
            return;
        }

        _doubleXpQueryPending = true;
        _doubleXpRequestSentAt = Time.unscaledTime;
        AdvanceScheduledRow(DoubleXpRowIndex, isPreferred);
        Plugin.Instance.Log.LogDebug($"Consulta interna enviada: {DoubleXpStatusCommand}");
    }

    private bool TrySendInternalChatCommand(string command)
    {
        var localCharacter = ClientChatPatch.LocalCharacter;
        var localUser = ClientChatPatch.LocalUser;
        if (localCharacter == Entity.Null || localUser == Entity.Null)
        {
            return false;
        }

        var world = _clientWorld;
        if (world == null || !world.IsCreated)
        {
            return false;
        }

        try
        {
            var entityManager = world.EntityManager;
            if (!entityManager.HasComponent<NetworkId>(localUser))
            {
                return false;
            }

            var networkEntity = entityManager.CreateEntity(GetNetworkEventComponents());
            entityManager.SetComponentData(networkEntity, new FromCharacter
            {
                Character = localCharacter,
                User = localUser
            });
            entityManager.SetComponentData(networkEntity, ChatNetworkEventType);
            entityManager.SetComponentData(networkEntity, new ChatMessageEvent
            {
                MessageText = new FixedString512Bytes(command),
                MessageType = ChatMessageType.Local,
                ReceiverEntity = entityManager.GetComponentData<NetworkId>(localUser)
            });
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Instance.Log.LogError($"Falha ao enviar consulta interna {command}: {ex}");
            return false;
        }
    }

    private void CompleteActiveRequest()
    {
        _activeBossIndex = -1;
        _loggedUnknownResponse = false;
        _nextQueryAt = _forcedQueryAt >= 0f
            ? Mathf.Max(Time.unscaledTime, _forcedQueryAt)
            : Time.unscaledTime + GapBetweenBossQueriesSeconds;
    }

    private void CompleteDoubleXpRequest(bool retry = false)
    {
        _doubleXpQueryPending = false;
        _doubleXpRequestSentAt = -1f;
        _nextQueryAt = retry && Plugin.DoubleXpMonitorEnabled.Value
            ? Time.unscaledTime + DoubleXpRetryDelaySeconds
            : Time.unscaledTime + GapBetweenBossQueriesSeconds;
    }

    private void TogglePinned(BossState boss)
    {
        boss.IsPinned = !boss.IsPinned;
        if (boss.IsPinned)
        {
            boss.PreferredOrder = _bosses
                .Where(item => item.IsPinned && item != boss)
                .Select(item => item.PreferredOrder)
                .DefaultIfEmpty(-1)
                .Max() + 1;
        }

        Plugin.PinnedBosses.Value = string.Join(',', _bosses
            .Where(item => item.IsPinned)
            .OrderBy(item => item.PreferredOrder)
            .Select(item => item.CommandName));
        Plugin.Instance.Config.Save();
    }

    private void ResetSessionKillCounters()
    {
        _sessionKillCount = 0;
        _lastCountedKillAtByBoss.Clear();
        foreach (var boss in _bosses)
        {
            boss.SessionKillCount = 0;
        }
    }

    private void RegisterBossKill(BossState boss, string source)
    {
        var now = Time.unscaledTime;
        if (_lastCountedKillAtByBoss.TryGetValue(boss.Index, out var lastCountedAt) &&
            now - lastCountedAt < KillCountDedupSeconds)
        {
            return;
        }

        boss.SessionKillCount++;
        _sessionKillCount++;
        _lastCountedKillAtByBoss[boss.Index] = now;
        Plugin.Instance.Log.LogDebug($"Boss morto contado na sessão ({source}): {boss.DisplayName}; total: {_sessionKillCount}.");
    }

    private void ResetDoubleXpStatus()
    {
        _doubleXpQueryPending = false;
        _doubleXpRequestSentAt = -1f;
        _doubleXpHasResponse = false;
        _doubleXpIsActive = false;
        _doubleXpHasError = false;
        _doubleXpRemainingSeconds = 0f;
    }

    private static bool LooksLikeDoubleXpResponse(string text)
    {
        var normalized = NormalizeForMatching(text);
        return normalized.Contains("dobro de xp", StringComparison.OrdinalIgnoreCase) &&
               (normalized.Contains("status de dobro", StringComparison.OrdinalIgnoreCase) ||
                normalized.Contains("nao possui dobro de xp", StringComparison.OrdinalIgnoreCase) ||
                Regex.IsMatch(normalized, @"\bduracao\s*:", RegexOptions.IgnoreCase));
    }

    private bool TryApplyDoubleXpResponse(string rawText)
    {
        var text = NormalizeForMatching(rawText);
        if (!LooksLikeDoubleXpResponse(text))
        {
            return false;
        }

        _doubleXpHasResponse = true;
        _doubleXpHasError = false;
        _doubleXpIsActive = false;
        _doubleXpRemainingSeconds = 0f;

        if (text.Contains("nao possui dobro de xp ativo", StringComparison.OrdinalIgnoreCase))
        {
            Plugin.Instance.Log.LogDebug("Status de Dobro de XP recebido: nenhum bônus ativo.");
            return true;
        }

        if (!TryParseDoubleXpDuration(text, out var seconds))
        {
            _doubleXpHasError = true;
            Plugin.Instance.Log.LogWarning("Resposta de Dobro de XP reconhecida, mas sem duração válida.");
            return true;
        }

        _doubleXpIsActive = true;
        _doubleXpRemainingSeconds = seconds;
        Plugin.Instance.Log.LogDebug($"Status de Dobro de XP recebido: {seconds:0.#} segundos restantes.");
        return true;
    }

    private static bool TryParseDoubleXpDuration(string text, out float seconds)
    {
        seconds = 0f;
        var found = false;
        var durationMatches = Regex.Matches(
            text,
            @"duracao\s*:\s*(?<value>(?:\d{1,3}:\d{2}(?::\d{2})?)|(?:\d+(?:[\.,]\d+)?\s*(?:d(?:ia|ias)?|h(?:ora|oras)?|m(?:in(?:uto|utos)?)?|s(?:eg(?:undo|undos)?)?)))",
            RegexOptions.IgnoreCase);
        foreach (Match match in durationMatches)
        {
            if (!TryParseTime(match.Groups["value"].Value, out var candidate))
            {
                continue;
            }

            // Um status pode trazer Nivel, Arma e Sangue. O bônus termina
            // quando o último desses tempos termina, então exibimos o maior.
            seconds = Mathf.Max(seconds, candidate);
            found = true;
        }

        return found && seconds > 0f;
    }

    private static string NormalizeForMatching(string text)
    {
        var stripped = StripRichText(text);
        var decomposed = stripped.Normalize(System.Text.NormalizationForm.FormD);
        var withoutMarks = decomposed
            .Where(character => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(character) != System.Globalization.UnicodeCategory.NonSpacingMark)
            .ToArray();
        return new string(withoutMarks).Normalize(System.Text.NormalizationForm.FormC);
    }

    private static bool TryApplyResponse(string rawText, BossState boss, out bool responseCompleted)
    {
        responseCompleted = false;
        var text = StripRichText(rawText);

        if (IsAvailableText(text))
        {
            boss.HasResponse = true;
            boss.IsAlive = true;
            boss.HasError = false;
            boss.RemainingSeconds = 0f;
            responseCompleted = true;
            return true;
        }

        if (IsNotFoundText(text))
        {
            boss.HasResponse = true;
            boss.IsAlive = false;
            boss.HasError = true;
            boss.RemainingSeconds = 0f;
            responseCompleted = true;
            return true;
        }

        var hasBossStatus =
            (text.Contains(boss.CommandName, StringComparison.OrdinalIgnoreCase) ||
             text.Contains(boss.DisplayName, StringComparison.OrdinalIgnoreCase)) &&
            IsDeadText(text);
        var hasRespawnTime = TryParseTime(text, out var seconds);
        if (!hasBossStatus && !hasRespawnTime)
        {
            return false;
        }

        boss.HasResponse = true;
        boss.IsAlive = false;
        boss.HasError = false;
        if (hasRespawnTime)
        {
            boss.RemainingSeconds = Mathf.Max(0f, seconds);
            responseCompleted = true;
        }

        return true;
    }

    private static bool LooksLikeBossResponse(string text, BossState boss)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        return text.Contains(boss.CommandName, StringComparison.OrdinalIgnoreCase) ||
               text.Contains(boss.DisplayName, StringComparison.OrdinalIgnoreCase) ||
               IsNotFoundText(text) ||
               System.Text.RegularExpressions.Regex.IsMatch(
                   text,
                   "\\b(respawn|renasc|cooldown|tempo restante|tempo para)\\b",
                   System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }

    private static bool IsNotFoundText(string text)
    {
        return System.Text.RegularExpressions.Regex.IsMatch(
            text,
            @"boss\s+n(?:\u00e3o|ao)\s+encontrado",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }

    private static string StripRichText(string text)
    {
        return System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", string.Empty).Trim();
    }

    private static bool IsDeadText(string text)
    {
        return System.Text.RegularExpressions.Regex.IsMatch(
            text,
            "\\b(morto|morta|dead|destru[ií]do|destru[ií]da)\\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }

    private static bool IsAvailableText(string text)
    {
        return System.Text.RegularExpressions.Regex.IsMatch(
            text,
            "\\b(dispon[ií]vel|available|alive|vivo|viva|renasceu|spawnado|liberado|up)\\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }

    private static bool TryParseTime(string text, out float seconds)
    {
        seconds = 0f;

        var clock = System.Text.RegularExpressions.Regex.Match(
            text,
            @"(?<!\d)(?<a>\d{1,3}):(?<b>\d{2})(?::(?<c>\d{2}))?(?!\d)");
        if (clock.Success)
        {
            var a = int.Parse(clock.Groups["a"].Value);
            var b = int.Parse(clock.Groups["b"].Value);
            var c = clock.Groups["c"].Success ? int.Parse(clock.Groups["c"].Value) : 0;
            seconds = clock.Groups["c"].Success ? a * 3600f + b * 60f + c : a * 60f + b;
            return true;
        }

        var unitMatches = System.Text.RegularExpressions.Regex.Matches(
            text,
            @"(?<value>\d+(?:[\.,]\d+)?)\s*(?<unit>d(?:ia|ias)?|h(?:ora|oras)?|m(?:in(?:uto|utos)?)?|s(?:eg(?:undo|undos)?)?)\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        foreach (System.Text.RegularExpressions.Match match in unitMatches)
        {
            var value = float.Parse(match.Groups["value"].Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture);
            var unit = match.Groups["unit"].Value.ToLowerInvariant();
            seconds += unit.StartsWith("d") ? value * 86400f :
                        unit.StartsWith("h") ? value * 3600f :
                        unit.StartsWith("m") ? value * 60f : value;
        }

        return unitMatches.Count > 0;
    }

    private void OnGUI()
    {
        if (!Plugin.Enabled.Value)
        {
            return;
        }

        EnsureStyles();
        var scale = UiScale;
        var logicalScreenWidth = Screen.width / scale;
        var logicalScreenHeight = Screen.height / scale;
        var width = Mathf.Max(420f, Plugin.PanelWidth.Value);
        var height = Mathf.Clamp(Plugin.PanelHeight.Value, 220f, Mathf.Max(220f, logicalScreenHeight - 12f));
        const float toggleSize = 34f;
        const float gap = 6f;
        const float headerHeight = 34f;

        InitializePanelPosition(width, height, toggleSize, gap, logicalScreenWidth);
        ClampPanelPosition(width, height, toggleSize, gap, logicalScreenWidth, logicalScreenHeight);

        var panelRect = new Rect(_panelPosition.x, _panelPosition.y, width, height);
        HandlePanelDragging(panelRect, headerHeight);
        ClampPanelPosition(width, height, toggleSize, gap, logicalScreenWidth, logicalScreenHeight);

        var lockRect = new Rect(panelRect.x + width + gap, panelRect.y, toggleSize, toggleSize);
        var toggleRect = new Rect(lockRect.x + toggleSize + gap, panelRect.y, toggleSize, toggleSize);
        var resizeRect = new Rect(toggleRect.x + 1f, toggleRect.y + toggleSize + 4f, toggleSize - 2f, 20f);
        var previousMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

        if (GUI.Button(lockRect, _interfaceUnlocked ? "○" : "●", _lockStyle))
        {
            ToggleInterfaceEditMode();
        }

        if (GUI.Button(toggleRect, _overlayShown ? "●" : "○", _toggleStyle))
        {
            _overlayShown = !_overlayShown;
        }

        if (GUI.Button(resizeRect, $"{Mathf.RoundToInt(scale * 100f)}%", _resizeStyle))
        {
            CycleUiScale();
        }

        if (!_overlayShown)
        {
            GUI.matrix = previousMatrix;
            return;
        }

        GUI.Box(panelRect, GUIContent.none, _boxStyle);
        var filterRect = new Rect(panelRect.x + panelRect.width - 146f, panelRect.y + 6f, 92f, headerHeight - 8f);
        if (GUI.Button(filterRect, Plugin.PinnedOnly.Value ? "Mostrar atos" : "So fixados", _filterStyle))
        {
            Plugin.PinnedOnly.Value = !Plugin.PinnedOnly.Value;
            Plugin.Instance.Config.Save();
            _scrollPosition = Vector2.zero;
        }
        if (Plugin.SessionKillCounterEnabled.Value)
        {
            GUI.Label(
                new Rect(panelRect.x + panelRect.width - 48f, panelRect.y + 6f, 40f, headerHeight - 8f),
                $"<color=#FFD84D><b>{_sessionKillCount}</b></color>",
                _labelStyle);
        }
        GUI.Label(
            new Rect(panelRect.x + 12f, panelRect.y + 6f, panelRect.width - 168f, headerHeight - 8f),
            "<b>Bosses</b>  (arraste o cabeçalho)",
            _labelStyle);

        var viewport = new Rect(
            panelRect.x + 8f,
            panelRect.y + headerHeight,
            panelRect.width - 16f,
            panelRect.height - headerHeight - 8f);
        var rowHeight = Mathf.Max(22f, OverlayFontSize + 8f);
        const float sectionHeaderHeight = 30f;
        var pinnedBosses = _bosses
            .Where(boss => boss.IsPinned)
            .OrderBy(boss => boss.PreferredOrder)
            .ToList();
        var showDoubleXpInPinned = Plugin.DoubleXpMonitorEnabled.Value;
        var preferredRows = GetPreferredRowKeys(pinnedBosses, showDoubleXpInPinned);
        var actBosses = Enumerable.Range(1, 4)
            .Select(GetActBosses)
            .ToList();
        var contentHeight = 8f;
        if (pinnedBosses.Count > 0 || showDoubleXpInPinned)
        {
            contentHeight += sectionHeaderHeight + preferredRows.Count * rowHeight;
        }

        if (!Plugin.PinnedOnly.Value)
        {
            for (var act = 1; act <= 4; act++)
            {
                contentHeight += sectionHeaderHeight;
                if (_expandedActs[act - 1])
                {
                    contentHeight += actBosses[act - 1].Count * rowHeight;
                    if (act == 4)
                    {
                        contentHeight += rowHeight * (showDoubleXpInPinned ? 2f : 3f);
                    }
                }
            }
        }
        else if (pinnedBosses.Count == 0 && !showDoubleXpInPinned)
        {
            contentHeight += rowHeight;
        }

        contentHeight = Mathf.Max(viewport.height, contentHeight);
        var maxScrollY = Mathf.Max(0f, contentHeight - viewport.height);
        if (Event.current != null && Event.current.type == EventType.ScrollWheel && viewport.Contains(Event.current.mousePosition))
        {
            _scrollPosition.y = Mathf.Clamp(_scrollPosition.y + Event.current.delta.y * rowHeight, 0f, maxScrollY);
            Event.current.Use();
        }
        _scrollPosition.y = Mathf.Clamp(_scrollPosition.y, 0f, maxScrollY);

        // O overload de BeginScrollView usado pelo UnityEngine.GUI não é
        // suportado pelo wrapper IL2CPP desta versão. O grupo fornece o mesmo
        // recorte e a rolagem é aplicada manualmente pelo mouse wheel.
        GUI.BeginGroup(viewport);
        var rowWidth = viewport.width - 10f;
        var pinButtonWidth = Mathf.Clamp(OverlayFontSize * 2.8f, 48f, 60f);
        var cursorY = 4f - _scrollPosition.y;

        if (pinnedBosses.Count > 0 || showDoubleXpInPinned)
        {
            GUI.Label(new Rect(4f, cursorY, rowWidth, sectionHeaderHeight), $"Preferenciais ({pinnedBosses.Count})", _sectionStyle);
            cursorY += sectionHeaderHeight;
            foreach (var rowIndex in preferredRows)
            {
                if (rowIndex == DoubleXpRowIndex)
                {
                    DrawDoubleXpRow(cursorY, rowWidth, rowHeight, allowReordering: true);
                }
                else
                {
                    var boss = _bosses.FirstOrDefault(item => item.Index == rowIndex);
                    if (boss == null)
                    {
                        continue;
                    }

                    DrawBossRow(boss, cursorY, rowWidth, rowHeight, pinButtonWidth, true, 0);
                }

                cursorY += rowHeight;
            }
        }

        if (Plugin.PinnedOnly.Value)
        {
            if (pinnedBosses.Count == 0 && !showDoubleXpInPinned)
            {
                GUI.Label(new Rect(4f, cursorY, rowWidth, rowHeight), "Nenhum boss fixado. Use 'Fixar' para adicionar um.", _labelStyle);
            }
        }
        else
        {
            for (var act = 1; act <= 4; act++)
            {
                var actBossList = actBosses[act - 1];
                var actHeader = $"{(_expandedActs[act - 1] ? "[-]" : "[+]" )} {GetActTitle(act)} ({actBossList.Count})";
                if (GUI.Button(new Rect(4f, cursorY, rowWidth, sectionHeaderHeight - 2f), actHeader, _sectionStyle))
                {
                    ToggleAct(act);
                }

                cursorY += sectionHeaderHeight;
                if (!_expandedActs[act - 1])
                {
                    continue;
                }

                foreach (var boss in actBossList)
                {
                    DrawBossRow(boss, cursorY, rowWidth, rowHeight, pinButtonWidth, false, act);
                    cursorY += rowHeight;
                }

                if (act == 4)
                {
                    DrawSessionCounterRow(cursorY, rowWidth, rowHeight);
                    cursorY += rowHeight;
                    DrawShortRespawnHighlightRow(cursorY, rowWidth, rowHeight);
                    cursorY += rowHeight;
                    if (!showDoubleXpInPinned)
                    {
                        DrawDoubleXpRow(cursorY, rowWidth, rowHeight);
                        cursorY += rowHeight;
                    }
                }
            }
        }
        GUI.EndGroup();
        CompleteBossRowReordering();
        GUI.matrix = previousMatrix;
    }

    private void InitializePanelPosition(float width, float height, float toggleSize, float gap, float logicalScreenWidth)
    {
        if (_panelPositionInitialized)
        {
            return;
        }

        var sideControlWidth = toggleSize * 2f + gap * 2f;
        var defaultX = logicalScreenWidth - width - sideControlWidth - Plugin.RightOffset.Value;
        var defaultY = Plugin.TopOffset.Value;
        _panelPosition = new Vector2(
            Plugin.PositionX.Value >= 0f ? Plugin.PositionX.Value : defaultX,
            Plugin.PositionY.Value >= 0f ? Plugin.PositionY.Value : defaultY);
        _panelPositionInitialized = true;
    }

    private void ClampPanelPosition(float width, float height, float toggleSize, float gap, float logicalScreenWidth, float logicalScreenHeight)
    {
        var sideControlWidth = toggleSize * 2f + gap * 2f;
        var maxX = Mathf.Max(4f, logicalScreenWidth - width - sideControlWidth - 4f);
        var maxY = Mathf.Max(4f, logicalScreenHeight - 38f);
        _panelPosition.x = Mathf.Clamp(_panelPosition.x, 4f, maxX);
        _panelPosition.y = Mathf.Clamp(_panelPosition.y, 4f, maxY);
    }

    private void CycleUiScale()
    {
        var current = UiScale;
        var next = UiScalePresets.FirstOrDefault(value => value > current + 0.001f);
        if (next <= 0f)
        {
            next = UiScalePresets[0];
        }

        Plugin.UiScale.Value = next;
        Plugin.Instance.Config.Save();
    }

    private void ToggleInterfaceEditMode()
    {
        _interfaceUnlocked = !_interfaceUnlocked;
        if (_interfaceUnlocked)
        {
            return;
        }

        _draggingPanel = false;
        _dragCandidateBossIndex = -1;
        _dragTargetBossIndex = -1;
        _draggingBoss = false;
        _dragInsertAfterTarget = false;
    }

    private void HandlePanelDragging(Rect panelRect, float headerHeight)
    {
        if (!_interfaceUnlocked)
        {
            return;
        }

        var currentEvent = Event.current;
        if (currentEvent == null || currentEvent.button != 0)
        {
            return;
        }

        // O painel e desenhado com GUI.matrix. O mouse continua chegando em
        // pixels da tela, enquanto panelRect usa coordenadas logicas; sem a
        // conversao o arraste fica inconsistente em escalas diferentes de 100%.
        var logicalMousePosition = currentEvent.mousePosition / UiScale;

        // O lado direito do cabeçalho contém os controles "So fixados" e a
        // quantidade de bosses; essa área precisa ficar livre para os botões.
        var dragHeaderWidth = Mathf.Max(40f, panelRect.width - 146f);
        if (currentEvent.type == EventType.MouseDown &&
            new Rect(panelRect.x, panelRect.y, dragHeaderWidth, headerHeight).Contains(logicalMousePosition))
        {
            _draggingPanel = true;
            _dragOffset = logicalMousePosition - _panelPosition;
            currentEvent.Use();
            return;
        }

        if (currentEvent.type == EventType.MouseDrag && _draggingPanel)
        {
            _panelPosition = logicalMousePosition - _dragOffset;
            currentEvent.Use();
            return;
        }

        if (currentEvent.type == EventType.MouseUp && _draggingPanel)
        {
            _draggingPanel = false;
            Plugin.PositionX.Value = _panelPosition.x;
            Plugin.PositionY.Value = _panelPosition.y;
            Plugin.Instance.Config.Save();
            currentEvent.Use();
        }
    }

    private static bool ShouldHighlightShortRespawn(BossState boss)
    {
        return Plugin.HighlightShortRespawnTimes.Value &&
               boss.HasResponse &&
               !boss.IsAlive &&
               !boss.HasError &&
               boss.RemainingSeconds > 0f &&
               boss.RemainingSeconds < 60f;
    }

    private string GetBossStatusText(BossState boss)
    {
        if (!boss.HasResponse)
        {
            return ActiveBoss == boss ? "consultando..." : "aguardando...";
        }

        if (boss.IsAlive)
        {
            return "VIVO";
        }

        if (boss.HasError)
        {
            return "NAO ENCONTRADO";
        }

        if (boss.RemainingSeconds > 0f)
        {
            var remaining = TimeSpan.FromSeconds(Math.Ceiling(boss.RemainingSeconds));
            return remaining.TotalDays >= 1
                ? $"{(int)remaining.TotalDays}d {remaining.Hours:00}:{remaining.Minutes:00}:{remaining.Seconds:00}"
                : $"{(int)remaining.TotalHours:00}:{remaining.Minutes:00}:{remaining.Seconds:00}";
        }

        return "MORTO";
    }

    private void EnsureStyles()
    {
        if (_boxStyle != null && _labelStyle != null && _toggleStyle != null && _pinButtonStyle != null && _sectionStyle != null && _resizeStyle != null && _filterStyle != null && _lockStyle != null)
        {
            _labelStyle.fontSize = OverlayFontSize;
            _toggleStyle.fontSize = OverlayFontSize + 4;
            _lockStyle.fontSize = OverlayFontSize + 1;
            _pinButtonStyle.fontSize = Mathf.Max(10, OverlayFontSize - 2);
            _sectionStyle.fontSize = OverlayFontSize;
            _resizeStyle.fontSize = Mathf.Max(9, OverlayFontSize - 5);
            _filterStyle.fontSize = Mathf.Max(10, OverlayFontSize - 3);
            return;
        }

        _boxStyle = new GUIStyle
        {
            alignment = TextAnchor.UpperLeft,
            normal = { textColor = new Color(1f, 1f, 1f, 0.92f) }
        };
        _labelStyle = new GUIStyle
        {
            alignment = TextAnchor.UpperLeft,
            richText = true,
            fontSize = OverlayFontSize,
            clipping = TextClipping.Clip,
            normal = { textColor = Color.white }
        };
        _toggleStyle = new GUIStyle
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = OverlayFontSize + 4,
            normal = { textColor = new Color(0.35f, 0.85f, 1f, 0.95f) },
            hover = { textColor = Color.white },
            active = { textColor = new Color(0.2f, 0.65f, 0.85f, 1f) }
        };
        _lockStyle = new GUIStyle
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = OverlayFontSize + 1,
            normal = { textColor = new Color(1f, 0.25f, 0.25f, 1f) },
            hover = { textColor = new Color(1f, 0.65f, 0.65f, 1f) },
            active = { textColor = new Color(0.85f, 0.1f, 0.1f, 1f) }
        };
        _pinButtonStyle = new GUIStyle
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.Max(10, OverlayFontSize - 2),
            normal = { textColor = new Color(0.65f, 0.8f, 1f, 1f) },
            hover = { textColor = Color.white },
            active = { textColor = new Color(0.35f, 0.6f, 1f, 1f) }
        };
        _sectionStyle = new GUIStyle
        {
            alignment = TextAnchor.MiddleLeft,
            fontSize = OverlayFontSize,
            normal = { textColor = new Color(0.95f, 0.85f, 0.45f, 1f) },
            hover = { textColor = Color.white },
            active = { textColor = new Color(1f, 0.95f, 0.55f, 1f) }
        };
        _resizeStyle = new GUIStyle
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.Max(9, OverlayFontSize - 5),
            normal = { textColor = new Color(0.65f, 0.72f, 0.8f, 0.85f) },
            hover = { textColor = Color.white },
            active = { textColor = new Color(0.45f, 0.8f, 1f, 1f) }
        };
        _filterStyle = new GUIStyle
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.Max(10, OverlayFontSize - 3),
            normal = { textColor = new Color(0.75f, 0.82f, 0.92f, 0.95f) },
            hover = { textColor = Color.white },
            active = { textColor = new Color(0.45f, 0.8f, 1f, 1f) }
        };
    }
}

[HarmonyPatch(typeof(ClientChatSystem), nameof(ClientChatSystem.OnUpdate))]
internal static class ClientChatSystemPatch
{
    [HarmonyPrefix]
    [HarmonyPriority(Priority.First)]
    private static void Prefix(ClientChatSystem __instance)
    {
        BossRespawnOverlayBehaviour.Instance?.HandleChatUpdate(__instance);
    }
}

[HarmonyPatch(typeof(ClientChatSystem), "ParseCommand")]
internal static class ClientChatCommandPatch
{
    [HarmonyPrefix]
    private static void Prefix(string text)
    {
        BossRespawnOverlayBehaviour.Instance?.NotifyManualChatCommand(text);
    }
}
