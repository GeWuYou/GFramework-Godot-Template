using System.Text.Json.Serialization;

namespace TemplateGame.Core.Content;

/// <summary>
///     核心规则配置的零反射源生成 JSON 序列化上下文。
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true)]
[JsonSerializable(typeof(BalanceConfig))]
internal sealed partial class TemplateGameJsonContext : JsonSerializerContext;
