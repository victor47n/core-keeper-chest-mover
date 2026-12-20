using System.Collections.Generic;
using Inventory;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Physics;
using Unity.Transforms;
using UnityEngine;

// Host mode of Chest Mover: when the game runs its own server in this process (single player, or you host a co-op
// world), the chests are moved in the SERVER world, where the game keeps chests loaded far from the player (about
// 300 tiles) and not only the ~20 tiles the client receives. A guest in someone else's world has no server here and
// uses the client mode (ChestMover.SendPass), which works up to ~20 tiles.
//
// The server system calls the game's own InventoryUtility.MoveAmount (the function InventoryUpdateSystem runs for
// the MoveAmount request the client mode sends), so the rules are the same: an item only moves into a slot that can take it, nothing
// is dropped on the floor, what does not fit stays in the "out" chest. The chests are found by tile + object id.
// Client and server worlds live in the same process, so the request and the result are plain statics.

public enum HostOutcome
{
    Pending,
    Done,
    NotLoaded,
    TargetCannotTake,
    SourceEmpty,
    Failed,
}

public struct HostRequest
{
    public int2 SourceTile;
    public ObjectID SourceId;
    public int2 TargetTile;
    public ObjectID TargetId;
    public bool KeepSlots;
}

public struct HostResult
{
    public HostOutcome Outcome;
    public int StartStacks;
    public int StartItems;
    public int LeftStacks;
    public int LeftItems;
    public int Passes;
}

public static class ChestMoverHost
{
    // True when the system is registered in a server world that runs in this process.
    public static bool Ready;

    private static bool _hasRequest;
    private static HostRequest _request;
    public static HostResult Result;

    public static void Submit(HostRequest request)
    {
        _request = request;
        _hasRequest = true;
        Result = new HostResult { Outcome = HostOutcome.Pending };
    }

    public static bool TakeRequest(out HostRequest request)
    {
        request = _request;
        if (!_hasRequest)
        {
            return false;
        }
        _hasRequest = false;
        return true;
    }

    public static void Reset()
    {
        _hasRequest = false;
        Result = default;
    }
}

// Created explicitly in the server world by ChestMoverMod, in the group that runs InventoryUpdateSystem, after it
// (the game's own inventory jobs of the tick are finished first).
[DisableAutoCreation]
[UpdateAfter(typeof(InventoryUpdateSystem))]
public class ChestMoverServerSystem : SystemBase
{
    private const int MaxPasses = 4;

    private struct SlotItem
    {
        public int Slot;
        public ObjectDataCD Data;
    }

    private EntityQuery _networkTimeQuery;
    private EntityQuery _ecbQuery;
    private EntityQuery _worldInfoQuery;
    private EntityQuery _physicsQuery;
    private EntityQuery _databaseQuery;
    private EntityQuery _skillTalentsQuery;
    private EntityQuery _upgradeCostsQuery;
    private EntityQuery _auxDataQuery;
    private EntityQuery _chestQuery;
    private readonly List<SlotItem> _items = new List<SlotItem>();
    private readonly List<SlotItem> _later = new List<SlotItem>();

    // Adds the system to the group that runs InventoryUpdateSystem. False = not ready yet, try again next frame.
    public static bool TryRegister(World world)
    {
        if (world.GetExistingSystemManaged<ChestMoverServerSystem>() != null)
        {
            return true;
        }
        SystemHandle inventorySystem = world.GetExistingSystem<InventoryUpdateSystem>();
        if (inventorySystem == SystemHandle.Null)
        {
            return false;
        }
        ComponentSystemGroup group = FindGroupContaining(world, inventorySystem);
        if (group == null)
        {
            return false;
        }
        ChestMoverServerSystem system = world.CreateSystemManaged<ChestMoverServerSystem>();
        group.AddSystemToUpdateList(system);
        group.SortSystems();
        Debug.Log($"[{ChestMoverMod.MOD_NAME}] Host mode ready in the local server world (long-range transfer).");
        return true;
    }

    private static ComponentSystemGroup FindGroupContaining(World world, SystemHandle target)
    {
        foreach (ComponentSystemBase system in world.Systems)
        {
            if (!(system is ComponentSystemGroup group))
            {
                continue;
            }
            using (NativeList<SystemHandle> children = group.GetAllSystems(Allocator.Temp))
            {
                for (int i = 0; i < children.Length; i++)
                {
                    if (children[i] == target)
                    {
                        return group;
                    }
                }
            }
        }
        return null;
    }

