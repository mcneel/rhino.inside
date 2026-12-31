using System;
using System.IO;
using System.Text;
using System.Reflection;
using System.Runtime.Loader;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Collections.Concurrent;

namespace RhinoInside
{
  public static class Resolver
  {
    static readonly ConcurrentDictionary<string, IntPtr> s_nativeCache = new();
    static AssemblyLoadContext s_context;
    static bool s_initialized;

    /// <summary>
    /// Directory used by assembly resolver to attempt load core Rhino assemblies.
    /// Examples:
    ///   'C:/Program Files/Rhino 8/System' on Windows
    ///   '/Application/Rhino 8.app/Contents/Frameworks' on Mac
    /// </summary>
    public static string RhinoSystemDirectory { get; private set; }

    /// <summary>
    /// Set up an assembly resolver to load RhinoCommon and other Rhino assemblies from where Rhino is installed
    /// </summary>
    /// <param name="useLatest">Whether or not to use the newest installation of Rhino on the system. By default the resolver will only use an installation with a matching major version</param>
    /// <exception cref="RhinoInsideInitializationException">Error occured during initialization.</exception>
    public static void Initialize(bool useLatest = false) => Initialize(RhinoFinder.FindRhinoSystemDirectory(useLatest));

    /// <summary>
    /// Set up an assembly resolver to load RhinoCommon and other Rhino assemblies from where Rhino is installed
    /// </summary>
    /// <param name="rhinoPath">Rhino installation path (e.g. 'C:/Program Files/Rhino 8' or '/Application/Rhino 8.app')</param>
    /// <exception cref="RhinoInsideInitializationException">Error occured during initialization.</exception>
    public static void Initialize(string rhinoPath)
    {
      if (s_initialized)
        throw new RhinoInsideInitializationException($"{typeof(Resolver).Assembly.GetName().Name} is already initialized");

      if (System.IntPtr.Size != 8)
        throw new RhinoInsideInitializationException("Only 64 bit applications can use RhinoInside");

      RhinoSystemDirectory = RhinoFinder.PrepareSystemPath(rhinoPath);
      PrepareRhinoEnv();
      s_initialized = true;
    }

    /// <summary>
    /// The RhinoLibrary loaded by PrepareRhinoEnv.
    /// </summary>
    static string s_rhinoLibraryPath;

    /// <summary>
    /// RhinoLibrary locations relative to RhinoSystemDirectory, in the order they are tried.
    /// Listing every layout lets one Rhino.Inside work with a full Rhino and with the
    /// RhinoCore build, as the search paths below do.
    /// </summary>
    static IEnumerable<string> RhinoLibraryCandidates()
    {
      if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
      {
        yield return "RhinoLibrary.dll";
      }
      else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
      {
        // Rhino.app
        yield return "RhinoLibrary.framework/Versions/A/RhinoLibrary";
        // RhinoCore
        yield return "libRhinoLibrary.dylib";
      }
      else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
      {
        yield return "libRhinoLibrary.so";
      }
      else
        throw new RhinoInsideInitializationException($"Unsupported platform");
    }

