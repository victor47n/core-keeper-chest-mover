using System.Collections.Generic;
using System.Globalization;
using ChestMoverOptions;
using Inventory;
using Pug.Sprite;
using PugMod;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using Object = UnityEngine.Object;

// Chest Mover 1.0.1 - works with Core Keeper 1.3.1.
// Move everything from one chest to another without emptying it by hand: point at the chest the items leave
// ("out", orange arrow up), press the key; point at the chest they go to ("in", green arrow down), press it again.
//
// How it works (client only, no Harmony, no server mod needed):
// - The transfer is made of the same requests the game's chest window sends when you drag an item:
//   player.QueueInputAction(UIInputAction.InventoryChange, Create.MoveAmount(...)), one per slot. The host runs them
//   with its own InventoryUpdateSystem, with or without this mod. The client entities in the request are turned into
//   the server's by the game's RPC code, like for the chest window.
// - MoveAmount (destroyExisting = false) only moves into a slot that can take the item (empty, or the same stackable
//   item under 9999, honouring slot requirements): InventoryUtility.TryMove returns false and leaves the item where it
//   is when no slot fits. MoveOrDropItem / MoveOrDropAmount / MoveOrDropItems would throw the rest on the floor, and
//   MoveInventory can grow the target's slot list: neither is used. So nothing ever falls on the floor: what does not
//   fit stays in the "out" chest.
// - Slot positions are kept when the same slot of the "in" chest is free: the request's slot hint is the item's own
//   slot. Requests whose slot is free go first, so the others (sent to the first free slot) never take their place.
// - The game sends one queued request per server tick. After the queue is empty the mod waits a moment for the
//   server's answer, reads the "out" chest again and sends one more pass for what is left (a stack only partly
//   merged into a 9999 stack, for example). It stops when the chest is empty or a pass moved nothing.
// - The client only has the chests near the player (SetGhostRelevancySetSystem: about 21 tiles to the sides and 14
//   up/down from the camera), so both chests must be in that area when the "in" chest is marked.
//
// Later (not in 1.0.0): a host mode for a far "out" chest (the server keeps chests loaded up to ~300 tiles from a
// player, more with a KeepAreaLoadedCD entity). The chests are remembered by tile + object id (ChestRef), not only by
// entity, so the same reference can be found again in the server world; the client would ask the host with a
// sentinel InventoryChangeData that the vanilla InventoryUpdateSystem ignores, read and removed from the
// InventoryChangeBuffer by a host system that runs first. See TransferMode.
//
// No System.Reflection, System.IO, Stopwatch or Harmony (the mod loader refuses them): see CLAUDE.md.

public class ChestMoverMod : IMod
{
    // Also the config folder name: <game config>/mods/ChestMover/.
    public const string MOD_NAME = "ChestMover";
    public const string MOD_VERSION = "1.0.1";

    private const double ConfigRefreshInterval = 5.0;

    private double _nextConfigRefresh;
    private World _serverWorld;
    private bool _serverPending;

    public void EarlyInit()
    {
        Debug.Log($"[{MOD_NAME}] Loading v{MOD_VERSION}");
        API.Client.OnWorldDestroyed += OnClientWorldDestroyed;
        API.Server.OnWorldCreated += OnServerWorldCreated;
        API.Server.OnWorldDestroyed += OnServerWorldDestroyed;
    }

    public void Init()
    {
        ChestMoverConfig.Reload();
        ChestMoverState.Unloaded = false;
        Debug.Log($"[{MOD_NAME}] Loaded v{MOD_VERSION} ({ChestMoverConfig.Describe()})");
        ModOptionsMenu.Register("Chest Mover", "Chest Mover", new[]
        {
            ModMenuOption.Key("Mark chest key", "Tecla de marcar baú",
                () => ChestMoverConfig.MarkKey.ToString(), ChestMoverConfig.SetMarkKey),
            ModMenuOption.Key("Cancel key", "Tecla de desmarcar",
                () => ChestMoverConfig.CancelKey.ToString(), ChestMoverConfig.SetCancelKey),
            ModMenuOption.Toggle("Keep slot positions", "Manter os itens no mesmo lugar",
                () => ChestMoverConfig.KeepSlots, ChestMoverConfig.SetKeepSlots),
            ModMenuOption.Toggle("Long range (local server)", "Longo alcance (servidor local)",
                () => ChestMoverConfig.HostMode, ChestMoverConfig.SetHostMode),
            ModMenuOption.Toggle("Debug log", "Registro para depuração",
                () => ChestMoverConfig.DebugLogging, ChestMoverConfig.SetDebugLogging),
        });
        ChestMoverOverlay.Create();
    }

    public void Shutdown()
    {
        API.Client.OnWorldDestroyed -= OnClientWorldDestroyed;
        API.Server.OnWorldCreated -= OnServerWorldCreated;
        API.Server.OnWorldDestroyed -= OnServerWorldDestroyed;
        ChestMoverHost.Ready = false;
        _serverWorld = null;
        ChestMoverState.Unloaded = true;
        ChestMover.Reset();
        MoveMarkers.Hide();
        ChestMoverOverlay.Destroy();
    }

    public void ModObjectLoaded(Object obj)
    {
    }

    public void Update()
    {
        double t0 = ChestMoverPerf.Begin();
        try
        {
            UpdateInner();
        }
        finally
        {
            ChestMoverPerf.End(ChestMoverPerf.Section.Update, t0);
            ChestMoverPerf.Report();
        }
    }

    private void UpdateInner()
    {
        double now = Time.realtimeSinceStartupAsDouble;
        if (now >= _nextConfigRefresh)
        {
            _nextConfigRefresh = now + ConfigRefreshInterval;
            ChestMoverConfig.Reload();
        }
        ModOptionsMenu.Update();
        TryRegisterServer();

        PlayerController player = Manager.main != null ? Manager.main.player : null;
        World world = GetClientWorld();
        if (player == null || world == null)
        {
            ChestMover.Reset();
            MoveMarkers.Hide();
            return;
        }
        double tTick = ChestMoverPerf.Begin();
        ChestMover.Tick(player, world);
        ChestMoverPerf.End(ChestMoverPerf.Section.Tick, tTick);
        double tMarkers = ChestMoverPerf.Begin();
        MoveMarkers.Show(world);
        ChestMoverPerf.End(ChestMoverPerf.Section.Markers, tMarkers);
    }

    private void OnClientWorldDestroyed()
    {
        ChestMover.Reset();
        MoveMarkers.Hide();
    }

    // A server world exists in this process in single player and when hosting (not for a guest). The game's systems
    // may not all exist when the event fires, so the registration is retried every frame.
    private void OnServerWorldCreated()
    {
        _serverPending = true;
        ChestMoverHost.Ready = false;
        TryRegisterServer();
    }

