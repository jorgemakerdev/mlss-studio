using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MlssStudio.App.Services;

public sealed partial class MgbaLaunchService : IMgbaLaunchService
{
    private const int SwRestore = 9;

    private readonly object _sync = new();

    private Process? _trackedProcess;
    private nint _trackedWindowHandle;

    public MgbaLaunchResult LaunchOrActivate(MgbaLaunchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.MgbaPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.SaveStatePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.RomPath);

        lock (_sync)
        {
            if (TryGetLiveTrackedProcess(out var trackedProcess))
            {
                var activated = TryActivateTrackedProcessWindow(trackedProcess);
                return new MgbaLaunchResult
                {
                    Outcome = MgbaLaunchOutcome.ActivatedExisting,
                    StatusMessage = activated
                        ? "mGBA is already running."
                        : "mGBA is already running, but its window could not be activated."
                };
            }

            try
            {
                var mgbaDirectory = Path.GetDirectoryName(request.MgbaPath);
                if (string.IsNullOrWhiteSpace(mgbaDirectory))
                {
                    throw new InvalidOperationException("mGBA executable directory is invalid.");
                }

                var startInfo = new ProcessStartInfo
                {
                    FileName = request.MgbaPath,
                    UseShellExecute = false
                };
                startInfo.ArgumentList.Add("-g");
                startInfo.ArgumentList.Add("-t");
                startInfo.ArgumentList.Add(request.SaveStatePath);
                startInfo.ArgumentList.Add(request.RomPath);

                var process = Process.Start(startInfo);
                if (process is null)
                {
                    throw new InvalidOperationException("mGBA process could not be started.");
                }

                process.EnableRaisingEvents = true;
                process.Exited += OnTrackedProcessExited;

                _trackedProcess = process;
                _trackedWindowHandle = CacheMainWindowHandle(process);

                if (process.HasExited)
                {
                    ClearTrackedProcessLocked(disposeProcess: true);
                    return new MgbaLaunchResult
                    {
                        Outcome = MgbaLaunchOutcome.Failed,
                        StatusMessage = "mGBA did not initialize correctly and exited before it became ready."
                    };
                }

                return new MgbaLaunchResult
                {
                    Outcome = MgbaLaunchOutcome.Launched,
                    StatusMessage = "mGBA launched."
                };
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
            {
                ClearTrackedProcessLocked(disposeProcess: true);
                return new MgbaLaunchResult
                {
                    Outcome = MgbaLaunchOutcome.Failed,
                    StatusMessage = $"mGBA launch failed: {ex.Message}"
                };
            }
        }
    }

    public string? GetTrackedProcessFailureMessage()
    {
        lock (_sync)
        {
            if (_trackedProcess is null)
            {
                return "mGBA was not initialized properly.";
            }

            try
            {
                if (_trackedProcess.HasExited)
                {
                    ClearTrackedProcessLocked(disposeProcess: true);
                    return "mGBA was not initialized properly. The emulator exited before the GDB server became available.";
                }
            }
            catch (InvalidOperationException)
            {
                ClearTrackedProcessLocked(disposeProcess: true);
                return "mGBA was not initialized properly. The emulator process is no longer available.";
            }

            return null;
        }
    }

    private bool TryGetLiveTrackedProcess(out Process process)
    {
        if (_trackedProcess is null)
        {
            process = null!;
            return false;
        }

        try
        {
            if (_trackedProcess.HasExited)
            {
                ClearTrackedProcessLocked(disposeProcess: true);
                process = null!;
                return false;
            }
        }
        catch (InvalidOperationException)
        {
            ClearTrackedProcessLocked(disposeProcess: true);
            process = null!;
            return false;
        }

        process = _trackedProcess;
        return true;
    }

    private nint CacheMainWindowHandle(Process process)
    {
        try
        {
            process.Refresh();
            return process.MainWindowHandle;
        }
        catch (Exception) when (process.HasExited)
        {
            return nint.Zero;
        }
    }

    private bool TryActivateTrackedProcessWindow(Process process)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        var handle = _trackedWindowHandle;
        if (handle == nint.Zero)
        {
            handle = CacheMainWindowHandle(process);
            _trackedWindowHandle = handle;
        }

        if (handle == nint.Zero)
        {
            return false;
        }

        if (IsIconic(handle))
        {
            ShowWindowAsync(handle, SwRestore);
        }

        return SetForegroundWindow(handle);
    }

    private void OnTrackedProcessExited(object? sender, EventArgs e)
    {
        if (sender is not Process process)
        {
            return;
        }

        lock (_sync)
        {
            if (_trackedProcess?.Id != process.Id)
            {
                return;
            }

            ClearTrackedProcessLocked(disposeProcess: true);
        }
    }

    private void ClearTrackedProcessLocked(bool disposeProcess)
    {
        if (_trackedProcess is not null)
        {
            _trackedProcess.Exited -= OnTrackedProcessExited;
            if (disposeProcess)
            {
                _trackedProcess.Dispose();
            }
        }

        _trackedProcess = null;
        _trackedWindowHandle = nint.Zero;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindowAsync(nint hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(nint hWnd);
}
