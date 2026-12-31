using System;
using System.Threading.Tasks;

using Rhino.Runtime.InProcess;

namespace RhinoInside
{
  /// <summary>
  /// How Rhino's window appears when <see cref="Launcher"/> starts it.
  /// </summary>
  /// <remarks>
  /// Same values as <see cref="WindowStyle"/> in RhinoCommon, without NoWindow. Can be used before <see cref="Resolver.Initialize(string)"/>.
  /// </remarks>
  public enum LaunchWindowStyle
  {
    /// <summary>
    /// Rhino shows its main window.
    /// </summary>
    Normal = 0,
    /// <summary>
    /// Rhino keeps its main window hidden.
    /// </summary>
    Hidden = 1,
    /// <summary>
    /// Rhino starts minimized.
    /// </summary>
    Minimized = 2,
    /// <summary>
    /// Rhino starts maximized.
    /// </summary>
    Maximized = 3
  }

  /// <summary>
  /// Launches Rhino and runs a program beside it. Implement it to launch Rhino your own way, and pass it to <see cref="Launcher.Run(Func{Task{int}}, ILauncher)"/>.
  /// </summary>
  public interface ILauncher
  {
    /// <summary>
    /// Runs the program and returns its exit code.
    /// </summary>
    /// <param name="program">The program to run. Returns the exit code</param>
    int Run(Func<Task<int>> program);

    /// <summary>
    /// Runs the action on Rhino's UI thread and waits for it. Starts Rhino when needed.
    /// </summary>
    /// <param name="action">What to run</param>
    void InvokeOnUI(Action action);
  }

  /// <summary>
  /// Runs your program with Rhino and its UI.
  /// </summary>
  public static partial class Launcher
  {
    /// <summary>
    /// The launcher in use, or null when there is none.
    /// </summary>
    public static ILauncher Current { get; private set; }

    /// <summary>
    /// Runs the program with the launcher for this platform. Call it once, from Main, after <see cref="Resolver.Initialize(string)"/>.
    /// Only macOS has one for now. On other platforms, pass your own <see cref="ILauncher"/>.
    /// </summary>
    /// <param name="program">Your program. Returns the exit code</param>
    /// <param name="windowStyle">How Rhino's window appears</param>
    /// <param name="rhinoArgs">Command line arguments for Rhino, like "/nosplash"</param>
    public static int Run(Func<Task<int>> program, LaunchWindowStyle windowStyle, params string[] rhinoArgs)
    {
      return Run(program, new MacOS(windowStyle, rhinoArgs));
    }

    /// <summary>
    /// Runs the program with the given launcher. Call it once, from Main, after <see cref="Resolver.Initialize(string)"/>.
    /// </summary>
    /// <param name="program">Your program. Returns the exit code</param>
    /// <param name="launcher">Launches Rhino</param>
    public static int Run(Func<Task<int>> program, ILauncher launcher)
    {
      ArgumentNullException.ThrowIfNull(program);
      ArgumentNullException.ThrowIfNull(launcher);

      if (Resolver.RhinoSystemDirectory is null)
        throw new InvalidOperationException("Call Resolver.Initialize before Launcher.Run.");

      // a program can only load Rhino once
      if (Current != null)
        throw new InvalidOperationException("Launcher is already running.");

      Current = launcher;
      return launcher.Run(program);
    }
  }
}
