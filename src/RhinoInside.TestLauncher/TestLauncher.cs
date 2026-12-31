using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

using Rhino;

namespace RhinoInside.TestLauncher
{
  static class TestLauncher
  {
    static TestLauncher()
    {
      string rhinoPath = Environment.GetEnvironmentVariable("RHINOINSIDE_RHINOPATH");
      Resolver.Initialize(rhinoPath);
      Console.WriteLine($"Loading Rhino @ {Resolver.RhinoSystemDirectory}");
    }

    [System.STAThread]
    static int Main(string[] args)
    {
      try
      {
        string arg = args[0];
        switch (arg)
        {
          case "test_InvokeOnUI":
            return TestCases.RunInvokeOnUI();
          case "test_ExitCode":
            return TestCases.RunExitCode();
          case "test_ExceptionOnUI":
            return TestCases.RunExceptionOnUI();
          case "test_WithoutRhino":
            return TestCases.RunWithoutRhino();
          case "test_ProgramThrows":
            return TestCases.RunProgramThrows();
          case "test_NoLauncherOnWindows":
            return TestCases.RunNoLauncherOnWindows();
          default:
            Console.Error.WriteLine($"Unknown test: {arg}");
            return 1;
        }
      }
      catch (Exception ex)
      {
        Console.Error.WriteLine(ex.ToString());
        return 1;
      }
    }
  }

  static class TestCases
  {
    static int Launch(Func<Task<int>> program) => Launcher.Run(program, CreateLauncher());

    static ILauncher CreateLauncher()
    {
      if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        return new Launcher.MacOS(LaunchWindowStyle.Hidden, "/nosplash");

      return new WindowsLauncher(LaunchWindowStyle.Hidden, "/nosplash");
    }

    public static int RunInvokeOnUI()
    {
      int mainThread = Environment.CurrentManagedThreadId;

      return Launch(() =>
      {
        int programThread = Environment.CurrentManagedThreadId;
        int uiThread = 0;
        bool invokeRequired = true, headless = true, hasDocument = false;

        Launcher.Current.InvokeOnUI(() =>
        {
          uiThread = Environment.CurrentManagedThreadId;
          invokeRequired = RhinoApp.InvokeRequired;
          headless = RhinoApp.IsRunningHeadless;
          hasDocument = RhinoDoc.ActiveDoc != null;
        });

        Console.WriteLine($"Rhino {RhinoApp.Version}, main thread {mainThread}, UI thread {uiThread}, program thread {programThread}, invoke required {invokeRequired}, headless {headless}, document {hasDocument}");
        bool passed = uiThread == mainThread && programThread != mainThread && !invokeRequired && !headless && hasDocument;
        return Task.FromResult(passed ? 0 : 1);
      });
    }

    public static int RunExitCode()
    {
      return Launch(() =>
      {
        Launcher.Current.InvokeOnUI(() => Console.WriteLine($"Rhino {RhinoApp.Version}"));
        return Task.FromResult(42);
      });
    }

    public static int RunExceptionOnUI()
    {
      return Launch(() =>
      {
        try
        {
          Launcher.Current.InvokeOnUI(() => throw new NotSupportedException("Thrown on UI"));
        }
        catch (NotSupportedException ex) when (ex.Message == "Thrown on UI")
        {
          return Task.FromResult(0);
        }

        return Task.FromResult(1);
      });
    }

    public static int RunWithoutRhino()
    {
      return Launch(() =>
      {
        // Rhino can not start without RhinoCommon
        bool loaded = AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "RhinoCommon");
        return Task.FromResult(loaded ? 1 : 0);
      });
    }

    public static int RunProgramThrows()
    {
      return Launch(() => throw new NotSupportedException("Thrown by program"));
    }

    public static int RunNoLauncherOnWindows()
    {
      try
      {
        Launcher.Run(() => Task.FromResult(1), LaunchWindowStyle.Hidden);
      }
      catch (PlatformNotSupportedException)
      {
        return 0;
      }

      return 1;
    }
  }
}