    private void OnServerWorldDestroyed()
    {
        _serverWorld = null;
        _serverPending = false;
        ChestMoverHost.Ready = false;
        ChestMoverHost.Reset();
    }

    private void TryRegisterServer()
    {
        if (!_serverPending)
        {
            return;
        }
        World world;
        try
        {
            world = API.Server.World;
        }
        catch (System.Exception)
        {
            return; // ECS manager not ready yet
        }
        if (world == null || !world.IsCreated)
        {
            return;
        }
        if (ChestMoverServerSystem.TryRegister(world))
        {
            _serverWorld = world;
            _serverPending = false;
            ChestMoverHost.Ready = true;
        }
    }

    private static World GetClientWorld()
    {
        try
        {
            World world = API.Client.World;
            return world != null && world.IsCreated ? world : null;
        }
        catch (System.Exception)
        {
            return null; // ECS manager not ready yet.
        }
    }
}

// ---- config ----

// One file per setting: <game config>/mods/ChestMover/cfg-<name>.json, edit its "value". Re-read every few seconds.
public class ChestMoverSettings
{
    // Point at a chest and press: first the chest the items leave, then the one they go to.
    public string markKey = "J";
    // Clears the marks.
    public string cancelKey = "Backspace";
    // Items go to the same slot in the new chest when it is free.
    public bool keepSlots = true;
    // Move the items in the game's own server (single player or hosting): reaches chests far away.
    public bool hostMode = true;
    // Writes what the mod does to Player.log.
    public bool debugLogging = false;
}

public static class ChestMoverConfig
{
    private const string Section = "cfg";

    private static IConfigEntry<string> _markKeyEntry, _cancelKeyEntry;
    private static IConfigEntry<bool> _keepSlotsEntry, _hostModeEntry, _debugEntry;
    private static string _lastDescription;

    public static KeyCode MarkKey { get; private set; } = KeyCode.J;
    public static KeyCode CancelKey { get; private set; } = KeyCode.Backspace;
    public static bool KeepSlots { get; private set; } = true;
    public static bool HostMode { get; private set; } = true;
    public static bool DebugLogging { get; private set; }

    public static void Reload()
    {
        var d = new ChestMoverSettings();
        var s = new ChestMoverSettings
        {
            markKey = Read(ref _markKeyEntry, "markKey", d.markKey,
                "Key that marks the chest under the cursor: first the chest the items leave, then the one they go to " +
                "(Unity KeyCode name, default J, None = off)."),
            cancelKey = Read(ref _cancelKeyEntry, "cancelKey", d.cancelKey,
                "Key that clears the marks (Unity KeyCode name, default Backspace, None = off)."),
            keepSlots = Read(ref _keepSlotsEntry, "keepSlots", d.keepSlots,
                "true = each item goes to the same slot in the new chest when that slot is free (default true)."),
            hostMode = Read(ref _hostModeEntry, "hostMode", d.hostMode,
                "true = move the items in the game's own server when it runs in this process (single player or hosting): " +
                "chests up to ~300 tiles away work. false = always the client mode, ~20 tiles (default true)."),
            debugLogging = Read(ref _debugEntry, "debugLogging", d.debugLogging,
                "true = write what the mod does to Player.log (default false)."),
        };
        MarkKey = ParseKey(s.markKey, KeyCode.J);
        CancelKey = ParseKey(s.cancelKey, KeyCode.Backspace);
        KeepSlots = s.keepSlots;
        HostMode = s.hostMode;
        DebugLogging = s.debugLogging;

        string description = Describe();
        if (_lastDescription != null && description != _lastDescription)
        {
            Debug.Log($"[{ChestMoverMod.MOD_NAME}] Settings changed: {description}");
        }
        _lastDescription = description;
    }

    private static T Read<T>(ref IConfigEntry<T> entry, string key, T defaultValue, string description)
    {
        try
        {
            if (entry == null)
            {
                entry = API.Config.Register(ChestMoverMod.MOD_NAME, Section, description, key, defaultValue);
            }
            return entry.Value;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"[{ChestMoverMod.MOD_NAME}] Could not read cfg-{key}.json, using the default: {e.Message}");
            return defaultValue;
        }
    }

    private static KeyCode ParseKey(string value, KeyCode fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }
        return System.Enum.TryParse(value.Trim(), true, out KeyCode key) ? key : fallback;
    }

    public static void SetMarkKey(string value) => Write(_markKeyEntry, value);
    public static void SetCancelKey(string value) => Write(_cancelKeyEntry, value);
    public static void SetKeepSlots(bool value) => Write(_keepSlotsEntry, value);
    public static void SetHostMode(bool value) => Write(_hostModeEntry, value);
    public static void SetDebugLogging(bool value) => Write(_debugEntry, value);

    private static void Write<T>(IConfigEntry<T> entry, T value)
    {
        if (entry == null)
        {
            return;
        }
        entry.Value = value;
        Reload();
    }

    public static string Describe()
    {
        return "markKey=" + MarkKey + " cancelKey=" + CancelKey + " keepSlots=" + KeepSlots + " hostMode=" + HostMode + " debugLogging=" + DebugLogging;
    }
}

// ---- shared state ----

public static class ChestMoverState
{
    public static bool Unloaded;
}

// A chest remembered by its tile and object id, plus the entity it had when last seen. Ghost entities on the client
// are recreated when the chest leaves and comes back into the player's area, so the tile is what identifies it.
// (The same tile + id also finds the chest in the server world, for the future host mode.)
public struct ChestRef
{
    public bool Set;
    public Entity Entity;
    public int2 Tile;
    public ObjectID Id;

    public static ChestRef Of(Entity entity, float3 position, ObjectID id)
    {
        return new ChestRef { Set = true, Entity = entity, Tile = TileOf(position), Id = id };
    }

    public static int2 TileOf(float3 position)
    {
        return (int2)math.round(position.xz);
    }

    public override string ToString()
    {
        return Id + " at " + Tile.x + "," + Tile.y;
    }
}

// How the items are moved. 1.0.0 has only the client mode; HostTransfer is the planned mode for far chests.
public enum TransferMode
{
    // Requests the game's chest window would send; both chests must be within ~20 tiles. Works in any world.
    ClientRequests,
    // The server world of this process moves the items; works up to ~300 tiles. Single player and hosting only.
    HostTransfer,
}

// ---- marking and transfer ----

public static class ChestMover
{
    // Tile distance from the cursor to the chest's center that still counts as "on the chest".
    private const float PickRadius = 1.5f;
    // No chest under the cursor: the chest closest to the player counts, up to this many tiles away.
    private const float NearPlayerRadius = 6f;
    private const float CandidateInterval = 0.1f;
    // What the client receives around the camera (half screen 15 x 8 + 6, see SetGhostRelevancySetSystem).
    private const float ClientAreaX = 21f;
    private const float ClientAreaZ = 14f;
    // After the game sent our last request: wait this long for the server's answer before reading the chest again.
    private const float SettleSeconds = 0.6f;
    // Give up if the game's request queue never empties (should take well under a second).
    private const float QueueTimeoutSeconds = 15f;
    private const int MaxPasses = 4;
    private const float HostTimeoutSeconds = 5f;

