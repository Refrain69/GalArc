using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace GalArc.Generator;

[Generator]
internal sealed class I18nGenerator : IIncrementalGenerator
{
    private const string NamespaceName = "GalArc.I18n";

    private static readonly DiagnosticDescriptor MissingNeutralDiagnostic = new(
        "GALARC001",
        "Missing neutral I18n JSON file",
        "I18n group '{0}' is missing neutral file '{0}.json'",
        "GalArc.I18n",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor InvalidJsonDiagnostic = new(
        "GALARC002",
        "Invalid I18n JSON file",
        "Failed to parse I18n file '{0}': {1}",
        "GalArc.I18n",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor MissingKeyDiagnostic = new(
        "GALARC003",
        "Missing I18n key",
        "I18n file '{0}' is missing key '{1}'",
        "GalArc.I18n",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor ExtraKeyDiagnostic = new(
        "GALARC004",
        "Extra I18n key",
        "I18n file '{0}' contains unknown key '{1}'",
        "GalArc.I18n",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor PlaceholderMismatchDiagnostic = new(
        "GALARC005",
        "I18n placeholder mismatch",
        "I18n file '{0}' key '{1}' has format placeholders [{2}] which do not match neutral [{3}]",
        "GalArc.I18n",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true
    );

    private static readonly Regex PlaceholderRegex = new(
        @"\{(\d+)(?:[:,][^}]*)?\}",
        RegexOptions.Compiled
    );

    private sealed class ResourceFile(string fileName, string group, string culture, string content)
    {
        public string FileName { get; } = fileName;
        public string Group { get; } = group;
        public string Culture { get; } = culture;
        public string Content { get; } = content;
    }

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValueProvider<ImmutableArray<AdditionalText>> jsonFiles = context
            .AdditionalTextsProvider.Where(static file =>
                file.Path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                && (file.Path.Contains("/I18n/") || file.Path.Contains("\\I18n\\"))
            )
            .Collect();

        context.RegisterSourceOutput(
            jsonFiles,
            static (spc, files) =>
            {
                if (files.IsDefaultOrEmpty)
                    return;

                List<ResourceFile> parsedFiles = [];
                foreach (AdditionalText file in files)
                {
                    SourceText text = file.GetText(spc.CancellationToken);
                    if (text is null)
                        continue;

                    string fileName = Path.GetFileName(file.Path);
                    string stem = Path.GetFileNameWithoutExtension(fileName);
                    int dot = stem.IndexOf('.');
                    string group = dot < 0 ? stem : stem.Substring(0, dot);
                    string culture = dot < 0 ? string.Empty : stem.Substring(dot + 1);
                    parsedFiles.Add(new ResourceFile(fileName, group, culture, text.ToString()));
                }

                foreach (
                    IGrouping<string, ResourceFile> group in parsedFiles
                        .GroupBy(f => f.Group, StringComparer.Ordinal)
                        .OrderBy(g => g.Key, StringComparer.Ordinal)
                )
                {
                    ProcessGroup(spc, group.Key, [.. group]);
                }
            }
        );
    }

    private static void ProcessGroup(
        SourceProductionContext spc,
        string groupName,
        List<ResourceFile> files
    )
    {
        ResourceFile neutralFile = files.FirstOrDefault(f => f.Culture.Length == 0);
        if (neutralFile is null)
        {
            spc.ReportDiagnostic(
                Diagnostic.Create(MissingNeutralDiagnostic, Location.None, groupName)
            );
            return;
        }

        if (
            !TryParseFlatJson(
                neutralFile.Content,
                out Dictionary<string, string> neutral,
                out string err
            )
        )
        {
            spc.ReportDiagnostic(
                Diagnostic.Create(InvalidJsonDiagnostic, Location.None, neutralFile.FileName, err)
            );
            return;
        }

        List<(string Culture, Dictionary<string, string> Values)> localized = [];
        foreach (
            ResourceFile file in files
                .Where(f => f.Culture.Length > 0)
                .OrderBy(f => f.Culture, StringComparer.Ordinal)
        )
        {
            if (!TryParseFlatJson(file.Content, out Dictionary<string, string> values, out err))
            {
                spc.ReportDiagnostic(
                    Diagnostic.Create(InvalidJsonDiagnostic, Location.None, file.FileName, err)
                );
                continue;
            }

            foreach (string key in neutral.Keys)
            {
                if (!values.TryGetValue(key, out string localizedValue))
                {
                    spc.ReportDiagnostic(
                        Diagnostic.Create(MissingKeyDiagnostic, Location.None, file.FileName, key)
                    );
                    continue;
                }

                string expected = GetPlaceholderSignature(neutral[key]);
                string actual = GetPlaceholderSignature(localizedValue);
                if (!string.Equals(expected, actual, StringComparison.Ordinal))
                {
                    spc.ReportDiagnostic(
                        Diagnostic.Create(
                            PlaceholderMismatchDiagnostic,
                            Location.None,
                            file.FileName,
                            key,
                            actual,
                            expected
                        )
                    );
                }
            }

            foreach (string key in values.Keys)
            {
                if (!neutral.ContainsKey(key))
                {
                    spc.ReportDiagnostic(
                        Diagnostic.Create(ExtraKeyDiagnostic, Location.None, file.FileName, key)
                    );
                }
            }

            localized.Add((file.Culture, values));
        }

        string source = GenerateClass(groupName, neutral, localized);
        spc.AddSource($"{groupName}.g.cs", source);
    }

    private static string GenerateClass(
        string groupName,
        Dictionary<string, string> neutral,
        List<(string Culture, Dictionary<string, string> Values)> localized
    )
    {
        string accessibility = groupName == "GuiStrings" ? "public" : "internal";
        StringBuilder sb = new();
        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine();
        sb.AppendLine("using System.Globalization;");
        sb.AppendLine();
        sb.AppendLine($"namespace {NamespaceName};");
        sb.AppendLine();
        sb.AppendLine($"{accessibility} static class {groupName}");
        sb.AppendLine("{");
        sb.AppendLine("    private static string ResolveCulture()");
        sb.AppendLine("    {");
        sb.AppendLine("        CultureInfo culture = CultureInfo.CurrentUICulture;");
        sb.AppendLine("        while (culture is not null && !string.IsNullOrEmpty(culture.Name))");
        sb.AppendLine("        {");
        sb.AppendLine("            switch (culture.Name)");
        sb.AppendLine("            {");
        foreach ((string culture, _) in localized)
        {
            sb.AppendLine($"                case \"{EscapeString(culture)}\":");
            sb.AppendLine($"                    return \"{EscapeString(culture)}\";");
        }
        sb.AppendLine("            }");
        sb.AppendLine("            culture = culture.Parent;");
        sb.AppendLine("        }");
        sb.AppendLine("        return string.Empty;");
        sb.AppendLine("    }");

        foreach (string key in neutral.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            string fallback = neutral[key];
            List<(string Culture, string Value)> overrides = [];
            foreach ((string culture, Dictionary<string, string> values) in localized)
            {
                if (
                    values.TryGetValue(key, out string localizedValue)
                    && !string.Equals(localizedValue, fallback, StringComparison.Ordinal)
                )
                {
                    overrides.Add((culture, localizedValue));
                }
            }

            sb.AppendLine();
            if (overrides.Count == 0)
            {
                sb.AppendLine($"    public static string {key} => \"{EscapeString(fallback)}\";");
            }
            else
            {
                sb.AppendLine($"    public static string {key} => ResolveCulture() switch");
                sb.AppendLine("    {");
                foreach ((string culture, string value) in overrides)
                {
                    sb.AppendLine(
                        $"        \"{EscapeString(culture)}\" => \"{EscapeString(value)}\","
                    );
                }
                sb.AppendLine($"        _ => \"{EscapeString(fallback)}\",");
                sb.AppendLine("    };");
            }
        }

        sb.AppendLine("}");
        return sb.ToString();
    }

    private static string GetPlaceholderSignature(string value)
    {
        HashSet<int> indices = [];
        foreach (Match match in PlaceholderRegex.Matches(value))
        {
            if (
                int.TryParse(
                    match.Groups[1].Value,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out int idx
                )
            )
            {
                indices.Add(idx);
            }
        }
        return string.Join(",", indices.OrderBy(i => i));
    }

    private static string EscapeString(string value)
    {
        StringBuilder sb = new(value.Length);
        foreach (char c in value)
        {
            switch (c)
            {
                case '\\':
                    sb.Append("\\\\");
                    break;
                case '"':
                    sb.Append("\\\"");
                    break;
                case '\r':
                    sb.Append("\\r");
                    break;
                case '\n':
                    sb.Append("\\n");
                    break;
                case '\t':
                    sb.Append("\\t");
                    break;
                default:
                    sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }

    private static bool TryParseFlatJson(
        string json,
        out Dictionary<string, string> result,
        out string error
    )
    {
        result = new Dictionary<string, string>(StringComparer.Ordinal);
        error = null;
        int pos = 0;
        if (json.Length > 0 && json[0] == '\uFEFF')
            pos = 1;

        SkipWhitespace(json, ref pos);
        if (pos >= json.Length || json[pos] != '{')
        {
            error = "Expected '{' at start of JSON object.";
            return false;
        }
        pos++;
        SkipWhitespace(json, ref pos);
        if (pos < json.Length && json[pos] == '}')
        {
            pos++;
            SkipWhitespace(json, ref pos);
            if (pos != json.Length)
            {
                error = $"Unexpected trailing character at index {pos}.";
                return false;
            }
            return true;
        }

        while (true)
        {
            SkipWhitespace(json, ref pos);
            if (!TryReadString(json, ref pos, out string key, out error))
                return false;

            SkipWhitespace(json, ref pos);
            if (pos >= json.Length || json[pos] != ':')
            {
                error = $"Expected ':' after key '{key}' at index {pos}.";
                return false;
            }
            pos++;

            SkipWhitespace(json, ref pos);
            if (!TryReadString(json, ref pos, out string value, out error))
                return false;

            if (result.ContainsKey(key))
            {
                error = $"Duplicate key '{key}'.";
                return false;
            }
            result[key] = value;

            SkipWhitespace(json, ref pos);
            if (pos >= json.Length)
            {
                error = "Unexpected end of JSON object.";
                return false;
            }
            if (json[pos] == ',')
            {
                pos++;
                continue;
            }
            if (json[pos] == '}')
            {
                pos++;
                SkipWhitespace(json, ref pos);
                if (pos != json.Length)
                {
                    error = $"Unexpected trailing character at index {pos}.";
                    return false;
                }
                return true;
            }
            error = $"Expected ',' or '}}' at index {pos}.";
            return false;
        }
    }

    private static void SkipWhitespace(string s, ref int pos)
    {
        while (pos < s.Length && char.IsWhiteSpace(s[pos]))
        {
            pos++;
        }
    }

    private static bool TryReadString(string s, ref int pos, out string value, out string error)
    {
        value = null;
        error = null;
        if (pos >= s.Length || s[pos] != '"')
        {
            error = $"Expected string quote at index {pos}.";
            return false;
        }
        pos++;
        StringBuilder sb = new();
        while (pos < s.Length)
        {
            char c = s[pos++];
            if (c == '"')
            {
                value = sb.ToString();
                return true;
            }
            if (c == '\\')
            {
                if (pos >= s.Length)
                {
                    error = "Unterminated escape sequence.";
                    return false;
                }
                char esc = s[pos++];
                switch (esc)
                {
                    case '"':
                        sb.Append('"');
                        break;
                    case '\\':
                        sb.Append('\\');
                        break;
                    case '/':
                        sb.Append('/');
                        break;
                    case 'b':
                        sb.Append('\b');
                        break;
                    case 'f':
                        sb.Append('\f');
                        break;
                    case 'n':
                        sb.Append('\n');
                        break;
                    case 'r':
                        sb.Append('\r');
                        break;
                    case 't':
                        sb.Append('\t');
                        break;
                    case 'u':
                        if (
                            pos + 4 > s.Length
                            || !ushort.TryParse(
                                s.Substring(pos, 4),
                                NumberStyles.AllowHexSpecifier,
                                CultureInfo.InvariantCulture,
                                out ushort codeUnit
                            )
                        )
                        {
                            error = $"Invalid unicode escape at index {pos}.";
                            return false;
                        }
                        sb.Append((char)codeUnit);
                        pos += 4;
                        break;
                    default:
                        error = $"Unknown escape sequence '\\{esc}' at index {pos - 1}.";
                        return false;
                }
            }
            else if (c < 0x20)
            {
                error = $"Unescaped control character at index {pos - 1}.";
                return false;
            }
            else
            {
                sb.Append(c);
            }
        }
        error = "Unterminated string literal.";
        return false;
    }
}
