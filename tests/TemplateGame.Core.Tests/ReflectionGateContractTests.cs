using System.Text.RegularExpressions;
using System.Xml.Linq;
using GFramework.Testing.Contracts;
using NUnit.Framework;
using TemplateGame.Core.Session;

namespace TemplateGame.Core.Tests;

/// <summary>
///     守卫 TemplateGame 生产代码的编译期反射门禁配置与反绕过契约：
///     确保 <c>GF_Reflect_001</c> 与 <c>IL2026/IL3050/IL2060/IL2070/IL2075</c> 在根 <c>.editorconfig</c> 中强制为编译错误，
///     所有豁免仅允许经过审计的白名单段（生产豁免必须为精确文件路径），且禁止内联抑制或 <c>&lt;NoWarn&gt;</c> 绕过。
/// </summary>
[TestFixture]
public sealed class ReflectionGateContractTests
{
    private static readonly HashSet<string> AllowedReflectionExemptionSections = new(StringComparer.Ordinal)
    {
        "tests/**.cs",
    };

    private static readonly string[] GuardedDiagnosticIds =
    [
        "GF_Reflect_001",
        "IL2026",
        "IL3050",
        "IL2060",
        "IL2070",
        "IL2075",
    ];

    private static readonly string[] CoreIlDiagnosticIds =
    [
        "IL2026",
        "IL3050",
        "IL2060",
        "IL2070",
        "IL2075",
    ];

    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(2);

    private static readonly Regex PragmaDisableRegex = new(
        @"^\s*#pragma\s+warning\s+disable\b(?<rest>.*)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant,
        RegexTimeout);

    private static readonly Regex SuppressMessageRegex = new(
        @"\b(?:Unconditional)?SuppressMessage(?:Attribute)?\s*\([^)]*\b(?:GF_Reflect_001|IL2026|IL3050|IL2060|IL2070|IL2075)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.Singleline,
        RegexTimeout);

    /// <summary>
    ///     使用 <see cref="ReflectionGateContractAssert" /> 静态扫描纯 C# 核心层源码，守卫零反射、无 <c>dynamic</c>、
    ///     源生成 JSON 与引擎/DI 命名空间隔离边界。
    /// </summary>
    [Test]
    public void CoreSources_PassReflectionAndLayerBoundaryContracts()
    {
        var coreDir = Path.Combine(ResolveRepositoryRoot(), "src", "TemplateGame.Core");
        ReflectionGateContractAssert.AssertNoViolations(
            coreDir,
            ReflectionGateOptions.ForPureDomainLayer(
                "GFramework.Godot",
                "Microsoft.Extensions.DependencyInjection"));
    }

    /// <summary>
    ///     使用 <see cref="ReflectionGateContractAssert" /> 静态扫描 Godot 宿主层源码，守卫零运行时反射与零反射 JSON。
    /// </summary>
    [Test]
    public void GameSources_PassAotReflectionContracts()
    {
        var gameDir = Path.Combine(ResolveRepositoryRoot(), "game");
        var options = ReflectionGateOptions.ForHostLayer();
        options.ExcludedDirectoryNames = ["bin", "obj", ".godot", ".git", ".vs", "addons"];
        ReflectionGateContractAssert.AssertNoViolations(gameDir, options);
    }

    /// <summary>
    ///     校验纯 C# 核心程序集编译期未引用任何 Godot 或 DI 容器程序集。
    /// </summary>
    [Test]
    public void CoreAssembly_DoesNotReferenceGodotOrDiAssemblies()
    {
        ReflectionGateContractAssert.AssertAssemblyDoesNotReference(
            typeof(GameSession).Assembly,
            ["Godot", "GodotSharp", "GFramework.Godot", "Microsoft.Extensions.DependencyInjection"]);
    }

