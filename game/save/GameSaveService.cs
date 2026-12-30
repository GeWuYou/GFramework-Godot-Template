using System.Text.Json;
using GFramework.Core.Abstractions.Storage;
using GFramework.Game.Abstractions.Data;
using GFramework.Game.Data;
using GFramework.Game.Storage;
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
///     <see cref="GuardedDocumentSlot{T}" /> 与 <see cref="GuardedSaveWorkflow" /> 内置防抖合并写入的版本化检查点持久化服务
///     （零原始 <c>System.IO.File</c> 写入）。
/// </summary>
internal sealed class GameSaveService : IDisposable, IAsyncDisposable
{
    internal const string CheckpointSlotId = "checkpoint";
    private const string CheckpointDocumentKey = "checkpoint.json";
    private static readonly Task<DocumentSaveResult?> NoopAutosaveTask = Task.FromResult<DocumentSaveResult?>(null);

    private readonly GuardedDocumentSlot<GameRunCheckpoint> _checkpointSlot;
    private readonly GuardedSaveWorkflow _workflow;

    internal GameSaveService(IStorage documents)
    {
        ArgumentNullException.ThrowIfNull(documents);

        var scopedStorage = new ScopedStorage(documents, "saves");
        var store = VersionedDocumentStore.CreateUtf8(
            scopedStorage,
            CheckpointDocumentKey,
            SerializeCheckpointUtf8,
            ParseCheckpointUtf8);
        _checkpointSlot = new GuardedDocumentSlot<GameRunCheckpoint>(store)
        {
            CoalesceDebounceOptions = new AutoSaveDebounceOptions(
                IdleSeconds: 1.5,
                MinIntervalSeconds: 4.0,
                MaxDirtyAgeSeconds: 15.0)
        };
        _workflow = new GuardedSaveWorkflow()
            .RegisterSlot(CheckpointSlotId, _checkpointSlot, ownsSlot: false);
    }

    /// <summary>获取当前是否存在尚未预约刷盘的脏检查点状态。</summary>
    internal bool HasPendingAutosave => _checkpointSlot.IsCoalescedDirty;

    /// <summary>标记检查点状态为脏，供防抖策略在静默窗口或高优先级事件时合并刷盘。</summary>
    internal void MarkCheckpointDirty(bool highPriority = false) =>
        _ = _checkpointSlot.MarkDirty(highPriority);

    /// <summary>按确定性帧步长推进防抖计时器；满足刷盘条件时通过槽位合并通道执行静默保存。</summary>
    internal Task<DocumentSaveResult?> TickAutosaveAsync(
        double deltaSeconds,
        Func<GameRunCheckpoint> snapshotProvider,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshotProvider);
        return TryDispatchCoalescedSaveAsync(deltaSeconds, snapshotProvider, highPriority: false, cancellationToken);
    }

    /// <summary>立即尝试预约并刷出待保存的脏检查点（用于暂停、切场景或退出前的高优先级兜底保存）。</summary>
    internal Task<DocumentSaveResult?> FlushPendingAutosaveAsync(
        Func<GameRunCheckpoint> snapshotProvider,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshotProvider);
        if (!_checkpointSlot.IsCoalescedDirty)
        {
            return NoopAutosaveTask;
        }

        return TryDispatchCoalescedSaveAsync(0.0, snapshotProvider, highPriority: true, cancellationToken);
    }

    /// <summary>加载检查点槽位并刷新其指纹状态；文件不存在时返回 <see langword="null" />。</summary>
    internal async Task<GameRunCheckpoint?> LoadCheckpointAsync(CancellationToken cancellationToken = default)
    {
        var result = await _workflow
            .LoadSlotAsync<GameRunCheckpoint>(CheckpointSlotId, cancellationToken)
            .ConfigureAwait(true);
        return result.Status == DocumentLoadStatus.Valid ? result.Value : null;
    }

    /// <summary>以乐观指纹守卫保存检查点快照，并通过槽位合并通道按修订号结算防抖状态，避免覆盖写盘期间到达的新变更。</summary>
    internal async Task<DocumentSaveResult> SaveCheckpointAsync(
        GameRunCheckpoint checkpoint,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        var result = await TryDispatchCoalescedSaveAsync(
            deltaSeconds: 0.0,
            snapshotProvider: () => checkpoint,
            highPriority: true,
            cancellationToken).ConfigureAwait(true);
        return result ?? new DocumentSaveResult(DocumentSaveStatus.Saved, _checkpointSlot.Observed?.Fingerprint);
    }

    private Task<DocumentSaveResult?> TryDispatchCoalescedSaveAsync(
        double deltaSeconds,
        Func<GameRunCheckpoint> snapshotProvider,
        bool highPriority,
        CancellationToken cancellationToken)
    {
        if (highPriority)
        {
            _ = _checkpointSlot.MarkDirty(highPriority: true);
        }

        DocumentSaveResult? result = null;
        if (!_checkpointSlot.TryStepCoalescedSave(
                deltaSeconds,
                snapshotProvider,
                onCompleted: r => Volatile.Write(ref result, r)))
        {
            return NoopAutosaveTask;
        }

        return AwaitCoalescedFlushAsync(() => Volatile.Read(ref result), cancellationToken);
    }

    private async Task<DocumentSaveResult?> AwaitCoalescedFlushAsync(
        Func<DocumentSaveResult?> readResult,
        CancellationToken cancellationToken)
    {
        try
        {
            await _checkpointSlot.FlushCoalescedWritesAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested && readResult() is { } completed)
        {
            return completed;
        }

        return readResult();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            _checkpointSlot.Dispose();
        }
        finally
        {
            _workflow.Dispose();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        try
        {
            await _checkpointSlot.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            await _workflow.DisposeAsync().ConfigureAwait(false);
        }
    }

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
