# 02 `.editorconfig` 草案

> 状态：**已落地（观察档 v0.2）**。仓库根已有 `.editorconfig`；实测数字见 `03` §14。
> 位置：仓库根目录 `游戏制作漫漫长路/.editorconfig`（路径 glob 相对该文件，因此都带 `Utopia/` 前缀）。
> 级别约定：`error` 阻断构建 / `warning` 新代码必须清零 / `suggestion` 仅 IDE 提示 / `none` 明确关闭。

---

## 1. 现状核查（2026-11-08）

| 项 | 守则 §3 要求 | 仓库实际 |
|---|---|---|
| `.editorconfig` | 根目录，管缩进/换行/命名 | **已落地（观察档）** |
| `TreatWarningsAsErrors` | 全项目 true | **已落地（2026-11-10）**：`Utopia/Directory.Build.props` 对全部 9 个工程统一 `true`，`src/` 无豁免（原「四个 csproj 都没有」为 2026-11-08 当时的记录） |
| `AnalysisLevel` | latest | **已落地（2026-11-10）**：`Utopia/Directory.Build.props` 统一 `latest`（原「未设置，用 SDK 默认」为当时记录） |
| 分析器 | `SimCore.Analyzers` SIM0001–0004 | 已存在，仅作用于 `src/SimCore` |
| `Nullable` | — | 四个 csproj 均已 `enable` |
| `ImplicitUsings` | — | 均已 `disable` |

结论：这份配置补的是"风格与 CA 规则"，不动已有的 SIM0001–0004。两者互补：SIM 管**本仓库的确定性/分层**，CA/IDE 管**通用 C# 正确性与风格**。

---

## 2. 完整配置

下面是仓库根 `.editorconfig` 的完整内容（已落地）。**不改任何 csproj 时，它只改变构建输出里的警告数量，不会让构建失败**（观察档把 error 级规则降成了 warning）。

