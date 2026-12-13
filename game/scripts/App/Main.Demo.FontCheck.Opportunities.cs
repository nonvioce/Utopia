using System.Text;
using System.Threading.Tasks;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 49 批：四个「限时机会」角标不得改变按钮布局。
    /// 菜单/事件角标在顶栏，委托/评鉴角标在系统面板内；逐个断言落在按钮矩形内、
    /// 竖屏不出界、不压暂停按钮与订单条，并保证角标只占按钮右上角、不盖按钮文字。
    /// </summary>
    private async Task<bool> CheckOpportunitiesAsync(StringBuilder report, Vector2 viewport)
    {
        bool ok = true;
        _hud.PreviewOpportunitiesForFontCheck();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        Control topBar = _hud.GetNode<Control>("SafeMargin/VBox/TopBar");
        Control pauseButton = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/TopRow/PauseButton");
        Control orderBar = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/OrderBar");
        Rect2 pauseRect = pauseButton.GetGlobalRect();
        Rect2 orderRect = orderBar.GetGlobalRect();

        (string ButtonPath, string BadgeName)[] topBadges =
        {
            ("SafeMargin/VBox/TopBar/TopVBox/TopRow/MenuButton", "MenuBadge"),
            ("SafeMargin/VBox/TopBar/TopVBox/TopRow/StoryButton", "OppBadge"),
        };
        var detail = new StringBuilder();
        foreach ((string buttonPath, string badgeName) in topBadges)
        {
            ok &= MeasureOppBadge(
                buttonPath + "/" + badgeName,
                _hud.GetNode<Control>(buttonPath),
                badgeName,
                topBar,
                viewport,
                pauseRect,
                orderRect,
                detail);
        }

        // 系统面板内的两个角标要等面板打开后布局才真实；打开后逐项量。
        _hud.OpenSystemPanel("fontcheck opportunities");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Control systemPanel = _hud.GetNode<Control>("SystemOverlay/SystemPanel");
        (string ButtonPath, string BadgeName)[] systemBadges =
        {
            ("SystemOverlay/SystemPanel/SystemVBox/SystemButtons/RequestButton", "OppBadge"),
            ("SystemOverlay/SystemPanel/SystemVBox/SystemButtons/ContestButton", "OppBadge"),
        };
        foreach ((string buttonPath, string badgeName) in systemBadges)
        {
            ok &= MeasureOppBadge(
                buttonPath + "/" + badgeName,
                _hud.GetNode<Control>(buttonPath),
                badgeName,
                systemPanel,
                viewport,
                pauseRect,
                orderRect,
                detail);
        }

        _hud.CloseSystemPanel();
        // 恢复真实机会态，避免后续截图/断言看到 fontcheck 的假数据。
        _hud.RefreshOpportunities();

        report.AppendLine("opp_badges: " + detail.ToString().TrimEnd(' ', ';'));
        if (!ok)
        {
            report.AppendLine("opp_badges_ok=False");
        }

        return ok;
    }

    /// <summary>单个角标：在按钮内、在容器内、竖屏内，且不压暂停/订单条或按钮中心文案。</summary>
    private static bool MeasureOppBadge(
        string label,
        Control button,
        string badgeName,
        Control container,
        Vector2 viewport,
        Rect2 pauseRect,
        Rect2 orderRect,
        StringBuilder detail)
    {
        Control badge = button.GetNode<Control>(badgeName);
        Rect2 buttonRect = button.GetGlobalRect();
        Rect2 badgeRect = badge.GetGlobalRect();
        Rect2 containerRect = container.GetGlobalRect();
        bool visible = badge.Visible;
        bool insideButton = badgeRect.Size.X > 0f
            && badgeRect.Size.Y > 0f
            && badgeRect.Position.X >= buttonRect.Position.X - 0.5f
            && badgeRect.Position.Y >= buttonRect.Position.Y - 0.5f
            && badgeRect.End.X <= buttonRect.End.X + 0.5f
            && badgeRect.End.Y <= buttonRect.End.Y + 0.5f;
        bool insideContainer = badgeRect.Position.X >= containerRect.Position.X - 0.5f
            && badgeRect.Position.Y >= containerRect.Position.Y - 0.5f
            && badgeRect.End.X <= containerRect.End.X + 0.5f
            && badgeRect.End.Y <= containerRect.End.Y + 0.5f;
        bool insideViewport = badgeRect.Position.X >= -0.5f
            && badgeRect.Position.Y >= -0.5f
            && badgeRect.End.X <= viewport.X + 0.5f
            && badgeRect.End.Y <= viewport.Y + 0.5f;
        bool clearPause = !badgeRect.Intersects(pauseRect);
        bool clearOrderBar = orderRect.Size.X <= 0f
            || orderRect.Size.Y <= 0f
            || !badgeRect.Intersects(orderRect);
        // 角标锚在右上角：左沿必须过按钮中线，文字在按钮中心，不会被盖住。
        bool clearText = badgeRect.Position.X >= buttonRect.Position.X + buttonRect.Size.X * 0.5f
            && badgeRect.Position.Y <= buttonRect.Position.Y + buttonRect.Size.Y * 0.5f;
        bool itemOk = visible && insideButton && insideContainer && insideViewport
            && clearPause && clearOrderBar && clearText;
        detail.Append(label)
            .Append("=(")
            .Append(badgeRect.Position.X.ToString("0.0")).Append(',')
            .Append(badgeRect.Position.Y.ToString("0.0")).Append(' ')
            .Append(badgeRect.Size.X.ToString("0.0")).Append('x')
            .Append(badgeRect.Size.Y.ToString("0.0"))
            .Append(") visible=").Append(visible)
            .Append(" inButton=").Append(insideButton)
            .Append(" inContainer=").Append(insideContainer)
            .Append(" inViewport=").Append(insideViewport)
            .Append(" pauseOk=").Append(clearPause)
            .Append(" orderOk=").Append(clearOrderBar)
            .Append(" textOk=").Append(clearText)
            .Append(';');
        return itemOk;
    }
}