    private enum Phase
    {
        Idle,
        SourceMarked,
        Transferring,
    }

    private struct SlotItem
    {
        public int Slot;
        public ObjectDataCD Data;
    }

    private static Phase _phase = Phase.Idle;
    public static ChestRef Source;
    public static ChestRef Target;
    // The chest that just received items, shown as "in" for DoneSeconds after the transfer.
    public static ChestRef Done;
    private static float _doneUntil;
    private const float DoneSeconds = 0.5f;
    // The chest the mark key would pick right now (shown with a white arrow).
    public static ChestRef Candidate;
    private static float _nextCandidate;
    // True while the server world runs the transfer (HostTransfer); false for the client requests.
    private static bool _hostMode;
    private static int _pass;
    private static int _startStacks;
    private static int _startItems;
    private static int _lastItems;
    private static int _sentThisPass;
    private static float _queueSentAt;
    private static bool _queueSeenEmpty;
    private static float _settleUntil;
    private static World _queryWorld;
    private static float _nextRefind;
    private static EntityQuery _chestQuery;
    private static bool _hasQuery;
    private static readonly List<SlotItem> _items = new List<SlotItem>();
    private static readonly List<SlotItem> _later = new List<SlotItem>();

    public static bool Transferring => _phase == Phase.Transferring;

    public static void Reset()
    {
        _phase = Phase.Idle;
        Source = default;
        Target = default;
        Candidate = default;
        Done = default;
        _hostMode = false;
        ChestMoverHost.Reset();
        _hasQuery = false;
        _queryWorld = null;
    }

    public static void Tick(PlayerController player, World world)
    {
        if (ChestMoverState.Unloaded)
        {
            return;
        }
        if (Done.Set && UnityEngine.Time.realtimeSinceStartup >= _doneUntil)
        {
            Done = default;
        }
        if (_phase == Phase.Transferring)
        {
            UpdateTransfer(player, world);
        }
        else if (_phase == Phase.SourceMarked)
        {
            // Walked away and back: the chest's client entity is a new one; find it so its arrow shows again.
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (now >= _nextRefind)
            {
                _nextRefind = now + 0.5f;
                Resolve(world, ref Source);
            }
        }
        UpdateCandidate(player, world);
        HandleInput(player, world);
    }

    // Preview of what the mark key would pick: the chest under the cursor, else the closest one to the player.
    private static void UpdateCandidate(PlayerController player, World world)
    {
        float now = UnityEngine.Time.realtimeSinceStartup;
        if (now < _nextCandidate)
        {
            return;
        }
        _nextCandidate = now + CandidateInterval;
        double t0 = ChestMoverPerf.Begin();
        FindCandidate(player, world);
        ChestMoverPerf.End(ChestMoverPerf.Section.Candidate, t0);
    }

    private static void FindCandidate(PlayerController player, World world)
    {
        Candidate = default;
        // The white arrow only helps while choosing the destination: nothing is shown with no chest marked.
        if (_phase != Phase.SourceMarked || ModOptionsMenu.Capturing || SendClientInputSystem.PlayerInputBlocked() ||
            ChestMoverConfig.MarkKey == KeyCode.None)
        {
            return;
        }
        bool hostMode = ChestMoverConfig.HostMode && ChestMoverHost.Ready;
        // Client mode: both chests must be inside the area the game sends to this computer.
        if (!hostMode && !InClientArea(Source.Tile))
        {
            return;
        }
        if (!TryPickChest(player, world, true, out Entity entity, out float3 position, out ObjectID id))
        {
            return;
        }
        ChestRef picked = ChestRef.Of(entity, position, id);
        if (math.all(picked.Tile == Source.Tile) || (!hostMode && !InClientArea(picked.Tile)))
        {
            return; // the same chest (the key would clear the mark), or one the transfer could not reach
        }
        Candidate = picked;
    }

    private static void Log(string message)
    {
        if (ChestMoverConfig.DebugLogging)
        {
            Debug.Log($"[{ChestMoverMod.MOD_NAME}] {message}");
        }
    }

    private static void Say(string english, string portuguese, float seconds = 3f)
    {
        ChestMoverOverlay.Flash(ModOptionsMenu.Text(english, portuguese), seconds);
    }

    // ---- input ----

    private static void HandleInput(PlayerController player, World world)
    {
        if (ModOptionsMenu.Capturing)
        {
            return; // the options menu is waiting for a key: picking J must not mark a chest
        }
        bool cancel = ChestMoverConfig.CancelKey != KeyCode.None && Input.GetKeyDown(ChestMoverConfig.CancelKey);
        bool mark = ChestMoverConfig.MarkKey != KeyCode.None && Input.GetKeyDown(ChestMoverConfig.MarkKey);
        if (!cancel && !mark)
        {
            return;
        }
        // Chat, menus and open inventories: the keys belong to them. (While our requests are still queued the game
        // also reports input as blocked; then only the cancel key is read.)
        bool blocked = SendClientInputSystem.PlayerInputBlocked();
        if (cancel && (!blocked || _phase == Phase.Transferring))
        {
            if (_phase != Phase.Idle)
            {
                if (_phase == Phase.Transferring)
                {
                    // Requests already handed to the game still run; nothing new is sent.
                    Log($"Cancelled during pass {_pass}");
                }
                Reset();
                Say("Chest Mover: marks cleared", "Chest Mover: marcação desfeita", 2f);
            }
            return;
        }
        if (!mark || blocked || _phase == Phase.Transferring)
        {
            return;
        }

        if (!TryPickChest(player, world, _phase == Phase.SourceMarked, out Entity entity, out float3 position, out ObjectID id))
        {
            Say("Chest Mover: no chest nearby", "Chest Mover: nenhum baú por perto");
            return;
        }
        ChestRef picked = ChestRef.Of(entity, position, id);

        if (_phase == Phase.Idle)
        {
            Source = picked;
            _phase = Phase.SourceMarked;
            Log($"Out chest marked: {Source}");
            Say("Chest Mover: now mark the destination chest", "Chest Mover: agora marque o baú de destino", 4f);
            return;
        }

        // Source marked: same chest again = unmark, another chest = target.
        if (math.all(picked.Tile == Source.Tile))
        {
            Reset();
            Say("Chest Mover: marks cleared", "Chest Mover: marcação desfeita", 2f);
            return;
        }
        Target = picked;
        Log($"In chest marked: {Target}");
        // Host mode (the game's server runs in this process) reaches chests far away; otherwise the client mode.
        StartTransfer(player, world,
            ChestMoverConfig.HostMode && ChestMoverHost.Ready ? TransferMode.HostTransfer : TransferMode.ClientRequests);
    }

