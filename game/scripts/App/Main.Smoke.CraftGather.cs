using System;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 27 批 smoke：加工 / 组合配方。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunCraftSmoke(out string report)
    {
        // —— 第 27 批：加工配方 / 组合配方（面板信号 → Validate → Execute → 事件/入仓）——
        ISimulation craftSim = _simHost.Simulation;
        _hud.OpenBuilds();
        bool craftPanelOk = _hud.BuildPanelOpen
            && _hud.FactoryRecipeRowCount == craftSim.Content.FactoryRecipes.Count
            && _hud.CombinationRecipeRowCount == craftSim.Content.CombinationRecipes.Count;

        string craftFactoryId = string.Empty;
        FactoryRecipeDef? craftFactoryRecipe = null;
        int craftFactoryHandle = -1;
        for (int handle = 0; handle < craftSim.Content.FactoryRecipes.Count; handle++)
        {
            FactoryRecipeDef definition = craftSim.Content.FactoryRecipes[handle];
            if (craftSim.Validate(new StartFactoryJob(definition.Id)).IsSuccess
                && _hud.FactoryRecipeEnabled(definition.Id))
            {
                craftFactoryId = definition.Id;
                craftFactoryRecipe = definition;
                craftFactoryHandle = handle;
                break;
            }
        }

        bool craftFactoryTextOk = false;
        bool craftFactoryStarted = false;
        bool craftFactoryDone = false;
        bool craftCombineOk = false;
        bool craftCombineTextOk = false;
        bool craftInvalidOk = false;
        bool craftSaveOk = false;
        int craftInputBefore = 0;
        int craftInputAfterStart = 0;
        int craftOutputBefore = 0;
        int craftOutputAfter = 0;
        int craftActiveBefore = 0;
        int craftActiveAfterStart = 0;
        int craftActiveAfterDone = 0;
        int craftStartedEvents = 0;
        int craftCompletedEvents = 0;
        int craftCombineEvents = 0;
        int craftCombineQuality = -1;
        int craftCombineUnits = 0;
        int craftInputHandle = -1;
        int craftOutputHandle = -1;
        int craftInputUnits = 0;
        int craftOutputUnits = 0;
        string craftCombineId = string.Empty;
        string craftCombineText = string.Empty;
        long craftCombineGoldBefore = 0;
        long craftCombineGoldAfter = 0;
        CommandResult craftFactoryLocked = CommandResult.Fail(CommandError.None);
        CommandResult craftFactoryUnknown = CommandResult.Fail(CommandError.None);
        CommandResult craftCombineUnknown = CommandResult.Fail(CommandError.None);
        CommandResult craftCombineAgain = CommandResult.Fail(CommandError.None);

        if (craftFactoryRecipe is not null && craftFactoryRecipe.Inputs.Count > 0)
        {
            craftInputUnits = craftFactoryRecipe.Inputs[0].Units;
            craftSim.Content.Crops.TryGetHandle(
                craftFactoryRecipe.Inputs[0].Crop,
                out craftInputHandle);
            craftSim.Content.Crops.TryGetHandle(craftFactoryRecipe.OutputCrop, out craftOutputHandle);
            craftOutputUnits = craftFactoryRecipe.OutputUnits;
            craftInputBefore = craftSim.Rules.Inventory.CountUnits(craftInputHandle);
            craftOutputBefore = craftSim.Rules.Inventory.CountUnits(craftOutputHandle);
            craftActiveBefore = CountActiveFactoryJobs(craftSim);
            var factoryInputHandles = new int[craftFactoryRecipe.Inputs.Count];
            var factoryInputBefore = new int[craftFactoryRecipe.Inputs.Count];
            for (int i = 0; i < craftFactoryRecipe.Inputs.Count; i++)
            {
                craftSim.Content.Crops.TryGetHandle(
                    craftFactoryRecipe.Inputs[i].Crop,
                    out factoryInputHandles[i]);
                factoryInputBefore[i] = craftSim.Rules.Inventory.CountUnits(factoryInputHandles[i]);
            }

            void OnCraftStarted(int jobId, int recipeHandle)
            {
                if (recipeHandle == craftFactoryHandle)
                {
                    craftStartedEvents++;
                }
            }

            _simHost.FactoryJobStarted += OnCraftStarted;
            _hud.PressFactoryRecipe(craftFactoryId);
            _simHost.FactoryJobStarted -= OnCraftStarted;
            craftInputAfterStart = craftSim.Rules.Inventory.CountUnits(craftInputHandle);
            craftActiveAfterStart = CountActiveFactoryJobs(craftSim);
            craftFactoryLocked = craftSim.Validate(new StartFactoryJob(craftFactoryId));
            bool factoryInputsDeducted = true;
            for (int i = 0; i < craftFactoryRecipe.Inputs.Count; i++)
            {
                factoryInputsDeducted &= craftSim.Rules.Inventory.CountUnits(factoryInputHandles[i])
                    == factoryInputBefore[i] - craftFactoryRecipe.Inputs[i].Units;
            }

            craftFactoryStarted = craftStartedEvents == 1
                && craftActiveAfterStart == craftActiveBefore + 1
                && craftInputAfterStart == craftInputBefore - craftInputUnits
                && factoryInputsDeducted
                && craftFactoryLocked.Error == CommandError.RecipeLocked
                && !_hud.FactoryRecipeEnabled(craftFactoryId);

            void OnCraftCompleted(int cropHandle, int units)
            {
                if (cropHandle == craftOutputHandle)
                {
                    craftCompletedEvents++;
                }
            }

            _simHost.FactoryJobCompleted += OnCraftCompleted;
            _simHost.StepTicks(craftFactoryRecipe.DurationTicks + 1);
            _simHost.FactoryJobCompleted -= OnCraftCompleted;
            craftOutputAfter = craftSim.Rules.Inventory.CountUnits(craftOutputHandle);
            craftActiveAfterDone = CountActiveFactoryJobs(craftSim);
            craftFactoryDone = craftCompletedEvents == 1
                && craftOutputAfter == craftOutputBefore + craftOutputUnits
                && craftActiveAfterDone == craftActiveBefore
                && _hud.FactoryRecipeEnabled(craftFactoryId);

            string inputName = craftInputHandle >= 0
                ? craftSim.Content.Crops[craftInputHandle].Name
                : string.Empty;
            string outputName = craftOutputHandle >= 0
                ? craftSim.Content.Crops[craftOutputHandle].Name
                : string.Empty;
            string factoryText = _hud.FactoryRecipeText(craftFactoryId);
            craftFactoryTextOk = factoryText.Contains(inputName, StringComparison.Ordinal)
                && factoryText.Contains(outputName, StringComparison.Ordinal)
                && factoryText.Contains("小时", StringComparison.Ordinal);
        }

        for (int handle = 0; handle < craftSim.Content.CombinationRecipes.Count; handle++)
        {
            CombinationRecipeDef definition = craftSim.Content.CombinationRecipes[handle];
            if (craftSim.Validate(new Combine(definition.Id)).IsSuccess
                && _hud.CombineEnabled(definition.Id))
            {
                craftCombineId = definition.Id;
                break;
            }
        }

        if (craftCombineId.Length > 0
            && craftSim.Content.CombinationRecipes.TryGet(
                craftCombineId,
                out CombinationRecipeDef? combineRecipe,
                out int combineHandle)
            && combineRecipe is not null)
        {
            var stockBefore = new int[combineRecipe.Inputs.Count];
            var stockAfter = new int[combineRecipe.Inputs.Count];
            var cropHandles = new int[combineRecipe.Inputs.Count];
            for (int i = 0; i < combineRecipe.Inputs.Count; i++)
            {
                craftSim.Content.Crops.TryGetHandle(combineRecipe.Inputs[i].Crop, out cropHandles[i]);
                stockBefore[i] = craftSim.Rules.Inventory.CountUnits(cropHandles[i]);
            }

            craftSim.Content.Crops.TryGetHandle(combineRecipe.OutputCrop, out int combineOutputHandle);
            int combineOutputBefore = craftSim.Rules.Inventory.CountUnits(combineOutputHandle);
            craftCombineGoldBefore = GoldOf(craftSim);

            void OnCombined(int recipeHandle, int cropHandle, int units, int quality)
            {
                if (recipeHandle == combineHandle)
                {
                    craftCombineEvents++;
                    craftCombineQuality = quality;
                    craftCombineUnits = units;
                }
            }

            _simHost.Combined += OnCombined;
            _hud.PressCombineRecipe(craftCombineId);
            _simHost.Combined -= OnCombined;
            craftCombineGoldAfter = GoldOf(craftSim);
            for (int i = 0; i < combineRecipe.Inputs.Count; i++)
            {
                stockAfter[i] = craftSim.Rules.Inventory.CountUnits(cropHandles[i]);
            }

            int combineOutputAfter = craftSim.Rules.Inventory.CountUnits(combineOutputHandle);
            craftCombineAgain = craftSim.Validate(new Combine(craftCombineId));
            bool inputsConsumed = true;
            for (int i = 0; i < combineRecipe.Inputs.Count; i++)
            {
                inputsConsumed &= stockAfter[i] == stockBefore[i] - combineRecipe.Inputs[i].Units;
            }

            craftCombineOk = craftCombineEvents == 1
                && craftCombineUnits == combineRecipe.OutputUnits
                && craftCombineQuality == 0
                && inputsConsumed
                && combineOutputAfter == combineOutputBefore + combineRecipe.OutputUnits
                && craftCombineGoldBefore - craftCombineGoldAfter == combineRecipe.GoldCost
                && craftCombineAgain.Error == CommandError.MissingIngredient
                && !_hud.CombineEnabled(craftCombineId);

            string outputName = combineRecipe.OutputCrop;
            if (craftSim.Content.Crops.TryGet(combineRecipe.OutputCrop, out CropDef? outputDef, out _)
                && outputDef is not null)
            {
                outputName = outputDef.Name;
            }

            craftCombineText = _hud.CombinationRecipeText(craftCombineId);
            bool inputNamesOk = true;
            for (int i = 0; i < combineRecipe.Inputs.Count; i++)
            {
                string inputName = combineRecipe.Inputs[i].Crop;
                if (craftSim.Content.Crops.TryGet(
                        combineRecipe.Inputs[i].Crop,
                        out CropDef? inputDef,
                        out _)
                    && inputDef is not null)
                {
                    inputName = inputDef.Name;
                }

                inputNamesOk &= craftCombineText.Contains(inputName, StringComparison.Ordinal);
            }

            craftCombineTextOk = inputNamesOk
                && craftCombineText.Contains(outputName, StringComparison.Ordinal)
                && craftCombineText.Contains(combineRecipe.GoldCost + " 金", StringComparison.Ordinal);
        }

        craftFactoryUnknown = craftSim.Validate(new StartFactoryJob("no_such_recipe"));
        craftCombineUnknown = craftSim.Validate(new Combine("no_such_recipe"));
        craftInvalidOk = craftFactoryUnknown.Error == CommandError.UnknownContent
            && craftCombineUnknown.Error == CommandError.UnknownContent;

        if (craftOutputHandle >= 0 && _factory is not null && _content is not null)
        {
            SimulationLoadResult craftLoaded = _factory.Load(
                _content,
                craftSim.Save(),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (craftLoaded.IsSuccess && craftLoaded.Simulation is not null)
            {
                int loadedOutput = craftLoaded.Simulation.Rules.Inventory.CountUnits(craftOutputHandle);
                int currentOutput = craftSim.Rules.Inventory.CountUnits(craftOutputHandle);
                bool loadedCombine = craftCombineId.Length == 0;
                if (craftCombineId.Length > 0
                    && craftSim.Content.CombinationRecipes.TryGet(
                        craftCombineId,
                        out CombinationRecipeDef? loadedRecipe,
                        out _)
                    && loadedRecipe is not null)
                {
                    craftSim.Content.Crops.TryGetHandle(
                        loadedRecipe.OutputCrop,
                        out int loadedCombineHandle);
                    loadedCombine = craftLoaded.Simulation.Rules.Inventory.CountUnits(loadedCombineHandle) >= 1;
                }

                craftSaveOk = loadedOutput == currentOutput && loadedCombine;
            }
        }

        bool craftAllOk = craftPanelOk
            && craftFactoryTextOk
            && craftFactoryStarted
            && craftFactoryDone
            && craftCombineOk
            && craftCombineTextOk
            && craftInvalidOk
            && craftSaveOk;
        report = "craft: factoryRows=" + _hud.FactoryRecipeRowCount
            + "/" + craftSim.Content.FactoryRecipes.Count
            + " combineRows=" + _hud.CombinationRecipeRowCount
            + "/" + craftSim.Content.CombinationRecipes.Count
            + " panelOk=" + craftPanelOk
            + " textOk=" + craftFactoryTextOk + "\n"
            + "craftFactory: id=" + craftFactoryId
            + " input=" + craftInputBefore + "->" + craftInputAfterStart
            + " output=" + craftOutputBefore + "->" + craftOutputAfter
            + " jobs=" + craftActiveBefore + "->" + craftActiveAfterStart + "->" + craftActiveAfterDone
            + " events=" + craftStartedEvents + "/" + craftCompletedEvents
            + " locked=" + craftFactoryLocked.Error
            + " startOk=" + craftFactoryStarted + " doneOk=" + craftFactoryDone + "\n"
            + "craftCombine: id=" + craftCombineId
            + " units=" + craftCombineUnits + " quality=" + craftCombineQuality
            + " gold=" + craftCombineGoldBefore + "->" + craftCombineGoldAfter
            + " events=" + craftCombineEvents
            + " again=" + craftCombineAgain.Error
            + " text=[" + craftCombineText + "]"
            + " textOk=" + craftCombineTextOk + " ok=" + craftCombineOk + "\n"
            + "craftInvalid: factoryUnknown=" + craftFactoryUnknown.Error
            + " combineUnknown=" + craftCombineUnknown.Error
            + " invalidOk=" + craftInvalidOk + " saveOk=" + craftSaveOk
            + " allOk=" + craftAllOk + "\n";
        return craftAllOk;
    }
}
