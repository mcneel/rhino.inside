using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;

using NUnit.Framework;

namespace RhinoInside.Tests
{
  [TestFixture]
  public class RhinoFinderTests
  {
    [Test]
    public void TestVersionKeysSortAsNumbers()
    {
      string[] keys = { "10.0", "9.0", "Other", "8.0" };
      Array.Sort(keys, RhinoFinder.CompareVersionKeys);
      Assert.AreEqual(new[] { "Other", "8.0", "9.0", "10.0" }, keys);
    }

    [DllImport("advapi32.dll")]
    static extern int RegOverridePredefKey(IntPtr hKey, IntPtr hNewHKey);

    [Test, Platform("Win"), TestCase(false, "9.0"), TestCase(true, "10.0")]
    public void TestFindRhino_Windows(bool useLatest, string expected)
    {
      var localMachine = new IntPtr(unchecked((int) 0x80000002));
      string id = "RhinoFinderTests-" + Guid.NewGuid();
      string installs = Path.Combine(Path.GetTempPath(), id);

      // Stands in for HKLM in this process only, so the real Rhino keys are never touched
      using var fakeLocalMachine = Microsoft.Win32.Registry.CurrentUser.CreateSubKey($@"Software\{id}");
      try
      {
        foreach (string version in new[] { "9.0", "10.0" })
        {
          string corePath = Path.Combine(installs, version, "System", "RhinoCore.dll");
          Directory.CreateDirectory(Path.GetDirectoryName(corePath));
          File.WriteAllText(corePath, "");
          using var installKey = fakeLocalMachine.CreateSubKey($@"SOFTWARE\McNeel\Rhinoceros\{version}\Install");
          installKey.SetValue("CoreDllPath", corePath);
        }

        Assert.AreEqual(0, RegOverridePredefKey(localMachine, fakeLocalMachine.Handle.DangerousGetHandle()));

        string expectedPath = Path.Combine(installs, expected, "System");
        Assert.IsTrue(RhinoFinder.TryFindRhino_Windows(9, useLatest, out string rhinoPath));
        Assert.AreEqual(expectedPath, rhinoPath);

#if NETFRAMEWORK
        // Private, because the public property caches the first Rhino it finds
        var find = typeof(Resolver).GetMethod("FindRhinoSystemDirectory", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Resolver.UseLatest = useLatest;
        Assert.AreEqual(expectedPath, find.Invoke(null, null));
#endif
      }
      finally
      {
#if NETFRAMEWORK
        Resolver.UseLatest = false;
#endif
        RegOverridePredefKey(localMachine, IntPtr.Zero);
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree($@"Software\{id}", false);
        if (Directory.Exists(installs))
          Directory.Delete(installs, recursive: true);
      }
    }

#if NET7_0_OR_GREATER
    readonly string _tempPath = Path.GetTempPath();
    readonly List<string> _searchPaths = new();
    string _finderTests;

    [SetUp]
    public void SetupSearchPaths()
    {
      if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
      {
        _finderTests = Path.Combine(_tempPath, "RhinoFinderTests");
        string systemTests = Path.Combine(_finderTests, "System");
        string userTests = Path.Combine(_finderTests, "User");
        List<string> paths = new()
        {
          _finderTests,
          systemTests,
          Path.Combine(systemTests, "Rhinoceros.app"),
          Path.Combine(systemTests, "Rhino 7.app"),
          Path.Combine(systemTests, "Rhino 8.app"),
          Path.Combine(systemTests, "Rhino 9.app"),
          userTests,
          Path.Combine(userTests, "Rhino 10.app")
        };

        foreach (var path in paths)
          Directory.CreateDirectory(path);

        _searchPaths.Add(systemTests);
        _searchPaths.Add(userTests);
      }
    }

    [TearDown]
    public void TearDownSearchPaths()
    {
      if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
      {
        Directory.Delete(_finderTests, recursive: true);
      }
    }

    [Test, TestCase(8), TestCase(9), TestCase(10)]
    public void TestFindMajorRhino(int minMajor)
    {
      if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
      {
        Assert.IsTrue(RhinoFinder.TryFindRhino_macOS(_searchPaths, minMajor, false, out string rhinoPath));
        Assert.IsTrue(rhinoPath.EndsWith($"Rhino {minMajor}.app/Contents/Frameworks"));
      }
      else if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
      {
        Assert.Ignore();
      }
    }

    [Test, TestCase(8), TestCase(9), TestCase(10)]
    public void TestFindLatestRhino(int minMajor)
    {
      if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
      {
        Assert.IsTrue(RhinoFinder.TryFindRhino_macOS(_searchPaths, minMajor, true, out string rhinoPath));
        Assert.IsTrue(rhinoPath.EndsWith("User/Rhino 10.app/Contents/Frameworks"));
      }
      else if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
      {
        Assert.Ignore();
      }
    }

    [Test]
    // no released Rhino matches
    [TestCase("WIP:11", 11, false, "RhinoWIP.app")]
    [TestCase("BETA:11", 11, false, "RhinoBETA.app")]
    [TestCase("WIP:11,BETA:11", 11, false, "RhinoBETA.app")]
    [TestCase("WIP:11", 9, true, "RhinoWIP.app")]
    // same version as a released Rhino
    [TestCase("WIP:9,BETA:9", 9, false, "Rhino 9.app")]
    [TestCase("WIP:10", 9, true, "Rhino 10.app")]
    [TestCase("WIP:10,BETA:10", 9, true, "Rhino 10.app")]
    // newest version wins over channel
    [TestCase("WIP:11,BETA:11", 9, true, "RhinoBETA.app")]
    [TestCase("WIP:12,BETA:11", 9, true, "RhinoWIP.app")]
    [TestCase("WIP:9,BETA:9", 9, true, "Rhino 10.app")]
    // no readable version
    [TestCase("WIP:", 9, true, "Rhino 10.app")]
    public void TestFindPreReleaseRhino(string preReleases, int minMajor, bool useLatest, string expected)
    {
      if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        Assert.Ignore();

      foreach (string preRelease in preReleases.Split(','))
      {
        string[] parts = preRelease.Split(':');
        CreatePreRelease(parts[0], parts[1]);
      }

      Assert.IsTrue(RhinoFinder.TryFindRhino_macOS(_searchPaths, minMajor, useLatest, out string rhinoPath));
      Assert.IsTrue(rhinoPath.EndsWith($"/{expected}/Contents/Frameworks"), rhinoPath);
    }

    [Test]
    public void TestPreReleaseOfOtherVersionIsNotFound()
    {
      if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        Assert.Ignore();

      CreatePreRelease("WIP", "12");

      Assert.IsFalse(RhinoFinder.TryFindRhino_macOS(_searchPaths, 11, false, out _));
    }

    // In the last search path, so a win by "System/Rhino 9.app" is not down to folder order
    void CreatePreRelease(string channel, string major)
    {
      string contents = Path.Combine(_finderTests, "User",$"Rhino{channel}.app", "Contents");
      Directory.CreateDirectory(contents);

      string version = major.Length > 0 ? $"<key>CFBundleShortVersionString</key>\n\t<string>{major}.1</string>" : "";
      File.WriteAllText(Path.Combine(contents, "Info.plist"), $"<plist><dict>\n\t{version}\n</dict></plist>");
    }

    [Test, TestCase("/Applications/Rhino 9.app"),TestCase("/Applications/Rhino 9.app/"), TestCase("/Applications/Rhino 9.app//")]
    public void TestPrepareSystemPath_macOS(string rhinoPath)
    {
      if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        Assert.Ignore();

      Assert.AreEqual("/Applications/Rhino 9.app/Contents/Frameworks", RhinoFinder.PrepareSystemPath(rhinoPath));
    }
#endif
  }
}