    // The chest under the cursor (up to PickRadius tiles from it); with none there, the chest closest to the player
    // (up to NearPlayerRadius tiles), skipping the already marked "out" chest when excludeSource is set. Only the chests
    // the game is drawing are looked at.
    private static bool TryPickChest(PlayerController player, World world, bool excludeSource, out Entity entity,
        out float3 position, out ObjectID id)
    {
        entity = Entity.Null;
        position = default;
        id = ObjectID.None;
        if (Manager.ui == null || Manager.ui.mouse == null || Manager.memory == null)
        {
            return false;
        }
        EntityManager em = world.EntityManager;
        Vector3 mouse = Manager.ui.mouse.GetMouseGameViewPosition();
        Vector3 me = player.transform.position;
        Chest byMouse = null;
        Chest byPlayer = null;
        float mouseSq = PickRadius * PickRadius;
        float playerSq = NearPlayerRadius * NearPlayerRadius;
        foreach (KeyValuePair<Entity, EntityMonoBehaviour> pair in Manager.memory.entityMonoLookUp)
        {
            // Table (pedestals, mannequins, aquariums, display tables...) is a Chest in the game's code, but it shows
            // a few items and is not storage: moving a whole chest into it would drop one item and stop.
            if (!(pair.Value is Chest chest) || chest is Table || chest == null || !chest.gameObject.activeInHierarchy ||
                !chest.entityExist)
            {
                continue;
            }
            Vector3 p = chest.transform.position; // render space, like the mouse point
            float dx = p.x - mouse.x;
            float dz = p.z - mouse.z;
            float sq = dx * dx + dz * dz;
            if (sq < mouseSq)
            {
                mouseSq = sq;
                byMouse = chest;
            }
            float mx = p.x - me.x;
            float mz = p.z - me.z;
            float psq = mx * mx + mz * mz;
            if (psq < playerSq && !(excludeSource && IsSourceChest(em, chest.entity)))
            {
                playerSq = psq;
                byPlayer = chest;
            }
        }
        Chest best = byMouse != null ? byMouse : byPlayer;
        if (best == null)
        {
            return false;
        }
        Entity e = best.entity;
        if (!em.Exists(e) || !em.HasBuffer<ContainedObjectsBuffer>(e) || !em.HasBuffer<InventoryBuffer>(e) ||
            !em.HasComponent<LocalTransform>(e))
        {
            Log($"{best} has no inventory in the client world");
            return false;
        }
        entity = e;
        position = em.GetComponentData<LocalTransform>(e).Position;
        id = em.HasComponent<ObjectDataCD>(e) ? em.GetComponentData<ObjectDataCD>(e).objectID : ObjectID.None;
        return true;
    }

    private static bool IsSourceChest(EntityManager em, Entity e)
    {
        if (!Source.Set || e == Entity.Null || !em.Exists(e) || !em.HasComponent<LocalTransform>(e))
        {
            return false;
        }
        return math.all(ChestRef.TileOf(em.GetComponentData<LocalTransform>(e).Position) == Source.Tile);
    }

    // ---- finding the chests again ----

    // Updates the reference's entity if the chest was recreated (left the player's area and came back).
    public static bool Resolve(World world, ref ChestRef chest)
    {
        if (!chest.Set)
        {
            return false;
        }
        EntityManager em = world.EntityManager;
        if (IsChestAt(em, chest.Entity, chest))
        {
            return true;
        }
        // Only called on a key press or between passes, so scanning the chests is cheap enough.
        EnsureQuery(world);
        NativeArray<Entity> entities = _chestQuery.ToEntityArray(Allocator.Temp);
        try
        {
            foreach (Entity e in entities)
            {
                if (IsChestAt(em, e, chest))
                {
                    Log($"{chest} found again as a new entity");
                    chest.Entity = e;
                    return true;
                }
            }
        }
        finally
        {
            entities.Dispose();
        }
        return false;
    }

    private static bool IsChestAt(EntityManager em, Entity e, ChestRef chest)
    {
        if (e == Entity.Null || !em.Exists(e) || !em.HasBuffer<ContainedObjectsBuffer>(e) || !em.HasBuffer<InventoryBuffer>(e) ||
            !em.HasComponent<LocalTransform>(e))
        {
            return false;
        }
        if (!math.all(ChestRef.TileOf(em.GetComponentData<LocalTransform>(e).Position) == chest.Tile))
        {
            return false;
        }
        ObjectID id = em.HasComponent<ObjectDataCD>(e) ? em.GetComponentData<ObjectDataCD>(e).objectID : ObjectID.None;
        return id == chest.Id;
    }

    private static void EnsureQuery(World world)
    {
        if (_hasQuery && _queryWorld == world)
        {
            return;
        }
        _chestQuery = world.EntityManager.CreateEntityQuery(
            ComponentType.ReadOnly<ContainedObjectsBuffer>(),
            ComponentType.ReadOnly<InventoryBuffer>(),
            ComponentType.ReadOnly<LocalTransform>());
        _queryWorld = world;
        _hasQuery = true;
    }

    // True when the tile is inside the area the client receives around the camera.
    private static bool InClientArea(int2 tile)
    {
        if (Manager.camera == null)
        {
            return true;
        }
        Vector3 center = Manager.camera.GetCameraTargetPosition();
        return math.abs(tile.x - center.x) <= ClientAreaX && math.abs(tile.y - center.z) <= ClientAreaZ;
    }

    // ---- transfer ----

    private static void StartTransfer(PlayerController player, World world, TransferMode mode)
    {
        if (mode == TransferMode.HostTransfer)
        {
            // The server world finds both chests by tile + id: neither has to be near (or even loaded here).
            _hostMode = true;
            _phase = Phase.Transferring;
            _queueSentAt = UnityEngine.Time.realtimeSinceStartup;
            ChestMoverHost.Submit(new HostRequest
            {
                SourceTile = Source.Tile,
                SourceId = Source.Id,
                TargetTile = Target.Tile,
                TargetId = Target.Id,
                KeepSlots = ChestMoverConfig.KeepSlots,
            });
            Log($"Transfer {Source} -> {Target} ({mode})");
            Say("Chest Mover: moving items...", "Chest Mover: passando os itens...", 2f);
            return;
        }
        bool sourceHere = Resolve(world, ref Source);
        bool targetHere = Resolve(world, ref Target);
        if (!sourceHere || !targetHere)
        {
            // Keep the "out" mark: walk closer and mark the "in" chest again.
            Target = default;
            bool far = !InClientArea(Source.Tile);
            Log($"Out chest not reachable (far={far}): {Source}");
            if (far)
            {
                Say("Chest Mover: first chest too far (max. about 20 tiles)",
                    "Chest Mover: o primeiro baú está longe (máx. uns 20 blocos)", 5f);
            }
            else
            {
                Say("Chest Mover: the first chest is gone. Mark it again", "Chest Mover: o primeiro baú sumiu. Marque de novo", 4f);
                Reset();
            }
            return;
        }
        EntityManager em = world.EntityManager;
        GetInventory(em, Target.Entity, out int targetStart, out int targetSize);
        if (targetSize <= 0)
        {
            Target = default;
            Say("Chest Mover: this chest cannot take items", "Chest Mover: esse baú não aceita itens", 3f);
            return;
        }
        CountItems(em, Source.Entity, out _startStacks, out _startItems);
        if (_startStacks == 0)
        {
            Target = default;
            Say("Chest Mover: the first chest is empty", "Chest Mover: o primeiro baú está vazio", 3f);
            return;
        }
        _phase = Phase.Transferring;
        _pass = 0;
        _lastItems = _startItems;
        Log($"Transfer {Source} -> {Target} ({mode}): {_startStacks} stacks, {_startItems} items");
        Say("Chest Mover: moving items...", "Chest Mover: passando os itens...", 2f);
        SendPass(player, world);
    }

