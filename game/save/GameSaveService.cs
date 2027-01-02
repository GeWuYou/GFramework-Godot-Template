using GFramework.Core.Abstractions.Storage;
using GFramework.Game.Abstractions.Data;
using GFramework.Game.Data;
using GFramework.Game.Storage;
using TemplateGame.Settings;

namespace TemplateGame.Save;

/// <summary>
///     零反射版本化局内检查点快照模型（经 <see cref="GameSettingsJsonContext" /> 与 <see cref="AotJsonDocumentCodec" /> 源生成编解码）。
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
///     基于 <see cref="ScopedStorage" />、<see cref="AotJsonDocumentCodec" /> 与
///     <see cref="CoalescedCheckpointSlot{T}" /> 的版本化检查点持久化服务
///     （内置确定性防抖、最新优先合并写入与 <c>.bak</c>/<c>.corrupt</c> 侧车保护，零原始 <c>System.IO.File</c> 写入）。
/// </summary>
internal sealed class GameSaveService : IDisposable, IAsyncDisposable
{
    private const string CheckpointDocumentKey = "checkpoint.json";
    private static readonly Task<DocumentSaveResult?> NoopAutosaveTask = Task.FromResult<DocumentSaveResult?>(null);

    private readonly CoalescedCheckpointSlot<GameRunCheckpoint> _checkpointSlot;
    private long _completedSaveCount;
    private DocumentSaveResult? _lastSaveResult;

    internal GameSaveService(IStorage documents)
    {
        ArgumentNullException.ThrowIfNull(documents);

        var scopedStorage = new ScopedStorage(documents, "saves");
        var codec = AotJsonDocumentCodec.CreateVersionedUtf8(
            GameSettingsJsonContext.Default.GameRunCheckpoint,
            static checkpoint => checkpoint.Version,
            GameRunCheckpoint.CurrentVersion,
            versionProperty: nameof(GameRunCheckpoint.Version));
        _checkpointSlot = new CoalescedCheckpointSlot<GameRunCheckpoint>(
            scopedStorage,
            CheckpointDocumentKey,
            codec,
            new CoalescedCheckpointSlotOptions<GameRunCheckpoint>
            {
                DebounceOptions = new AutoSaveDebounceOptions(
                    IdleSeconds: 1.5,
                    MinIntervalSeconds: 4.0,
                    MaxDirtyAgeSeconds: 15.0),
                PreserveBackupSnapshot = true,
                PreserveCorruptSnapshot = true,
                OnSaveCompleted = RecordSaveResult
            });
    }

    /// <summary>获取当前是否存在尚未预约刷盘的脏检查点状态。</summary>
    internal bool HasPendingAutosave => _checkpointSlot.IsDirty;

    /// <summary>标记检查点状态为脏，供防抖策略在静默窗口或高优先级事件时合并刷盘。</summary>
    internal void MarkCheckpointDirty(bool highPriority = false) =>
        _ = _checkpointSlot.MarkDirty(highPriority);

    /// <summary>按确定性帧步长推进防抖计时器；满足刷盘条件时通过检查点门面执行静默合并保存。</summary>
    internal Task<DocumentSaveResult?> TickAutosaveAsync(
        double deltaSeconds,
        Func<GameRunCheckpoint> snapshotProvider,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshotProvider);
        var countBefore = Volatile.Read(ref _completedSaveCount);
        if (!_checkpointSlot.TryStepAutosave(deltaSeconds, snapshotProvider))
        {
            return NoopAutosaveTask;
        }

        return AwaitFlushResultAsync(countBefore, cancellationToken);
    }

    /// <summary>立即绕过防抖窗口刷出待保存的脏检查点（用于暂停、切场景或退出前的高优先级兜底保存）。</summary>
    internal Task<DocumentSaveResult?> FlushPendingAutosaveAsync(
        Func<GameRunCheckpoint> snapshotProvider,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshotProvider);
        if (!_checkpointSlot.IsDirty && !_checkpointSlot.HasPendingWrites)
        {
            return NoopAutosaveTask;
        }

        return FlushAndReadResultAsync(snapshotProvider, cancellationToken);
    }

    /// <summary>加载检查点槽位并刷新其指纹状态；文件不存在时返回 <see langword="null" />。</summary>
    internal async Task<GameRunCheckpoint?> LoadCheckpointAsync(CancellationToken cancellationToken = default)
    {
        var result = await _checkpointSlot.LoadAsync(cancellationToken).ConfigureAwait(true);
        return result.Status == DocumentLoadStatus.Valid ? result.Value : null;
    }

    /// <summary>以乐观指纹守卫保存检查点快照，并通过槽位合并通道按修订号结算防抖状态，避免覆盖写盘期间到达的新变更。</summary>
    internal async Task<DocumentSaveResult> SaveCheckpointAsync(
        GameRunCheckpoint checkpoint,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        _ = _checkpointSlot.MarkDirty(highPriority: true);
        var result = await FlushAndReadResultAsync(() => checkpoint, cancellationToken).ConfigureAwait(true);
        return result ?? new DocumentSaveResult(DocumentSaveStatus.Saved, _checkpointSlot.Observed?.Fingerprint);
    }

    private void RecordSaveResult(DocumentSaveResult result)
    {
        Volatile.Write(ref _lastSaveResult, result);
        Interlocked.Increment(ref _completedSaveCount);
    }

    private DocumentSaveResult? ReadCompletedResultSince(long countBefore) =>
        Volatile.Read(ref _completedSaveCount) != countBefore
            ? Volatile.Read(ref _lastSaveResult)
            : null;

    private async Task<DocumentSaveResult?> AwaitFlushResultAsync(long countBefore, CancellationToken cancellationToken)
    {
        try
        {
            await _checkpointSlot.FlushAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested && ReadCompletedResultSince(countBefore) is { } completed)
        {
            return completed;
        }

        return ReadCompletedResultSince(countBefore);
    }

    private async Task<DocumentSaveResult?> FlushAndReadResultAsync(
        Func<GameRunCheckpoint> snapshotProvider,
        CancellationToken cancellationToken)
    {
        var countBefore = Volatile.Read(ref _completedSaveCount);
        try
        {
            var flushed = await _checkpointSlot
                .FlushAsync(snapshotProvider, cancellationToken: cancellationToken)
                .ConfigureAwait(true);
            return flushed ? ReadCompletedResultSince(countBefore) : null;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested && ReadCompletedResultSince(countBefore) is { } completed)
        {
            return completed;
        }
    }

    /// <inheritdoc />
    public void Dispose() => _checkpointSlot.Dispose();

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _checkpointSlot.DisposeAsync();
}
