using System;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

using Rhino;
using Rhino.Runtime.InProcess;

#pragma warning disable CA1001 // Lives until the process ends
#pragma warning disable CA1031 // Any error has to reach the other thread

namespace RhinoInside
{
  /// <summary>
  /// Base for launchers that run Rhino with its UI on one thread, and the program on another.
  /// </summary>
  /// <remarks>
  /// In <see cref="Run"/>, start <see cref="RunProgram"/> on another thread, then call <see cref="RunRhinoWhenNeeded"/> on the thread Rhino should use.
  /// Rhino keeps running when the program ends, so close it or end the process then.
  /// </remarks>
  public abstract class LauncherBase : ILauncher
  {
    // Rhino's own context does not exist yet when the program starts
    sealed class RhinoSynchronizationContext : SynchronizationContext
    {
      readonly LauncherBase _launcher;

      public RhinoSynchronizationContext(LauncherBase launcher) => _launcher = launcher;

      public override SynchronizationContext CreateCopy() => this;

      public override void Post(SendOrPostCallback d, object state)
      {
        if (_launcher._rhinoContext is SynchronizationContext rhino)
          rhino.Post(d, state);
        else
          base.Post(d, state);
      }

      public override void Send(SendOrPostCallback d, object state)
      {
        if (_launcher._rhinoContext is SynchronizationContext rhino)
          rhino.Send(d, state);
        else
          base.Send(d, state);
      }
    }

    // a debug Rhino loads slowly, but one that never gets ready should not hang the program
    static readonly TimeSpan s_startTimeout = TimeSpan.FromMinutes(5);

    readonly LaunchWindowStyle _windowStyle;
    readonly string[] _rhinoArgs;
    readonly ManualResetEventSlim _requested = new(false);
    readonly ManualResetEventSlim _started = new(false);
    SynchronizationContext _rhinoContext;
    Exception _startFailure;

    /// <summary>
    /// Sets how Rhino starts.
    /// </summary>
    /// <param name="windowStyle">How Rhino's window appears</param>
    /// <param name="rhinoArgs">Command line arguments for Rhino, like "/nosplash"</param>
    protected LauncherBase(LaunchWindowStyle windowStyle, params string[] rhinoArgs)
    {
      _windowStyle = windowStyle;
      _rhinoArgs = rhinoArgs ?? Array.Empty<string>();
    }

    /// <summary>
    /// True when Rhino has started and has a document.
    /// </summary>
    protected bool IsRhinoReady => _started.IsSet && _startFailure is null;

    /// <inheritdoc/>
    public abstract int Run(Func<Task<int>> program);

    /// <inheritdoc/>
    public void InvokeOnUI(Action action)
    {
      ArgumentNullException.ThrowIfNull(action);

      EnsureStarted();
      SendToRhinoThread(action);
    }

    /// <summary>
    /// Runs the program and returns its exit code, or 1 when it fails. Call it on a different thread than Rhino's.
    /// </summary>
    /// <param name="program">The program to run. Returns the exit code</param>
    protected async Task<int> RunProgram(Func<Task<int>> program)
    {
      ArgumentNullException.ThrowIfNull(program);

      SynchronizationContext.SetSynchronizationContext(new RhinoSynchronizationContext(this));

      try
      {
        return await program().ConfigureAwait(false);
      }
      catch (Exception ex)
      {
        await Console.Error.WriteLineAsync($"Unhandled error: {ex}").ConfigureAwait(false);
        return 1;
      }
    }

    /// <summary>
    /// Runs Rhino on this thread, starting at the first <see cref="InvokeOnUI"/>. Returns when Rhino closes, or when the program ends without using Rhino.
    /// </summary>
    /// <param name="programRun">The running program</param>
    protected void RunRhinoWhenNeeded(Task programRun)
    {
      ArgumentNullException.ThrowIfNull(programRun);

      int signal = WaitHandle.WaitAny(new[] { _requested.WaitHandle, ((IAsyncResult)programRun).AsyncWaitHandle });
      if (signal != 0)
        return;

      try
      {
        RunRhino();
        MarkFailed(new InvalidOperationException("Rhino closed before it was ready."));
      }
      catch (Exception ex)
      {
        Console.Error.WriteLine($"Could not start Rhino: {ex}");
        MarkFailed(ex);
      }
    }

    void EnsureStarted()
    {
      _requested.Set();

      if (!_started.Wait(s_startTimeout))
        MarkFailed(new TimeoutException($"Rhino was not ready within {s_startTimeout}."));

      if (_startFailure != null)
        throw new InvalidOperationException("Rhino could not be started.", _startFailure);
    }

    // Not inlined, so RhinoCommon is not needed before the resolver is ready
    [MethodImpl(MethodImplOptions.NoInlining)]
    void RunRhino()
    {
#pragma warning disable CA2000 // Needed until the process ends
      var core = new RhinoCore(_rhinoArgs, (WindowStyle)_windowStyle);
#pragma warning restore CA2000

      void onIdle(object sender, EventArgs e)
      {
        // Rhino can be idle before it has a document
        if (RhinoDoc.ActiveDoc is null)
          return;

        RhinoApp.Idle -= onIdle;
        _rhinoContext = SynchronizationContext.Current;
        _started.Set();
      }

      RhinoApp.Idle += onIdle;

      core.Run();
    }

    void MarkFailed(Exception failure)
    {
      if (_started.IsSet)
        return;

      _startFailure = failure;
      _started.Set();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void SendToRhinoThread(Action action)
    {
      if (!RhinoApp.InvokeRequired)
      {
        action();
        return;
      }

      ExceptionDispatchInfo error = null;
      using var done = new ManualResetEventSlim(false);

      // keeps async-local state, like the current test in a test runner
      var context = ExecutionContext.Capture();

      RhinoApp.InvokeOnUiThread(new Action(() =>
      {
        try
        {
          ExecutionContext.Run(context, _ => action(), null);
        }
        catch (Exception ex)
        {
          error = ExceptionDispatchInfo.Capture(ex);
        }
        finally
        {
          done.Set();
        }
      }));

      done.Wait();
#pragma warning disable CA1508 // Set by the action above
      error?.Throw();
#pragma warning restore CA1508
    }
  }
}
