using HydrateOrDiedrate.Config;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.Common.Database;

namespace HydrateOrDiedrate;

public sealed class RainHarvesterManager
{
    private readonly ICoreServerAPI serverAPI;
    
    private readonly Dictionary<BlockPos, RainHarvesterData> activeHarvesters = [];
    private readonly Dictionary<ChunkPos, Dictionary<BlockPos, RainHarvesterData>> inactiveHarvestersByChunk = [];

    public bool ParticlesEnabled { get; set; } = ModConfig.Instance.Rain.EnableParticles;

    private int globalTickCounter = 1;

    internal RainHarvesterManager(HydrateOrDiedrateModSystem mod, ICoreServerAPI api)
    {
        serverAPI = api;
        mod.GameTickListenerIds.Add(api.Event.RegisterGameTickListener(ScheduleTickProcessing, 2000));
        mod.GameTickListenerIds.Add(api.Event.RegisterGameTickListener(OnInactiveHarvesterCheck, 10000));
    }

    public void RegisterHarvester(BlockPos position, RainHarvesterData data)
    {
        float rainIntensity = data.GetRainIntensity();
        if (IsRainyAndOpenToSky(data, rainIntensity))
        {
            activeHarvesters[position] = data;
        }
        else
        {
            ChunkPos chunkKey = new(position);
            if (!inactiveHarvestersByChunk.TryGetValue(chunkKey, out var chunkDict))
            {
                chunkDict = [];
                inactiveHarvestersByChunk[chunkKey] = chunkDict;
            }
            chunkDict[position] = data;
        }
    }

    public void UnregisterHarvester(BlockPos position)
    {
        activeHarvesters.Remove(position);
        ChunkPos chunkKey = new(position);
        if (inactiveHarvestersByChunk.TryGetValue(chunkKey, out var chunkDict))
        {
            chunkDict.Remove(position);
            if (chunkDict.Count == 0)
            {
                inactiveHarvestersByChunk.Remove(chunkKey);
            }
        }
    }

    private void ScheduleTickProcessing(float deltaTime)
    {
        if (serverAPI.World.AllOnlinePlayers.Length == 0) return;
        ProcessTick(deltaTime);
    }

    private void ProcessTick(float deltaTime)
    {
        globalTickCounter = (globalTickCounter % 10) + 1;
        var toRemove = new List<BlockPos>();

        float speedOfTime = serverAPI.World.Calendar.SpeedOfTime;
        float calendarSpeedMul = serverAPI.World.Calendar.CalendarSpeedMul;
        foreach (var kvp in activeHarvesters)
        {
            ProcessHarvesterTick(kvp, deltaTime, speedOfTime, calendarSpeedMul, toRemove);
        }
        foreach (var pos in toRemove)
        {
            if (activeHarvesters.TryGetValue(pos, out var removedHarvester))
            {
                activeHarvesters.Remove(pos);
                ChunkPos chunkKey = new(pos);
                if (!inactiveHarvestersByChunk.TryGetValue(chunkKey, out var chunkDict))
                {
                    chunkDict = [];
                    inactiveHarvestersByChunk[chunkKey] = chunkDict;
                }
                chunkDict[pos] = removedHarvester;
            }
        }
    }

    private void ProcessHarvesterTick(KeyValuePair<BlockPos, RainHarvesterData> kvp, float deltaTime, float speedOfTime, float calendarSpeedMul, List<BlockPos> toRemove)
    {
        BlockPos position = kvp.Key;
        RainHarvesterData harvesterData = kvp.Value;
        float rainIntensity = harvesterData.GetRainIntensity();

        if (ParticlesEnabled)
        {
            harvesterData.OnParticleTickUpdate(deltaTime);
        }

        harvesterData.UpdateCalculatedTickInterval(deltaTime, speedOfTime, calendarSpeedMul, rainIntensity);
        int tickIntervalDifference = harvesterData.calculatedTickInterval - harvesterData.previousCalculatedTickInterval;
        harvesterData.adaptiveTickInterval += tickIntervalDifference;

        if (harvesterData.adaptiveTickInterval <= globalTickCounter &&
            harvesterData.previousCalculatedTickInterval > globalTickCounter)
        {
            harvesterData.adaptiveTickInterval = globalTickCounter + 2;
        }

        if (harvesterData.adaptiveTickInterval > 10)
        {
            harvesterData.adaptiveTickInterval -= 9;
        }

        if (globalTickCounter == harvesterData.adaptiveTickInterval)
        {
            int newAdaptiveTickInterval = harvesterData.adaptiveTickInterval + harvesterData.calculatedTickInterval;
            if (newAdaptiveTickInterval > 10)
            {
                newAdaptiveTickInterval -= 10;
            }

            harvesterData.adaptiveTickInterval = newAdaptiveTickInterval;
            harvesterData.OnHarvest(rainIntensity);

            if (!IsRainyAndOpenToSky(harvesterData, rainIntensity))
            {
                toRemove.Add(position);
            }
        }
    }

    private void OnInactiveHarvesterCheck(float deltaTime)
    {
        IBlockAccessor blockAccessor = serverAPI.World.BlockAccessor;
        List<BlockPos> toActivate = [];
        foreach (var kvp in inactiveHarvestersByChunk)
        {
            ChunkPos chunkKey = kvp.Key;
            double centerX = chunkKey.X * 32 + 16;
            double centerY = chunkKey.Y * 32 + 16;
            double centerZ = chunkKey.Z * 32 + 16;

            BlockPos centerBlockPos = new((int)centerX, (int)centerY, (int)centerZ);
            int distanceToRain = blockAccessor.GetDistanceToRainFall(centerBlockPos, 4, 1);
            if (distanceToRain > 32)
            {
                continue;
            }
            foreach (var harvesterKvp in kvp.Value)
            {
                BlockPos pos = harvesterKvp.Key;
                RainHarvesterData harvesterData = harvesterKvp.Value;
                if (harvesterData.IsOpenToSky(pos))
                {
                    toActivate.Add(pos);
                }
            }
        }
        foreach (var pos in toActivate)
        {
            ChunkPos chunkKey = new(pos);
            if (inactiveHarvestersByChunk.TryGetValue(chunkKey, out var chunkDict) && chunkDict.TryGetValue(pos, out var harvesterData))
            {
                chunkDict.Remove(pos);
                if (chunkDict.Count == 0)
                {
                    inactiveHarvestersByChunk.Remove(chunkKey);
                }

                activeHarvesters[pos] = harvesterData;
            }
        }
    }

    private static bool IsRainyAndOpenToSky(RainHarvesterData harvesterData, float rainIntensity) => rainIntensity > 0 && harvesterData.IsOpenToSky(harvesterData.BlockEntity.Pos);
}
