using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.State;
using Funfun.Sim.Time;
using Funfun.Game.Assets;
using Funfun.Game.Audio;
using Funfun.Game.Camera;
using Funfun.Game.Input;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 仓库卖货 smoke：选中番茄 → 滑条设 N → 点「卖出」→ 再卖余量。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunWarehouseSellSmoke(ISimulation sim, out string report)
    {
        // 仓库卖货：选中番茄 → 滑条设 N → 点「卖出」→ 再卖余量；
        // 库存与金币差额必须和 Rules 的预估一致，证明表现层没有自己算价格、
        // 也没有绕开 SellCrop 改库存。
        bool sellOk = false;
        bool quantityOk = false;
        int soldUnits = 0;
        int quantitySold = 0;
        int quantityChosen = 0;
        string quantityText = string.Empty;
        long soldGold = 0;
        long soldExpected = 0;
        if (sim.Content.Crops.TryGetHandle("tomato", out int tomatoHandle)
            && sim.World.TryFirst<Wallet>(out EntityId walletEntity))
        {
            long goldBefore = sim.World.Get<Wallet>(walletEntity).Gold;
            int stockBefore = sim.Rules.Inventory.CountUnits(tomatoHandle);
            _hud.SelectWarehouseCrop("tomato");
            bool selectedOk = _hud.SelectedWarehouseCropId == "tomato";

            // 预设按钮：10 超过库存时钳到库存，「全部」等于库存，「1」回 1。
            _hud.PressWarehouseQuantityTen();
            bool tenClampOk = _hud.SelectedWarehouseQuantity == Mathf.Min(10, stockBefore);
            _hud.PressWarehouseQuantityAll();
            bool allPresetOk = _hud.SelectedWarehouseQuantity == stockBefore;
            _hud.PressWarehouseQuantityOne();
            bool onePresetOk = _hud.SelectedWarehouseQuantity == 1;

            quantityChosen = Mathf.Min(3, stockBefore);
            _hud.SetWarehouseQuantity(quantityChosen);
            quantityText = _hud.WarehouseQuantityText;
            bool quantitySetOk = _hud.SelectedWarehouseQuantity == quantityChosen
                && quantityText == "×" + quantityChosen;
            long priceQuantity = sim.Rules.Price.SellValue(tomatoHandle, quantityChosen);
            _hud.PressWarehouseSell();
            int stockAfterQuantity = sim.Rules.Inventory.CountUnits(tomatoHandle);
            long goldAfterQuantity = sim.World.Get<Wallet>(walletEntity).Gold;
            quantitySold = stockBefore - stockAfterQuantity;
            quantityOk = selectedOk
                && tenClampOk
                && allPresetOk
                && onePresetOk
                && quantitySetOk
                && stockBefore > 0
                && quantitySold == quantityChosen
                && goldAfterQuantity - goldBefore == priceQuantity;

            long priceRest = sim.Rules.Price.SellValue(tomatoHandle, stockAfterQuantity);
            if (stockAfterQuantity > 0)
            {
                _hud.SellSelected(stockAfterQuantity);
            }

            int stockAfter = sim.Rules.Inventory.CountUnits(tomatoHandle);
            long goldAfter = sim.World.Get<Wallet>(walletEntity).Gold;
            soldUnits = stockBefore - stockAfter;
            soldGold = goldAfter - goldBefore;
            soldExpected = priceQuantity + (stockAfterQuantity > 0 ? priceRest : 0);
            sellOk = selectedOk
                && stockBefore > 0
                && stockAfter == 0
                && soldUnits == stockBefore
                && soldGold == soldExpected
                && _hud.SelectedWarehouseCropId == "tomato";
        }

        report = "warehouseSell: crop=tomato sold=" + soldUnits + " gold=" + soldGold
            + " expected=" + soldExpected + " sellOk=" + sellOk + "\n"
            + "quantity: qty=" + quantityChosen + " text=" + quantityText
            + " sold=" + quantitySold + " ok=" + quantityOk + "\n";
        return sellOk && quantityOk;
    }
}
