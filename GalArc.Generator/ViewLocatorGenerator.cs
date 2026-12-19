using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GalArc.Generator;

[Generator]
internal sealed class ViewLocatorGenerator : IIncrementalGenerator
{
    private const string ViewLocatorBaseName = "GalArc";
    private const string ArcOptionsBaseName = "GalArc.Models.Formats.Commons";
    private const string ArcOptionsFullName = "GalArc.Models.Formats.Commons.ArcOptions";
    private const string SettingOptionsBaseName = "GalArc.Infrastructure.Settings";
    private const string SettingOptionsFullName = "GalArc.Infrastructure.Settings.SettingOptions";
    private const string OptionViewAttributeFullName =
        "GalArc.Models.Formats.Commons.OptionViewAttribute";

    private sealed class ViewMapping(
        string optionTypeName,
        string viewTypeName,
        bool isSettingOption,
        int inheritanceDepth
    )
    {
        public string OptionTypeName { get; } = optionTypeName;
        public string ViewTypeName { get; } = viewTypeName;
        public bool IsSettingOption { get; } = isSettingOption;
        public int InheritanceDepth { get; } = inheritanceDepth;
    }

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<INamedTypeSymbol> classDeclarations = context
            .SyntaxProvider.CreateSyntaxProvider(
                predicate: static (s, _) => s is ClassDeclarationSyntax c && c.BaseList is not null,
                transform: static (ctx, _) =>
                    ctx.SemanticModel.GetDeclaredSymbol((ClassDeclarationSyntax)ctx.Node)
                    as INamedTypeSymbol
            )
            .Where(static m => m is not null)!;

        IncrementalValueProvider<ImmutableArray<INamedTypeSymbol>> collected =
            classDeclarations.Collect();

