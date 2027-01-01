using HarmonyLib;
using HydrateOrDiedrate.Config;
using HydrateOrDiedrate.Hot_Weather;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace HydrateOrDiedrate.patches;

[HarmonyPatch]
public static class CollectibleBehaviorWearablePatches
{
    public const string FONT_CLOSE_TAG = "</font>";

    [HarmonyPatch(typeof(CollectibleBehaviorWearable), nameof(CollectibleBehaviorWearable.GetHeldItemInfo))]
    [HarmonyTranspiler]
    public static IEnumerable<CodeInstruction> AddCoolingStats(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
    {
        var matcher = new CodeMatcher(instructions, generator).Start();
    
        var getMaxWarmth = AccessTools.Method(typeof(CollectibleBehaviorWearable), nameof(CollectibleBehaviorWearable.GetMaxWarmth));
        matcher.MatchStartForward(
            CodeMatch.IsLdarg(),
            CodeMatch.Calls(getMaxWarmth),
            CodeMatch.IsStloc()
        );
    
        matcher.Advance(2);
        var maxWarmthLocalIndex = matcher.Instruction.LocalIndex();
    
        var maxCooling = generator.DeclareLocal(typeof(float));
        matcher.InsertAfterAndAdvance(
            CodeInstruction.LoadArgument(1),
            new CodeInstruction(OpCodes.Callvirt, AccessTools.PropertyGetter(typeof(ItemSlot), nameof(ItemSlot.Itemstack))),
            new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(CoolingManager), nameof(CoolingManager.GetMaxCooling))),
            CodeInstruction.StoreLocal(maxCooling.LocalIndex)
        );
    
        var skipExtraCheckTarget = generator.DefineLabel();
        var extraCheckTarget = generator.DefineLabel();
        matcher.MatchEndForward(
            new CodeMatch(instruction => instruction.IsLdloc() && instruction.LocalIndex() == maxWarmthLocalIndex),
            CodeMatch.LoadsConstant(0f),
            new CodeMatch(instruction => instruction.opcode == OpCodes.Beq || instruction.opcode == OpCodes.Beq_S)
        );
        var normalRejectTarget = (Label)matcher.Instruction.operand;
        matcher.Instruction.operand = extraCheckTarget;
    
        matcher.InsertAfterAndAdvance(
            new CodeInstruction(OpCodes.Br, skipExtraCheckTarget),
            CodeInstruction.LoadLocal(maxCooling.LocalIndex).WithLabels(extraCheckTarget),
            new CodeInstruction(OpCodes.Ldc_R4, 0f),
            new CodeInstruction(OpCodes.Beq, normalRejectTarget)
        );
        matcher.Advance(1);
        
        matcher.Labels.Add(skipExtraCheckTarget);
        
        matcher.MatchEndForward(
            new CodeMatch(OpCodes.Isinst, typeof(ItemSlotCreative)),
            new CodeMatch(instruction => instruction.opcode == OpCodes.Brtrue || instruction.opcode == OpCodes.Brtrue_S)
        );
        var notCreativeInvTarget = (Label)matcher.Instruction.operand;
    
        matcher.MatchEndForward(
            CodeMatch.Calls(AccessTools.Method(typeof(CollectibleBehaviorWearable), nameof(CollectibleBehaviorWearable.GetWarmth))),
            CodeMatch.IsStloc()
        );
        var warmthLocalIndex = matcher.Instruction.LocalIndex();

        matcher.MatchEndForward(
            CodeMatch.Calls(AccessTools.Method(typeof(ColorUtil), nameof(ColorUtil.Int2Hex))),
            CodeMatch.IsStloc()
        );

        var colorLocalIndex = matcher.Instruction.LocalIndex();

        matcher.InsertAfterAndAdvance(
            CodeInstruction.LoadArgument(0), //this
            CodeInstruction.LoadArgument(1), //inSlot
            CodeInstruction.LoadArgument(2), //dsc
            CodeInstruction.LoadLocal(colorLocalIndex),
            CodeInstruction.LoadLocal(8), //condStr //TODO this should be dynamically decided as well
            CodeInstruction.LoadLocal(warmthLocalIndex),
            new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(CollectibleBehaviorWearablePatches), nameof(AppendWarmthAndCooling))),
            new CodeInstruction(OpCodes.Br, notCreativeInvTarget)
        );

        matcher.MatchEndForward(
            new CodeMatch(OpCodes.Ldarg_2), //dsc
            CodeMatch.LoadsConstant("clothing-maxwarmth")
        );

        var startPos = matcher.Pos;
        matcher.MatchStartForward(
            new CodeMatch(instruction => instruction.operand is MethodInfo method && method.DeclaringType == typeof(StringBuilder)),
            new CodeMatch(OpCodes.Pop)
        );
        matcher.RemoveInstructionsInRange(startPos, matcher.Pos);
        matcher.Start().Advance(startPos);

        matcher.InsertAndAdvance(
            CodeInstruction.LoadArgument(0), //this
            CodeInstruction.LoadArgument(1), //inSlot
            CodeInstruction.LoadArgument(2), //dsc
            CodeInstruction.LoadLocal(maxWarmthLocalIndex),
            CodeInstruction.LoadLocal(maxCooling.LocalIndex),
            new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(CollectibleBehaviorWearablePatches), nameof(AppendMaxWarmthAndMaxCooling)))
        );
    
        return matcher.InstructionEnumeration();
    }

    public static void AppendWarmthAndCooling(CollectibleBehaviorWearable wearableBh, ItemSlot inSlot, StringBuilder dsc,string color, string condStr, float warmth)
    {
        float cooling = wearableBh.GetCooling(inSlot) * ModConfig.Instance.HeatAndCooling.CoolingTempOffsetPerPoint;
        var temperatureFormat = Lang.GetUnformatted("hydrateordiedrate:itemwearable-temperature-format");

        dsc.AppendFormat("<font color=\"{0}\">", color);
        dsc.AppendLine(condStr);
        dsc.Append(FONT_CLOSE_TAG);
        dsc.Append(Lang.Get("hydrateordiedrate:itemwearable-warmth"));
        dsc.Append(": ");
        dsc.Append("<font color=\"#ff8444\">");
        dsc.AppendFormat(temperatureFormat, warmth);
        dsc.Append(FONT_CLOSE_TAG);
        dsc.Append(", ");
        dsc.Append(Lang.Get("hydrateordiedrate:itemwearable-cooling"));
        dsc.Append(": ");
        dsc.Append("<font color=\"#84dfff\">");
        dsc.AppendFormat(temperatureFormat, cooling);
        dsc.AppendLine(FONT_CLOSE_TAG);
    }

    public static void AppendMaxWarmthAndMaxCooling(CollectibleBehaviorWearable wearableBh, ItemSlot inSlot, StringBuilder dsc,float maxWarmth, float maxCooling)
    {
        var temperatureFormat = Lang.GetUnformatted("hydrateordiedrate:itemwearable-temperature-format");

        dsc.Append("<font size=13>");
        dsc.Append(Lang.Get("hydrateordiedrate:itemwearable-maxwarmth"));
        dsc.Append(": ");
        dsc.AppendFormat(temperatureFormat, maxWarmth);

        dsc.Append(" | ");

        dsc.Append(Lang.Get("hydrateordiedrate:itemwearable-maxcooling"));
        dsc.Append(": ");
        dsc.AppendFormat(temperatureFormat, maxCooling);
        dsc.AppendLine(FONT_CLOSE_TAG);
    }
}