```ini
# ============================================================
# Utopia 代码风格与静态规则（v0.2 观察档，2026-11-08）
# 位置：仓库根目录。glob 相对本文件，故带 Utopia/ 前缀。
# 配套：文档/代码评审/02-editorconfig草案.md、03-CA规则清单.md
# ============================================================
root = true

# ---------------- 全局 ----------------
[*]
charset = utf-8
insert_final_newline = true
trim_trailing_whitespace = true
indent_style = space
indent_size = 4
# 不设 end_of_line：仓库无 .gitattributes 且 core.autocrlf=true，
# 强制统一换行会把整文件差异混进 diff（见 AGENTS_WINDOWS.md「环境」）。

[*.gd]
indent_style = tab
indent_size = 4

[*.{json,yml,yaml,md}]
indent_size = 2

[*.{csproj,props,targets,sln}]
indent_size = 2

# ---------------- C# 文件布局 ----------------
[*.cs]
# 括号与换行：与现存代码一致（Allman）
csharp_new_line_before_open_brace = all
csharp_new_line_before_else = true
csharp_new_line_before_catch = true
csharp_new_line_before_finally = true
csharp_new_line_before_members_in_object_initializers = true
csharp_new_line_before_members_in_anonymous_types = true
csharp_new_line_between_query_expression_clauses = true
csharp_indent_case_contents = true
csharp_indent_switch_labels = true
csharp_indent_labels = one_less_than_current

# 空格
csharp_space_after_cast = false
csharp_space_after_keywords_in_control_flow_statements = true
csharp_space_between_method_declaration_parameter_list_parentheses = false
csharp_space_between_method_call_parameter_list_parentheses = false
csharp_space_between_parentheses = false
csharp_space_before_colon_in_inheritance_clause = true
csharp_space_after_colon_in_inheritance_clause = true
csharp_space_around_binary_operators = before_and_after
csharp_space_after_comma = true
csharp_space_before_comma = false
csharp_space_after_dot = false
csharp_space_before_dot = false
csharp_space_after_semicolon_in_for_statement = true
csharp_space_before_semicolon_in_for_statement = false
csharp_space_around_declaration_statements = false
csharp_space_before_open_square_brackets = false
csharp_space_between_empty_square_brackets = false

# 语句级风格
csharp_prefer_braces = true:warning                      # A141 大括号不省略
csharp_prefer_simple_using_statement = true:suggestion    # A52 using 声明
csharp_style_namespace_declarations = file_scoped:suggestion  # 存量是 block，只提示新文件
csharp_style_var_for_built_in_types = false:suggestion
csharp_style_var_when_type_is_apparent = true:suggestion
csharp_style_var_elsewhere = false:suggestion
csharp_style_expression_bodied_methods = when_on_single_line:suggestion
csharp_style_expression_bodied_properties = true:suggestion
csharp_style_expression_bodied_accessors = true:suggestion
csharp_style_expression_bodied_constructors = false:suggestion
csharp_style_conditional_delegate_call = true:suggestion  # B25 ?.Invoke
csharp_style_deconstructed_variable_declaration = true:suggestion
csharp_style_inlined_variable_declaration = true:suggestion
csharp_style_pattern_matching_over_is_with_cast_check = true:suggestion   # A3
csharp_style_pattern_matching_over_as_with_null_check = true:suggestion   # A3
csharp_style_prefer_null_check_over_type_check = true:suggestion
csharp_style_throw_expression = true:suggestion
csharp_style_unused_value_assignment_preference = discard_variable:suggestion
csharp_style_unused_value_expression_statement_preference = discard_variable:suggestion
csharp_style_implicit_object_creation_when_type_is_apparent = true:suggestion
csharp_style_prefer_method_group_conversion = true:suggestion

# 通用 C# 习惯
dotnet_style_qualification_for_field = false:suggestion
dotnet_style_qualification_for_property = false:suggestion
dotnet_style_qualification_for_method = false:suggestion
dotnet_style_qualification_for_event = false:suggestion
dotnet_style_predefined_type_for_locals_parameters_members = true:suggestion
dotnet_style_predefined_type_for_member_access = true:suggestion
dotnet_style_require_accessibility_modifiers = for_non_interface_members:suggestion
dotnet_style_readonly_field = true:warning                # A6/B2 默认 readonly
dotnet_style_object_initializer = true:suggestion         # A19
dotnet_style_collection_initializer = true:suggestion     # A19
dotnet_style_null_propagation = true:suggestion
dotnet_style_coalesce_expression = true:suggestion
dotnet_style_prefer_is_null_check_over_reference_equality_method = true:suggestion
dotnet_style_explicit_tuple_names = true:suggestion
dotnet_style_prefer_inferred_tuple_names = true:suggestion
dotnet_style_prefer_inferred_anonymous_type_member_names = true:suggestion
dotnet_style_prefer_compound_assignment = true:suggestion
dotnet_style_prefer_simplified_interpolation = true:suggestion
dotnet_style_prefer_simplified_boolean_expressions = true:suggestion
dotnet_style_prefer_conditional_expression_over_assignment = false:suggestion
dotnet_style_prefer_conditional_expression_over_return = false:suggestion
dotnet_style_operator_placement_when_wrapping = beginning_of_line

# ---------------- 命名 ----------------
# 全部 suggestion：存量里 _camelCase / PascalCase / 无前缀三种写法并存。
dotnet_naming_rule.private_instance_fields.severity = suggestion
dotnet_naming_rule.private_instance_fields.symbols = private_instance_fields
dotnet_naming_rule.private_instance_fields.style = underscore_camel
dotnet_naming_symbols.private_instance_fields.applicable_kinds = field
dotnet_naming_symbols.private_instance_fields.applicable_accessibilities = private, protected, private_protected
dotnet_naming_style.underscore_camel.required_prefix = _
dotnet_naming_style.underscore_camel.capitalization = camel_case

# 放在实例字段之后：静态字段优先匹配这条
dotnet_naming_rule.static_fields.severity = suggestion
dotnet_naming_rule.static_fields.symbols = static_fields
dotnet_naming_rule.static_fields.style = pascal
dotnet_naming_symbols.static_fields.applicable_kinds = field
dotnet_naming_symbols.static_fields.required_modifiers = static
dotnet_naming_style.pascal.capitalization = pascal_case

dotnet_naming_rule.constants.severity = suggestion
dotnet_naming_rule.constants.symbols = constants
dotnet_naming_rule.constants.style = pascal
dotnet_naming_symbols.constants.applicable_kinds = field
dotnet_naming_symbols.constants.required_modifiers = const

dotnet_naming_rule.interfaces.severity = suggestion
dotnet_naming_rule.interfaces.symbols = interfaces
dotnet_naming_rule.interfaces.style = interface_style
dotnet_naming_symbols.interfaces.applicable_kinds = interface
dotnet_naming_style.interface_style.required_prefix = I
dotnet_naming_style.interface_style.capitalization = pascal_case

dotnet_naming_rule.type_parameters.severity = suggestion
dotnet_naming_rule.type_parameters.symbols = type_parameters
dotnet_naming_rule.type_parameters.style = t_prefix
dotnet_naming_symbols.type_parameters.applicable_kinds = type_parameter
dotnet_naming_style.t_prefix.required_prefix = T
dotnet_naming_style.t_prefix.capitalization = pascal_case

# ---------------- 分析器总开关 ----------------
# 先按类别定基调，再用逐条规则覆盖。这样 SDK 升级新增的规则不会突然刷屏。
dotnet_analyzer_diagnostic.category-Style.severity = suggestion
dotnet_analyzer_diagnostic.category-Performance.severity = suggestion
dotnet_analyzer_diagnostic.category-Usage.severity = suggestion
dotnet_analyzer_diagnostic.category-Design.severity = suggestion
dotnet_analyzer_diagnostic.category-Maintainability.severity = suggestion
dotnet_analyzer_diagnostic.category-Naming.severity = none
dotnet_analyzer_diagnostic.category-Documentation.severity = none
dotnet_analyzer_diagnostic.category-Reliability.severity = warning
dotnet_analyzer_diagnostic.category-Security.severity = warning
dotnet_analyzer_diagnostic.category-Globalization.severity = warning
dotnet_analyzer_diagnostic.category-Interoperability.severity = warning

# ---- 观察档：error 级规则先降为 warning，避免首次测量中断构建 ----
# 测量完成后按 §5 决定是否恢复 error（现状：6 条命中 0，可直接恢复）。
dotnet_diagnostic.CA2214.severity = warning   # A95  构造中调用虚成员
dotnet_diagnostic.CA2200.severity = warning   # A62  throw ex 丢堆栈
dotnet_diagnostic.CA1069.severity = warning   # A8   枚举值重复
dotnet_diagnostic.CA5350.severity = warning   # A114 弱加密算法
dotnet_diagnostic.CA5351.severity = warning   # A114 已破加密算法
dotnet_diagnostic.CA5394.severity = warning   # A71  不安全随机源

# ---- warning：新代码必须清零 ----
dotnet_diagnostic.CA1001.severity = warning # A51  持有可释放字段却不可释放
dotnet_diagnostic.CA1031.severity = suggestion # A63  捕获通用异常（边界处兜底属常态；见 03 §14）
dotnet_diagnostic.CA1032.severity = warning # A68  异常缺标准构造
dotnet_diagnostic.CA1044.severity = warning # A91  只写属性
dotnet_diagnostic.CA1047.severity = warning # A108 密封类型里的 protected 成员
dotnet_diagnostic.CA1050.severity = warning # A122 类型不在命名空间
dotnet_diagnostic.CA1062.severity = suggestion # A59/B15 边界参数校验；Bridge 目录升 warning
dotnet_diagnostic.CA1063.severity = warning # A46  IDisposable 实现不标准
dotnet_diagnostic.CA1064.severity = warning # A68  异常类型不可见
dotnet_diagnostic.CA1065.severity = warning # A59  在意外位置抛异常
dotnet_diagnostic.CA1067.severity = warning # A12/B6 实现 IEquatable 未重写 Equals
dotnet_diagnostic.CA1068.severity = warning # A98  CancellationToken 不在最后
dotnet_diagnostic.CA1305.severity = warning # A4/A13 格式化未指定 IFormatProvider
dotnet_diagnostic.CA1307.severity = warning # A1   字符串比较未指定比较方式
dotnet_diagnostic.CA1309.severity = warning # A1   应使用序数比较
dotnet_diagnostic.CA1310.severity = warning # A1   正确性要求序数比较
dotnet_diagnostic.CA1401.severity = warning # B48  P/Invoke 不应公开
dotnet_diagnostic.CA1508.severity = warning # A152 死分支
dotnet_diagnostic.CA1815.severity = suggestion # B6   值类型未重写相等（DTO/SoA 结构体误报 496 条，见 03 §14）
dotnet_diagnostic.CA1816.severity = warning # A49  SuppressFinalize 用法
dotnet_diagnostic.CA1819.severity = warning # A92  属性返回数组
dotnet_diagnostic.CA2000.severity = warning # A52  未及时释放
dotnet_diagnostic.CA2011.severity = warning # —    无限递归
dotnet_diagnostic.CA2012.severity = warning # —    ValueTask 用法
dotnet_diagnostic.CA2013.severity = warning # B6   ReferenceEquals 用于值类型
dotnet_diagnostic.CA2014.severity = warning # —    循环内 stackalloc
dotnet_diagnostic.CA2016.severity = warning # A77  未透传取消令牌
dotnet_diagnostic.CA2100.severity = warning # A113 SQL 拼接
dotnet_diagnostic.CA2101.severity = warning # B48  P/Invoke 字符串封送
dotnet_diagnostic.CA2211.severity = warning # A100 可见可变静态字段
dotnet_diagnostic.CA2213.severity = warning # A51  可释放字段未释放
dotnet_diagnostic.CA2215.severity = warning # A49  Dispose 未调基类
dotnet_diagnostic.CA2227.severity = warning # A25  集合属性可写
dotnet_diagnostic.CA2241.severity = warning # A1   格式参数个数不符
dotnet_diagnostic.CA2242.severity = warning # —    NaN 比较写错
dotnet_diagnostic.CA2245.severity = warning # —    属性自赋值
dotnet_diagnostic.CA3001.severity = warning # A113 SQL 注入（污点分析）

# ---- suggestion：值得改但不阻断 ----
dotnet_diagnostic.CA1002.severity = suggestion  # A96  暴露 List<T>
dotnet_diagnostic.CA1003.severity = suggestion  # A41  用泛型 EventHandler
dotnet_diagnostic.CA1008.severity = suggestion  # A7   枚举缺 0 值
dotnet_diagnostic.CA1019.severity = suggestion  # A41  特性参数无访问器
dotnet_diagnostic.CA1024.severity = suggestion  # A100 该用属性
dotnet_diagnostic.CA1027.severity = suggestion  # A8   Flags 枚举
dotnet_diagnostic.CA1040.severity = suggestion  # A102 空接口
dotnet_diagnostic.CA1043.severity = suggestion  # A25  索引器参数类型
dotnet_diagnostic.CA1052.severity = suggestion  # A107 静态类
dotnet_diagnostic.CA1060.severity = suggestion  # B48  P/Invoke 归入 NativeMethods
dotnet_diagnostic.CA1507.severity = suggestion  # A153 用 nameof
dotnet_diagnostic.CA1708.severity = suggestion  # A131 标识符仅大小写不同
dotnet_diagnostic.CA1710.severity = suggestion  # A128 后缀规范
dotnet_diagnostic.CA1716.severity = suggestion  # A122 避免关键字
dotnet_diagnostic.CA1720.severity = suggestion  # A134 标识符含类型名
dotnet_diagnostic.CA1724.severity = suggestion  # A122 类型名与命名空间同名
dotnet_diagnostic.CA1814.severity = suggestion  # A16  交错数组优于多维
dotnet_diagnostic.CA1822.severity = suggestion  # A100 可标记 static
dotnet_diagnostic.CA1823.severity = suggestion  # A146 未使用私有字段
dotnet_diagnostic.CA1825.severity = suggestion  # B16  零长数组分配
dotnet_diagnostic.CA1846.severity = suggestion  # B16  Substring 改 AsSpan
dotnet_diagnostic.CA1847.severity = suggestion  # A1   Contains(char)
dotnet_diagnostic.CA1852.severity = suggestion  # A108 密封内部类型
dotnet_diagnostic.CA1859.severity = suggestion  # A96  用具体类型
dotnet_diagnostic.CA1861.severity = suggestion  # A1   常量数组作实参
dotnet_diagnostic.CA1860.severity = suggestion  # A31  Any() 改 Count > 0（热点）
dotnet_diagnostic.CA2225.severity = suggestion  # B49  运算符需同名方法
dotnet_diagnostic.CA2008.severity = suggestion  # A80  未指定 TaskScheduler
dotnet_diagnostic.CA2009.severity = suggestion  # —    不可变集合上再转

# ---- IDE：代码风格（需 EnforceCodeStyleInBuild 才会进构建）----
dotnet_diagnostic.IDE0005.severity = warning    # 多余 using
dotnet_diagnostic.IDE0011.severity = warning    # A141 大括号
dotnet_diagnostic.IDE0044.severity = warning    # A6   可 readonly 字段
dotnet_diagnostic.IDE0051.severity = warning    # A146 未使用私有成员（守则 §3）
dotnet_diagnostic.IDE0052.severity = warning    # A146 未读取私有成员
dotnet_diagnostic.IDE0022.severity = suggestion
dotnet_diagnostic.IDE0032.severity = suggestion
dotnet_diagnostic.IDE0055.severity = suggestion # 格式
dotnet_diagnostic.IDE0058.severity = suggestion # 表达式值未使用
dotnet_diagnostic.IDE0060.severity = suggestion # 未使用参数
dotnet_diagnostic.IDE0074.severity = suggestion
dotnet_diagnostic.IDE0075.severity = suggestion
dotnet_diagnostic.IDE0090.severity = suggestion
dotnet_diagnostic.IDE0130.severity = suggestion # 命名空间与目录
dotnet_diagnostic.IDE1006.severity = suggestion # 命名规则
dotnet_diagnostic.IDE0300.severity = suggestion # 集合表达式
dotnet_diagnostic.IDE0301.severity = suggestion

# ---- 明确关闭（理由见 03-CA规则清单.md §10）----
dotnet_diagnostic.CA1051.severity = none   # 可见实例字段（SimSnapshot SoA 例外）
dotnet_diagnostic.CA1303.severity = none   # 字面量本地化
dotnet_diagnostic.CA1308.severity = none   # 强制大写
dotnet_diagnostic.CA1707.severity = none   # 下划线（中文测试名）
dotnet_diagnostic.CA1801.severity = none   # 未使用参数（接口/回调实现）
dotnet_diagnostic.CA1812.severity = none   # 未实例化内部类（反射/Godot）
dotnet_diagnostic.CA2007.severity = none   # ConfigureAwait（会破坏 Godot 主线程亲和）
dotnet_diagnostic.CA2254.severity = none   # 日志模板（无 ILogger）
dotnet_diagnostic.CA1848.severity = none   # LoggerMessage（无 ILogger）
dotnet_diagnostic.IDE0161.severity = none  # 文件作用域命名空间（存量 block 风格）
dotnet_diagnostic.IDE0290.severity = none  # 主构造函数

# ---------------- 按项目/目录收紧 ----------------
[Utopia/src/SimCore/**.cs]
# 确定性：任何隐式文化/区域差异都是哈希漂移来源
# 观察档先 warning；恢复 error 的条件见 03 §14（当前命中 0，可安全恢复）
dotnet_diagnostic.CA1305.severity = warning
dotnet_diagnostic.CA1307.severity = warning
dotnet_diagnostic.CA1309.severity = warning
dotnet_diagnostic.CA1310.severity = warning
dotnet_diagnostic.CA5394.severity = warning
# 30Hz 模拟循环：性能规则升级
dotnet_diagnostic.CA1822.severity = warning
dotnet_diagnostic.CA1846.severity = warning
dotnet_diagnostic.CA1847.severity = warning
dotnet_diagnostic.CA1861.severity = warning
dotnet_diagnostic.CA1825.severity = warning

[Utopia/src/GameCore/**.cs]
dotnet_diagnostic.CA1822.severity = warning
dotnet_diagnostic.CA1859.severity = warning

[Utopia/src/Bridge/**.cs]
# 桥是外部边界：参数校验、集合属性、可见字段都要严
dotnet_diagnostic.CA1062.severity = warning
dotnet_diagnostic.CA2227.severity = warning
dotnet_diagnostic.CA1051.severity = warning
dotnet_diagnostic.CA2000.severity = warning
# Godot Node 生命周期走 _ExitTree，不走 Dispose；CA2213 在此必然误报（实测 SimHost._sdf）
dotnet_diagnostic.CA2213.severity = none

[Utopia/tests/**.cs]
# 测试不是产品代码：中文方法名带下划线、构造辅助对象不释放、断言用字符串重载都是常态
dotnet_diagnostic.CA1707.severity = none
dotnet_diagnostic.CA1062.severity = none
dotnet_diagnostic.CA2000.severity = none
dotnet_diagnostic.CA1815.severity = none
dotnet_diagnostic.CA1852.severity = none
dotnet_diagnostic.CA1822.severity = none
dotnet_diagnostic.CA1031.severity = none
dotnet_diagnostic.CA1305.severity = none
dotnet_diagnostic.CA1307.severity = none
dotnet_diagnostic.CA5394.severity = none

[Utopia/tools/BalanceSim/**.cs]
# 命令行工具：解析自家参数，文化差异无实害
dotnet_diagnostic.CA1305.severity = suggestion

[Utopia/legacy/**.cs]
# 旧 C# 表现层，不参与编译，仅存档参考
dotnet_analyzer_diagnostic.severity = none

[Utopia/addons/**.cs]
# 第三方 addon
dotnet_analyzer_diagnostic.severity = none

[Utopia/tools/SimCore.Analyzers/**.cs]
# 分析器工程自身不套用业务规则
dotnet_analyzer_diagnostic.severity = suggestion
```

