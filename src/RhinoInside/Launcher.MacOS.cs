using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

using Rhino;

#pragma warning disable CA1034 // Reads as Launcher.MacOS

namespace RhinoInside
{
  public static partial class Launcher
  {
    /// <summary>
    /// Launches Rhino on macOS, with its UI on the main thread and your program on another.
    /// </summary>
    /// <remarks>
    /// Rhino starts at the first <see cref="LauncherBase.InvokeOnUI"/>. The process ends when your program does.
    /// </remarks>
    public sealed class MacOS : LauncherBase
    {
      static readonly TimeSpan s_exitTimeout = TimeSpan.FromSeconds(30);

      /// <summary>
      /// Creates a launcher to pass to <see cref="Launcher.Run(Func{Task{int}}, ILauncher)"/>.
      /// </summary>
      /// <param name="windowStyle">How Rhino's window appears</param>
      /// <param name="rhinoArgs">Command line arguments for Rhino, like "/nosplash"</param>
      public MacOS(LaunchWindowStyle windowStyle, params string[] rhinoArgs) : base(windowStyle, rhinoArgs)
      {
        if (!OperatingSystem.IsMacOS())
          throw new PlatformNotSupportedException("Rhino.Inside only has a launcher for macOS. Pass your own ILauncher to Launcher.Run.");
      }

      /// <summary>
      /// Runs the program, then ends the process with its exit code. Use <see cref="Launcher.Run(Func{Task{int}}, ILauncher)"/> instead of calling this.
      /// </summary>
      /// <param name="program">The program to run. Returns the exit code</param>
      public override int Run(Func<Task<int>> program)
      {
        // macOS only allows UI on the main thread, so the program has to move to another one
        var programRun = Task.Run(async () => Exit(await RunProgram(program).ConfigureAwait(false)));
        RunRhinoWhenNeeded(programRun);

        // the program thread ends the process
        programRun.GetAwaiter().GetResult();
        return 1;
      }

      void Exit(int exitCode)
      {
        if (IsRhinoReady)
        {
          ExitOnRhinoThread(exitCode);

          // only gets past this when the main thread is stuck
          Thread.Sleep(s_exitTimeout);
        }

        ExitNow(exitCode);
      }

      [MethodImpl(MethodImplOptions.NoInlining)]
      static void ExitOnRhinoThread(int exitCode)
      {
        RhinoApp.InvokeOnUiThread(new Action(() => ExitNow(exitCode)));
      }

      // RhinoApp.Exit does not exit cleanly inside another program, and can not return the exit code
      // RhinoCore.Dispose does nothing, or closes Rhino but leaves the process hanging
      // Environment.Exit makes Rhino complain that it was not closed properly, or crashes and loses the exit code
      static void ExitNow(int exitCode)
      {
        Console.Out.Flush();
        Console.Error.Flush();
        NativeExit(exitCode);
      }

      [DllImport("libc", EntryPoint = "_exit")]
      [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
      static extern void NativeExit(int status);
    }
  }
}