    // Slot range of the chest's own inventory (what the game's chest window shows). Also used by the host mode.
    public static void GetInventory(EntityManager em, Entity chest, out int start, out int size)
    {
        start = 0;
        size = 0;
        DynamicBuffer<InventoryBuffer> inventories = em.GetBuffer<InventoryBuffer>(chest, true);
        if (inventories.Length == 0)
        {
            return;
        }
        InventoryBuffer inventory = inventories[0];
        if (inventory.cantAddObjectsToInventory)
        {
            return;
        }
        int length = em.GetBuffer<ContainedObjectsBuffer>(chest, true).Length;
        start = inventory.startIndex;
        size = math.clamp(inventory.size, 0, math.max(0, length - start));
    }

    public static void CountItems(EntityManager em, Entity chest, out int stacks, out int items)
    {
        stacks = 0;
        items = 0;
        GetInventory(em, chest, out int start, out int size);
        DynamicBuffer<ContainedObjectsBuffer> contents = em.GetBuffer<ContainedObjectsBuffer>(chest, true);
        for (int i = start; i < start + size; i++)
        {
            if (contents[i].objectID != ObjectID.None)
            {
                stacks++;
                items += contents[i].amount;
            }
        }
    }

    // Queues one MoveAmount per filled slot of the "out" chest.
    private static void SendPass(PlayerController player, World world)
    {
        EntityManager em = world.EntityManager;
        GetInventory(em, Source.Entity, out int sourceStart, out int sourceSize);
        GetInventory(em, Target.Entity, out int targetStart, out int targetSize);
        DynamicBuffer<ContainedObjectsBuffer> source = em.GetBuffer<ContainedObjectsBuffer>(Source.Entity, true);
        DynamicBuffer<ContainedObjectsBuffer> target = em.GetBuffer<ContainedObjectsBuffer>(Target.Entity, true);

        _items.Clear();
        _later.Clear();
        for (int i = 0; i < sourceSize; i++)
        {
            ContainedObjectsBuffer item = source[sourceStart + i];
            if (item.objectID == ObjectID.None)
            {
                continue;
            }
            var entry = new SlotItem { Slot = i, Data = item.objectData };
            // Same slot free (or the same item with room): goes first, to keep its place.
            bool ownSlotFits = false;
            if (ChestMoverConfig.KeepSlots && i < targetSize)
            {
                ObjectDataCD there = target[targetStart + i].objectData;
                ownSlotFits = there.objectID == ObjectID.None ||
                    (there.objectID == item.objectID && there.variation == item.variation && there.amount < 9999);
            }
            (ownSlotFits ? _items : _later).Add(entry);
        }
        _items.AddRange(_later);

        Entity from = Source.Entity;
        Entity to = Target.Entity;
        // endIndex = start + size: search the whole "in" chest, like the game's own InventoryHandler.TryMoveTo.
        int end = targetStart + targetSize;
        foreach (SlotItem entry in _items)
        {
            int hint = ChestMoverConfig.KeepSlots && entry.Slot < targetSize ? entry.Slot : 0;
            player.QueueInputAction(new UIInputActionData
            {
                action = UIInputAction.InventoryChange,
                // destroyExisting = false: never replaces anything; no free slot = the item stays where it is.
                inventoryChangeData = Inventory.Create.MoveAmount(from, sourceStart + entry.Slot, to, targetStart + hint, end,
                    int.MaxValue, false),
            });
        }
        _pass++;
        _sentThisPass = _items.Count;
        _queueSentAt = UnityEngine.Time.realtimeSinceStartup;
        _queueSeenEmpty = false;
        Log($"Pass {_pass}: {_sentThisPass} requests ({_items.Count - _later.Count} to the same slot)");
    }

    // Waits for the server world's answer (it runs the whole transfer in one tick).
    private static void UpdateHost(PlayerController player, World world)
    {
        HostResult result = ChestMoverHost.Result;
        if (result.Outcome == HostOutcome.Pending)
        {
            if (UnityEngine.Time.realtimeSinceStartup - _queueSentAt > HostTimeoutSeconds)
            {
                Log("The server system did not answer");
                Say("Chest Mover: the server did not answer", "Chest Mover: o servidor não respondeu", 4f);
                Reset();
            }
            return;
        }
        ChestMoverHost.Reset();
        _hostMode = false;
        switch (result.Outcome)
        {
            case HostOutcome.Done:
                _startStacks = result.StartStacks;
                _startItems = result.StartItems;
                Log($"Done (host): {_startItems - result.LeftItems} of {_startItems} items moved, {result.LeftStacks} stacks left, " +
                    $"{result.Passes} pass(es)");
                Report(result.LeftStacks, result.LeftItems);
                return;
            case HostOutcome.NotLoaded:
                Log($"Chest not loaded in the server world: {Source} / {Target}");
                Say("Chest Mover: a chest is not loaded (too far from every player)",
                    "Chest Mover: um baú não está carregado (longe demais de todos os jogadores)", 5f);
                Reset();
                return;
            case HostOutcome.TargetCannotTake:
                Target = default;
                _phase = Phase.SourceMarked;
                Say("Chest Mover: this chest cannot take items", "Chest Mover: esse baú não aceita itens", 3f);
                return;
            case HostOutcome.SourceEmpty:
                Target = default;
                _phase = Phase.SourceMarked;
                Say("Chest Mover: the first chest is empty", "Chest Mover: o primeiro baú está vazio", 3f);
                return;
            default:
                // The server system failed (see the log): try the client mode, which needs both chests nearby.
                Log("Host mode failed; trying the client mode");
                _phase = Phase.SourceMarked;
                StartTransfer(player, world, TransferMode.ClientRequests);
                return;
        }
    }