---

## 3. 关键取舍（每条都可以被推翻，但需要理由）

| # | 取舍 | 为什么 |
|---|---|---|
| 1 | **不设 `end_of_line`** | 仓库无 `.gitattributes`、`core.autocrlf=true`，且明确要求"不要把整文件换行差异混进 diff"。设了就等于给下一次全库重排发许可证。 |
| 2 | **GDScript 用 tab，C# 用 4 空格** | 与现状一致（`Main.gd` 用 tab，`SimEngine.cs` 用 4 空格）。不统一这两种语言的缩进。 |
| 3 | **命名规则全部 `suggestion`** | 存量三种写法并存（`_factories` / `FactoryLock` / `InitialCapacity`）。设 warning 会一次刷出上百条，团队会直接关掉整个文件。 |
| 4 | **先按 category 定基调，再逐条覆盖** | SDK 升级会新增默认规则。分类别兜底 = 新规则默认落在"提示"而不是"阻断"。 |
| 5 | **`CA1051`（可见实例字段）全局关闭、Bridge 目录重开** | `SimSnapshot` 的 SoA 数组是有意的 public 字段（性能 + 直通）。这是**已知例外**，模拟层由评审清单 `§3.4` 兜住；桥是外部边界，仍要求属性。 |
| 6 | **`CA1707`（下划线）关闭** | 测试方法名是中文 + 下划线（`句柄连续_无空洞`），字段是 `_e0`。这条规则在本仓库只会产生噪音。 |
| 7 | **`CA2007`（ConfigureAwait）关闭** | Godot 需要在主线程继续执行；`ConfigureAwait(false)` 会破坏线程亲和性。这条规则适用于类库，不适用于游戏运行时。 |
| 8 | **`CA1305/1307/1310` 在 SimCore 升 error** | 确定性哈希最怕隐式的区域/文化差异；`InvariantGlobalization=true` 只是兜底，不是许可。 |
| 9 | **`CA1062` 只对 Bridge 强调** | 内部方法的参数校验收益低、噪音高；桥是外部输入边界，必须校验。 |
| 10 | **不采用 A140（省略默认访问修饰符）** | 手册建议"能省就省"，但本仓库现有代码一致显式写 `private`。两种都能自洽，选现状。`dotnet_style_require_accessibility_modifiers = for_non_interface_members` 对应此决定。 |
| 11 | **`file_scoped` 命名空间只给 suggestion** | 存量全是 block 风格；一次性转换会产生巨量 diff。 |
| 12 | **`IDE0161`/`IDE0290` 直接关闭** | 同上：新语法糖不强推，避免"为了用新语法而改代码"。 |
| 13 | **路径 glob 用 `/**.cs`，不用 `/**/*.cs`** | .NET 的 EditorConfig 实现里 `**/` 不匹配"零层目录"：`src/Bridge/SimHost.cs`、`tools/BalanceSim/Program.cs` 这类直接放在目录下的文件会漏配。实测漏掉了 BalanceSim 的 10 条 `CA1305`。 |
| 14 | **`CA1815` 降为 suggestion** | 实测 496 条，全部来自 DTO/SoA 结构体。规则该管的是"会进字典/集合的 struct"，静态分析判定不了，交给评审 §3.5。 |
| 15 | **`CA1031` 降为 suggestion** | 实测 18 条全部落在存档/桥的边界兜底，属于有意设计；真正危险的是"吞掉且不记录"，机器判不了，交给评审 §3.10。 |

