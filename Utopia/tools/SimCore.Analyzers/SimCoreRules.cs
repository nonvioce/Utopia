using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SimCore.Analyzers
{
    /// <summary>
    /// SimCore 编译期守卫(对应技术设计 08 §8.5 CI 第 2/3 步)。
    /// 只在 src/SimCore 源文件上生效;obj/.godot 生成物跳过。
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class SimCoreRules : DiagnosticAnalyzer
    {
        public const string NoFloatId = "SIM0001";
        public const string NoGodotId = "SIM0002";
        public const string MechNoDomainId = "SIM0003";
        public const string NoAmbientRandomId = "SIM0004";

        private static readonly DiagnosticDescriptor NoFloat = new DiagnosticDescriptor(
            NoFloatId,
            "SimCore 禁止 float/double",
            "SimCore 内禁止使用 {0};一切分数走 Fp32(02 §2.1 确定性纪律)",
            "Determinism", DiagnosticSeverity.Error, isEnabledByDefault: true);

        private static readonly DiagnosticDescriptor NoGodot = new DiagnosticDescriptor(
            NoGodotId,
            "SimCore 禁止引用 Godot",
            "SimCore 必须保持纯 C#、零 Godot 依赖(01 §1.1);发现引用 {0}",
            "Layering", DiagnosticSeverity.Error, isEnabledByDefault: true);

        private static readonly DiagnosticDescriptor MechNoDomain = new DiagnosticDescriptor(
            MechNoDomainId,
            "Mech 禁止引用 Domain",
            "机制模块只依赖 Infra/Components/Content(01 §1.1);发现引用 {0}",
            "Layering", DiagnosticSeverity.Error, isEnabledByDefault: true);

        private static readonly DiagnosticDescriptor NoAmbientRandom = new DiagnosticDescriptor(
            NoAmbientRandomId,
            "SimCore 禁止 System.Random/DateTime",
            "随机只来自 RngStream、时间只来自 tick(02 §2.1);发现使用 {0}",
            "Determinism", DiagnosticSeverity.Error, isEnabledByDefault: true);

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(NoFloat, NoGodot, MechNoDomain, NoAmbientRandom);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();

            context.RegisterSyntaxTreeAction(AnalyzeTree);
            context.RegisterSyntaxNodeAction(AnalyzeTypeUsage, SyntaxKind.IdentifierName, SyntaxKind.ObjectCreationExpression);
        }

        private static string? NormalizePath(SyntaxTree tree)
        {
            string path = tree.FilePath.Replace('\\', '/');
            if (path.Length == 0) return null;
            if (path.Contains("/obj/") || path.Contains("/.godot/") || path.EndsWith(".g.cs", StringComparison.Ordinal))
                return null;
            if (!path.Contains("/src/SimCore/")) return null;
            return path;
        }

        private static void AnalyzeTree(SyntaxTreeAnalysisContext context)
        {
            string? path = NormalizePath(context.Tree);
            if (path == null) return;
            bool inMech = path.Contains("/src/SimCore/Mech/");
            SyntaxNode root = context.Tree.GetRoot(context.CancellationToken);

            foreach (SyntaxToken token in root.DescendantTokens())
            {
                if (token.IsKind(SyntaxKind.FloatKeyword) || token.IsKind(SyntaxKind.DoubleKeyword))
                {
                    context.ReportDiagnostic(Diagnostic.Create(NoFloat, token.GetLocation(), token.Text));
                }
                else if (token.IsKind(SyntaxKind.NumericLiteralToken))
                {
                    string text = token.Text;
                    bool hexOrBinary = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                                       || text.StartsWith("0b", StringComparison.OrdinalIgnoreCase);
                    if (hexOrBinary) continue;

                    char last = text.Length > 0 ? text[text.Length - 1] : '\0';
                    bool explicitFloat = last == 'f' || last == 'F' || last == 'd' || last == 'D';
                    bool implicitDouble = last != 'm' && last != 'M'
                                          && (text.IndexOf('.') >= 0 || text.IndexOf('e') >= 0 || text.IndexOf('E') >= 0);
                    if (explicitFloat || implicitDouble)
                        context.ReportDiagnostic(Diagnostic.Create(NoFloat, token.GetLocation(), text));
                }
                else if (token.IsKind(SyntaxKind.IdentifierToken)
                         && token.ValueText == "Godot"
                         && token.Parent is not QualifiedNameSyntax
                         && token.Parent is not UsingDirectiveSyntax)
                {
                    // 裸 Godot 标识符;Godot.* 限定名/using 由下方节点级检查统一报告。
                    context.ReportDiagnostic(Diagnostic.Create(NoGodot, token.GetLocation(), token.ValueText));
                }
            }

            // 限定名/using 只在节点层才能看到完整文本(Godot.* / SimCore.Domain.*)。
            foreach (SyntaxNode node in root.DescendantNodes())
            {
                if (node is UsingDirectiveSyntax u)
                {
                    string text = u.Name?.ToString() ?? string.Empty;
                    if (text == "Godot" || text.StartsWith("Godot.", StringComparison.Ordinal))
                        context.ReportDiagnostic(Diagnostic.Create(NoGodot, u.GetLocation(), text));
                    if (inMech && text.StartsWith("SimCore.Domain", StringComparison.Ordinal))
                        context.ReportDiagnostic(Diagnostic.Create(MechNoDomain, u.GetLocation(), text));
                }
                else if (node is QualifiedNameSyntax q)
                {
                    string text = q.ToString();
                    if (text.StartsWith("Godot.", StringComparison.Ordinal))
                        context.ReportDiagnostic(Diagnostic.Create(NoGodot, q.GetLocation(), text));
                    if (inMech && text.StartsWith("SimCore.Domain", StringComparison.Ordinal))
                        context.ReportDiagnostic(Diagnostic.Create(MechNoDomain, q.GetLocation(), text));
                }
            }
        }

        /// <summary>
        /// 语义检查:System.Random / DateTime / DateTimeOffset / Single / Double。
        /// 用语义而非名字,避免误伤 MutationCategory.Random 这类合法枚举成员。
        /// </summary>
        private static void AnalyzeTypeUsage(SyntaxNodeAnalysisContext context)
        {
            if (NormalizePath(context.Node.SyntaxTree) == null) return;

            ITypeSymbol? type = context.Node switch
            {
                ObjectCreationExpressionSyntax creation => context.SemanticModel.GetTypeInfo(creation, context.CancellationToken).Type,
                IdentifierNameSyntax id => context.SemanticModel.GetSymbolInfo(id, context.CancellationToken).Symbol as ITypeSymbol,
                _ => null,
            };
            if (type == null) return;

            string ns = type.ContainingNamespace?.ToDisplayString() ?? string.Empty;
            if (ns != "System") return;

            string name = type.Name;
            if (name == "Random" || name == "DateTime" || name == "DateTimeOffset" || name == "Single" || name == "Double")
                context.ReportDiagnostic(Diagnostic.Create(NoAmbientRandom, context.Node.GetLocation(), "System." + name));
        }
    }
}
