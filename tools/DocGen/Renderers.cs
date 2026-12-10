using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Funfun.Sim.DocGen;

/// <summary>把文档模型渲染成参考文档，以及可注入手写文档的索引块。</summary>
internal static class Renderers
{
    private const string TickDoc = "事件发生时的绝对 tick。";
    private const string SeqDoc = "事件的全局序号（从 1 起单调递增）。";

    private static readonly Regex RemarkLabels = new(
        @"(?m)^(成功|失败|注意|效果|前置|返回)：",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly (string Title, string[] Types)[] ApiGroups =
    [
        ("入口与门面", ["ISimulation", "ISimulationFactory", "NewGameOptions", "SimulationLoadResult", "TickAdvanceResult", "Snapshot", "SimApiVersion", "ModSystemFailure"]),
        ("命令、事件与系统顺序", ["ICommand", "ISimEvent", "CommandResult", "CommandError", "SystemIds"]),
        ("异常与读档错误", ["SimException", "WorldException", "ContentException", "SaveException", "SaveError"]),
        ("世界、组件与实体", ["IWorldView", "DynamicRow", "IComponent", "IKeyedComponent", "IPairKeyedComponent", "EntityId"]),
        ("时间与空间", ["ICalendar", "GameDate", "GridPoint"]),
        ("规则查询", ["IRules", "RuleUnits", "IPriceRules", "ICropRules", "IGrowthRules", "IFieldRules", "IWorkerRules", "IUnlockRules", "ISkillRules", "IInventoryRules", "IEconomyRules", "IRankingRules", "ITourRules", "IContestRules", "IProductionRules", "IMapRules", "SkillModifiers"]),
        ("内容加载", ["IContent", "IContentTable", "ContentLoadOptions", "ContentLoadResult", "ContentIssue", "ContentFingerprint"]),
    ];

    private static readonly (string File, string Title)[] CommandGroups =
    [
        ("FieldCommands.cs", "田地与作物"),
        ("WorkerCommands.cs", "工人"),
        ("ConstructionCommands.cs", "建筑、道路与土地"),
        ("ProductionCommands.cs", "加工、道具、畜牧、采集与车辆"),
        ("ProgressCommands.cs", "执照、研究、技能、图鉴与观光"),
        ("SocialCommands.cs", "委托、评鉴、交货与剧情"),
        ("SystemCommands.cs", "系统与调试"),
    ];

    private static readonly (string File, string Title)[] EventGroups =
    [
        ("TimeEvents.cs", "时间"),
        ("FieldEvents.cs", "天气与作物"),
        ("WorkerEvents.cs", "工人"),
        ("ConstructionEvents.cs", "建筑、道路与土地"),
        ("ProductionEvents.cs", "加工、道具、畜牧、采集与车辆"),
        ("ProgressEvents.cs", "执照、研究、技能、图鉴、角色与观光"),
        ("SocialEvents.cs", "委托、评鉴、交货与剧情"),
        ("WorldEvents.cs", "经济、排行、游客、日志与 mod"),
    ];

    private static readonly (string File, string Title)[] StateGroups =
    [
        ("CoreState.cs", "核心：时钟、钱包与格"),
        ("WorldState.cs", "世界：天气、月度事件与财务"),
        ("FieldState.cs", "田地与作物"),
        ("WorkerState.cs", "工人"),
        ("BuildingState.cs", "建筑"),
        ("InventoryState.cs", "仓库与道具"),
        ("ProductionState.cs", "加工、畜牧、采集与车辆"),
        ("ProgressState.cs", "执照、研究、土地、图鉴、技能、评鉴、委托、剧情、场所、观光、角色与投资"),
        ("SocialState.cs", "交货、游客、日志与延迟事件"),
        ("RankingState.cs", "排行榜"),
    ];

    private static readonly (string File, string Title)[] ContentGroups =
    [
        ("TimeDef.cs", "时间与日历"),
        ("ConstantsDef.cs", "全局常量"),
        ("TuningDef.cs", "调参常量"),
        ("MapDef.cs", "地图布局"),
        ("NewGameDef.cs", "新档配置"),
        ("TourismDef.cs", "观光参数"),
        ("SkillShopDef.cs", "技能商店"),
        ("CropDefs.cs", "作物与天气"),
        ("BuildingDefs.cs", "建筑、组合与配方"),
        ("WorkerDefs.cs", "工人、装备、道具与午饭"),
        ("ProductionDefs.cs", "畜牧、采集、土地与车辆"),
        ("ProgressDefs.cs", "执照、研究、委托、技能、图鉴、投资、场所、观光与角色"),
        ("SocialDefs.cs", "顾客、对手、评鉴、排行与害虫"),
        ("EventDefs.cs", "月度事件、剧情、延迟事件与日志"),
        ("ChipDefs.cs", "建筑模型与内置物件"),
        ("Mods.cs", "mod 清单与声明式扩展"),
        ("ContentFiles.cs", "内容文件名"),
    ];

    public static string RenderApi(Model model)
    {
        var md = new MarkdownBuilder();
        Header(md, "宿主 API 参考", model,
        [
            "这里是不带数据的契约类型：门面、结果、错误码、异常、世界视图、日历、规则查询与内容入口。",
            "命令见 [commands.md](commands.md)，事件见 [events.md](events.md)，状态组件见 [state.md](state.md)，内容表见 [content.md](content.md)。",
        ]);

        var byName = Of(model, Category.Api).ToDictionary(t => DocNames.Simple(t.Type), StringComparer.Ordinal);
        var listed = new HashSet<string>(StringComparer.Ordinal);

        md.Heading(2, "目录");
        var index = new List<IReadOnlyList<string>>();
        foreach ((string title, string[] names) in ApiGroups)
        {
            var present = new List<string>();
            foreach (string name in names)
            {
                if (byName.TryGetValue(name, out TypeDoc? type))
                {
                    present.Add("`" + type.Name + "`");
                    listed.Add(name);
                }
                else
                {
                    model.Warnings.Add("API 分组「" + title + "」里的 " + name + " 在契约里不存在");
                }
            }

            index.Add([title, string.Join("、", present)]);
        }

        md.Table(["分组", "类型"], index);

        foreach ((string title, string[] names) in ApiGroups)
        {
            md.Heading(2, title);
            foreach (string name in names)
            {
                if (byName.TryGetValue(name, out TypeDoc? type))
                {
                    RenderType(md, model, type, 3);
                }
            }
        }

        foreach (TypeDoc extra in byName.Values.Where(t => !listed.Contains(DocNames.Simple(t.Type))))
        {
            model.Warnings.Add("API 类型 " + extra.Name + " 没有归入任何文档分组");
        }

        return md.ToString();
    }

    public static string RenderCommands(Model model)
    {
        var md = new MarkdownBuilder();
        Header(md, "命令参考", model,
        [
            "每条命令是一个 `sealed record`，实现 `ICommand`：内容引用用字符串 id，实体引用用 `EntityId`。",
            "命令在调用时立即生效，不进 tick 队列；`ISimulation.Validate` 用同样的判定做预检但不改动世界。",
            "「失败码」列列出该命令可能返回的 `CommandError`，各码的含义见 [api.md](api.md#commanderror)。",
        ]);
        md.Heading(2, "索引");
        AppendCommandIndex(md, model, string.Empty);
        md.Heading(2, "详情");
        foreach (IGrouping<string, TypeDoc> group in Grouped(Of(model, Category.Commands), CommandGroups))
        {
            md.Heading(3, GroupTitle(CommandGroups, group.Key));
            foreach (TypeDoc type in group.OrderBy(t => t.SourceLine))
            {
                RenderType(md, model, type, 4);
            }
        }

        return md.ToString();
    }

    public static string RenderEvents(Model model)
    {
        var md = new MarkdownBuilder();
        Header(md, "事件参考", model,
        [
            "每个事件是一个只读结构体，实现 `ISimEvent`；上层用 `ISimulation.DrainEvents` 取走事件，用模式匹配取出具体类型。",
            "所有事件都带 `Tick`（事件发生时的绝对 tick）与 `Seq`（全局序号，从 1 起单调递增）；下表只列事件自己的字段。",
        ]);
        md.Heading(2, "索引");
        AppendEventIndex(md, model, string.Empty);
        md.Heading(2, "详情");
        foreach (IGrouping<string, TypeDoc> group in Grouped(Events(model), EventGroups))
        {
            md.Heading(3, GroupTitle(EventGroups, group.Key));
            foreach (TypeDoc type in group.OrderBy(t => t.SourceLine))
            {
                RenderEvent(md, model, type, 4);
            }
        }

        List<TypeDoc> enums = Of(model, Category.Events).Where(t => !t.IsEvent)
            .OrderBy(t => t.SourceFile, StringComparer.Ordinal)
            .ThenBy(t => t.SourceLine)
            .ToList();
        if (enums.Count > 0)
        {
            md.Heading(3, "事件字段用到的枚举与结构");
            foreach (TypeDoc type in enums)
            {
                RenderType(md, model, type, 4);
            }
        }

        return md.ToString();
    }

    public static string RenderState(Model model)
    {
        var md = new MarkdownBuilder();
        Header(md, "状态组件参考", model,
        [
            "组件是无状态的纯数据结构（`struct`），只描述实体的一个方面；实体是组件的组合。",
            "「键」列：带键组件给出 `Key` 的取值（世界据此维护「键 → 实体」索引）；「单例」表示全场景只有一个实体。",
        ]);
        md.Heading(2, "索引");
        AppendComponentIndex(md, model, string.Empty);
        md.Heading(2, "详情");
        foreach (IGrouping<string, TypeDoc> group in Grouped(Of(model, Category.State), StateGroups))
        {
            md.Heading(3, GroupTitle(StateGroups, group.Key));
            foreach (TypeDoc type in group.OrderBy(t => t.SourceLine))
            {
                RenderType(md, model, type, 4);
            }
        }

        return md.ToString();
    }

    public static string RenderContent(Model model)
    {
        var md = new MarkdownBuilder();
        Header(md, "内容表参考", model,
        [
            "每张表一个 JSON 文件：表文件顶层是数组，单例文件顶层是对象；文件名见 `ContentFiles`。",
            "JSON 键名 = 属性名的 snake_case（`RarityWeightBp` → `rarity_weight_bp`）；封闭集合用枚举，JSON 里写字符串（见各枚举的「JSON 名」）。",
            "「默认值」列是 JSON 省略该键时取到的值；位置记录里没有默认值的键标「必填」。",
        ]);
        md.Heading(2, "文件一览");
        AppendContentFiles(md, model, string.Empty);
        md.Heading(2, "详情");
        foreach (IGrouping<string, TypeDoc> group in Grouped(Of(model, Category.Content), ContentGroups))
        {
            md.Heading(3, GroupTitle(ContentGroups, group.Key));
            if (group.Key == "Mods.cs")
            {
                md.Paragraph("mod 清单与声明式扩展的 JSON 形状以 `docs/06-数据格式.md` 的「mod」一节为准（例如 `features[].id` 对应 `ModFeatureInfo.FeatureId`，`blueprints[].components` 是嵌套对象）。下表的「JSON 键」是属性名的 snake_case；标「不在 JSON 里」的成员由加载器填入。");
            }

            foreach (TypeDoc type in group.OrderBy(t => t.SourceLine))
            {
                RenderType(md, model, type, 4);
            }
        }

        return md.ToString();
    }

    public static string Counts(Model model)
    {
        int commands = model.Types.Count(t => t.Category == Category.Commands);
        int events = model.Types.Count(t => t.Category == Category.Events && t.IsEvent);
        int eventEnums = model.Types.Count(t => t.Category == Category.Events && !t.IsEvent);
        int components = model.Types.Count(t => t.Category == Category.State && t.Kind != TypeKind.Enum);
        int enums = model.Types.Count(t => t.Category == Category.State && t.Kind == TypeKind.Enum);
        int content = model.Types.Count(t => t.Category == Category.Content);
        int rules = model.Types.Count(t => t.Namespace == "Funfun.Sim.Rules" && t.Kind == TypeKind.Interface);
        return "契约版本 " + model.Version + "：命令 " + commands + " 条、事件 " + events + " 个（另有事件字段辅助类型 "
            + eventEnums + " 个）、状态组件 " + components + " 个（另有枚举 " + enums + " 个）、内容定义 " + content
            + " 个、规则查询接口 " + rules + " 个。";
    }

    public static string CommandsIndex(Model model)
    {
        var md = new MarkdownBuilder();
        AppendCommandIndex(md, model, "reference/commands.md");
        return md.ToString();
    }

    public static string EventsIndex(Model model)
    {
        var md = new MarkdownBuilder();
        AppendEventIndex(md, model, "reference/events.md");
        return md.ToString();
    }

    public static string ComponentsIndex(Model model)
    {
        var md = new MarkdownBuilder();
        AppendComponentIndex(md, model, "reference/state.md");
        return md.ToString();
    }

    public static string ContentFilesTable(Model model)
    {
        var md = new MarkdownBuilder();
        AppendContentFiles(md, model, "reference/content.md");
        return md.ToString();
    }

    private static IEnumerable<TypeDoc> Of(Model model, Category category) =>
        model.Types.Where(t => t.Category == category);

    private static IEnumerable<TypeDoc> Events(Model model) =>
        Of(model, Category.Events).Where(t => t.IsEvent);

    private static void Header(MarkdownBuilder md, string title, Model model, IReadOnlyList<string> notes)
    {
        md.Line("# " + title);
        md.Blank();
        md.Line("> 本文件由 `tools/DocGen` 根据 `src/Funfun.Sim.Abstractions` 的源码与 XML 注释自动生成，请勿手改。");
        md.Line("> 重新生成：`dotnet run --project tools/DocGen`；校验是否过期：`dotnet run --project tools/DocGen -- --check`。");
        md.Line("> 契约版本：" + model.Version + "。");
        foreach (string note in notes)
        {
            md.Line("> " + note);
        }
    }

    private static IEnumerable<IGrouping<string, TypeDoc>> Grouped(IEnumerable<TypeDoc> types, (string File, string Title)[] groups)
    {
        var byFile = types.GroupBy(t => t.SourceFile, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g, StringComparer.Ordinal);
        foreach ((string file, string _) in groups)
        {
            if (byFile.Remove(file, out IGrouping<string, TypeDoc>? group))
            {
                yield return group;
            }
        }

        foreach (IGrouping<string, TypeDoc> group in byFile.Values.OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            yield return group;
        }
    }

    private static string GroupTitle((string File, string Title)[] groups, string file)
    {
        foreach ((string candidate, string title) in groups)
        {
            if (candidate == file)
            {
                return title;
            }
        }

        return file;
    }

    private static string Remark(string text) => RemarkLabels.Replace(text, "**$1**：");

    private static void RenderType(MarkdownBuilder md, Model model, TypeDoc type, int level)
    {
        md.Heading(level, "`" + type.Name + "`");
        if (model.ContentFileOfType.TryGetValue(type.FullName, out string? file))
        {
            md.Paragraph("文件：`" + file + "`");
        }

        if (type.Kind != TypeKind.Enum)
        {
            md.Code(type.Declaration);
        }

        md.Paragraph(model.Xml.Summary(type.DocKey));
        md.Paragraph(Remark(model.Xml.Remarks(type.DocKey)));

        if (type.Kind == TypeKind.Enum)
        {
            RenderEnum(md, model, type);
        }
        else
        {
            RenderMembers(md, model, type);
        }
    }

    private static void RenderEnum(MarkdownBuilder md, Model model, TypeDoc type)
    {
        if (type.Category == Category.Content)
        {
            md.Paragraph(type.JsonEnum ? "JSON 表示：字符串（见「JSON 名」列）。" : "JSON 表示：整数（见「值」列）。");
        }

        bool jsonNames = type.EnumMembers.Any(m => m.JsonName is not null);
        var rows = new List<IReadOnlyList<string>>();
        foreach (EnumMemberDoc member in type.EnumMembers)
        {
            var cells = new List<string> { "`" + member.Name + "`", member.Value.ToString(CultureInfo.InvariantCulture) };
            if (jsonNames)
            {
                cells.Add(member.JsonName is null ? "—" : "`" + member.JsonName + "`");
            }

            cells.Add(model.Xml.Summary(member.DocKey));
            rows.Add(cells);
        }

        md.Table(jsonNames ? ["成员", "值", "JSON 名", "说明"] : ["成员", "值", "说明"], rows);
    }

    private static void RenderMembers(MarkdownBuilder md, Model model, TypeDoc type)
    {
        if (type.Members.Count == 0)
        {
            return;
        }

        var rows = new List<IReadOnlyList<string>>();
        if (type.Positional)
        {
            foreach (MemberDoc member in type.Members)
            {
                string doc = model.Xml.Param(type.DocKey, member.ParamName ?? member.Name);
                if (type.Category == Category.Content)
                {
                    string key = member.JsonKey is null ? "—（不在 JSON 里）" : "`" + member.JsonKey + "`";
                    rows.Add([key, "`" + member.TypeName + "`", member.DefaultValue ?? "必填", doc]);
                }
                else
                {
                    rows.Add(["`" + member.Name + "`", "`" + member.TypeName + "`", doc]);
                }
            }

            md.Table(
                type.Category == Category.Content ? ["JSON 键", "类型", "默认值", "说明"]
                    : type.Category == Category.Commands ? ["参数", "类型", "说明"]
                    : ["字段", "类型", "说明"],
                rows);
            return;
        }

        if (type.Kind == TypeKind.StaticClass)
        {
            var others = new List<IReadOnlyList<string>>();
            foreach (MemberDoc member in type.Members)
            {
                if (member.IsConst)
                {
                    rows.Add(["`" + member.Name + "`", "`" + (member.ConstValue ?? string.Empty) + "`", model.Xml.Summary(member.DocKey)]);
                }
                else
                {
                    others.Add(["`" + member.Signature + "`", ApiDoc(model, member)]);
                }
            }

            md.Table(["常量", "值", "说明"], rows);
            md.Table(["成员", "说明"], others);
            return;
        }

        foreach (MemberDoc member in type.Members)
        {
            switch (type.Category)
            {
                case Category.Content:
                    string key = member.JsonKey is null ? "—（不在 JSON 里）" : "`" + member.JsonKey + "`";
                    rows.Add([key, "`" + member.TypeName + "`", member.DefaultValue ?? "—", model.Xml.Summary(member.DocKey)]);
                    break;
                case Category.State:
                    rows.Add(["`" + member.Name + "`", "`" + member.TypeName + "`", StateDoc(model, member)]);
                    break;
                default:
                    rows.Add(["`" + member.Signature + "`", ApiDoc(model, member)]);
                    break;
            }
        }

        md.Table(
            type.Category == Category.Content ? ["JSON 键", "类型", "默认值", "说明"]
                : type.Category == Category.State ? ["字段", "类型", "说明"]
                : ["成员", "说明"],
            rows);
    }

    private static string StateDoc(Model model, MemberDoc member)
    {
        string doc = model.Xml.Summary(member.DocKey);
        if (doc.Length > 0)
        {
            return doc;
        }

        return member.Name switch
        {
            "Key" => "组件的键（见 `IKeyedComponent`）。",
            "KeyA" => "第一键（见 `IPairKeyedComponent`）。",
            "KeyB" => "第二键（见 `IPairKeyedComponent`）。",
            _ => string.Empty,
        };
    }

    private static string ApiDoc(Model model, MemberDoc member)
    {
        XElement? entry = model.Xml.Find(member.DocKey);
        if (entry is null)
        {
            return string.Empty;
        }

        var parts = new List<string>();
        string summary = model.Xml.Block(entry.Element("summary"));
        if (summary.Length > 0)
        {
            parts.Add(summary);
        }

        foreach (XElement parameter in entry.Elements("param"))
        {
            parts.Add("参数 `" + parameter.Attribute("name")?.Value + "`：" + model.Xml.Block(parameter));
        }

        foreach (XElement parameter in entry.Elements("typeparam"))
        {
            parts.Add("类型参数 `" + parameter.Attribute("name")?.Value + "`：" + model.Xml.Block(parameter));
        }

        string returns = model.Xml.Block(entry.Element("returns"));
        if (returns.Length > 0)
        {
            parts.Add("返回：" + returns);
        }

        foreach (XElement exception in entry.Elements("exception"))
        {
            parts.Add("异常 `" + XmlDoc.ShortCref(exception.Attribute("cref")?.Value) + "`：" + model.Xml.Block(exception));
        }

        return string.Join("<br>", parts);
    }

    /// <summary>指向某个类型详情的小节链接；<paramref name="linkBase"/> 为空表示链接在本文件内。</summary>
    private static string Link(string name, string linkBase) =>
        "[`" + name + "`](" + linkBase + "#" + Anchors.Of(name) + ")";

    private static void AppendCommandIndex(MarkdownBuilder md, Model model, string linkBase)
    {
        foreach (IGrouping<string, TypeDoc> group in Grouped(Of(model, Category.Commands), CommandGroups))
        {
            md.Paragraph("**" + GroupTitle(CommandGroups, group.Key) + "**");

            var rows = new List<IReadOnlyList<string>>();
            foreach (TypeDoc type in group.OrderBy(t => t.SourceLine))
            {
                var codes = new List<string>();
                foreach (string code in FailureCodes(model, type))
                {
                    codes.Add("`" + code + "`");
                }

                rows.Add([
                    Link(type.Name, linkBase),
                    model.Xml.Summary(type.DocKey),
                    codes.Count == 0 ? "—" : string.Join("、", codes),
                ]);
            }

            md.Table(["命令", "作用", "失败码"], rows);
        }
    }

    private static IReadOnlyList<string> FailureCodes(Model model, TypeDoc type)
    {
        const string prefix = "F:Funfun.Sim.CommandError.";
        var codes = new List<string>();
        foreach (string cref in model.Xml.Crefs(type.DocKey, "remarks"))
        {
            if (cref.StartsWith(prefix, StringComparison.Ordinal))
            {
                string code = cref.Substring(prefix.Length);
                if (!codes.Contains(code, StringComparer.Ordinal))
                {
                    codes.Add(code);
                }
            }
        }

        return codes;
    }

    private static void AppendEventIndex(MarkdownBuilder md, Model model, string linkBase)
    {
        foreach (IGrouping<string, TypeDoc> group in Grouped(Events(model), EventGroups))
        {
            md.Paragraph("**" + GroupTitle(EventGroups, group.Key) + "**");

            var rows = new List<IReadOnlyList<string>>();
            foreach (TypeDoc type in group.OrderBy(t => t.SourceLine))
            {
                var fields = new List<string>();
                foreach (MemberDoc member in type.Members)
                {
                    if (member.Name is not ("Tick" or "Seq"))
                    {
                        fields.Add("`" + member.Name + "`");
                    }
                }

                rows.Add([Link(type.Name, linkBase), model.Xml.Summary(type.DocKey), string.Join("、", fields)]);
            }

            md.Table(["事件", "何时发布", "字段"], rows);
        }
    }

    private static void RenderEvent(MarkdownBuilder md, Model model, TypeDoc type, int level)
    {
        md.Heading(level, "`" + type.Name + "`");
        md.Code(type.Declaration);
        md.Paragraph(model.Xml.Summary(type.DocKey));
        md.Paragraph(Remark(model.Xml.Remarks(type.DocKey)));

        var rows = new List<IReadOnlyList<string>>();
        foreach (MemberDoc member in type.Members)
        {
            string doc = model.Xml.Param(type.DocKey, member.ParamName ?? member.Name);
            if ((member.Name == "Tick" && doc == TickDoc) || (member.Name == "Seq" && doc == SeqDoc))
            {
                continue;
            }

            if (member.Name is "Tick" or "Seq")
            {
                model.Warnings.Add("事件 " + type.Name + " 的 " + member.Name + " 说明与统一说明不一致，已单独列出");
            }

            rows.Add(["`" + member.Name + "`", "`" + member.TypeName + "`", doc]);
        }

        md.Table(["字段", "类型", "说明"], rows);
    }

    private static void AppendComponentIndex(MarkdownBuilder md, Model model, string linkBase)
    {
        var components = new List<IReadOnlyList<string>>();
        var enums = new List<IReadOnlyList<string>>();
        foreach (TypeDoc type in Of(model, Category.State).OrderBy(t => t.Name, StringComparer.Ordinal))
        {
            if (type.Kind == TypeKind.Enum)
            {
                enums.Add(["`" + type.Name + "`", model.Xml.Summary(type.DocKey)]);
                continue;
            }

            string summary = model.Xml.Summary(type.DocKey);
            string key = type.KeyExpression is { } expression
                ? "`" + expression + "`"
                : summary.Contains("（单例）", StringComparison.Ordinal) ? "单例" : "—";
            components.Add([Link(type.Name, linkBase), key, summary]);
        }

        md.Table(["组件", "键", "说明"], components);
        md.Table(["枚举", "说明"], enums);
    }

    private static void AppendContentFiles(MarkdownBuilder md, Model model, string linkBase)
    {
        var rows = new List<IReadOnlyList<string>>();
        foreach (ContentFileRow row in model.ContentFiles)
        {
            bool inContent = model.Types.Any(t => t.FullName == row.RowTypeFullName && t.Category == Category.Content);
            string rowType = inContent ? Link(row.RowType, linkBase) : "`" + row.RowType + "`";
            rows.Add(["`" + row.File + "`", "`" + row.Member + "`", rowType, model.Xml.Summary(row.DocKey)]);
        }

        md.Table(["文件", "内容表", "行类型", "说明"], rows);
    }
}