### 与手册的两处真实分歧

- **`CA1860` vs `A31`**：CA1860 建议用 `Count > 0` 代替 `Any()`（避免委托调用），而手册 A31 建议用 `Any()` 代替 `Count() > 0`（避免全量遍历）。
  在 `IEnumerable<T>` 上 `Any()` 更优；在已知有 `Count` 的集合（`List<T>`/数组）上 `Count > 0` 更优。**结论：热路径按具体类型判断，非热路径随便。** 规则保持 suggestion，不升 warning。
- **`A140` vs `IDE0040`**：见上表第 10 条。

---

## 4. 预期噪音与测量方法

落地前必须先量，否则不知道要还多少债。建议在**不动任何 csproj** 的前提下先放文件，然后：

```bash
# Git Bash（仓库根）
dotnet build Utopia/Utopia.sln -v q 2>&1 \
  | grep -oE "warning (CA|IDE|CS)[0-9]+" | sort | uniq -c | sort -rn
```

```powershell
# PowerShell
dotnet build Utopia\Utopia.sln -v q 2>&1 |
  Select-String -Pattern "warning (CA|IDE|CS)[0-9]+" -AllMatches |
  ForEach-Object { $_.Matches.Value } | Group-Object | Sort-Object Count -Descending
```

### 实测结果（2026-11-08，详见 `03` §14）

