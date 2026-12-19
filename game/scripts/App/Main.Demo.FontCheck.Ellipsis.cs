using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{

    /// <summary>
    /// 文本溢出探针：把真实的作物/委托名称与按钮文案替换成超长串，验证
    /// Label 走 TrimEllipsis、按钮不改变尺寸不撑破面板，随后恢复原文。
    /// </summary>
    private async Task<bool> CheckTextEllipsisAsync(StringBuilder report)
    {
        bool ok = true;
        _hud.OpenWarehouse();
        await TwoLayoutFramesAsync();
        Control grid = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel/WarehouseScroll/WarehouseGrid");
        Control scroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel/WarehouseScroll");
        Control warehousePanel = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel");
        bool cropOk = false;
        string cropDetail = "no-cell";
        if (grid.GetChildCount() > 0
            && grid.GetChild(0) is Control cell
            && cell.GetChildCount() > 0
            && cell.GetChild(0) is Control content
            && content.GetChildCount() > 1
            && content.GetChild(1) is Label cropName)
        {
            Vector2 cellSizeBefore = cell.Size;
            Rect2 panelBefore = warehousePanel.GetGlobalRect();
            string original = cropName.Text;
            bool behaviorOk = cropName.ClipText
                && cropName.TextOverrunBehavior == TextServer.OverrunBehavior.TrimEllipsis;
            cropName.Text = "胡萝卜玉米南瓜番茄胡萝卜玉米南瓜番茄胡萝卜玉米南瓜番茄";
            await TwoLayoutFramesAsync();
            Rect2 cellRect = cell.GetGlobalRect();
            Rect2 nameRect = cropName.GetGlobalRect();
            Rect2 panelRect = warehousePanel.GetGlobalRect();
            Rect2 scrollRect = scroll.GetGlobalRect();
            bool layoutOk = Math.Abs(cell.Size.X - cellSizeBefore.X) <= 0.5f
                && nameRect.Position.X >= cellRect.Position.X - 0.5f
                && nameRect.End.X <= cellRect.End.X + 0.5f
                && cellRect.Position.X >= scrollRect.Position.X - 0.5f
                && cellRect.End.X <= scrollRect.End.X + 0.5f
                && panelRect.Size.X <= panelBefore.Size.X + 0.5f
                && panelRect.End.X <= 1080f - 36f + 0.5f;
            cropOk = behaviorOk && layoutOk;
            cropDetail = "behavior=" + cropName.TextOverrunBehavior
                + " cell_w=" + cellRect.Size.X.ToString("0.#")
                + " name_w=" + nameRect.Size.X.ToString("0.#")
                + " panel_w=" + panelRect.Size.X.ToString("0.#")
                + " ok=" + cropOk;
            cropName.Text = original;
            await TwoLayoutFramesAsync();
        }

        if (!cropOk)
        {
            ok = false;
        }

        _hud.OpenRequests();
        await TwoLayoutFramesAsync();
        Control requestPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/RequestPanel");
        Control actionBar = _hud.GetNode<Control>("SafeMargin/VBox/ActionBar");
        Control requestScroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/RequestPanel/RequestVBox/RequestScroll");
        Control rows = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/RequestPanel/RequestVBox/RequestScroll/RequestRows");
        bool requestOk = false;
        bool buttonOk = false;
        string requestDetail = "no-row";
        string buttonDetail = "no-row";
        if (rows.GetChildCount() > 0
            && rows.GetChild(0) is VBoxContainer box
            && box.GetChildCount() > 1
            && box.GetChild(0) is HBoxContainer header
            && header.GetChildCount() >= 3
            && header.GetChild(0) is Label requestName
            && header.GetChild(2) is Button actionButton)
        {
            string originalName = requestName.Text;
            Vector2 rowSizeBefore = header.Size;
            Rect2 panelBefore = requestPanel.GetGlobalRect();
            bool nameBehavior = requestName.ClipText
                && requestName.TextOverrunBehavior == TextServer.OverrunBehavior.TrimEllipsis;
            requestName.Text = "农场早餐丰收集市农场早餐丰收集市农场早餐丰收集市";
            await TwoLayoutFramesAsync();
            Rect2 panelRect = requestPanel.GetGlobalRect();
            Rect2 headerRect = header.GetGlobalRect();
            Rect2 nameRect = requestName.GetGlobalRect();
            bool requestLayout = Math.Abs(header.Size.X - rowSizeBefore.X) <= 0.5f
                && nameRect.Position.X >= headerRect.Position.X - 0.5f
                && nameRect.End.X <= headerRect.End.X + 0.5f
                && headerRect.End.X <= panelRect.End.X + 0.5f
                && panelRect.Size.X <= panelBefore.Size.X + 0.5f
                && panelRect.End.X <= 1080f - 36f + 0.5f
                && panelRect.End.Y <= actionBar.GetGlobalRect().Position.Y + 0.5f;
            requestOk = nameBehavior && requestLayout;
            requestDetail = "behavior=" + requestName.TextOverrunBehavior
                + " row_w=" + header.Size.X.ToString("0.#")
                + " name_w=" + nameRect.Size.X.ToString("0.#")
                + " ok=" + requestOk;
            requestName.Text = originalName;
            await TwoLayoutFramesAsync();

            string originalButton = actionButton.Text;
            Vector2 buttonSizeBefore = actionButton.Size;
            bool buttonBehavior = actionButton.ClipText
                && actionButton.TextOverrunBehavior == TextServer.OverrunBehavior.TrimEllipsis;
            actionButton.Text = "接单交付已完成已过期缺货待接单进度剩月";
            await TwoLayoutFramesAsync();
            Rect2 panelRect2 = requestPanel.GetGlobalRect();
            Rect2 headerRect2 = header.GetGlobalRect();
            Rect2 buttonRect = actionButton.GetGlobalRect();
            buttonOk = buttonBehavior
                && Math.Abs(actionButton.Size.X - buttonSizeBefore.X) <= 0.5f
                && Math.Abs(actionButton.Size.Y - buttonSizeBefore.Y) <= 0.5f
                && buttonRect.Position.X >= headerRect2.Position.X - 0.5f
                && buttonRect.End.X <= headerRect2.End.X + 0.5f
                && headerRect2.End.X <= panelRect2.End.X + 0.5f;
            buttonDetail = "behavior=" + actionButton.TextOverrunBehavior
                + " w=" + actionButton.Size.X.ToString("0.#") + "/" + buttonSizeBefore.X.ToString("0.#")
                + " ok=" + buttonOk;
            actionButton.Text = originalButton;
            await TwoLayoutFramesAsync();
        }

        if (!requestOk || !buttonOk)
        {
            ok = false;
        }

        _hud.CloseRequests();
        _hud.OpenActions();
        await TwoLayoutFramesAsync();
        report.AppendLine("ellipsis_crop: " + cropDetail);
        report.AppendLine("ellipsis_request: " + requestDetail);
        report.AppendLine("ellipsis_button: " + buttonDetail);
        report.AppendLine("ellipsis_result=" + (ok ? "PASS" : "FAIL"));
        return ok;
    }
}
