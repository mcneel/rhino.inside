#if !NETFRAMEWORK
using System;
using System.Diagnostics;

using NUnit.Framework;

namespace RhinoInside.Tests
{
  [TestFixture]
  public class LauncherTests
  {
    static readonly TimeSpan s_timeout = TimeSpan.FromMinutes(2);

    [Test, StartsRhino]
    public void TestInvokeOnUI() => RunLauncherTest("test_InvokeOnUI", 0);

    [Test, StartsRhino]
    public void TestExitCode() => RunLauncherTest("test_ExitCode", 42);

    [Test, StartsRhino]
    public void TestExceptionOnUI() => RunLauncherTest("test_ExceptionOnUI", 0);

    [Test]
    public void TestWithoutRhino() => RunLauncherTest("test_WithoutRhino", 0);

    [Test]
    public void TestProgramThrows()
    {
      // A test client that fails to start also exits with 1
      string error = RunLauncherTest("test_ProgramThrows", 1);
      StringAssert.Contains("Unhandled error: System.NotSupportedException: Thrown by program", error);
    }

    [Test, Platform("Win")]
    public void TestNoLauncherOnWindows() => RunLauncherTest("test_NoLauncherOnWindows", 0);

    static string RunLauncherTest(string args, int expectedExitCode)
    {
      var pinfo = new ProcessStartInfo
      {
        FileName = "rhinoinside-testlauncher",
        Arguments = args,
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true
      };

      using var p = Process.Start(pinfo);
      var output = p.StandardOutput.ReadToEndAsync();
      var error = p.StandardError.ReadToEndAsync();

      // A Rhino that never closes should fail the test, not block it
      bool exited = p.WaitForExit((int)s_timeout.TotalMilliseconds);
      if (!exited)
      {
        p.Kill(entireProcessTree: true);
        p.WaitForExit((int)s_timeout.TotalMilliseconds);
      }

      // Something Rhino started can keep the output open
      System.Threading.Tasks.Task.WaitAll(new[] { output, error }, 5000);
      string errorText = error.IsCompleted ? error.Result : "";
      TestContext.WriteLine(output.IsCompleted ? output.Result : "");
      TestContext.WriteLine(errorText);

      Assert.IsTrue(exited, $"{args} did not end within {s_timeout}");
      Assert.AreEqual(expectedExitCode, p.ExitCode);
      return errorText;
    }
  }
}
#endif