| 轮次 | 唯一警告 | 主要来源 |
|---|---:|---|
| 无配置（基线） | **10** | 8 条 CS + `CA2014`×2。守则 §3 的「0 警告」不成立 |
| 草案原样 | **579** | `CA1815` 496、`CA1307` 26、`CA1305` 19、`CA1031` 18 |
| 观察档 v0.2 | **20** | 净新增 10 条，全部可执行 |

调整过的四条（已写回 §2 配置）：

| 规则 | 原定 | 实测 | 改为 | 理由 |
|---|---|---|---|---|
| `CA1815` | warning | 496 | **suggestion** | 全部来自 DTO/SoA 结构体，不参与相等比较 |
| `CA1031` | warning | 18 | **suggestion** | 全部落在存档/桥的边界兜底，是有意为之 |
| `CA1307`/`CA1305`/`CA5394`/`CA1031` | — | 26+19+… | **tests 目录 none** | 测试断言与构造辅助对象的文化/释放问题无实害 |
| `CA2213` | warning | 1 | **Bridge 目录 none** | Godot `Node` 在 `_ExitTree` 释放，不走 `Dispose`；规则不认 Godot 生命周期 |

> 结论：**先量再定级**是这类配置唯一的正确顺序。按草案原样上线，团队第一天就会把整个文件删掉。

