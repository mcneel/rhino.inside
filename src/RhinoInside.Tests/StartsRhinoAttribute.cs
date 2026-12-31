using System;
using System.Runtime.InteropServices;

using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;

using OSPlatform = System.Runtime.InteropServices.OSPlatform;

namespace RhinoInside.Tests
{
  /// <summary>
  /// Put this on tests that start Rhino. Skips them where Rhino can not start.
  /// </summary>
  [AttributeUsage(AttributeTargets.Method)]
  public sealed class StartsRhinoAttribute : NUnitAttribute, IApplyToTest
  {
    // Rhino on Windows needs WPF and Windows Forms, which net9.0 and net10.0 only have in their -windows versions
#if NETFRAMEWORK || WINDOWS
    const bool HasWindowsDesktop = true;
#else
    const bool HasWindowsDesktop = false;
#endif

    public void ApplyToTest(Test test)
    {
      if (HasWindowsDesktop || !RuntimeInformation.IsOSPlatform(OSPlatform.Windows) || test.RunState == RunState.NotRunnable)
        return;

      test.RunState = RunState.Ignored;
      test.Properties.Set(PropertyNames.SkipReason, "Rhino on Windows needs net48 or a -windows framework");
    }
  }
}