    /// <summary>
    ///     校验根目录 <c>.editorconfig</c> 对 <c>GF_Reflect_001</c> 与核心层 <c>IL*</c> 规则的强制错误配置及豁免白名单。
    /// </summary>
    [Test]
    public void EditorConfig_EnforcesReflectionGates_AndRejectsUnauditedExemptions()
    {
        var repoRoot = ResolveRepositoryRoot();
        var entries = ParseEditorConfig(Path.Combine(repoRoot, ".editorconfig"));

        AssertRequiredEntry(entries, "*.cs", "dotnet_diagnostic.GF_Reflect_001.severity", "error");
        AssertRequiredEntry(entries, "src/**.cs", "gframework_reflection.forbid_reflection", "true");
        AssertRequiredEntry(entries, "game/**.cs", "gframework_reflection.forbid_reflection", "true");

        foreach (var ilId in CoreIlDiagnosticIds)
        {
            AssertRequiredEntry(entries, "src/**.cs", $"dotnet_diagnostic.{ilId}.severity", "error");
        }

        foreach (var section in AllowedReflectionExemptionSections)
        {
            if (string.Equals(section, "tests/**.cs", StringComparison.Ordinal))
            {
                continue;
            }

            Assert.That(
                section.IndexOfAny(['*', '?', '[', '{']),
                Is.EqualTo(-1),
                $"生产反射豁免段 '[{section}]' 必须是精确文件路径，禁止使用通配符。");
        }

        var unauthorized = entries
            .Where(IsWeakeningReflectionGate)
            .Where(e => !AllowedReflectionExemptionSections.Contains(e.Section))
            .Select(e => $"[{e.Section}] {e.Key} = {e.Value}")
            .ToList();

        Assert.That(
            unauthorized,
            Is.Empty,
            "发现未经审计的反射门禁豁免或降级配置。若确有必要豁免单个生产文件，请在 .editorconfig 中添加精确文件路径段，并在 ReflectionGateContractTests.AllowedReflectionExemptionSections 中登记理由："
            + string.Join("; ", unauthorized));
    }

    /// <summary>
    ///     校验生产源码（<c>src/</c> 与 <c>game/</c>，不含第三方 <c>game/addons/</c>）中不存在针对反射门禁的内联抑制。
    /// </summary>
    [Test]
    public void ProductionSources_ContainNoInlineReflectionGateSuppressions()
    {
        var repoRoot = ResolveRepositoryRoot();
        var violations = new List<string>();

        foreach (var file in EnumerateProductionCSharpFiles(repoRoot))
        {
            var relPath = Path.GetRelativePath(repoRoot, file).Replace('\\', '/');
            var content = File.ReadAllText(file);
            CheckFileForSuppressions(relPath, content, violations);
        }

        Assert.That(
            violations,
            Is.Empty,
            "生产代码禁止使用 #pragma warning disable 或 [SuppressMessage]/[UnconditionalSuppressMessage] 绕过反射门禁："
            + string.Join("; ", violations));
    }

