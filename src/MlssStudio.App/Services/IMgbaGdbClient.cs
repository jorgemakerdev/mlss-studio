namespace MlssStudio.App.Services;

public interface IMgbaGdbClient
{
    Task<MgbaGdbCommandResult> WriteSelectedRoomAndContinueAsync(
        ushort roomId,
        Func<string?>? abortReasonProvider = null,
        CancellationToken ct = default);

    Task<MgbaGdbCommandResult> WriteDebugSpawnAndContinueAsync(
        MgbaDebugSpawnRequest request,
        Func<string?>? abortReasonProvider = null,
        CancellationToken ct = default)
    {
        return WriteSelectedRoomAndContinueAsync(request.RoomId, abortReasonProvider, ct);
    }
}