    private static void UpdateTransfer(PlayerController player, World world)
    {
        if (_hostMode)
        {
            UpdateHost(player, world);
            return;
        }
        float now = UnityEngine.Time.realtimeSinceStartup;
        if (!_queueSeenEmpty)
        {
            if (player.GetNextUIInputAction().action != UIInputAction.None)
            {
                if (now - _queueSentAt > QueueTimeoutSeconds)
                {
                    Log("The game did not send the requests in time; stopping");
                    Finish(world, true);
                }
                return;
            }
            _queueSeenEmpty = true;
            _settleUntil = now + SettleSeconds;
            return;
        }
        if (now < _settleUntil)
        {
            return;
        }

        if (!Resolve(world, ref Source) || !Resolve(world, ref Target))
        {
            Log("A chest left the area during the transfer");
            Say("Chest Mover: a chest went out of reach. The rest stayed in the first chest",
                "Chest Mover: um baú ficou longe. O resto ficou no primeiro baú", 5f);
            Reset();
            return;
        }
        CountItems(world.EntityManager, Source.Entity, out int stacks, out int items);
        Log($"After pass {_pass}: {stacks} stacks, {items} items left");
        if (stacks == 0)
        {
            Finish(world, false);
            return;
        }
        bool progress = items != _lastItems;
        _lastItems = items;
        if (progress && _pass < MaxPasses)
        {
            SendPass(player, world);
            return;
        }
        Finish(world, false);
    }

    private static void Finish(World world, bool timedOut)
    {
        int stacks = 0;
        int items = 0;
        if (Resolve(world, ref Source))
        {
            CountItems(world.EntityManager, Source.Entity, out stacks, out items);
        }
        Log($"Done: {_startItems - items} of {_startItems} items moved, {stacks} stacks left, timedOut={timedOut}");
        Report(stacks, items);
    }

    // Tells the player how it went, from what is left in the "out" chest, and clears the marks.
    private static void Report(int stacks, int items)
    {
        ChestRef movedTo = items < _startItems ? Target : default;
        if (stacks == 0)
        {
            Say($"Chest Mover: {_startStacks} stacks moved", $"Chest Mover: {_startStacks} pilhas passaram", 3f);
        }
        else if (items == _startItems)
        {
            Say("Chest Mover: nothing moved. Is the chest full? (guests cannot move items)",
                "Chest Mover: nada passou. O baú está cheio? (visitante não pode mexer nos itens)", 5f);
        }
        else
        {
            Say($"Chest Mover: {stacks} stacks did not fit and stayed in the first chest",
                $"Chest Mover: {stacks} pilhas não couberam e ficaram no primeiro baú", 5f);
        }
        Reset();
        if (movedTo.Set)
        {
            // Feedback that the items really went there: the "in" chest keeps its green outline and arrow a moment.
            Done = movedTo;
            _doneUntil = UnityEngine.Time.realtimeSinceStartup + DoneSeconds;
        }
    }
}

// ---- markers ----

// Pixel-art arrow above each marked chest: orange pointing up = items leave, green pointing down = items go in.
// Same approach as Chest Keeper's gems: plain sprites parented to the chest's graphical object.
public static class MoveMarkers
{
    private const float PixelsPerTile = 16f;
    private const float Lift = 0.9f;
    private const float BobTiles = 0.06f;
    private const float BobSpeed = 3f;
    private static readonly Vector3 Offset = new Vector3(0f, 0.5f + 1.625f, -2.4375f);
    // D = outline, H = highlight, C = body, S = shade, . = transparent. Top row first.
    private static readonly string[] ArrowUp =
    {
        "....D....",
        "...DHD...",
        "..DHCCD..",
        ".DHCCCSD.",
        "DDDCCCDDD",
        "..DCCSD..",
        "..DCCSD..",
        "..DDDDD..",
    };

    private static GameObject _out;
    private static GameObject _in;
    private static GameObject _hint;
    private static Sprite _outSprite;
    private static Sprite _inSprite;
    private static Sprite _hintSprite;
    private static Transform _container;

    public static void Show(World world)
    {
        Camera camera = Manager.main != null && Manager.camera != null ? Manager.camera.gameCamera : null;
        bool hideUI = Manager.prefs != null && Manager.prefs.hideInGameUI;
        if (camera == null || Manager.memory == null || hideUI || ChestMoverState.Unloaded)
        {
            Hide();
            return;
        }
        EnsureResources();
        Place(ref _out, "ChestMoverOut", _outSprite, ChestMover.Source, camera, 0f, _outOutline, OutOutlineColor);
        ChestRef inChest = ChestMover.Target.Set ? ChestMover.Target : ChestMover.Done;
        Place(ref _in, "ChestMoverIn", _inSprite, inChest, camera, 0.5f, _inOutline, InOutlineColor);
        Place(ref _hint, "ChestMoverHint", _hintSprite, ChestMover.Candidate, camera, 0.25f, null, default);
    }

    public static void Hide()
    {
        Detach(_out, _outOutline);
        Detach(_in, _inOutline);
        Detach(_hint, null);
    }

    // Colored outline of the marked chests, the same way the game draws the white one under the cursor
    // (EntityMonoBehaviour.UpdateOutline): the chest is a SpriteObject (instanced, not a SpriteRenderer) and its
    // outline is the SpriteObject's outlineColor, transparent = no outline. The game rewrites that color only when the
    // hover state changes, so the mod sets it again every frame while the chest is marked.
    private static readonly Color OutOutlineColor = new Color(1f, 0.58f, 0.16f, 1f);
    private static readonly Color InOutlineColor = new Color(0.35f, 0.9f, 0.45f, 1f);

    private sealed class OutlineSlot
    {
        public EntityMonoBehaviour Mono;
        public bool Logged;
        public readonly List<SpriteObject> Targets = new List<SpriteObject>();
        public readonly List<OutlineController> Controllers = new List<OutlineController>();
    }

    private static readonly OutlineSlot _outOutline = new OutlineSlot();
    private static readonly OutlineSlot _inOutline = new OutlineSlot();

