using System.Linq;
using DevTools.Testing;
using DevTools.Testing.Utils;
using RimWorld;
using Verse;

namespace ImprovedWorkbenches.Tests;

// These in-game smoke tests exercise the normal bill objects and patched game paths
// behind common player actions; the test runner does not automate mouse input.
[TestFixture(TestType.Playing)]
public class WorkbenchSmokeTests : IMapGeneration
{
    private Map map = null!;
    private Thing? previousSelection;
    private readonly List<Thing> spawnedThings = new();
    private readonly List<Building_WorkTable> worktables = new();
    private readonly List<int> worktableIds = new();

    public MapGenerationSettings MapGenerationSettings { get; } = new()
    {
        size = 100,
        biome = BiomeDefOf.TemperateForest
    };

    [SetUp]
    public void SetUp()
    {
        map = Find.CurrentMap;
        previousSelection = Find.Selector.SingleSelectedThing;
    }

    [Test]
    public void TargetCountBillCountsExtraMatchingProductsOutsideStockpiles()
    {
        bool oldCountOutsideStockpiles = ModSettings_ImprovedWorkbenches._countOutsideStockpiles;
        Thing? extraMeal = null;
        Bill_Production? bill = null;
        ExtendedBillDataStorage? storage = Find.World.GetComponent<ExtendedBillDataStorage>();

        try
        {
            ModSettings_ImprovedWorkbenches._countOutsideStockpiles = true;
            (RecipeDef recipe, ThingDef tableDef) = FindSimpleMealRecipeAndTable();
            Building_WorkTable table = SpawnWorktable(tableDef);

            bill = (Bill_Production)recipe.MakeNewBill();
            bill.repeatMode = BillRepeatModeDefOf.TargetCount;
            table.BillStack.AddBill(bill);

            Expect.IsNotNull(storage, "The mod's per-world bill data should be initialized in a playing game.");
            ExtendedBillData extendedData = storage!.GetOrCreateExtendedDataFor(bill);
            extendedData.ProductAdditionalFilter = new ThingFilter();
            extendedData.ProductAdditionalFilter.SetAllow(ThingDefOf.MealFine, true);

            int countBeforeLooseMeal = recipe.WorkerCounter.CountProducts(bill);
            extraMeal = ThingMaker.MakeThing(ThingDefOf.MealFine);
            extraMeal.stackCount = 3;
            GenSpawn.Spawn(extraMeal, FindEmptyCell(), map);
            spawnedThings.Add(extraMeal);

            int countAfterLooseMeal = recipe.WorkerCounter.CountProducts(bill);
            Expect.AreEqual(countBeforeLooseMeal + 3, countAfterLooseMeal,
                "A Do-until target with an added Fine Meal product should include loose meals on the map.");
        }
        finally
        {
            ModSettings_ImprovedWorkbenches._countOutsideStockpiles = oldCountOutsideStockpiles;
            if (bill != null)
                storage?.DeleteExtendedDataFor(bill);
        }
    }

    [Test]
    public void CopyAndPasteLinkMirrorsBillSettingsAcrossWorkbenches()
    {
        ExtendedBillDataStorage? storage = Find.World.GetComponent<ExtendedBillDataStorage>();
        Bill_Production? sourceBill = null;
        Bill_Production? pastedBill = null;

        try
        {
            (RecipeDef recipe, ThingDef tableDef) = FindSimpleMealRecipeAndTable();
            Building_WorkTable sourceTable = SpawnWorktable(tableDef);
            Building_WorkTable destinationTable = SpawnWorktable(tableDef, sourceTable.Position);

            sourceBill = (Bill_Production)recipe.MakeNewBill();
            sourceBill.repeatMode = BillRepeatModeDefOf.TargetCount;
            sourceBill.targetCount = 8;
            sourceTable.BillStack.AddBill(sourceBill);

            Expect.IsNotNull(storage, "The mod's per-world bill data should be initialized in a playing game.");
            ExtendedBillData sourceData = storage!.GetOrCreateExtendedDataFor(sourceBill);
            sourceData.CountAway = true;
            sourceData.Name = "Smoke test meals";

            BillCopyPaste clipboard = new();
            clipboard.DoCopy(sourceBill);
            Expect.IsTrue(clipboard.CanPasteInto(destinationTable),
                "A compatible workbench should accept a copied bill.");
            clipboard.DoPasteInto(destinationTable, link: true);

            pastedBill = destinationTable.BillStack.Bills.OfType<Bill_Production>().SingleOrDefault();
            Expect.IsNotNull(pastedBill, "Pasting should create a bill on the destination workbench.");
            Expect.AreEqual(8, pastedBill!.targetCount, "The pasted bill should receive the source target count.");
            Expect.IsTrue(storage.IsLinkedBill(pastedBill), "Paste Link should associate the source and pasted bills.");
            Expect.IsTrue(storage.GetExtendedDataFor(pastedBill)!.CountAway,
                "The copied bill should retain the additional count-away option.");

            sourceBill.targetCount = 12;
            sourceData.CountAway = false;
            storage.MirrorBillToLinkedBills(sourceBill);

            Expect.AreEqual(12, pastedBill.targetCount,
                "Changing a linked source bill should update the pasted bill's target count.");
            Expect.IsFalse(storage.GetExtendedDataFor(pastedBill)!.CountAway,
                "Linked bills should mirror the source's count-away setting.");
        }
        finally
        {
            if (storage != null)
            {
                if (sourceBill != null)
                    storage.DeleteExtendedDataFor(sourceBill);
                if (pastedBill != null)
                    storage.DeleteExtendedDataFor(pastedBill);
            }
        }
    }

