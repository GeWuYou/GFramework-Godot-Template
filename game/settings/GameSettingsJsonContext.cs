using System.Text.Json.Serialization;
using GFramework.Game.Abstractions.Setting.Data;
using TemplateGame.Save;
using RuntimeJsonSerializer = GFramework.Game.Serializer.JsonSerializer;

namespace TemplateGame.Settings;

/// <summary>
///     系统设置与持久化模型的零反射源生成 JSON 上下文，覆盖内置设置节、模板偏好节与版本化检查点。
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    WriteIndented = true)]
[JsonSerializable(typeof(AudioSettings))]
[JsonSerializable(typeof(GraphicsSettings))]
[JsonSerializable(typeof(LocalizationSettings))]
[JsonSerializable(typeof(InputBindingsSettings))]
[JsonSerializable(typeof(AccessibilitySettings))]
[JsonSerializable(typeof(GameplayPreferenceSettings))]
[JsonSerializable(typeof(GameRunCheckpoint))]
internal sealed partial class GameSettingsJsonContext : JsonSerializerContext
{
    /// <summary>创建基于本源生成上下文的零反射 <see cref="RuntimeJsonSerializer" />。</summary>
    /// <returns>零反射运行时 JSON 序列化器实例。</returns>
    internal static RuntimeJsonSerializer CreateSerializer() => new(Default);
}
