using System.Diagnostics;
using System.Runtime.Versioning;
using FocusTool.Enforcement;

namespace FocusTool.Enforcement.Windows;

/// <summary>
/// Lists and terminates processes.
/// </summary>
/// <remarks>
/// <see cref="List"/> returns a snapshot, as the interface requires, so a
/// termination during a reconciliation pass cannot disturb the enumeration.
///
/// Reading a process's executable path can throw for a process owned by another
/// account or one that exits mid-read. That is caught per process: an unreadable
/// path becomes null rather than dropping the process from the listing, because a
/// browser running as another user is still one to consider.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WindowsProcessController : IProcessController
{
    public IReadOnlyList<RunningProcess> List()
    {
        var snapshot = new List<RunningProcess>();

        foreach (var process in Process.GetProcesses())
        {
            try
            {
                snapshot.Add(new RunningProcess(process.Id, process.ProcessName, TryGetPath(process)));
            }
            catch
            {
                // The process vanished between enumeration and read. Skip it; the
                // next cycle sees the current reality anyway.
            }
            finally
            {
                process.Dispose();
            }
        }

        return snapshot;
    }

    public bool Terminate(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            process.Kill(entireProcessTree: true);
            return true;
        }
        catch (ArgumentException)
        {
            // Already gone. Nothing to do, and not a failure.
            return false;
        }
        catch (Exception)
        {
            // Access denied or a race on exit. Reported as not terminated so the
            // caller does not record a kill that did not happen.
            return false;
        }
    }

    private static string? TryGetPath(Process process)
    {
        try
        {
            return process.MainModule?.FileName;
        }
        catch
        {
            return null;
        }
    }
}
