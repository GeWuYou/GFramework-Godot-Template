using GFramework.Godot.Localization;
using GFramework.Godot.Setting.Data;

namespace TemplateGame.Localization;

/// <summary>
///     应用本地化门面：托管单一 <see cref="GodotLocalizationService" /> 实例，
///     提供 BCP47/别名规范化、缓存 locale、区域文化复合格式化与异常隔离的语言切换广播。
/// </summary>
public static class GameText
{
    /// <summary>默认简体中文语言代码。</summary>
    public const string DefaultLocale = "zh_CN";

    /// <summary>英文语言代码。</summary>
    public const string EnglishLocale = "en";

    static GameText()
    {
        Service = new GodotLocalizationService(new GodotLocalizationOptions
        {
            DefaultLocale = DefaultLocale,
            AvailableLocales = [DefaultLocale, EnglishLocale],
            LocalizationMap = new LocalizationMap(),
            AuthoredKeyPrefix = "l10n."
        });
        Service.LocaleChanged += static (_, _) => LocaleChanged?.Invoke();
    }

    /// <summary>获取底层 <see cref="GodotLocalizationService" /> 单例以供 DI 与框架服务复用。</summary>
    public static GodotLocalizationService Service { get; }

    /// <summary>当前生效语言代码变更时触发。</summary>
    public static event Action? LocaleChanged;

    /// <summary>获取当前生效的规范化语言代码（<c>zh_CN</c> 或 <c>en</c>）。</summary>
    public static string CurrentLocale => Service.CurrentLocale;

    /// <summary>将任意语言标识（支持 BCP47 标签与显示别名）规范化为受支持的模板语言代码。</summary>
    /// <param name="locale">原始语言代码。</param>
    /// <returns>规范化后的 <c>zh_CN</c> 或 <c>en</c>。</returns>
    public static string NormalizeLocale(string? locale) => Service.NormalizeLocale(locale);

    /// <summary>按当前语言查找本地化键对应的译文。</summary>
    /// <param name="key">本地化键名。</param>
    /// <returns>对应的本地化文本。</returns>
    public static string Tr(string key) => Service.Get(key);

    /// <summary>按当前语言查找本地化模板并套用复合格式参数。</summary>
    /// <param name="key">本地化模板键名。</param>
    /// <param name="args">格式参数列表。</param>
    /// <returns>格式化后的本地化文本。</returns>
    public static string Fmt(string key, params object?[] args) => Service.Get(key, args);

    /// <summary>切换运行时语言并在实际变更时通知监听界面刷新文案。</summary>
    /// <param name="locale">目标语言代码。</param>
    public static void SetLocale(string locale) => _ = Service.SetLocale(locale);
}
