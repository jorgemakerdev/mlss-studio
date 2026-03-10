using System.Globalization;
using System.Net.Sockets;
using System.Text;

namespace MlssStudio.App.Services;

public sealed class MgbaGdbClient : IMgbaGdbClient, IDisposable
{
    private const string DefaultHost = "127.0.0.1";
    private const int DefaultPort = 2345;
    private const uint RoomAddress1 = 0x02001E90;
    private const uint RoomAddress2 = 0x02001E9C;
    private const uint MarioXAddress = 0x02006C14;
    private const uint MarioYAddress = 0x02006C18;
    private const uint LuigiXAddress = 0x02006FB0;
    private const uint LuigiYAddress = 0x02006FB4;
    private static readonly TimeSpan InitialConnectDelay = TimeSpan.FromMilliseconds(750);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(350);
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan IoTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan InitialPacketProbeTimeout = TimeSpan.FromMilliseconds(250);
    private const int MaxConnectAttempts = 8;
    private const int MaxPacketPayloadLength = 64 * 1024;
    private const int MaxPacketSendAttempts = 3;

    private readonly string _host;
    private readonly int _port;
    private readonly object _sync = new();
    private readonly SemaphoreSlim _commandGate = new(1, 1);

    private TcpClient? _client;
    private NetworkStream? _stream;

    public MgbaGdbClient(string host = DefaultHost, int port = DefaultPort)
    {
        _host = host;
        _port = port;
    }

    public async Task<MgbaGdbCommandResult> WriteSelectedRoomAndContinueAsync(
        ushort roomId,
        Func<string?>? abortReasonProvider = null,
        CancellationToken ct = default)
    {
        await _commandGate.WaitAsync(ct);
        try
        {
            await EnsureConnectedAsync(abortReasonProvider, ct);

            var encodedValue = EncodeUInt16LittleEndian(roomId);

            var firstReply = await SendCommandExpectReplyAsync(
                BuildWriteMemoryPayload(RoomAddress1, encodedValue),
                ct);
            if (!string.Equals(firstReply, "OK", StringComparison.Ordinal))
            {
                return Failure($"mGBA GDB write failed at 0x{RoomAddress1:x8}: {firstReply}", firstReply);
            }

            var secondReply = await SendCommandExpectReplyAsync(
                BuildWriteMemoryPayload(RoomAddress2, encodedValue),
                ct);
            if (!string.Equals(secondReply, "OK", StringComparison.Ordinal))
            {
                return Failure($"mGBA GDB write failed at 0x{RoomAddress2:x8}: {secondReply}", secondReply);
            }

            await SendContinueAsync(ct);
            return new MgbaGdbCommandResult
            {
                Success = true,
                StatusMessage = $"Spawn room rewritten to #{roomId} on mGBA.",
                LastReply = secondReply
            };
        }
        catch (MgbaInitializationFailedException ex)
        {
            Disconnect();
            return Failure(ex.Message, suppressErrorDialog: true);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or SocketException or TimeoutException)
        {
            Disconnect();
            return Failure($"mGBA GDB command failed: {ex.Message}");
        }
        catch (OperationCanceledException)
        {
            Disconnect();
            return Failure("mGBA GDB command was cancelled.", suppressErrorDialog: true);
        }
        finally
        {
            _commandGate.Release();
        }
    }