    private static void ApplyOutline(OutlineSlot slot, EntityMonoBehaviour mono, Color color)
    {
        if (slot.Mono != mono)
        {
            ClearOutline(slot); // the chest's graphical object was reused for another chest
            slot.Mono = mono;
        }
        // Where the game itself puts the outline: the interactable's sprite objects and controllers, else the first
        // sprite object of the chest.
        InteractableObject interactable = mono.interactable;
        if (interactable != null)
        {
            AddController(slot, interactable.optionalOutlineController);
            foreach (InteractableObject.SubInteractingData data in interactable.subInteractingData)
            {
                foreach (SpriteObject sprite in data.optionalSpriteObjectOutlines)
                {
                    AddTarget(slot, sprite);
                }
                foreach (OutlineController controller in data.optionalOutlineControllers)
                {
                    AddController(slot, controller);
                }
            }
        }
        else
        {
            foreach (OutlineController controller in mono.outlineControllers)
            {
                AddController(slot, controller);
            }
            if (mono.spriteObjects != null && mono.spriteObjects.Count > 0)
            {
                AddTarget(slot, mono.spriteObjects[0]);
            }
        }
        if (!slot.Logged && ChestMoverConfig.DebugLogging)
        {
            slot.Logged = true;
            Debug.Log($"[{ChestMoverMod.MOD_NAME}] Outline on {mono}: interactable={(interactable != null)} " +
                      $"spriteObjects={slot.Targets.Count} controllers={slot.Controllers.Count}");
        }
        foreach (SpriteObject sprite in slot.Targets)
        {
            if (sprite != null)
            {
                sprite.outlineColor = color;
            }
        }
        foreach (OutlineController controller in slot.Controllers)
        {
            if (controller != null)
            {
                controller.showOutline = true;
                controller.SetColor(color);
            }
        }
    }

    private static void AddTarget(OutlineSlot slot, SpriteObject sprite)
    {
        if (sprite != null && !slot.Targets.Contains(sprite))
        {
            slot.Targets.Add(sprite);
        }
    }

    private static void AddController(OutlineSlot slot, OutlineController controller)
    {
        if (controller != null && !slot.Controllers.Contains(controller))
        {
            slot.Controllers.Add(controller);
        }
    }

    private static void ClearOutline(OutlineSlot slot)
    {
        foreach (SpriteObject sprite in slot.Targets)
        {
            if (sprite != null)
            {
                sprite.outlineColor = Color.clear;
            }
        }
        foreach (OutlineController controller in slot.Controllers)
        {
            if (controller != null)
            {
                controller.showOutline = false;
                controller.ResetColor();
            }
        }
        slot.Targets.Clear();
        slot.Controllers.Clear();
        slot.Mono = null;
        slot.Logged = false;
    }

    private static void Place(ref GameObject marker, string name, Sprite sprite, ChestRef chest, Camera camera, float phase,
        OutlineSlot outline, Color outlineColor)
    {
        if (!chest.Set || !Manager.memory.TryGetEntityMono(chest.Entity, out EntityMonoBehaviour mono) || mono == null ||
            !mono.entityExist || mono.entity != chest.Entity)
        {
            Detach(marker, outline);
            return;
        }
        if (outline != null)
        {
            double tOutline = ChestMoverPerf.Begin();
            ApplyOutline(outline, mono, outlineColor);
            ChestMoverPerf.End(ChestMoverPerf.Section.Outline, tOutline);
        }
        if (marker == null)
        {
            marker = new GameObject(name);
            marker.transform.SetParent(_container, false);
            var icon = new GameObject("Arrow");
            icon.transform.SetParent(marker.transform, false);
            SpriteRenderer renderer = icon.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = 30001;
        }
        if (marker.transform.parent != mono.transform)
        {
            marker.transform.SetParent(mono.transform, false);
        }
        if (!marker.activeSelf)
        {
            marker.SetActive(true);
        }
        Quaternion facing = camera.transform.rotation;
        Transform root = marker.transform;
        float bob = math.sin((UnityEngine.Time.realtimeSinceStartup + phase) * BobSpeed) * BobTiles;
        root.localPosition = Offset;
        root.rotation = facing;
        root.position += facing * Vector3.up * (Lift + bob);
        Vector3 parentScale = root.parent != null ? root.parent.lossyScale : Vector3.one;
        root.localScale = new Vector3(SafeInverse(parentScale.x), SafeInverse(parentScale.y), SafeInverse(parentScale.z));
    }

    // Detaches the marker from the chest's graphical object, which the game reuses for other entities.
    private static void Detach(GameObject marker, OutlineSlot outline)
    {
        if (outline != null && outline.Mono != null)
        {
            try
            {
                ClearOutline(outline);
            }
            catch (System.Exception)
            {
                outline.Targets.Clear(); // destroyed together with the chest's graphical object
                outline.Controllers.Clear();
                outline.Mono = null;
            }
        }
        if (marker == null)
        {
            return;
        }
        try
        {
            marker.SetActive(false);
            marker.transform.SetParent(_container, false);
        }
        catch (System.Exception)
        {
            // destroyed together with the chest's graphical object
        }
    }

    private static float SafeInverse(float value)
    {
        return math.abs(value) > 0.0001f ? 1f / value : 1f;
    }

    private static void EnsureResources()
    {
        if (_container == null)
        {
            var container = new GameObject("ChestMoverMarkers");
            Object.DontDestroyOnLoad(container);
            _container = container.transform;
        }
        if (_outSprite == null)
        {
            _outSprite = CreateArrow(false, new Color32(102, 45, 8, 255), new Color32(255, 150, 48, 255),
                new Color32(255, 222, 160, 255), new Color32(205, 100, 25, 255));
        }
        if (_hintSprite == null)
        {
            _hintSprite = CreateArrow(true, new Color32(70, 70, 80, 255), new Color32(235, 235, 240, 255),
                new Color32(255, 255, 255, 255), new Color32(170, 170, 185, 255));
        }
        if (_inSprite == null)
        {
            _inSprite = CreateArrow(true, new Color32(20, 70, 35, 255), new Color32(90, 215, 110, 255),
                new Color32(205, 255, 205, 255), new Color32(50, 160, 75, 255));
        }
    }

    private static Sprite CreateArrow(bool pointDown, Color32 outline, Color32 body, Color32 highlight, Color32 shade)
    {
        int width = ArrowUp[0].Length;
        int height = ArrowUp.Length;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        texture.filterMode = FilterMode.Point;
        texture.wrapMode = TextureWrapMode.Clamp;
        for (int row = 0; row < height; row++)
        {
            string line = ArrowUp[pointDown ? height - 1 - row : row];
            for (int x = 0; x < width; x++)
            {
                char c = line[x];
                Color32 color = c == 'D' ? outline : c == 'C' ? body : c == 'H' ? highlight : c == 'S' ? shade
                    : new Color32(0, 0, 0, 0);
                texture.SetPixel(x, height - 1 - row, color); // texture rows go bottom-up
            }
        }
        texture.Apply();
        return Sprite.Create(texture, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), PixelsPerTile);
    }
}

// ---- on-screen message ----

// Short message in the game's own text: a copy of the "new item discovered" text (same pixel font, outline and
// scale), above the game's own "new item" texts and the other Keepers' messages. Same as Target Keeper.
// Plain Unity IMGUI is the fallback if the game's text cannot be copied.
public class ChestMoverOverlay : MonoBehaviour
{
    private const float FadeSeconds = 0.6f;
    // Height of the hotbar (plus a margin), in lines of text.
    private const float HotbarLiftLines = 2.4f;