---

## 5. 三档上线路径

### 档 B：只放文件（零风险）

1. 根目录新增 `.editorconfig`（§2 全文）。
2. 不改任何 csproj。
3. 结果：IDE 出提示；`dotnet build` 输出里会出现 CA 警告，但构建仍然成功。

适合：先让团队感受两周噪音，再决定下一步。

### 档 C：警告棘轮（推荐）

新增根目录 `Directory.Build.props`（**目前不存在**）：

```xml
<Project>
  <PropertyGroup>
    <!-- 只开推荐子集，避免 latest 把实验性规则也拉进来 -->
    <AnalysisLevel>latest-recommended</AnalysisLevel>
    <EnableNETAnalyzers>true</EnableNETAnalyzers>
    <!-- 让 IDE 风格规则进入构建；否则 IDE0005 等只在编辑器里出现 -->
    <EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>
    <!-- 暂不开；等存量清零后再考虑 -->
    <!-- <TreatWarningsAsErrors>true</TreatWarningsAsErrors> -->
  </PropertyGroup>
</Project>
```

再加一个与 `check_size.py` 同构的 `tools/check_warnings.py`：

- 跑 `dotnet build`，正则统计 `warning (CA|IDE)\d+`；
- 结果与 `tools/warnings_baseline.json` 比较；
- **总数只许降**；新增文件按 0 计；
- 超基线 → 非 0 退出，插进 `ci.ps1` 第 3 步之后。