    public async Task<MgbaGdbCommandResult> WriteDebugSpawnAndContinueAsync(
        MgbaDebugSpawnRequest request,
        Func<string?>? abortReasonProvider = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await _commandGate.WaitAsync(ct);
        try
        {
            await EnsureConnectedAsync(abortReasonProvider, ct);
            var writes = new (uint Address, string Value)[]
            {
                (RoomAddress1, EncodeUInt16LittleEndian(request.RoomId)),
                (RoomAddress2, EncodeUInt16LittleEndian(request.RoomId)),
                (MarioXAddress, EncodePosition(request.MarioX)),
                (MarioYAddress, EncodePosition(request.MarioY)),
                (LuigiXAddress, EncodePosition(request.LuigiX)),
                (LuigiYAddress, EncodePosition(request.LuigiY))
            };

            var previousValues = new string[writes.Length];
            for (var i = 0; i < writes.Length; i++)
            {
                previousValues[i] = await ReadMemoryAsync(writes[i].Address, writes[i].Value.Length / 2, ct);
            }

            for (var i = 0; i < writes.Length; i++)
            {
                var write = writes[i];
                var reply = await SendCommandExpectReplyAsync(
                    BuildWriteMemoryPayload(write.Address, write.Value),
                    ct);
                if (!string.Equals(reply, "OK", StringComparison.Ordinal))
                {
                    await TryRollbackAsync(writes, previousValues, i - 1, ct);
                    return Failure($"mGBA GDB write failed at 0x{write.Address:x8}: {reply}. Previous values were restored where possible.", reply);
                }

                var verified = await ReadMemoryAsync(write.Address, write.Value.Length / 2, ct);
                if (!string.Equals(verified, write.Value, StringComparison.OrdinalIgnoreCase))
                {
                    await TryRollbackAsync(writes, previousValues, i, ct);
                    return Failure($"mGBA GDB verification failed at 0x{write.Address:x8}. Previous values were restored where possible.", verified);
                }
            }

            await SendContinueAsync(ct);
            return new MgbaGdbCommandResult
            {
                Success = true,
                StatusMessage = $"Debug spawn sent to room #{request.RoomId}.",
                LastReply = "OK"
            };
        }
        catch (MgbaInitializationFailedException ex)
        {
            Disconnect();
            return Failure(ex.Message, suppressErrorDialog: true);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or SocketException or TimeoutException or OverflowException)
        {
            Disconnect();
            return Failure($"mGBA GDB command failed: {ex.Message}");
        }
        catch (OperationCanceledException)
        {
            Disconnect();
            return Failure("mGBA GDB command was cancelled.", suppressErrorDialog: true);
        }
        finally
        {
            _commandGate.Release();
        }
    }

    public void Dispose()
    {
        Disconnect();
        _commandGate.Dispose();
    }

    private async Task EnsureConnectedAsync(Func<string?>? abortReasonProvider, CancellationToken ct)
    {
        lock (_sync)
        {
            if (_client is { Connected: true } && _stream is not null)
            {
                return;
            }
        }

        Exception? lastFailure = null;

        for (var attempt = 0; attempt < MaxConnectAttempts; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            ThrowIfInitializationFailed(abortReasonProvider);

            if (attempt == 0)
            {
                await DelayWithAbortChecksAsync(InitialConnectDelay, abortReasonProvider, ct);
            }
            else
            {
                await DelayWithAbortChecksAsync(RetryDelay, abortReasonProvider, ct);
            }

            ThrowIfInitializationFailed(abortReasonProvider);

            var client = new TcpClient();
            try
            {
                await ConnectWithTimeoutAsync(client, _host, _port, ct);

                var stream = client.GetStream();
                stream.ReadTimeout = (int)IoTimeout.TotalMilliseconds;
                stream.WriteTimeout = (int)IoTimeout.TotalMilliseconds;

                await InitializeSessionAsync(stream, ct);

                lock (_sync)
                {
                    Disconnect();
                    _client = client;
                    _stream = stream;
                }

                return;
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or SocketException or TimeoutException)
            {
                lastFailure = ex;
                client.Dispose();
            }
        }

        throw new IOException(
            $"Unable to connect to the mGBA GDB server at {_host}:{_port} after {MaxConnectAttempts} attempts. {lastFailure?.Message}",
            lastFailure);
    }

    private async Task<string> SendCommandExpectReplyAsync(string payload, CancellationToken ct)
    {
        var stream = GetRequiredStream();
        return await SendCommandExpectReplyAsync(stream, payload, ct);
    }

    private static async Task<string> SendCommandExpectReplyAsync(NetworkStream stream, string payload, CancellationToken ct)
    {
        await WritePacketExpectAckAsync(stream, payload, ct);
        var reply = await ReadPacketAsync(stream, ct);
        await WriteSingleByteAsync(stream, (byte)'+', ct);
        return reply;
    }

    private async Task SendContinueAsync(CancellationToken ct)
    {
        var stream = GetRequiredStream();
        await WritePacketExpectAckAsync(stream, "c", ct);
    }

