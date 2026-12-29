using GFramework.Godot.Audio;
using Godot;
using TemplateGame.Settings;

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

/// <summary>设置页音频滑块拖拽松手后的试听总线类别。</summary>
public enum AudioPreviewChannel
{
    /// <summary>战斗/世界音效总线试听。</summary>
    Sfx = 0,

    /// <summary>界面交互音效总线试听。</summary>
    Ui = 1,

    /// <summary>环境音景总线试听。</summary>
    Ambient = 2
}

/// <summary>
///     轻量级多总线音频服务：基于 <see cref="GodotAudioService" /> 管理 UI/Combat/Ambient 声道池与程序化 PCM16 合成音效。
/// </summary>
public sealed partial class GameAudioService : GodotAudioService
{
    /// <summary>程序化音效采样率（Hz）。</summary>
    public const int ProceduralSampleRate = 22050;

    internal const string UiHover = "ui.hover";
    internal const string UiClick = "ui.click";
    internal const string UiBack = "ui.back";
    internal const string UiDisabled = "ui.disabled";
    internal const string UiFocus = "ui.focus";
    private const string SfxPreviewCueId = "preview.sfx";
    private const string AmbientPreviewCueId = "preview.ambient";
    private const string AmbientPreviewGroup = "ambient_preview";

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

    /// <summary>播放音频滑块拖拽结束后的对应总线试听提示音。</summary>
    /// <param name="channel">目标试听总线类别。</param>
    public void PlaySliderPreview(AudioPreviewChannel channel)
    {
        if (channel == AudioPreviewChannel.Ui)
        {
            Play(UiCue.Click);
            return;
        }

        var isAmbient = channel == AudioPreviewChannel.Ambient;
        var cueId = isAmbient ? AmbientPreviewCueId : SfxPreviewCueId;
        if (!HasSfx(cueId))
        {
            RegisterSfx(cueId, CreatePreviewStream(channel));
        }

        _ = PlaySfx(
            cueId,
            voiceGroup: isAmbient ? AmbientPreviewGroup : AudioVoiceGroups.Combat,
            minIntervalMsec: 80UL,
            gainDb: isAmbient ? -6.0f : -4.0f,
            pitchJitter: 0.0f,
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

    /// <summary>为音频设置试听合成确定性的 22050Hz 单声道 16-bit PCM 音频流。</summary>
    /// <param name="channel">试听总线类别。</param>
    /// <returns>新建的单声道 PCM16 音频流。</returns>
    public static AudioStreamWav CreatePreviewStream(AudioPreviewChannel channel)
    {
        var synth = new ProceduralAudio(ProceduralSampleRate);
        return channel switch
        {
            AudioPreviewChannel.Ambient => synth.SynthesizeTone(0.18, 260.0, 310.0, gain: 0.18, noiseMix: 0.14),
            AudioPreviewChannel.Sfx => synth.SynthesizeTone(0.11, 380.0, 220.0, gain: 0.28, noiseMix: 0.12),
            _ => CreateCueStream(UiCue.Click)
        };
    }

    /// <inheritdoc />
    protected override void OnAudioReady()
    {
        base.OnAudioReady();
        RegisterSfx(UiHover, CreateCueStream(UiCue.Hover));
        RegisterSfx(UiFocus, CreateCueStream(UiCue.Hover));
        RegisterSfx(UiClick, CreateCueStream(UiCue.Click));
        RegisterSfx(UiBack, CreateCueStream(UiCue.Back));
        RegisterSfx(UiDisabled, CreateCueStream(UiCue.Back));
        RegisterSfx(SfxPreviewCueId, CreatePreviewStream(AudioPreviewChannel.Sfx));
        RegisterSfx(AmbientPreviewCueId, CreatePreviewStream(AudioPreviewChannel.Ambient));
    }

    private static string ToCueId(UiCue cue) => cue switch
    {
        UiCue.Hover => UiHover,
        UiCue.Back => UiBack,
        _ => UiClick
    };

    private static GodotAudioServiceOptions CreateOptions()
    {
        var options = GodotAudioServiceOptions.FromBusMap(GameSettingsService.AudioBuses);
        options.VoiceGroups =
        [
            new AudioVoiceGroupConfig(AudioVoiceGroups.Interface, 4, GameSettingsService.AudioBuses.GetPrimaryUiBusName()),
            new AudioVoiceGroupConfig(AudioVoiceGroups.Combat, 6, GameSettingsService.AudioBuses.GetPrimarySfxBusName()),
            new AudioVoiceGroupConfig(AmbientPreviewGroup, 2, GameSettingsService.AudioBuses.GetPrimaryAmbientBusName())
        ];
        options.DefaultCrossfadeSeconds = 0.6f;
        options.DefaultStopFadeSeconds = 0.3f;
        options.PitchRngSeed = 0x2468ACE1u;
        return options;
    }
}