    protected override void OnCreate()
    {
        base.OnCreate();
        _networkTimeQuery = Singleton<NetworkTime>();
        _ecbQuery = Singleton<BeginSimulationEntityCommandBufferSystem.Singleton>();
        _worldInfoQuery = Singleton<WorldInfoCD>();
        _physicsQuery = Singleton<PhysicsWorldSingleton>();
        _databaseQuery = Singleton<PugDatabase.DatabaseBankCD>();
        _skillTalentsQuery = Singleton<SkillTalentsTableCD>();
        _upgradeCostsQuery = Singleton<UpgradeCostsTableCD>();
        _auxDataQuery = Singleton<InventoryAuxDataSystemDataCD>();
        _chestQuery = GetEntityQuery(
            ComponentType.ReadOnly<ContainedObjectsBuffer>(),
            ComponentType.ReadOnly<InventoryBuffer>(),
            ComponentType.ReadOnly<LocalTransform>(),
            ComponentType.ReadOnly<ObjectDataCD>());
    }

    // Same query options the game uses for these singletons (some live on system entities).
    private EntityQuery Singleton<T>()
    {
        return GetEntityQuery(new EntityQueryDesc
        {
            All = new[] { ComponentType.ReadOnly<T>() },
            Options = EntityQueryOptions.IncludeSystems,
        });
    }

    protected override void OnUpdate()
    {
        if (!ChestMoverHost.TakeRequest(out HostRequest request))
        {
            return;
        }
        HostResult result = new HostResult { Outcome = HostOutcome.Failed };
        double start = UnityEngine.Time.realtimeSinceStartupAsDouble;
        try
        {
            result = Run(request);
        }
        catch (System.Exception e)
        {
            Debug.LogError($"[{ChestMoverMod.MOD_NAME}] Host transfer failed: {e}");
        }
        Log($"The server tick took {(UnityEngine.Time.realtimeSinceStartupAsDouble - start) * 1000.0:0.00} ms");
        ChestMoverHost.Result = result;
    }

    private HostResult Run(HostRequest request)
    {
        var result = new HostResult { Outcome = HostOutcome.Failed };
        if (!_networkTimeQuery.TryGetSingleton(out NetworkTime networkTime) ||
            _ecbQuery.IsEmptyIgnoreFilter || _worldInfoQuery.IsEmptyIgnoreFilter || _physicsQuery.IsEmptyIgnoreFilter ||
            _databaseQuery.IsEmptyIgnoreFilter || _skillTalentsQuery.IsEmptyIgnoreFilter ||
            _upgradeCostsQuery.IsEmptyIgnoreFilter || _auxDataQuery.IsEmptyIgnoreFilter)
        {
            Log("The inventory singletons are not ready");
            return result;
        }

        Entity from = FindChest(request.SourceTile, request.SourceId);
        Entity to = FindChest(request.TargetTile, request.TargetId);
        if (from == Entity.Null || to == Entity.Null)
        {
            Log($"Chest not loaded in the server world (out found={from != Entity.Null}, in found={to != Entity.Null})");
            result.Outcome = HostOutcome.NotLoaded;
            return result;
        }

        EntityManager em = EntityManager;
        // The game's inventory jobs for this tick must be done before the buffers are touched here.
        em.CompleteAllTrackedJobs();

        ChestMover.GetInventory(em, to, out int targetStart, out int targetSize);
        if (targetSize <= 0)
        {
            result.Outcome = HostOutcome.TargetCannotTake;
            return result;
        }
        ChestMover.CountItems(em, from, out result.StartStacks, out result.StartItems);
        if (result.StartStacks == 0)
        {
            result.Outcome = HostOutcome.SourceEmpty;
            return result;
        }

        InventoryHandlerShared handler = CreateHandler(networkTime);
        {
            int lastItems = result.StartItems;
            int stacks = result.StartStacks;
            int items = result.StartItems;
            while (result.Passes < MaxPasses && stacks > 0)
            {
                result.Passes++;
                SendPass(em, ref handler, from, to, request.KeepSlots);
                ChestMover.CountItems(em, from, out stacks, out items);
                if (items == lastItems)
                {
                    break; // nothing moved: the other chest is full
                }
                lastItems = items;
            }
            result.LeftStacks = stacks;
            result.LeftItems = items;
        }
        result.Outcome = HostOutcome.Done;
        Log($"Moved {result.StartItems - result.LeftItems} of {result.StartItems} items in {result.Passes} pass(es), " +
            $"{result.LeftStacks} stacks left");
        return result;
    }

