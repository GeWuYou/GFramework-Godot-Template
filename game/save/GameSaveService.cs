using System.Text.Json;
using GFramework.Core.Abstractions.Storage;
using GFramework.Game.Abstractions.Data;
using GFramework.Game.Data;
using GFramework.Game.Storage;
using GFramework.Gameplay.Common.Persistence;
using TemplateGame.Settings;

namespace TemplateGame.Save;

/// <summary>
///     零反射版本化局内检查点快照模型（经 <see cref="GameSettingsJsonContext" /> 源生成序列化）。
/// </summary>
/// <param name="Version">文档架构版本号（当前为 <c>1</c>）。</param>
/// <param name="Turn">当前回合数。</param>
/// <param name="Score">当前分数。</param>
/// <param name="Lives">剩余生命值。</param>
internal sealed record GameRunCheckpoint(
    int Version,
    int Turn,
    int Score,
    int Lives)
{
    /// <summary>当前支持的检查点文档版本号。</summary>
    internal const int CurrentVersion = 1;
}

/// <summary>
///     基于 <see cref="ScopedStorage" />、<see cref="VersionedDocumentStore{T}" />、
///     <see cref="GuardedSaveWorkflow" /> 与 <see cref="DirtyFlushDebouncePolicy" /> 的版本化检查点持久化服务
///     （零原始 <c>System.IO.File</c> 写入）。
/// </summary>
internal sealed class GameSaveService : IDisposable
{
    internal const string CheckpointSlotId = "checkpoint";
    private const string CheckpointDocumentKey = "checkpoint.json";
    private static readonly Task<DocumentSaveResult?> NoopAutosaveTask = Task.FromResult<DocumentSaveResult?>(null);

    private readonly GuardedSaveWorkflow _workflow;
    private readonly DirtyFlushDebouncePolicy _autosaveDebounce = new(new DirtyFlushDebounceOptions(
        IdleSeconds: 1.5,
        MinIntervalSeconds: 4.0,
        MaxDirtyAgeSeconds: 15.0));
    private bool _loaded;

    internal GameSaveService(IStorage documents)
    {
        ArgumentNullException.ThrowIfNull(documents);

        var scopedStorage = new ScopedStorage(documents, "saves");
        var store = VersionedDocumentStore.CreateUtf8(
            scopedStorage,
            CheckpointDocumentKey,
            SerializeCheckpointUtf8,
            ParseCheckpointUtf8);
        var slot = new GuardedDocumentSlot<GameRunCheckpoint>(store);
        _workflow = new GuardedSaveWorkflow().RegisterSlot(CheckpointSlotId, slot);
    }

    /// <summary>获取当前是否存在尚未预约刷盘的脏检查点状态。</summary>
    internal bool HasPendingAutosave => _autosaveDebounce.IsDirty;

    /// <summary>标记检查点状态为脏，供防抖策略在静默窗口或高优先级事件时合并刷盘。</summary>
    internal void MarkCheckpointDirty(bool highPriority = false) => _autosaveDebounce.MarkDirty(highPriority);

    /// <summary>按确定性帧步长推进防抖计时器；满足刷盘条件时预约当前脏修订号并执行静默保存。</summary>
    internal Task<DocumentSaveResult?> TickAutosaveAsync(
        double deltaSeconds,
        Func<GameRunCheckpoint> snapshotProvider,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshotProvider);
        if (!_autosaveDebounce.ShouldFlush(deltaSeconds))
        {
            return NoopAutosaveTask;
        }

