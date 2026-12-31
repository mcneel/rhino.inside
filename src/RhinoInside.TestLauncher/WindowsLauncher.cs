using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace RhinoInside.TestLauncher
{
  /// <summary>
  /// Runs Rhino on the thread that calls Run, which has to be STA, and the program on another.
  /// </summary>
  sealed class WindowsLauncher : LauncherBase
  {
    public WindowsLauncher(LaunchWindowStyle windowStyle, params string[] rhinoArgs) : base(windowStyle, rhinoArgs) { }

    public override int Run(Func<Task<int>> program)
    {
      var programRun = Task.Run(async () =>
      {
        int exitCode = await RunProgram(program).ConfigureAwait(false);

        if (IsRhinoReady)
          InvokeOnUI(() => EndProcess(exitCode));

        return exitCode;
      });

      RunRhinoWhenNeeded(programRun);
      return programRun.GetAwaiter().GetResult();
    }

    // RhinoApp.Exit does not exit cleanly inside another program, and can not return the exit code
    // RhinoCore.Dispose does nothing, or closes Rhino but leaves the process hanging
    // Environment.Exit makes Rhino complain that it was not closed properly, or crashes and loses the exit code
    static void EndProcess(int exitCode)
    {
      Console.Out.Flush();
      Console.Error.Flush();
      TerminateProcess(GetCurrentProcess(), (uint)exitCode);
    }

    [DllImport("kernel32.dll")]
    static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll")]
    static extern bool TerminateProcess(IntPtr process, uint exitCode);
  }
}
