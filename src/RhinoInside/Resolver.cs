using System;
using System.Reflection;

namespace RhinoInside
{
  public class Resolver
  {
    /// <summary>
    /// Set up an assembly resolver to load RhinoCommon and other Rhino
    /// assemblies from where Rhino is installed
    /// </summary>
    public static void Initialize()
    {
      if (System.IntPtr.Size != 8)
        throw new Exception("Only 64 bit applications can use RhinoInside");
      AppDomain.CurrentDomain.AssemblyResolve += ResolveForRhinoAssemblies;
    }

    /// <summary>
    /// Set up an assembly resolver to load RhinoCommon and other Rhino
    /// assemblies from where Rhino is installed
    /// </summary>
    /// <param name="rhinoPath">Rhino installation path (e.g. 'C:/Program Files/Rhino 8' or '/Application/Rhino 8.app')</param>
    public static void Initialize(string rhinoPath)
    {
      _rhinoSystemDirectory = RhinoFinder.PrepareSystemPath(rhinoPath);
      Initialize();
    }

    static string _rhinoSystemDirectory;

    /// <summary>
    /// Directory used by assembly resolver to attempt load core Rhino assemblies. If not manually set,
    /// this will be determined by inspecting the registry
    /// </summary>
    public static string RhinoSystemDirectory
    {
      get
      {
        if (string.IsNullOrWhiteSpace(_rhinoSystemDirectory))
          _rhinoSystemDirectory = FindRhinoSystemDirectory();
        return _rhinoSystemDirectory;
      }
      set
      {
        _rhinoSystemDirectory = value;
      }
    }

    /// <summary>
    /// Whether or not to use the newest installation of Rhino on the system. By default the resolver will only use an
    /// installation with a matching major version.
    /// </summary>
    public static bool UseLatest { get; set; } = false;

    static Assembly ResolveForRhinoAssemblies(object sender, ResolveEventArgs args)
    {
      var assemblyName = new AssemblyName(args.Name).Name;
      foreach (var directory in GetSearchPaths())
      {
        string path = System.IO.Path.Combine(directory, assemblyName + ".dll");
        if (System.IO.File.Exists(path))
          return Assembly.LoadFrom(path);
      }

      return null;
    }

    static System.Collections.Generic.IEnumerable<string> GetSearchPaths()
    {
      yield return RhinoSystemDirectory;

      // Grasshopper.dll is in Plug-ins\Grasshopper, and RhinoCodePluginGH in its Components folder
      const string PLUGINS = "Plug-ins";
      var systemDirectory = RhinoSystemDirectory.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
      foreach (var pluginsDirectory in new[] { System.IO.Path.Combine(systemDirectory, PLUGINS), System.IO.Path.Combine(System.IO.Path.GetDirectoryName(systemDirectory), PLUGINS) })
      {
        yield return System.IO.Path.Combine(pluginsDirectory, "Grasshopper");
        yield return System.IO.Path.Combine(pluginsDirectory, "Grasshopper", "Components");
      }
    }

    static string FindRhinoSystemDirectory()
    {
      var major = Assembly.GetExecutingAssembly().GetName().Version.Major;
      string baseName = @"SOFTWARE\McNeel\Rhinoceros";
      using (var baseKey = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(baseName))
      {
        string[] children = baseKey.GetSubKeyNames();
        Array.Sort(children, RhinoFinder.CompareVersionKeys);
        string versionName = "";
        for (int i = children.Length - 1; i >= 0; i--)
        {
          // 20 Jan 2020 S. Baer (https://github.com/mcneel/rhino.inside/issues/248)
          // A generic double.TryParse is failing when run under certain locales.
          if (double.TryParse(children[i], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double d))
          {
            versionName = children[i];

            if (!UseLatest && (int)Math.Floor(d) != major)
              continue;

            using (var installKey = baseKey.OpenSubKey($"{versionName}\\Install"))
            {
              string corePath = installKey.GetValue("CoreDllPath") as string;
              if (System.IO.File.Exists(corePath))
              {
                return System.IO.Path.GetDirectoryName(corePath);
              }
            }
          }
        }
      }
      return null;
    }
  }
}