    // One MoveAmount per filled slot of the "out" chest, run right here with the game's own code (the public
    // InventoryUtility.MoveAmount, which is what the game's InventoryUpdateSystem runs for the same request). Slots
    // that are free in the "in" chest go first, so the other items (sent to the first free slot) never take their place.
    private void SendPass(EntityManager em, ref InventoryHandlerShared handler, Entity from, Entity to, bool keepSlots)
    {
        ChestMover.GetInventory(em, from, out int sourceStart, out int sourceSize);
        ChestMover.GetInventory(em, to, out int targetStart, out int targetSize);
        _items.Clear();
        _later.Clear();
        {
            DynamicBuffer<ContainedObjectsBuffer> source = em.GetBuffer<ContainedObjectsBuffer>(from, true);
            DynamicBuffer<ContainedObjectsBuffer> target = em.GetBuffer<ContainedObjectsBuffer>(to, true);
            for (int i = 0; i < sourceSize; i++)
            {
                ContainedObjectsBuffer item = source[sourceStart + i];
                if (item.objectID == ObjectID.None)
                {
                    continue;
                }
                var entry = new SlotItem { Slot = i, Data = item.objectData };
                bool ownSlotFits = false;
                if (keepSlots && i < targetSize)
                {
                    ObjectDataCD there = target[targetStart + i].objectData;
                    ownSlotFits = there.objectID == ObjectID.None ||
                        (there.objectID == item.objectID && there.variation == item.variation && there.amount < 9999);
                }
                (ownSlotFits ? _items : _later).Add(entry);
            }
        }
        _items.AddRange(_later);

        int end = targetStart + targetSize;
        foreach (SlotItem entry in _items)
        {
            int hint = keepSlots && entry.Slot < targetSize ? entry.Slot : 0;
            // destroyExisting = false: never replaces anything; no free slot = the item stays where it is.
            InventoryUtility.MoveAmount(in handler, from, sourceStart + entry.Slot, to, targetStart + hint, end,
                int.MaxValue, false);
        }
    }

    // Same InventoryHandlerShared the game's InventoryUpdateSystem builds and updates every tick.
    private InventoryHandlerShared CreateHandler(NetworkTime networkTime)
    {
        EntityCommandBuffer ecb = _ecbQuery.GetSingleton<BeginSimulationEntityCommandBufferSystem.Singleton>()
            .CreateCommandBuffer(World.Unmanaged);
        var handler = new InventoryHandlerShared(ref CheckedStateRef,
            _databaseQuery.GetSingleton<PugDatabase.DatabaseBankCD>(),
            _skillTalentsQuery.GetSingleton<SkillTalentsTableCD>(),
            _upgradeCostsQuery.GetSingleton<UpgradeCostsTableCD>(),
            _auxDataQuery.GetSingleton<InventoryAuxDataSystemDataCD>());
        handler.Update(ref CheckedStateRef, ecb, networkTime);
        return handler;
    }

    private Entity FindChest(int2 tile, ObjectID id)
    {
        EntityManager em = EntityManager;
        NativeArray<Entity> entities = _chestQuery.ToEntityArray(Allocator.Temp);
        try
        {
            foreach (Entity e in entities)
            {
                if (em.GetComponentData<ObjectDataCD>(e).objectID == id &&
                    math.all(ChestRef.TileOf(em.GetComponentData<LocalTransform>(e).Position) == tile))
                {
                    return e;
                }
            }
        }
        finally
        {
            entities.Dispose();
        }
        return Entity.Null;
    }

    private static void Log(string message)
    {
        if (ChestMoverConfig.DebugLogging)
        {
            Debug.Log($"[{ChestMoverMod.MOD_NAME}] Host: {message}");
        }
    }
}