        context.RegisterSourceOutput(
            collected,
            (spc, source) =>
            {
                if (source.IsDefaultOrEmpty)
                    return;

                HashSet<INamedTypeSymbol> seen = new(SymbolEqualityComparer.Default);
                List<ViewMapping> mappings = [];

                foreach (INamedTypeSymbol classSymbol in source)
                {
                    if (!seen.Add(classSymbol))
                        continue;

                    if (classSymbol.IsGenericType)
                        continue;

                    if (!TryClassify(classSymbol, out bool isSettingOption, out int depth))
                        continue;

                    string explicitView = GetOptionViewTypeName(classSymbol);
                    if (explicitView is not null)
                    {
                        mappings.Add(
                            new ViewMapping(
                                classSymbol.ToDisplayString(
                                    SymbolDisplayFormat.FullyQualifiedFormat
                                ),
                                explicitView,
                                isSettingOption,
                                depth
                            )
                        );
                        continue;
                    }

                    if (classSymbol.IsAbstract || HasAncestorWithOptionView(classSymbol))
                        continue;

                    string derivedView = DeriveViewTypeName(classSymbol, isSettingOption);
                    if (derivedView is not null)
                    {
                        mappings.Add(
                            new ViewMapping(
                                classSymbol.ToDisplayString(
                                    SymbolDisplayFormat.FullyQualifiedFormat
                                ),
                                derivedView,
                                isSettingOption,
                                depth
                            )
                        );
                    }
                }

                string sourceCode = GenerateSource(mappings);
                spc.AddSource("ViewLocator.g.cs", sourceCode);
            }
        );
    }

    private static bool TryClassify(
        INamedTypeSymbol symbol,
        out bool isSettingOption,
        out int depth
    )
    {
        isSettingOption = false;
        depth = 0;
        INamedTypeSymbol baseType = symbol.BaseType;
        while (baseType is not null)
        {
            depth++;
            string display = baseType.ToDisplayString();
            if (display == ArcOptionsFullName)
            {
                isSettingOption = false;
                return true;
            }
            if (display == SettingOptionsFullName)
            {
                isSettingOption = true;
                return true;
            }
            baseType = baseType.BaseType;
        }
        return false;
    }

    private static string GetOptionViewTypeName(INamedTypeSymbol symbol)
    {
        foreach (AttributeData attr in symbol.GetAttributes())
        {
            if (attr.AttributeClass?.ToDisplayString() != OptionViewAttributeFullName)
                continue;
            if (
                attr.ConstructorArguments.Length == 1
                && attr.ConstructorArguments[0].Value is INamedTypeSymbol viewSymbol
            )
            {
                return viewSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            }
        }
        return null;
    }

    private static bool HasAncestorWithOptionView(INamedTypeSymbol symbol)
    {
        INamedTypeSymbol baseType = symbol.BaseType;
        while (baseType is not null)
        {
            if (GetOptionViewTypeName(baseType) is not null)
                return true;
            baseType = baseType.BaseType;
        }
        return false;
    }

    private static string DeriveViewTypeName(INamedTypeSymbol symbol, bool isSettingOption)
    {
        string viewName = symbol.Name.EndsWith("Options", StringComparison.Ordinal)
            ? symbol.Name.Substring(0, symbol.Name.Length - "Options".Length) + "Widget"
            : symbol.Name + "Widget";

        string ns = symbol.ContainingNamespace?.ToDisplayString() ?? string.Empty;
        if (isSettingOption)
        {
            if (ns.EndsWith(".ViewModels", StringComparison.Ordinal))
            {
                ns = ns.Substring(0, ns.Length - ".ViewModels".Length) + ".Views";
            }
            else if (ns.Contains(".ViewModels."))
            {
                ns = ns.Replace(".ViewModels.", ".Views.");
            }
        }

        return string.IsNullOrEmpty(ns) ? $"global::{viewName}" : $"global::{ns}.{viewName}";
    }

    private static string GenerateSource(List<ViewMapping> mappings)
    {
        List<ViewMapping> arcMappings =
        [
            .. mappings
                .Where(m => !m.IsSettingOption)
                .OrderByDescending(m => m.InheritanceDepth)
                .ThenBy(m => m.OptionTypeName, StringComparer.Ordinal),
        ];
        List<ViewMapping> settingMappings =
        [
            .. mappings
                .Where(m => m.IsSettingOption)
                .OrderByDescending(m => m.InheritanceDepth)
                .ThenBy(m => m.OptionTypeName, StringComparer.Ordinal),
        ];

        StringBuilder sb = new();
        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine();
        sb.AppendLine("using Avalonia.Controls;");
        sb.AppendLine("using Avalonia.Controls.Templates;");
        sb.AppendLine($"using {ArcOptionsBaseName};");
        sb.AppendLine($"using {SettingOptionsBaseName};");
        sb.AppendLine();
        sb.AppendLine($"namespace {ViewLocatorBaseName}");
        sb.AppendLine("{");
        sb.AppendLine("    internal sealed partial class ViewLocator : IDataTemplate");
        sb.AppendLine("    {");
        sb.AppendLine("        public Control Build(object param)");
        sb.AppendLine("        {");
        sb.AppendLine("            if (param is ArcOptions arcOptions)");
        sb.AppendLine("                return BuildArcOptions(arcOptions);");
        sb.AppendLine("            else if (param is SettingOptions settingOptions)");
        sb.AppendLine("                return BuildSettingOptions(settingOptions);");
        sb.AppendLine("            else");
        sb.AppendLine(
            "                return new TextBlock { Text = \"Not Found: \" + param?.GetType().FullName };"
        );
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        private Control BuildArcOptions(ArcOptions param)");
        sb.AppendLine("        {");
        sb.AppendLine("            return param switch");
        sb.AppendLine("            {");
        foreach (ViewMapping m in arcMappings)
        {
            sb.AppendLine($"                {m.OptionTypeName} => new {m.ViewTypeName}(),");
        }
        sb.AppendLine(
            "                _ => new TextBlock { Text = \"Not Found: \" + param?.GetType().FullName }"
        );
        sb.AppendLine("            };");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        private Control BuildSettingOptions(SettingOptions param)");
        sb.AppendLine("        {");
        sb.AppendLine("            return param switch");
        sb.AppendLine("            {");
        foreach (ViewMapping m in settingMappings)
        {
            sb.AppendLine($"                {m.OptionTypeName} => new {m.ViewTypeName}(),");
        }
        sb.AppendLine(
            "                _ => new TextBlock { Text = \"Not Found: \" + param?.GetType().FullName }"
        );
        sb.AppendLine("            };");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine("}");

        return sb.ToString();
    }
}
