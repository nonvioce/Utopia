using System.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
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

    private async void RunFontCheckAndQuit(ISimulation sim)
    {
        bool ok = true;
        var report = new StringBuilder();
        report.AppendLine("== fontcheck ==");
        // 布局门禁必须确定性：关闭所有开合/滚动 Tween，避免低帧率下量到中间态。
        UiMotion.ReducedMotion = true;

        // headless 的 dummy display 默认给正方形视口；强制回到设计分辨率，
        // 让竖屏布局断言验证真机口径（1080×1920），而不是宽屏假绿。
        GetTree().Root.Size = new Vector2I(1080, 1920);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        Theme? theme = ResourceCatalog.Instance.UiTheme;
        Font? font = theme?.DefaultFont ?? ResourceCatalog.Instance.Font;
        int fontSize = theme?.DefaultFontSize ?? 0;
        report.AppendLine("font=" + (font?.ResourcePath ?? "<null>"));
        report.AppendLine("font_size=" + fontSize);
        if (font is null or not FontFile)
        {
            report.AppendLine("font_error=主题字体不是 FontFile");
            ok = false;
        }

        var checkedChars = new HashSet<char>();
        var missing = new List<string>();
        if (font is not null)
        {
            if (fontSize < 28)
            {
                report.AppendLine("font_error=默认字号小于 28，竖屏可读性不达标");
                ok = false;
            }

            foreach (char c in BuildFontCheckSample(sim))
            {
                if (char.IsWhiteSpace(c) || !checkedChars.Add(c))
                {
                    continue;
                }

                if (!font.HasChar(c))
                {
                    missing.Add("U+" + ((int)c).ToString("X4") + "'" + c + "'");
                }
            }
        }

        report.AppendLine("glyphs_checked=" + checkedChars.Count + " missing=" + missing.Count);
        if (missing.Count > 0)
        {
            report.AppendLine("missing_chars=" + string.Join(" ", missing));
            ok = false;
        }
        ok &= CheckBadgeTextCompaction(report);
        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        (float bandTop, float bandBottom) = _hud.GetSafeBand();
        ok &= await CheckChromeAndWarehouseAsync(sim, report, viewport, bandTop, bandBottom);
        ok &= await CheckToastAsync(report, viewport);
        ok &= await CheckInfoPanelsAsync(sim, report, viewport);
        ok &= await CheckActionPanelsAsync(sim, report, viewport);
        ok &= await CheckGrowthPanelsAsync(sim, report, viewport);
        ok &= await CheckStoryAndPlotOpsAsync(sim, report, viewport);
        ok &= await CheckOpportunitiesAsync(report, viewport);
        ok &= await CheckTextEllipsisAsync(report);
        ok &= await CheckSeedGridLongNameAsync(report);

        _hud.OpenActions();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        // 前面的 build-place 自检会把相机聚焦到虚影；这里按当前底栏重新 Fit，
        // 保证最后的 cover 断言仍验证真实首屏口径。
        FitCamera();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        float zoom = _cameraRig.CurrentZoom;
        float coveredWidth = _world.WorldRect.Size.X * zoom;
        float coveredHeight = _world.WorldRect.Size.Y * zoom;
        // FitCamera 在 HUD 上下各留 8px 呼吸空间，验收用同一口径。
        float availableHeight = viewport.Y - (bandTop + 8f) - (bandBottom + 8f);
        // cover：宽高都必须铺满可视区，任何一边露出空底色都算失败。
        bool cameraOk = zoom > 0f
            && coveredWidth >= viewport.X - 1f
            && coveredHeight >= availableHeight - 1f;
        if (!cameraOk)
        {
            ok = false;
        }
        report.AppendLine(
            "cameraZoom=" + zoom.ToString("0.###")
            + " covered=" + coveredWidth.ToString("0.0") + "x" + coveredHeight.ToString("0.0"));
        ok &= await CheckThreeResolutionLayoutsAsync(report);
        report.AppendLine("result=" + (ok ? "PASS" : "FAIL"));

        GD.Print(report.ToString());
        GetTree().Quit(ok ? 0 : 1);
    }



    private static string BuildFontCheckSample(ISimulation sim)
    {
        var sample = new StringBuilder();
        sample.Append("金币天气速度继续暂停地块空地可播种撂荒选择作物后点播种阶段已成熟水分预计单位约金浇水收获卖");
        sample.Append("点地块进行操作");
        sample.Append("快捷键浮层收获浇水播种建造按下松开长按连点空格");
        sample.Append("卖出估值选中单价卖光仓库");
        sample.Append("没有这个内容目标不存在参数不对不够还差这不是可耕种的地块这块地在撂荒已经有作物了工人正在这块地上作业");
        sample.Append("搜索名称清除没有匹配的物品清除搜索");
        sample.Append("搜索记录没有匹配的记录清除搜索");
        sample.Append("这种作物不能播种当前季节不能种这种作物还没解锁这块地上没有作物还没成熟再等等这块地没有撂荒库存不够");
        sample.Append("这个速度档不可用操作失败错误码收获单位灾害清除了株挂机结算检测到系统时间回拨");
        sample.Append("仓库种子操作季节加工生产动物产出鸡蛋牛奶面粉当前选择");
        sample.Append("菜单保存读取关闭系统槽位保存时间暂无存档已读取自动续开始新游戏删除档");
        sample.Append("模组功能已加载跳过失败隔离脚本白名单仅允许包内不做沙箱未找到");
        sample.Append("单个功能只隔离它自己");
        sample.Append("建筑动物加工开工喂食饥饿存栏饲料产出配方原料成品空闲进度");
        sample.Append("加工配方组合配方炖菜蔬菜锅慢熬小时手续费");
        sample.Append("商店购买已养价入");
        sample.Append("委托接单交付已完成已过期缺货待接单进度剩月农场早餐丰收集市奖励期限");
        sample.Append("技能稀有传说普通已售刷新下次自动天买到获得货架勤快之手好收成绿拇指市场嗅觉省种能手黄金季节");
        sample.Append("已习得");
        sample.Append("还没有习得技能");
        sample.Append("货架");
        sample.Append("排序：获得顺序");
        sample.Append("排序：稀有度↓");
        sample.Append("数量↓数量↑单价↓单价↑");
        sample.Append("排序：名称");
        sample.Append("成长执照研究树已解锁已完成覆盖作物建筑配方前置未满足已满足购买研究全局售价改良品种提高草莓栽培土壤学胡萝卜育种南瓜育种草莓执照商店执照加工执照");
        sample.Append("全部可买已完成这一类还没有条目看全部");
        sample.Append("搜索名称清除没有匹配的条目清除搜索");
        sample.Append("城镇场所投资份额分红追加已满额未入股开放已开放条件农夫市集茶馆天文台面包坊债券粮仓基金磨坊股份建成任意栋完成研究");
        sample.Append("搜索名称清除没有匹配的条目清除搜索");
        sample.Append("详情关闭效果产量加成售价窗口商店权重生长速度浇水收获单位额外开垦块无附加效果");
        sample.Append("图鉴已发现未发现？？？新图鉴");
        sample.Append("只看未发现");
        sample.Append("待接单 已接单 这一类还没有委托 看全部");
        sample.Append("日志还没有记录第天卖货收入加工完成喂了一头动买道具现有种下成熟");
        sample.Append("全部农场市场动物商店没有这类记录");
        sample.Append("道具洒水壶肥料加价牌增产喷剂堆肥自动喷灌持有单价已用完已达上限买用");
        sample.Append("建造房屋道路装饰全部铺路拆路拆除建筑退出占地放置点地图落子确认再点一次危险操作暂无内容未随契约交付等待模拟层预览跟随可放置不可放置轮廓半收起");
        sample.Append("土地待售已购清障障碍碎石堆购买北边乱石坡后山空地无障碍已清障先清理山石才能买地这块地已经买过了这块地没有山石这块地已经清障了要先买前面的地块");
        sample.Append("买下");
        sample.Append("这栋建筑还没解锁超出地图范围这块地不能占用已被占用这里没有建筑不是道路不是草地地图上没有道路");
        sample.Append("用在此地块目标未选中地块这块地没有作物道具用完了");
        sample.Append("仓库里还没有作物先去播种吧去选种子商店今天没有可卖的动物去种地还没有可接的委托货架暂时空了稍后再来看看去仓库");
        sample.Append("图鉴还没有条目还没有记录去地里忙活一下吧这一类还没有记录看全部暂无可雇工人去建造还没有在岗工人在上面雇一位吧去雇佣");
        sample.Append("附近没有可采集的点车库里还没有车型还没有可解锁的执照还没有可研究的项目还没有可开放的场所还没有可入股的项目");
        sample.Append("这一类还没有采集点看全部");
        sample.Append("这一类的道具还没有看全部浇水工量加价增产");
        sample.Append("还没有发现观光点这个月还没有开放赛事商店还没有上架道具还没有待售土地还没有加工配方还没有组合配方该分类还没有可用建筑");
        sample.Append("看全部建筑装饰类内容尚未随契约交付还没有可回顾的剧情去农场当前季节没有可种作物去看种子当前没有可播种的作物去商店");
        sample.Append("还没有安装Mod关闭已满仓金币不足住房已满没有空位无工人无作物先去仓库卖货先用掉再买先选种子播种");
        sample.Append("补满全田水分给作物追加生长进度每单位金额外大幅");
        sample.Append("胡萝卜玉米南瓜番茄雨晴春夏秋冬多云");
        sample.Append("本周下周预告当季可种天气效果生长水分灾害周逐时日历未配置");
        sample.Append("全部卖出数量数量选择");
        sample.Append("顾客订单早餐店奶站收单价剩余天交付");
        sample.Append("音量主音效音乐百分比减少动效开关静音开关屏幕震动当前音乐白昼夜晚雨声SunnyPeaceful");
        sample.Append("重置默认删除槽位确认不可恢复取消");
        sample.Append("再按一次返回退出");
        sample.Append("交1先接这条委托这条委托不要这种作物这项已经交齐");
        sample.Append("·×「」（）,./:;!?()：，。、；！？");
        sample.Append("金 当季 非当季 未解锁 需要解锁 种子 售价 生长 按株扣费 选择种子 需研究");
        sample.Append("说明 开放费 当前状态 未开放 类型 数值 点值 万分比 满意度 观光吸引力 首次入股 涨价 不可追加 波动 本月分红 +-%±");
        sample.Append("主持 角色 到访 人数 评分基数 吸引力 人气 冷却 月数 金币奖励 研究点奖励 道具掉落 当前评分 当前状态 未发现 冷却中 已执行 次 最佳 人 个月 无 –");
        sample.Append("采集 类型 产出 物品 每次 金币 每轮 次数 再生 间隔 开放 季节 位置 列 行 可采 冷却 已采空 仅金币 不再生 全季 秋 树木 山石");
        sample.Append("全部采集");
        sample.Append("车辆 购车费 基础载重 速度 装运加成 升级费 每级载重 最高等级 当前等级 当前载重 下一级费用 所在位置 当前状态 未拥有 已满级 已装货 运往谷仓 回车库 未定位 单位 级 未知");
        sample.Append("工人详情 类型 初始 力量 脑力 体力上限 雇佣费 月薪 午饭 玉米 时 不吃午饭 机器人 当前 满意度 行为状态 所在位置 未定位 当前装备 无装备 当前作业 播种 打理 收获 地块 休息 移动 空闲 作业中 未知 第 列 行 # （万分比） × ·");
        sample.Append("配方详情 所需建筑 原料 成品 加工时长 元素权重 甜 酸 苦 咸 鲜 爽 香 口感 说明 可开工 不可开工");
        sample.Append("动物详情 产物 买价 饲料 成长时长 产出间隔 已养 可购买 不可购买 立即 不吃饲料");
        sample.Append("评鉴详情 赛事 报名费 头名奖金 二三名 亚军 季军 每单位得分 品质 加成 获奖线 夺冠 售价 人气 对手 底分 浮动 计分方式 四维口味之和 报名状态 提交状态 可报名 可提交 不可报名 不可提交");
        sample.Append("元素 甜 酸 苦 咸 鲜 爽 香 口感 评鉴 详情 不可报名 不可提交");
        sample.Append("委托详情 状态 需求 进度 剩余期限 期限 奖励 复接间隔 上架 开局可接 第 月 开放 说明 接单状态 交付状态 待接单 进行中 已完成 不可接单 可交付 不可交付 未接单 已到期 已交齐 不复接 个月");
        sample.Append("建筑详情 造价 工期 占地 住房 月维护 拆除费 特殊效果 移动加成 收获加成 人气 吸引力 地力 四季产量 内置物件 自动浇水 春 夏 秋 冬");
        sample.Append("作物详情 可播种 种子价 基础售价 生长时长 生长阶段 单次产量 最多收获 可种季节 需水区间 丰收概率 解锁 已解锁 未解锁 四维口味 小时 全季 是 否 详情 作物");
        sample.Append("成长详情 类别 执照 说明 覆盖内容 购买价 开局解锁 当前状态 前置状态 研究效果 研究费 无前置 未完成 已满足 未满足");
        sample.Append("道具详情 效果 说明 购买价 当前持有 持有上限 开局持有 不限");

        // 帮助浮层静态文案：标题、关闭按钮与四段说明全部进字形样本。
        sample.Append(HelpText.OverlayTitle);
        sample.Append(HelpText.CloseButtonText);
        sample.Append(HelpText.ReplayOnboardingText);
        for (int i = 0; i < HelpText.Sections.Length; i++)
        {
            HelpText.HelpSection section = HelpText.Sections[i];
            sample.Append(section.Title);
            for (int row = 0; row < section.Rows.Length; row++)
            {
                sample.Append(section.Rows[row]);
            }
        }

        // 新手引导与「?」入口文案同样纳入字形样本。
        sample.Append(OnboardingText.HelpEntryText);
        sample.Append(OnboardingText.HelpEntryTooltip);
        sample.Append(OnboardingText.NextButtonText);
        sample.Append(OnboardingText.FinishButtonText);
        sample.Append(OnboardingText.FinishNoticeText);
        sample.Append(OnboardingText.SkipButtonText);
        sample.Append(OnboardingText.StepLabel(0));
        for (int i = 0; i < OnboardingText.Steps.Length; i++)
        {
            sample.Append(OnboardingText.Steps[i].Title);
            sample.Append(OnboardingText.Steps[i].Description);
        }

        // 失败码文案全部进字形样本：任意一条 toast 都不能缺字。
        foreach (CommandError error in Enum.GetValues<CommandError>())
        {
            sample.Append(CommandErrorText.Describe(CommandResult.Fail(error)));
            sample.Append(CommandErrorText.Describe(CommandResult.Fail(error, 7)));
        }

        for (int i = 0; i < sim.Content.Crops.Count; i++)
        {
            sample.Append(sim.Content.Crops[i].Name);
        }

        for (int i = 0; i < sim.Content.Customers.Count; i++)
        {
            sample.Append(sim.Content.Customers[i].Name);
        }

        for (int i = 0; i < sim.Content.Weathers.Count; i++)
        {
            sample.Append(sim.Content.Weathers[i].Name);
        }

        for (int i = 0; i < sim.Content.Skills.Count; i++)
        {
            sample.Append(sim.Content.Skills[i].Name);
            sample.Append(sim.Content.Skills[i].Description);
        }

        for (int i = 0; i < sim.Content.Licenses.Count; i++)
        {
            sample.Append(sim.Content.Licenses[i].Name);
            sample.Append(sim.Content.Licenses[i].Description);
        }

        for (int i = 0; i < sim.Content.Research.Count; i++)
        {
            sample.Append(sim.Content.Research[i].Name);
            sample.Append(sim.Content.Research[i].Description);
        }

        for (int i = 0; i < sim.Content.Places.Count; i++)
        {
            sample.Append(sim.Content.Places[i].Name);
            sample.Append(sim.Content.Places[i].Description);
            sample.Append(sim.Content.Places[i].TermExplain);
        }

        for (int i = 0; i < sim.Content.Investments.Count; i++)
        {
            sample.Append(sim.Content.Investments[i].Name);
            sample.Append(sim.Content.Investments[i].Description);
        }

        return sample.ToString();
    }

    private void CaptureScreenshotAndQuit()
    {
        // 截图内容守卫：非 story 演示绝不能被自动弹出的剧情弹窗盖住；
        // 天气浮层必须完整落在视口内（首帧开合走真实 UiMotion 时也不得被锚点撑爆）。
        if (_demoMode != "story" && _hud.StoryPanelOpen)
        {
            GD.PushError("[Funfun] 截图失败：--demo=" + _demoMode + " 被剧情弹窗遮挡");
            GetTree().Quit(1);
            return;
        }

        if (_demoMode == "weather")
        {
            Control weatherPanel = _hud.GetNode<Control>("WeatherOverlay/WeatherPanel");
            Rect2 rect = weatherPanel.GetGlobalRect();
            Vector2 viewport = GetViewport().GetVisibleRect().Size;
            if (rect.Position.X < -0.5f || rect.Position.Y < -0.5f
                || rect.End.X > viewport.X + 0.5f || rect.End.Y > viewport.Y + 0.5f)
            {
                GD.PushError("[Funfun] 截图失败：天气浮层越界 " + rect);
                GetTree().Quit(1);
                return;
            }
        }

        string? directory = Path.GetDirectoryName(_shotPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        Image? image = GetViewport().GetTexture().GetImage();
        if (image is null || image.GetWidth() == 0 || image.GetHeight() == 0)
        {
            GD.PushError("[Funfun] 截图失败：viewport 没有可用图像");
            GetTree().Quit(1);
            return;
        }

        Error error = image.SavePng(_shotPath);
        if (error != Error.Ok)
        {
            GD.PushError("[Funfun] 截图保存失败 " + _shotPath + "：" + error);
            GetTree().Quit(1);
            return;
        }

        GD.Print("[Funfun] 截图已保存：" + _shotPath + "（"
            + image.GetWidth() + "×" + image.GetHeight() + "）");
        GetTree().Quit(0);
    }

    private static bool HasUserArg(string arg)
    {
        foreach (string value in OS.GetCmdlineUserArgs())
        {
            if (value == arg)
            {
                return true;
            }
        }

        return false;
    }
}
