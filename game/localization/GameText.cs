using System.Globalization;
using Godot;

namespace TemplateGame.Localization;

/// <summary>
///     轻量级本地化门面：封装 <see cref="TranslationServer" /> 译文查找、复合格式化、语言规范化与运行期切换通知。
/// </summary>
public static class GameText
{
    /// <summary>默认简体中文语言代码。</summary>
    public const string DefaultLocale = "zh_CN";

    /// <summary>英文语言代码。</summary>
    public const string EnglishLocale = "en";

    private static string _currentLocale = DefaultLocale;

    /// <summary>当前生效语言代码变更时触发。</summary>
    public static event Action? LocaleChanged;

    /// <summary>获取当前生效的规范化语言代码（<c>zh_CN</c> 或 <c>en</c>）。</summary>
    public static string CurrentLocale => _currentLocale;

    /// <summary>将任意语言标识规范化为受支持的模板语言代码。</summary>
    /// <param name="locale">原始语言代码。</param>
    /// <returns>规范化后的 <c>zh_CN</c> 或 <c>en</c>。</returns>
    public static string NormalizeLocale(string? locale)
    {
        if (!string.IsNullOrWhiteSpace(locale) &&
            (string.Equals(locale, EnglishLocale, StringComparison.OrdinalIgnoreCase) ||
             locale.StartsWith("en_", StringComparison.OrdinalIgnoreCase) ||
             locale.StartsWith("en-", StringComparison.OrdinalIgnoreCase)))
        {
            return EnglishLocale;
        }

        return DefaultLocale;
    }

    /// <summary>按当前语言查找本地化键对应的译文。</summary>
    /// <param name="key">本地化键名。</param>
    /// <returns>对应的本地化文本。</returns>
    public static string Tr(string key) => TranslationServer.Translate(key).ToString();

    /// <summary>按当前语言查找本地化模板并套用复合格式参数。</summary>
    /// <param name="key">本地化模板键名。</param>
    /// <param name="args">格式参数列表。</param>
    /// <returns>格式化后的本地化文本。</returns>
    public static string Fmt(string key, params object[] args)
    {
        var template = Tr(key);
        return args.Length == 0
            ? template
            : string.Format(CultureInfo.CurrentCulture, template, args);
    }

    /// <summary>切换运行时语言并在实际变更时通知监听界面刷新文案。</summary>
    /// <param name="locale">目标语言代码。</param>
    public static void SetLocale(string locale)
    {
        var normalized = NormalizeLocale(locale);
        var changed = !string.Equals(_currentLocale, normalized, StringComparison.Ordinal);
        _currentLocale = normalized;
        TranslationServer.SetLocale(normalized);
        if (changed)
        {
            LocaleChanged?.Invoke();
        }
    }
}