    /// <summary>
    /// The first RhinoLibrary candidate that exists, or the first candidate when none does,
    /// so that loading it reports the file a full Rhino would have.
    /// </summary>
    static string FindRhinoLibrary()
    {
      string first = null;
      foreach (var candidate in RhinoLibraryCandidates())
      {
        var path = Path.Combine(RhinoSystemDirectory, candidate);
        if (File.Exists(path))
          return path;
        first ??= path;
      }
      return first;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void SetLoaderProc(Action p);
    static void PrepareRhinoEnv()
    {
      SetupXamarin();
      EnsureBundleExecutable();

      s_rhinoLibraryPath = FindRhinoLibrary();
      nint rhinoLibraryHandle = NativeLibrary.Load(s_rhinoLibraryPath);

      try
      {
        IntPtr handle = NativeLibrary.GetExport(rhinoLibraryHandle, "RhLibRegisterDotNetInitializer");

        GCHandle loaderProcHandle = default;
        Action loaderProc = () =>
        {
          ExecuteLoadProc(AssemblyLoadContext.Default);
          loaderProcHandle.Free();
        };
        loaderProcHandle = GCHandle.Alloc(loaderProc);

        var setLoaderProc = Marshal.GetDelegateForFunctionPointer<SetLoaderProc>(handle);
        setLoaderProc(loaderProc);
      }
      catch (TypeInitializationException typeInitEx)
      {
        throw new RhinoInsideInitializationException($"Unsupported Rhino version", typeInitEx);
      }
      catch (Exception loadEx)
      {
        throw new RhinoInsideInitializationException($"Initialization error: {loadEx.Message} ", loadEx);
      }

      s_context = AssemblyLoadContext.GetLoadContext(typeof(Resolver).Assembly);
      s_context.ResolvingUnmanagedDll += NativeAssemblyResolve;
      s_context.Resolving += ManagedAssemblyResolve;

      AppDomain.CurrentDomain.AssemblyLoad += ManagedAssemblyLoaded;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int GetCLRRuntimeHost(ref Guid ptr, out IntPtr handle);
    static void SetupXamarin()
    {
      if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
      {
        var libCoreClr = NativeLibrary.Load("libcoreclr.dylib");
        var getClrRuntimeHostPtr = NativeLibrary.GetExport(libCoreClr, "GetCLRRuntimeHost");
        var getClrRuntimeHost = Marshal.GetDelegateForFunctionPointer<GetCLRRuntimeHost>(getClrRuntimeHostPtr);
        // var hostId = new Guid(0x90F1A06C, 0x7712, 0x4762, 0x86, 0xB5, 0x7A, 0x5E, 0xBA, 0x6B, 0xDB, 0x02);
        var hostId4 = new Guid(0x64F6D366, 0xD7C2, 0x4F1F, 0xB4, 0xB2, 0xE8, 0x16, 0x0C, 0xAC, 0x43, 0xAF);
        var result = getClrRuntimeHost(ref hostId4, out var coreclr_handle);
        if (result != 0 || coreclr_handle == IntPtr.Zero)
          throw new InvalidOperationException("Could not get CLR Runtime Host");

        // set handle/domain id for xamarin.mac to use
        var libXamarin = NativeLibrary.Load(Path.Combine(RhinoSystemDirectory, "libxamarin-dotnet-coreclr.dylib"));
        var coreClrHandlePtr = NativeLibrary.GetExport(libXamarin, "coreclr_handle");
        var coreClrDomainIdPtr = NativeLibrary.GetExport(libXamarin, "coreclr_domainId");
        Marshal.WriteIntPtr(coreClrHandlePtr, coreclr_handle);
        Marshal.WriteInt32(coreClrDomainIdPtr, AppDomain.CurrentDomain.Id);
      }
    }

    // Rhino crashes when it starts with its UI in a program that has no bundle executable name,
    // and a program that is not in an .app has none
    static void EnsureBundleExecutable()
    {
      if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        return;

      IntPtr info = CFBundleGetInfoDictionary(CFBundleGetMainBundle());
      IntPtr key = CreateCFString("CFBundleExecutable");
      if (info != IntPtr.Zero && CFDictionaryGetValue(info, key) == IntPtr.Zero)
        CFDictionarySetValue(info, key, CreateCFString(AppDomain.CurrentDomain.FriendlyName));
    }

    static IntPtr CreateCFString(string value)
    {
      const uint UTF8 = 0x08000100;
      return CFStringCreateWithCString(IntPtr.Zero, Encoding.UTF8.GetBytes(value + "\0"), UTF8);
    }

    const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    [DllImport(CF)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    static extern IntPtr CFBundleGetMainBundle();

    [DllImport(CF)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    static extern IntPtr CFBundleGetInfoDictionary(IntPtr bundle);

    [DllImport(CF)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    static extern IntPtr CFDictionaryGetValue(IntPtr dictionary, IntPtr key);

    [DllImport(CF)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    static extern void CFDictionarySetValue(IntPtr dictionary, IntPtr key, IntPtr value);

    [DllImport(CF)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    static extern IntPtr CFStringCreateWithCString(IntPtr allocator, byte[] value, uint encoding);

    static void ExecuteLoadProc(AssemblyLoadContext context)
    {
      // Revert to this once dotnetstart.10.dll is available.
      // int dotnetMajor = Environment.Version.Major;
      // TryGetAssemblyPathFromName($"dotnetstart.{dotnetMajor}", out string dotnetstartLib);

      // 2026.03.25 - Luis Fraguada
      // Temp workaround to build against .net10 and find dotnetstart.9.dll until dotnetstart.10.dll is available. 
      // We should remove this loop and directly look for dotnetstart.10.dll once it's available.
      string dotnetstartLib = null;
      for (int version = Environment.Version.Major; version >= 8; --version)
      {
        if (TryGetAssemblyPathFromName($"dotnetstart.{version}", out dotnetstartLib))
          break;
      }
      if (dotnetstartLib is null)
        throw new RhinoInsideInitializationException($"Could not find dotnetstart dll for .NET {Environment.Version.Major} or earlier in '{RhinoSystemDirectory}'");
      var assembly = context.LoadFromAssemblyPath(dotnetstartLib);
      var programType = assembly?.GetType("dotnetstart.DotNetInitialization");
      var method = programType?.GetMethod("Start");
      method?.Invoke(null, new object[] { "headless" });
    }

    static void ManagedAssemblyLoaded(object sender, AssemblyLoadEventArgs args)
    {
      var assembly = args.LoadedAssembly;

      if (assembly.IsDynamic
              || AssemblyLoadContext.GetLoadContext(assembly) == s_context)
      {
        return;
      }

      NativeLibrary.SetDllImportResolver(assembly, NativeAssemblyResolve);
    }

    static IntPtr NativeAssemblyResolve(string libname, Assembly assembly, DllImportSearchPath? searchPath)
    {
      if (s_nativeCache.TryGetValue(libname, out var ptr))
      {
        return ptr;
      }

      foreach (string path in new List<string>
      {
          assembly.Location,
          Path.Combine(RhinoSystemDirectory, "netcore"),
          RhinoSystemDirectory,
      })
      {
        var file = Path.Combine(path, libname + ".dll");
        if (File.Exists(file))
        {
          ptr = NativeLibrary.Load(file);
          s_nativeCache[libname] = ptr;
          return ptr;
        }
      }

      s_nativeCache[libname] = IntPtr.Zero;
      return IntPtr.Zero;
    }

    static IntPtr NativeAssemblyResolve(Assembly assembly, string name)
    {
      if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
      {
        if (!string.IsNullOrEmpty(name) && name == "RhinoLibrary")
          return NativeLibrary.Load(s_rhinoLibraryPath);
      }

      return IntPtr.Zero;
    }

    static Assembly ManagedAssemblyResolve(AssemblyLoadContext arg1, AssemblyName assemblyName)
    {
      string name = assemblyName.Name;

      if (string.IsNullOrEmpty(name) || name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase))
      {
        return default;
      }

      // load Microsoft.macOS in the default context as xamarin initialization requires it there
      // if (name == "Microsoft.macOS")
      // {
      //   return default;
      // }

      if (TryGetAssemblyPathFromName(name, out var path))
      {
        return arg1.LoadFromAssemblyPath(path);
      }

      return default;
    }

    static bool TryGetAssemblyPathFromName(string name, out string file)
    {
      file = default;

      foreach (string path in GetSearchPaths())
        if (TryGetAssemblyPathFromName(path, name, out string f))
        {
          file = f;
          return true;
        }

      return false;
    }

    static bool TryGetAssemblyPathFromName(string path, string name, out string file)
    {
      file = default;

      string f = Path.Combine(path, name + ".dll");
      if (File.Exists(f))
      {
        file = f;
        return true;
      }

      f = Path.ChangeExtension(f, ".rhp");
      if (File.Exists(f))
      {
        file = f;
        return true;
      }

      f = Path.ChangeExtension(f, ".gha");
      if (File.Exists(f))
      {
        file = f;
        return true;
      }

      return false;
    }

    static IEnumerable<string> GetSearchPaths()
    {
      if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
      {
        // Rhino.app
        yield return Path.Combine(RhinoSystemDirectory, "RhCore.framework/Resources");
        // RhinoCore
        yield return Path.Combine(RhinoSystemDirectory);
      }
      else if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
      {
        yield return Path.Combine(RhinoSystemDirectory, "netcore");
        yield return Path.Combine(RhinoSystemDirectory);
      }
      else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
      { 
        yield return Path.Combine(RhinoSystemDirectory);
      }

      foreach (var path in GetPluginSearchPaths())
      {
        yield return path;

        // Each plug-in has its own folder in Rhino.app, e.g. GrasshopperPlugin.rhp/Grasshopper.dll.
        // Elsewhere a .rhp is a file, so nothing matches.
        if (Directory.Exists(path))
        {
          foreach (var pluginDirectory in Directory.EnumerateDirectories(path, "*.rhp"))
            yield return pluginDirectory;
        }

        // Grasshopper.dll is here everywhere else: Windows, Linux and the Mac RhinoCore build
        yield return Path.Combine(path, "Grasshopper");

        // RhinoCodePluginGH is here
        yield return Path.Combine(path, "GrasshopperPlugin.rhp", "Components");
        yield return Path.Combine(path, "Grasshopper", "Components");
      }

      yield return Path.GetDirectoryName(typeof(Resolver).Assembly.Location);
    }

    static IEnumerable<string> GetPluginSearchPaths()
    {
      if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
      {
        // Must match the path Rhino uses (not Versions/A), or Grasshopper finds its components twice and shows a conflict dialog
        const string MANAGED_PLUGINS = "RhCore.framework/Resources/ManagedPlugIns";
        // Rhino.app
        yield return Path.Combine(RhinoSystemDirectory, MANAGED_PLUGINS);
        // RhinoCore
        yield return Path.Combine(RhinoSystemDirectory, "Plug-ins");
      }
      else if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) || RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
      {
        const string PLUGINS = "Plug-ins";
        yield return Path.Combine(RhinoSystemDirectory, PLUGINS);
        yield return Path.Combine(Path.GetDirectoryName(RhinoSystemDirectory), PLUGINS);
      }
      else
      {
        throw new RhinoInsideInitializationException($"Unsupported platform");
      }
    }
  }
}