        return FlushReservedAutosaveAsync(snapshotProvider, cancellationToken);
    }

    /// <summary>立即尝试预约并刷出待保存的脏检查点（用于暂停、切场景或退出前的高优先级兜底保存）。</summary>
    internal Task<DocumentSaveResult?> FlushPendingAutosaveAsync(
        Func<GameRunCheckpoint> snapshotProvider,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshotProvider);
        if (!_autosaveDebounce.IsDirty)
        {
            return NoopAutosaveTask;
        }

        return FlushReservedAutosaveAsync(snapshotProvider, cancellationToken);
    }

    /// <summary>加载检查点槽位并刷新其指纹状态；文件不存在时返回 <see langword="null" />。</summary>
    internal async Task<GameRunCheckpoint?> LoadCheckpointAsync(CancellationToken cancellationToken = default)
    {
        var result = await _workflow
            .LoadSlotAsync<GameRunCheckpoint>(CheckpointSlotId, cancellationToken)
            .ConfigureAwait(true);
        _loaded = true;
        return result.Status == DocumentLoadStatus.Valid ? result.Value : null;
    }

    /// <summary>以乐观指纹守卫保存检查点快照。</summary>
    internal async Task<DocumentSaveResult> SaveCheckpointAsync(
        GameRunCheckpoint checkpoint,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        var reserved = _autosaveDebounce.TryReserveFlush(out var revision);
        try
        {
            var result = await SaveCheckpointCoreAsync(checkpoint, cancellationToken).ConfigureAwait(true);
            if (reserved)
            {
                if (result.Succeeded)
                {
                    _autosaveDebounce.NotifyFlushSucceeded(revision);
                }
                else
                {
                    _autosaveDebounce.NotifyFlushFailed(revision);
                }
            }

            return result;
        }
        catch
        {
            if (reserved)
            {
                _autosaveDebounce.NotifyFlushFailed(revision);
            }

            throw;
        }
    }

    private async Task<DocumentSaveResult?> FlushReservedAutosaveAsync(
        Func<GameRunCheckpoint> snapshotProvider,
        CancellationToken cancellationToken)
    {
        if (!_autosaveDebounce.TryReserveFlush(out var revision))
        {
            return null;
        }

        try
        {
            var result = await SaveCheckpointCoreAsync(snapshotProvider(), cancellationToken).ConfigureAwait(true);
            if (result.Succeeded)
            {
                _autosaveDebounce.NotifyFlushSucceeded(revision);
            }
            else
            {
                _autosaveDebounce.NotifyFlushFailed(revision);
            }

            return result;
        }
        catch
        {
            _autosaveDebounce.NotifyFlushFailed(revision);
            throw;
        }
    }

    private async Task<DocumentSaveResult> SaveCheckpointCoreAsync(
        GameRunCheckpoint checkpoint,
        CancellationToken cancellationToken)
    {
        if (!_loaded)
        {
            _ = await _workflow
                .LoadSlotAsync<GameRunCheckpoint>(CheckpointSlotId, cancellationToken)
                .ConfigureAwait(true);
            _loaded = true;
        }

        return await _workflow
            .SaveSlotAsync(CheckpointSlotId, checkpoint, cancellationToken: cancellationToken)
            .ConfigureAwait(true);
    }

    /// <inheritdoc />
    public void Dispose() => _workflow.Dispose();

    private static ReadOnlyMemory<byte> SerializeCheckpointUtf8(GameRunCheckpoint value) =>
        JsonSerializer.SerializeToUtf8Bytes(value, GameSettingsJsonContext.Default.GameRunCheckpoint);

    private static DocumentParseResult<GameRunCheckpoint> ParseCheckpointUtf8(ReadOnlyMemory<byte> utf8)
    {
        try
        {
            var parsed = JsonSerializer.Deserialize(utf8.Span, GameSettingsJsonContext.Default.GameRunCheckpoint);
            if (parsed is null)
            {
                return DocumentParseResult.Corrupt<GameRunCheckpoint>("Checkpoint JSON deserialized to null.");
            }

            if (parsed.Version != GameRunCheckpoint.CurrentVersion)
            {
                return DocumentParseResult.IncompatibleVersion<GameRunCheckpoint>(
                    $"Unsupported checkpoint schema version: {parsed.Version}.");
            }

            return DocumentParseResult.Valid(parsed);
        }
        catch (JsonException ex)
        {
            return DocumentParseResult.Corrupt<GameRunCheckpoint>("Malformed checkpoint JSON.", ex);
        }
    }
}