    /// <summary>
    ///     校验 <c>Directory.Build.props</c> 与生产项目文件未通过 <c>&lt;NoWarn&gt;</c> 屏蔽反射门禁诊断。
    /// </summary>
    [Test]
    public void ProductionProjectFiles_DoNotSuppressReflectionGateInNoWarn()
    {
        var repoRoot = ResolveRepositoryRoot();
        var projectFiles = new List<string> { Path.Combine(repoRoot, "Directory.Build.props") };

        var srcDir = Path.Combine(repoRoot, "src");
        if (Directory.Exists(srcDir))
        {
            projectFiles.AddRange(Directory.EnumerateFiles(srcDir, "*.csproj", SearchOption.AllDirectories));
        }

        var gameDir = Path.Combine(repoRoot, "game");
        if (Directory.Exists(gameDir))
        {
            projectFiles.AddRange(Directory.EnumerateFiles(gameDir, "*.csproj", SearchOption.AllDirectories));
        }

        var violations = new List<string>();
        foreach (var file in projectFiles.Where(File.Exists))
        {
            var doc = XDocument.Load(file);
            var relPath = Path.GetRelativePath(repoRoot, file).Replace('\\', '/');
            foreach (var noWarn in doc.Descendants().Where(e => string.Equals(e.Name.LocalName, "NoWarn", StringComparison.Ordinal)))
            {
                var tokens = noWarn.Value.Split([';', ',', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
                foreach (var id in GuardedDiagnosticIds)
                {
                    if (tokens.Contains(id, StringComparer.OrdinalIgnoreCase))
                    {
                        violations.Add($"{relPath}: <NoWarn> contains {id}");
                    }
                }
            }
        }

        Assert.That(violations, Is.Empty, "生产项目文件禁止在 <NoWarn> 中屏蔽反射门禁：" + string.Join("; ", violations));
    }

    /// <summary>
    ///     校验纯 C# 核心库项目启用了 <c>IsAotCompatible</c> 以激活编译期剪裁与 AOT 分析器门禁。
    /// </summary>
    [Test]
    public void CoreProject_EnablesIsAotCompatible()
    {
        var repoRoot = ResolveRepositoryRoot();
        var coreProjectPath = Path.Combine(repoRoot, "src", "TemplateGame.Core", "TemplateGame.Core.csproj");
        Assert.That(File.Exists(coreProjectPath), Is.True, $"未找到核心项目文件：{coreProjectPath}");

        var doc = XDocument.Load(coreProjectPath);
        var isAotCompatible = doc
            .Descendants()
            .FirstOrDefault(e => string.Equals(e.Name.LocalName, "IsAotCompatible", StringComparison.Ordinal))
            ?.Value
            .Trim();

        Assert.That(isAotCompatible, Is.EqualTo("true").IgnoreCase);
    }

    private static void CheckFileForSuppressions(string relPath, string content, List<string> violations)
    {
        var lines = content.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var match = PragmaDisableRegex.Match(lines[i]);
            if (!match.Success)
            {
                continue;
            }

            var rest = StripTrailingLineComment(match.Groups["rest"].Value).Trim();
            if (rest.Length == 0)
            {
                violations.Add($"{relPath}:{i + 1} blanket '#pragma warning disable'");
                continue;
            }

            foreach (var id in GuardedDiagnosticIds)
            {
                if (Regex.IsMatch(rest, $@"\b{Regex.Escape(id)}\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, RegexTimeout))
                {
                    violations.Add($"{relPath}:{i + 1} '#pragma warning disable {id}'");
                }
            }
        }

        if (SuppressMessageRegex.IsMatch(content))
        {
            violations.Add($"{relPath} contains [SuppressMessage]/[UnconditionalSuppressMessage] for reflection gate");
        }
    }

    private static string StripTrailingLineComment(string value)
    {
        var commentIndex = value.IndexOf("//", StringComparison.Ordinal);
        return commentIndex >= 0 ? value[..commentIndex] : value;
    }

    private static bool IsWeakeningReflectionGate(EditorConfigEntry entry)
    {
        if (string.Equals(entry.Key, "gframework_reflection.forbid_reflection", StringComparison.OrdinalIgnoreCase))
        {
            return !string.Equals(entry.Value, "true", StringComparison.OrdinalIgnoreCase);
        }

        if (string.Equals(entry.Key, "gframework_reflection.forbid_reflection_json", StringComparison.OrdinalIgnoreCase)
            || string.Equals(entry.Key, "gframework_reflection.forbid_dynamic", StringComparison.OrdinalIgnoreCase))
        {
            return string.Equals(entry.Value, "false", StringComparison.OrdinalIgnoreCase);
        }

        foreach (var id in GuardedDiagnosticIds)
        {
            if (string.Equals(entry.Key, $"dotnet_diagnostic.{id}.severity", StringComparison.OrdinalIgnoreCase))
            {
                return !string.Equals(entry.Value, "error", StringComparison.OrdinalIgnoreCase);
            }
        }

        return false;
    }

    private static void AssertRequiredEntry(
        IReadOnlyList<EditorConfigEntry> entries,
        string section,
        string key,
        string expectedValue)
    {
        var match = entries.LastOrDefault(e =>
            string.Equals(e.Section, section, StringComparison.Ordinal)
            && string.Equals(e.Key, key, StringComparison.OrdinalIgnoreCase));

        Assert.That(match, Is.Not.Null, $"缺少必需的 .editorconfig 配置：[{section}] {key} = {expectedValue}");
        Assert.That(
            match!.Value,
            Is.EqualTo(expectedValue).IgnoreCase,
            $"期望 [{section}] {key} = {expectedValue}，实际为 '{match.Value}'。");
    }

    private static List<EditorConfigEntry> ParseEditorConfig(string path)
    {
        Assert.That(File.Exists(path), Is.True, $"未找到 .editorconfig：{path}");
        var entries = new List<EditorConfigEntry>();
        var currentSection = string.Empty;

        foreach (var rawLine in File.ReadLines(path))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line[0] is '#' or ';')
            {
                continue;
            }

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                currentSection = line[1..^1].Trim();
                continue;
            }

            var eq = line.IndexOf('=');
            if (eq <= 0)
            {
                continue;
            }

            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();
            entries.Add(new EditorConfigEntry(currentSection, key, value));
        }

        return entries;
    }

    private static IEnumerable<string> EnumerateProductionCSharpFiles(string repoRoot)
    {
        string[] roots = [Path.Combine(repoRoot, "src"), Path.Combine(repoRoot, "game")];
        foreach (var root in roots)
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(repoRoot, file).Replace('\\', '/');
                if (rel.StartsWith("game/addons/", StringComparison.OrdinalIgnoreCase)
                    || rel.Contains("/obj/", StringComparison.OrdinalIgnoreCase)
                    || rel.Contains("/bin/", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                yield return file;
            }
        }
    }

    private static string ResolveRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "TemplateGame.sln")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Unable to locate TemplateGame repository root from test base directory.");
    }

    private sealed record EditorConfigEntry(string Section, string Key, string Value);
}
