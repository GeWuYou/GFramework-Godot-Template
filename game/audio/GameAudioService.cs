using GFramework.Godot.Audio;
using Godot;

namespace TemplateGame.Audio;

/// <summary>界面交互程序化音效键枚举。</summary>
public enum UiCue
{
    /// <summary>按钮悬停提示音。</summary>
    Hover = 0,

    /// <summary>按钮点击确认音。</summary>
    Click = 1,

    /// <summary>关闭或返回提示音。</summary>
    Back = 2
}

/// <summary>
///     轻量级多总线音频服务：基于 <see cref="GodotAudioService" /> 管理 UI 交互声道池与程序化 PCM16 合成音效。
/// </summary>
public sealed partial class GameAudioService : GodotAudioService
{
    /// <summary>程序化音效采样率（Hz）。</summary>
    public const int ProceduralSampleRate = 22050;

    private const string HoverCueId = "ui.hover";
    private const string ClickCueId = "ui.click";
    private const string BackCueId = "ui.back";
    private const string DisabledCueId = "ui.disabled";

    /// <summary>初始化分组声道池与默认音频配置。</summary>
    public GameAudioService()
        : base(CreateOptions())
    {
    }

    /// <summary>播放指定界面交互音效。</summary>
    /// <param name="cue">界面音效类型。</param>
    public void Play(UiCue cue)
    {
        var cueId = ToCueId(cue);
        if (!HasSfx(cueId))
        {
            RegisterSfx(cueId, CreateCueStream(cue));
        }

        var (minIntervalMs, gainDb, pitchJitter) = cue switch
        {
            UiCue.Hover => (60UL, -8.0f, 0.02f),
            UiCue.Back => (45UL, -5.0f, 0.0f),
            _ => (40UL, -4.5f, 0.0f)
        };

        _ = PlaySfx(
            cueId,
            voiceGroup: AudioVoiceGroups.Interface,
            minIntervalMsec: minIntervalMs,
            gainDb: gainDb,
            pitchJitter: pitchJitter,
            priority: 1);
    }

    /// <summary>为指定界面音效合成确定性的 22050Hz 单声道 16-bit PCM 音频流。</summary>
    /// <param name="cue">界面音效类型。</param>
    /// <returns>新建的单声道 PCM16 音频流。</returns>
    public static AudioStreamWav CreateCueStream(UiCue cue)
    {
        var synth = new ProceduralAudio(ProceduralSampleRate);
        return cue switch
        {
            UiCue.Hover => synth.SynthesizeTone(0.055, 620.0, 760.0, gain: 0.16, noiseMix: 0.04),
            UiCue.Back => synth.SynthesizeTone(0.095, 520.0, 340.0, gain: 0.22, noiseMix: 0.05),
            _ => synth.SynthesizeTone(0.075, 480.0, 680.0, gain: 0.24, noiseMix: 0.06)
        };
    }

    /// <inheritdoc />
    protected override void OnAudioReady()
    {
        base.OnAudioReady();
        RegisterSfx(HoverCueId, CreateCueStream(UiCue.Hover));
        RegisterSfx(ClickCueId, CreateCueStream(UiCue.Click));
        RegisterSfx(BackCueId, CreateCueStream(UiCue.Back));
        RegisterSfx(DisabledCueId, CreateCueStream(UiCue.Back));
    }

    private static string ToCueId(UiCue cue) => cue switch
    {
        UiCue.Hover => HoverCueId,
        UiCue.Back => BackCueId,
        _ => ClickCueId
    };

    private static GodotAudioServiceOptions CreateOptions() => new()
    {
        VoiceGroups =
        [
            new AudioVoiceGroupConfig(AudioVoiceGroups.Interface, 4, "UI"),
            new AudioVoiceGroupConfig(AudioVoiceGroups.Combat, 6, "SFX")
        ],
        EnableAmbientChannel = true,
        DefaultCrossfadeSeconds = 0.6f,
        DefaultStopFadeSeconds = 0.3f,
        SilentDb = -72f,
        PitchRngSeed = 0x2468ACE1u
    };
}