这样存量债不用一次还完，但新代码不会继续欠。`size_baseline.json` 已经证明这套模式在本仓库跑得通。

### 档 D：全量清零

存量警告归零后，在 `Directory.Build.props` 打开 `TreatWarningsAsErrors=true`，并把 `03` 里标 warning 的规则按需升 error。**在存量没还清前不要开**——一开就是几百个错误，团队会直接绕过 CI。

---

## 6. 不做什么

- **不引入第三方分析器包**（StyleCop / Roslynator / Meziantou / AsyncFixer）。内置 CA + 自研 SIM 已经够用；每加一个包就多一套版本兼容和噪音源。等 CI 稳定一个里程碑后再评估。
- **不做全库 `dotnet format`**。会在一个 commit 里改几千行，违背"每批一个 commit"和"只许变小"。
- **不把 `.editorconfig` 当作规范文档**。它只表达"机器能查的"；意图与取舍写在 `01` 和本文件里。
- **不追求 207 条全覆盖**。能被机器稳定判定的是少数；剩下的靠评审清单，不要硬塞进规则。

---

## 7. Godot / GDScript 注意点

| 项 | 说明 |
|---|---|
| GDScript 不走 CA | `gdlint`（gdtoolkit）单独跑，只开致命错误 + 未使用变量（守则 §3） |
| `[Export]` 字段 | Godot 要求字段而非属性。若桥层用了 `[Export]`，`CA1051` 已在全局关闭，不会误报 |
| Godot 生成物 | `.godot/`、`obj/` 不在编译范围；不需要额外排除 |
| `addons/` | 第三方插件，已整目录关闭分析器 |
| `legacy/` | 旧 C# 表现层不参与编译，已整目录关闭 |
| 主线程亲和 | 这就是 `CA2007` 必须关闭的原因；`await` 之后必须回到 Godot 主线程 |
| 性能 | C# 只承担 SimHost 桥与 SimCore；GDScript 的热点不在 CA 覆盖范围，靠 `--shot`/帧时间实测 |
