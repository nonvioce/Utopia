#!/usr/bin/env python3
"""Assert every command in docs/03 has a headless regression in Main.Smoke*.

The contract command catalog is the source of truth. Each command maps to one or
more source patterns (direct constructor or SimHost wrapper); the script only
checks presence, not assertion strength. Missing coverage fails the build job.
"""

from __future__ import annotations

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
CATALOG = ROOT / "docs" / "03-命令目录.md"
SMOKE_GLOB = "Main.Smoke*.cs"
SMOKE_DIR = ROOT / "game" / "scripts" / "App"

# command -> regex alternatives. Keep direct constructors first; wrappers are fine
# when the smoke exercises the same Validate/Execute path through SimHost.
PATTERNS: dict[str, list[str]] = {
    "PlantCrop": [r"new\s+PlantCrop\(", r"\bTryPlant\("],
    "WaterPlot": [r"new\s+WaterPlot\(", r"\bTryWater\("],
    "HarvestPlot": [r"new\s+HarvestPlot\(", r"\bTryHarvest\("],
    "TillPlot": [r"new\s+TillPlot\(", r"\bTryTillPlot\("],
    "FallowPlot": [r"new\s+FallowPlot\(", r"\bTryFallowPlot\("],
    "SetPlotPlan": [r"new\s+SetPlotPlan\(", r"\bTrySetPlotPlan\("],
    "SetPreferredWorker": [r"new\s+SetPreferredWorker\(", r"\bTrySetPreferredWorker\("],
    "HireWorker": [r"new\s+HireWorker\(", r"\bTryHireWorker\("],
    "FireWorker": [r"new\s+FireWorker\(", r"\bTryFireWorker\("],
    "BuyEquipment": [r"new\s+BuyEquipment\(", r"\bTryBuyEquipment\("],
    "PlaceBuilding": [r"new\s+PlaceBuilding\(", r"\bTryPlaceBuilding\("],
    "PlaceBuildingAtNextFree": [r"new\s+PlaceBuildingAtNextFree\(", r"\bTryPlaceBuildingAtNextFree\("],
    "DemolishBuilding": [r"new\s+DemolishBuilding\(", r"\bTryDemolishBuilding\("],
    "PlaceRoad": [r"new\s+PlaceRoad\(", r"\bTryPlaceRoad\("],
    "RemoveRoad": [r"new\s+RemoveRoad\(", r"\bTryRemoveRoad\("],
    "PlaceRoadAny": [r"new\s+PlaceRoadAny\(", r"\bTryPlaceRoadAny\("],
    "RemoveRoadAny": [r"new\s+RemoveRoadAny\(", r"\bTryRemoveRoadAny\("],
    "BuyLand": [r"new\s+BuyLand\(", r"\bTryBuyLand\("],
    "ClearObstacle": [r"new\s+ClearObstacle\(", r"\bTryClearObstacle\("],
    "StartFactoryJob": [r"new\s+StartFactoryJob\(", r"\bTryStartFactoryJob\("],
    "Combine": [r"new\s+Combine\(", r"\bTryCombine\("],
    "BuyItem": [r"new\s+BuyItem\(", r"\bTryBuyItem\("],
    "UseItem": [r"new\s+UseItem\(", r"\bTryUseItem\("],
    "UseItemAt": [r"new\s+UseItemAt\(", r"\bTryUseItemAt\("],
    "GrantItem": [r"new\s+GrantItem\("],
    "BuyAnimal": [r"new\s+BuyAnimal\(", r"\bTryBuyAnimal\("],
    "FeedAnimals": [r"new\s+FeedAnimals\(", r"\bTryFeedAnimals\("],
    "Gather": [r"new\s+Gather\(", r"\bTryGather\("],
    "BuyVehicle": [r"new\s+BuyVehicle\(", r"\bTryBuyVehicle\("],
    "UpgradeVehicle": [r"new\s+UpgradeVehicle\(", r"\bTryUpgradeVehicle\("],
    "SellCrop": [r"new\s+SellCrop\(", r"\bTrySell\("],
    "PurchaseLicense": [r"new\s+PurchaseLicense\(", r"\bTryBuyLicense\("],
    "PurchaseResearch": [r"new\s+PurchaseResearch\(", r"\bTryBuyResearch\("],
    "OpenPlace": [r"new\s+OpenPlace\(", r"\bTryOpenPlace\("],
    "PurchaseInvestment": [r"new\s+PurchaseInvestment\(", r"\bTryPurchaseInvestment\("],
    "GrantSkill": [r"new\s+GrantSkill\("],
    "BuySkill": [r"new\s+BuySkill\(", r"\bTryBuySkill\("],
    "RefreshSkillShop": [r"new\s+RefreshSkillShop\(", r"\bTryRefreshSkillShop\("],
    "DiscoverBibleEntry": [r"new\s+DiscoverBibleEntry\("],
    "DiscoverTours": [r"new\s+DiscoverTours\(", r"\bTryDiscoverTours\("],
    "ExecuteTour": [r"new\s+ExecuteTour\(", r"\bTryExecuteTour\("],
    "AcceptRequest": [r"new\s+AcceptRequest\(", r"\bTryAcceptRequest\("],
    "DeliverRequest": [r"new\s+DeliverRequest\(", r"\bTryDeliverRequest\("],
    "DeliverRequestAll": [r"new\s+DeliverRequestAll\(", r"\bTryDeliverRequestAll\("],
    "FulfillDelivery": [r"new\s+FulfillDelivery\(", r"\bTryFulfillDelivery\("],
    "EnterContest": [r"new\s+EnterContest\(", r"\bTryEnterContest\("],
    "SubmitContest": [r"new\s+SubmitContest\(", r"\bTrySubmitContest\("],
    "ChooseStory": [r"new\s+ChooseStory\(", r"\bTryChooseStory\("],
    "SetSpeed": [r"new\s+SetSpeed\(", r"\bRequestSpeed\("],
    "GrantGold": [r"new\s+GrantGold\("],
    "ScheduleDelayedEvent": [r"new\s+ScheduleDelayedEvent\("],
    "AppendEventLog": [r"new\s+AppendEventLog\("],
}


def catalog_commands() -> list[str]:
    commands: list[str] = []
    for line in CATALOG.read_text(encoding="utf-8").splitlines():
        match = re.match(r"\| \[`([A-Za-z]+)`\]", line)
        if match:
            commands.append(match.group(1))
    return commands


def main() -> int:
    commands = catalog_commands()
    smoke = "\n".join(
        path.read_text(encoding="utf-8")
        for path in sorted(SMOKE_DIR.glob(SMOKE_GLOB))
    )

    missing: list[str] = []
    for command in commands:
        patterns = PATTERNS.get(command)
        if not patterns:
            missing.append(f"{command}: no pattern in tools/check_command_coverage.py")
            continue
        if not any(re.search(pattern, smoke) for pattern in patterns):
            missing.append(f"{command}: not exercised in {SMOKE_GLOB}")

    if missing:
        print("command coverage: FAIL")
        for item in missing:
            print(" -", item)
        return 1

    print(f"command coverage: PASS commands={len(commands)}/{len(commands)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