    [Test]
    public void NewBillUsesConfiguredStoreModeAndWorkbenchPawnRestriction()
    {
        bool oldDropOnFloorByDefault = ModSettings_ImprovedWorkbenches._dropOnFloorByDefault;
        Pawn? pawn = null;
        WorktableRestrictionDataStorage? restrictionStorage = Find.World.GetComponent<WorktableRestrictionDataStorage>();
        Building_WorkTable? table = null;

        try
        {
            ModSettings_ImprovedWorkbenches._dropOnFloorByDefault = true;
            (RecipeDef recipe, ThingDef tableDef) = FindSimpleMealRecipeAndTable();
            table = SpawnWorktable(tableDef);
            pawn = PawnKindDefOf.Colonist.AsBuilder().WithMap(map).Spawn();
            spawnedThings.Add(pawn);

            Expect.IsNotNull(restrictionStorage,
                "The mod's per-world workbench restriction storage should be initialized in a playing game.");
            WorktableRestrictionData restriction = restrictionStorage!.GetWorktableRestrictionData(table.thingIDNumber);
            restriction.isRestricted = true;
            restriction.restrictionPawn = pawn;
            worktableIds.Add(table.thingIDNumber);

            Find.Selector.Select(table);
            Bill_Production newBill = (Bill_Production)recipe.MakeNewBill();
            table.BillStack.AddBill(newBill);

            Expect.AreEqual(BillStoreModeDefOf.DropOnFloor, newBill.GetStoreMode(),
                "New bills should use the configured Drop on Floor default.");
            Expect.ReferencesAreEqual(pawn, newBill.PawnRestriction,
                "A new bill created at a restricted workbench should inherit its pawn restriction.");
        }
        finally
        {
            ModSettings_ImprovedWorkbenches._dropOnFloorByDefault = oldDropOnFloorByDefault;
        }
    }

    [TearDown]
    public void TearDown()
    {
        ExtendedBillDataStorage? storage = Find.World?.GetComponent<ExtendedBillDataStorage>();
        foreach (Building_WorkTable table in worktables)
        {
            foreach (Bill_Production bill in table.BillStack.Bills.OfType<Bill_Production>().ToList())
                storage?.DeleteExtendedDataFor(bill);
            table.BillStack.Clear();
        }

        WorktableRestrictionDataStorage? restrictionStorage = Find.World?.GetComponent<WorktableRestrictionDataStorage>();
        foreach (int id in worktableIds)
            restrictionStorage?.RemoveWorktableRestrictionData(id);

        foreach (Thing thing in spawnedThings)
        {
            if (thing != null && !thing.Destroyed)
                thing.Destroy(DestroyMode.Vanish);
        }

        Find.Selector.ClearSelection();
        if (previousSelection != null && !previousSelection.Destroyed)
            Find.Selector.Select(previousSelection);

        spawnedThings.Clear();
        worktables.Clear();
        worktableIds.Clear();
    }

    private Building_WorkTable SpawnWorktable(ThingDef tableDef, IntVec3? awayFrom = null)
    {
        ThingDef? stuff = tableDef.MadeFromStuff ? GenStuff.AllowedStuffsFor(tableDef).FirstOrDefault() : null;
        Building_WorkTable table = (Building_WorkTable)ThingMaker.MakeThing(tableDef, stuff);
        GenSpawn.Spawn(table, FindEmptyCell(awayFrom, tableDef), map);
        spawnedThings.Add(table);
        worktables.Add(table);
        return table;
    }

    private IntVec3 FindEmptyCell(IntVec3? awayFrom = null, ThingDef? footprint = null) => map.AllCells.First(cell =>
        cell.Standable(map) && !cell.Fogged(map) &&
        (awayFrom == null || cell.DistanceTo(awayFrom.Value) >= 8) &&
        (footprint == null
            ? cell.GetThingList(map).Count == 0
            : GenAdj.OccupiedRect(cell, Rot4.North, footprint.size).Cells.All(occupiedCell =>
                occupiedCell.InBounds(map) && occupiedCell.Standable(map) &&
                !occupiedCell.Fogged(map) && occupiedCell.GetThingList(map).Count == 0)));

    private static (RecipeDef Recipe, ThingDef TableDef) FindSimpleMealRecipeAndTable()
    {
        RecipeDef recipe = DefDatabase<RecipeDef>.AllDefsListForReading.First(candidate =>
            candidate.AvailableNow && candidate.products?.Count == 1 &&
            candidate.products[0].thingDef == ThingDefOf.MealSimple);

        ThingDef tableDef = DefDatabase<ThingDef>.AllDefsListForReading.First(def =>
            def.thingClass != null && typeof(Building_WorkTable).IsAssignableFrom(def.thingClass) &&
            def.AllRecipes != null && def.AllRecipes.Contains(recipe) &&
            (!def.MadeFromStuff || GenStuff.AllowedStuffsFor(def).Any()));

        return (recipe, tableDef);
    }
}
