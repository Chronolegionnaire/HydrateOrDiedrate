using HydrateOrDiedrate.Config;
using InsanityLib.Generators.Attributes;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace HydrateOrDiedrate;

[AutoRegistryName("RainHarvester")] //TODO refactor to have propper prefix
public class RegisterRainHarvester(BlockEntity blockEntity) : BlockEntityBehavior(blockEntity)
{
    private RainHarvesterManager harvesterManager;
    private RainHarvesterData harvesterData;

    public override void Initialize(ICoreAPI api, JsonObject properties)
    {
        base.Initialize(api, properties);

        if (api.Side == EnumAppSide.Server)
        {
            harvesterManager = api.ModLoader.GetModSystem<HydrateOrDiedrateModSystem>().RainHarvesterManager;
            float configRainMultiplier = ModConfig.Instance.Rain.RainMultiplier;
            harvesterData = new RainHarvesterData(Blockentity, configRainMultiplier);
            harvesterManager.RegisterHarvester(Blockentity.Pos, harvesterData);
        }
    }

    public override void OnBlockRemoved()
    {
        if (harvesterManager != null && harvesterData != null)
        {
            harvesterManager.UnregisterHarvester(Blockentity.Pos);
        }
        base.OnBlockRemoved();
    }
    
    public override void OnBlockUnloaded()
    {
        if (harvesterManager != null && harvesterData != null)
        {
            harvesterManager.UnregisterHarvester(Blockentity.Pos);
        }
        base.OnBlockUnloaded();
    }
}