    private static ChestMoverOverlay _instance;
    private static string _flash;
    private static float _flashUntil;

    private PugText _line;
    private GameObject _root;
    private string _shown;
    private float _lineHeight;
    private int _made;
    private ItemDiscoveryUI _discovery;
    private bool _nativeFailed;
    private string _text;
    private Color _color;

    private GUIStyle _style;
    private int _styleSize;

    public static void Create()
    {
        if (_instance != null)
        {
            return;
        }
        var go = new GameObject("ChestMoverOverlay");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<ChestMoverOverlay>();
    }

    public static void Destroy()
    {
        if (_instance != null)
        {
            _instance.DestroyLine();
            Object.Destroy(_instance.gameObject);
            _instance = null;
        }
    }

    public static void Flash(string text, float seconds)
    {
        _flash = text;
        _flashUntil = UnityEngine.Time.realtimeSinceStartup + seconds;
        if (ChestMoverConfig.DebugLogging)
        {
            Debug.Log($"[{ChestMoverMod.MOD_NAME}] Message: {text}");
        }
    }

    private void Update()
    {
        if (!CollectText() || _nativeFailed || !EnsureLine())
        {
            Hide();
            return;
        }
        if (!_root.activeSelf)
        {
            _root.SetActive(true);
        }
        if (_lineHeight <= 0f)
        {
            // One line's height in world units: the lift below is measured in lines, so it follows the UI scale.
            _line.Render("Ag", false, true, true);
            _lineHeight = WorldBounds(_line).size.y;
            _shown = null;
        }
        if (_shown != _text)
        {
            _line.Render(_text, false, true, true);
            _shown = _text;
        }
        _line.SetTempColor(_color);

        // The container sits at the screen's bottom-left, where the hotbar covers the text: lift it above the hotbar.
        float bottom = _discovery.container.position.y + _lineHeight * HotbarLiftLines;
        foreach (ItemDiscoveryTextUI active in _discovery.activeTexts)
        {
            if (active != null && active.gameObject.activeSelf && active.pugText != null)
            {
                bottom = Mathf.Max(bottom, WorldBounds(active.pugText).max.y);
            }
        }
        // Fish Keeper and Target Keeper put their messages in the same place: stack above them.
        foreach (Transform sibling in _discovery.container)
        {
            if (sibling.gameObject.activeSelf && (sibling.name == "FishKeeperText3" || sibling.name == "FishKeeperText4" ||
                sibling.name == "TargetKeeperText"))
            {
                PugText other = sibling.GetComponentInChildren<PugText>();
                if (other != null)
                {
                    bottom = Mathf.Max(bottom, WorldBounds(other).max.y);
                }
            }
        }
        _root.transform.localPosition = Vector3.zero;
        Bounds own = WorldBounds(_line);
        _root.transform.position += new Vector3(0f, bottom - own.min.y, 0f);
    }

    private static Bounds WorldBounds(PugText text)
    {
        Rect d = text.dimensions;
        Transform t = text.transform;
        Vector3 a = t.TransformPoint(new Vector3(d.xMin, d.yMin, 0f));
        Vector3 b = t.TransformPoint(new Vector3(d.xMax, d.yMax, 0f));
        Bounds bounds = new Bounds(a, Vector3.zero);
        bounds.Encapsulate(b);
        return bounds;
    }

    private bool CollectText()
    {
        _text = null;
        float now = UnityEngine.Time.realtimeSinceStartup;
        if (ChestMoverState.Unloaded || _flash == null || now >= _flashUntil ||
            Manager.main == null || Manager.main.player == null || Manager.text == null)
        {
            return false;
        }
        _text = _flash;
        _color = Manager.text.rarityTextColors[(int)(Rarity.Common + 1)];
        _color.a *= math.saturate((_flashUntil - now) / FadeSeconds);
        return true;
    }

    private bool EnsureLine()
    {
        try
        {
            ItemDiscoveryUI discovery = Manager.ui != null ? Manager.ui.ItemDiscoveryUI : null;
            if (discovery == null || discovery.discoveryTextPrefab == null || discovery.container == null)
            {
                return false;
            }
            if (discovery != _discovery)
            {
                DestroyLine();
                _discovery = discovery;
                _made = 0;
            }
            if (_line == null || _root == null)
            {
                if (_made >= 4)
                {
                    throw new System.InvalidOperationException("the copied text keeps disappearing");
                }
                _made++;
                MakeLine();
                _shown = null;
            }
            return true;
        }
        catch (System.Exception e)
        {
            _nativeFailed = true;
            DestroyLine();
            Debug.LogWarning($"[{ChestMoverMod.MOD_NAME}] Could not copy the game's text, using a plain one: {e.Message}");
            return false;
        }
    }

    private void MakeLine()
    {
        GameObject go = Object.Instantiate(_discovery.discoveryTextPrefab.gameObject, _discovery.container);
        go.SetActive(false);
        go.name = "ChestMoverText";
        ItemDiscoveryTextUI script = go.GetComponent<ItemDiscoveryTextUI>();
        PugText text = script != null && script.pugText != null ? script.pugText : go.GetComponentInChildren<PugText>(true);
        if (script != null)
        {
            Object.DestroyImmediate(script);
        }
        if (text == null)
        {
            Object.Destroy(go);
            throw new System.InvalidOperationException("no PugText in the item discovery text");
        }
        text.localize = false;
        text.formatFields = null;
        _root = go;
        _line = text;
    }

    private void Hide()
    {
        if (_line != null && _shown != null)
        {
            _line.Clear(true, true);
        }
        _shown = null;
        if (_root != null && _root.activeSelf)
        {
            _root.SetActive(false);
        }
    }

    private void DestroyLine()
    {
        try
        {
            if (_line != null)
            {
                _line.Clear(true, true);
            }
        }
        catch (System.Exception)
        {
            // already gone with its scene
        }
        if (_root != null)
        {
            Object.Destroy(_root);
        }
        _line = null;
        _root = null;
        _shown = null;
        _lineHeight = 0f;
    }

    private void OnGUI()
    {
        if (!_nativeFailed || !CollectText())
        {
            return;
        }
        int size = math.max(14, Screen.height / 40);
        if (_style == null || _styleSize != size)
        {
            _style = new GUIStyle(GUI.skin.label)
            {
                fontSize = size,
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
            };
            _styleSize = size;
        }
        var rect = new Rect(0f, Screen.height * 0.16f, Screen.width, size * 1.6f);
        float shadow = math.max(1f, size / 12f);
        _style.normal.textColor = new Color(0f, 0f, 0f, 0.85f * _color.a);
        GUI.Label(new Rect(rect.x + shadow, rect.y + shadow, rect.width, rect.height), _text, _style);
        _style.normal.textColor = _color;
        GUI.Label(rect, _text, _style);
    }
}