    private static string BuildWriteMemoryPayload(uint address, string encodedValue)
    {
        var byteCount = encodedValue.Length / 2;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"M{address:x},{byteCount:x}:{encodedValue}");
    }

    private static string EncodeUInt16LittleEndian(ushort value)
    {
        var low = (byte)(value & 0xFF);
        var high = (byte)((value >> 8) & 0xFF);
        return $"{low:x2}{high:x2}";
    }

    private static string EncodePosition(int pixelValue)
    {
        var fixedPoint = checked((uint)Math.Max(0, pixelValue) << 8);
        return string.Concat(
            (fixedPoint & 0xFF).ToString("x2", CultureInfo.InvariantCulture),
            ((fixedPoint >> 8) & 0xFF).ToString("x2", CultureInfo.InvariantCulture),
            ((fixedPoint >> 16) & 0xFF).ToString("x2", CultureInfo.InvariantCulture),
            ((fixedPoint >> 24) & 0xFF).ToString("x2", CultureInfo.InvariantCulture));
    }

    private async Task<string> ReadMemoryAsync(uint address, int byteCount, CancellationToken ct)
    {
        var reply = await SendCommandExpectReplyAsync(
            string.Create(CultureInfo.InvariantCulture, $"m{address:x},{byteCount:x}"),
            ct);
        if (reply.Length != byteCount * 2 || reply.Any(ch => !Uri.IsHexDigit(ch)))
        {
            throw new InvalidDataException($"Invalid GDB memory response for 0x{address:x8}: {reply}");
        }

        return reply.ToLowerInvariant();
    }

    private async Task TryRollbackAsync(
        IReadOnlyList<(uint Address, string Value)> writes,
        IReadOnlyList<string> previousValues,
        int lastWrittenIndex,
        CancellationToken ct)
    {
        for (var i = Math.Min(lastWrittenIndex, writes.Count - 1); i >= 0; i--)
        {
            try
            {
                _ = await SendCommandExpectReplyAsync(
                    BuildWriteMemoryPayload(writes[i].Address, previousValues[i]),
                    ct);
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or SocketException or TimeoutException)
            {
                return;
            }
        }
    }

    private NetworkStream GetRequiredStream()
    {
        lock (_sync)
        {
            return _stream ?? throw new InvalidOperationException("mGBA GDB client is not connected.");
        }
    }

    private static async Task WritePacketAsync(NetworkStream stream, string payload, CancellationToken ct)
    {
        var packet = $"${payload}#{ComputeChecksum(payload)}";
        var bytes = Encoding.ASCII.GetBytes(packet);
        await stream.WriteAsync(bytes, ct);
    }

    private static async Task WritePacketExpectAckAsync(NetworkStream stream, string payload, CancellationToken ct)
    {
        for (var attempt = 0; attempt < MaxPacketSendAttempts; attempt++)
        {
            await WritePacketAsync(stream, payload, ct);
            var ack = await ReadSingleByteAsync(stream, ct);
            if (ack == '+')
            {
                return;
            }

            if (ack != '-')
            {
                throw new InvalidOperationException($"Unexpected GDB ACK byte '{(char)ack}'.");
            }
        }

        throw new IOException("GDB server rejected the packet after multiple retransmission attempts.");
    }

    private static string ComputeChecksum(string payload)
    {
        var checksum = 0;
        foreach (var ch in payload)
        {
            checksum = (checksum + ch) & 0xFF;
        }

        return checksum.ToString("x2", CultureInfo.InvariantCulture);
    }

    private static async Task ExpectAckAsync(NetworkStream stream, CancellationToken ct)
    {
        var ack = await ReadSingleByteAsync(stream, ct);
        if (ack != '+')
        {
            throw new InvalidOperationException($"Unexpected GDB ACK byte '{(char)ack}'.");
        }
    }

    private static async Task<string> ReadPacketAsync(NetworkStream stream, CancellationToken ct)
    {
        while (true)
        {
            var marker = await ReadSingleByteAsync(stream, ct);
            if (marker == '$')
            {
                break;
            }

            if (marker == '+')
            {
                continue;
            }

            throw new InvalidOperationException($"Unexpected GDB packet marker '{(char)marker}'.");
        }

        return await ReadPacketPayloadAsync(stream, ct);
    }

    private static async Task<byte> ReadSingleByteAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[1];
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(IoTimeout);

        try
        {
            var read = await stream.ReadAsync(buffer, timeoutCts.Token);
            if (read == 0)
            {
                throw new IOException("The mGBA GDB server closed the connection.");
            }

            return buffer[0];
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException("Timed out waiting for a response from the mGBA GDB server.");
        }
    }

    private static Task WriteSingleByteAsync(NetworkStream stream, byte value, CancellationToken ct)
    {
        return stream.WriteAsync(new[] { value }, ct).AsTask();
    }

    private static async Task ConnectWithTimeoutAsync(TcpClient client, string host, int port, CancellationToken ct)
    {
        using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        connectCts.CancelAfter(ConnectTimeout);

        try
        {
            await client.ConnectAsync(host, port, connectCts.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException("Timed out waiting for the mGBA GDB server.");
        }
    }

    private static async Task InitializeSessionAsync(NetworkStream stream, CancellationToken ct)
    {
        var initialPacket = await TryReadInitialPacketAsync(stream, ct);
        if (initialPacket is not null)
        {
            await WriteSingleByteAsync(stream, (byte)'+', ct);
            return;
        }

        _ = await SendCommandExpectReplyAsync(stream, "?", ct);
    }

    private static async Task<string?> TryReadInitialPacketAsync(NetworkStream stream, CancellationToken ct)
    {
        var marker = await TryReadSingleByteAsync(stream, InitialPacketProbeTimeout, ct);
        if (!marker.HasValue)
        {
            return null;
        }

        while (marker.HasValue)
        {
            if (marker.Value == '$')
            {
                return await ReadPacketPayloadAsync(stream, ct);
            }

            if (marker.Value == '+')
            {
                marker = await TryReadSingleByteAsync(stream, InitialPacketProbeTimeout, ct);
                continue;
            }

            throw new InvalidOperationException($"Unexpected GDB packet marker '{(char)marker.Value}'.");
        }

        return null;
    }

    private static async Task<byte?> TryReadSingleByteAsync(NetworkStream stream, TimeSpan timeout, CancellationToken ct)
    {
        var buffer = new byte[1];
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);

        try
        {
            var read = await stream.ReadAsync(buffer, timeoutCts.Token);
            if (read == 0)
            {
                throw new IOException("The mGBA GDB server closed the connection.");
            }

            return buffer[0];
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }

    private static async Task<string> ReadPacketPayloadAsync(NetworkStream stream, CancellationToken ct)
    {
        var payloadBuilder = new StringBuilder();
        while (true)
        {
            var next = await ReadSingleByteAsync(stream, ct);
            if (next == '#')
            {
                break;
            }

            if (payloadBuilder.Length >= MaxPacketPayloadLength)
            {
                throw new InvalidDataException("GDB packet exceeds the configured payload limit.");
            }

            payloadBuilder.Append((char)next);
        }

        var checksumBytes = new[]
        {
            (char)await ReadSingleByteAsync(stream, ct),
            (char)await ReadSingleByteAsync(stream, ct)
        };

        var payload = payloadBuilder.ToString();
        var expectedChecksum = ComputeChecksum(payload);
        var receivedChecksum = new string(checksumBytes);

        if (!string.Equals(expectedChecksum, receivedChecksum, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"GDB checksum mismatch. Expected {expectedChecksum}, received {receivedChecksum}.");
        }

        return payload;
    }

    private void Disconnect()
    {
        lock (_sync)
        {
            _stream?.Dispose();
            _client?.Dispose();
            _stream = null;
            _client = null;
        }
    }

    private static void ThrowIfInitializationFailed(Func<string?>? abortReasonProvider)
    {
        var abortReason = abortReasonProvider?.Invoke();
        if (!string.IsNullOrWhiteSpace(abortReason))
        {
            throw new MgbaInitializationFailedException(abortReason);
        }
    }

    private static async Task DelayWithAbortChecksAsync(
        TimeSpan delay,
        Func<string?>? abortReasonProvider,
        CancellationToken ct)
    {
        var remaining = delay;
        var slice = TimeSpan.FromMilliseconds(100);

        while (remaining > TimeSpan.Zero)
        {
            ThrowIfInitializationFailed(abortReasonProvider);

            var nextSlice = remaining < slice ? remaining : slice;
            await Task.Delay(nextSlice, ct);
            remaining -= nextSlice;
        }
    }

    private static MgbaGdbCommandResult Failure(string statusMessage, string lastReply = "", bool suppressErrorDialog = false)
    {
        return new MgbaGdbCommandResult
        {
            Success = false,
            StatusMessage = statusMessage,
            LastReply = lastReply,
            SuppressErrorDialog = suppressErrorDialog
        };
    }

    private sealed class MgbaInitializationFailedException(string message) : InvalidOperationException(message);
}
