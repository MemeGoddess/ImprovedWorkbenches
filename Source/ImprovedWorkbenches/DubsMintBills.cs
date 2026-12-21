using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ImprovedWorkbenches;

[HarmonyPatch]
public static class DubsMintBills
{
    [HarmonyTargetMethod]
    public static MethodBase TargetMethod()
    {
        var type = AccessTools.TypeByName("DubsMintMenus.MainTabWindow_MintBillMenu");
        if (type == null)
        {
            Verse.Log.Error("Dubs Mint Menus Compat: Unable to find type");
            return null;
        }

        var method = AccessTools.Method(type, "Doink");
        if (method == null)
        {
            Verse.Log.Error("Dubs Mint Menus Compat: Unable to find method");
        }
        return method;
    }

    [HarmonyPrepare]
    public static bool Prepare() => ModLister.AnyModActiveNoSuffix(["dubwise.dubsmintmenus"]);

    [HarmonyTranspiler]
    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
    {
        var linkBill = AccessTools.Method(typeof(DubsMintBills), nameof(AddLinkButton));
        var tipRegionByKey = AccessTools.Method(typeof(TooltipHandler), nameof(TooltipHandler.TipRegionByKey), [typeof(Rect), typeof(string)]);
        var matcher = new CodeMatcher(instructions);
        var locals = __originalMethod.GetMethodBody()!.LocalVariables;
        var workbench = locals.FirstOrDefault(x => x.LocalType == typeof(Building_WorkTable));
        if (workbench == null)
        {
            Log.Error("Could not find Workbench Local in Dubs Mint Menu");
            return matcher.Instructions();
        }

        var patchedOnce = false;
        matcher.MatchEndForward([
            new(OpCodes.Ldloc_S),
            new(x => x.opcode == OpCodes.Ldstr && x.operand is "PasteBillTip" or "ClipboardBillNotAvailable"),
            new(OpCodes.Call, tipRegionByKey)
        ])
        .Repeat(x =>
        {
            patchedOnce = true;
            matcher.InsertAfterAndAdvance(
                matcher.InstructionAt(-2),
                new(OpCodes.Ldloc, workbench!.LocalIndex),
                new(OpCodes.Call, linkBill));
        });

        if (matcher.IsInvalid && !patchedOnce)
        {
            Log.Error("Unable to add Link button to Dubs Mint Bills Menu");
            return instructions;
        }
        
        matcher.Start();
        matcher.MatchStartForward([
            new(OpCodes.Ldloc_S),
            new(OpCodes.Call, AccessTools.Method(typeof(Mouse), nameof(Mouse.IsOver))),
            new(OpCodes.Brfalse),
        ]);
        if (matcher.IsInvalid)
        {
            Log.Error("Unable to find >=15 bill count hook for Dubs Mint Bills Menu");
            return instructions;
        }
        var rectInstruction = matcher.Instruction;

        matcher.InsertAndAdvance(
            rectInstruction,
            new(OpCodes.Ldloc, workbench!.LocalIndex),
            new(OpCodes.Call, linkBill));
        
        return matcher.Instructions();
    }

    private static void AddLinkButton(Rect rect, Building_WorkTable workbench)
    {
        var newRect = rect with { x = rect.x - 25 };
        if (BillUtility.Clipboard == null || BillUtility.Clipboard is not Bill_Production billProd || !BillCopyPaste.CanWorkTableDoRecipeNow(workbench, billProd.recipe))
        {
            GUI.color = Color.gray;
            Widgets.DrawTextureFitted(newRect, Resources.Link, 1f);
            GUI.color = Color.white;
            return;
        }
        
        if (!Widgets.ButtonImageFitted(newRect, Resources.Link, Color.white )) 
            return;
        
        var newBill = (Bill_Production)billProd.recipe.MakeNewBill();
        workbench.BillStack.AddBill(newBill);
        Main.Instance.GetExtendedBillDataStorage().MirrorBills(billProd, newBill, false);
        Main.Instance.GetExtendedBillDataStorage().LinkBills(billProd, newBill);
    }
}
