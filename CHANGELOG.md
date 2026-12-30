# Change Log

## [Unreleased]
- Updated rhino and grasshopper dependencies to 9.0.26300.9401 (Rhino 9 release)
- Support the RhinoCore build on macOS: load libRhinoLibrary.dylib and find assemblies and plug-ins in the folder it is in
- Allow a trailing slash on the Rhino path passed to `Resolver.Initialize`
- Find RhinoWIP and RhinoBETA on macOS. A released Rhino of the same major version is always used first
- Fix `useLatest` on Windows picking Rhino 9 over Rhino 10
- Fix a crash on macOS when a program that is not in an .app starts Rhino with its UI
- Add `Launcher` to run your program with Rhino and its UI (macOS, moved from Rhino.Testing). Pass your own `ILauncher` to launch Rhino another way

## [9.0.26314.20380]
- Find Grasshopper and other bundled plug-ins on macOS
- Find Grasshopper from the Rhino install on Windows when using .NET Framework

## [9.0.26013.16420]
- Added .net 10 targets

## [9.0.26013.1000]
- Added version number generation

## [9.0.10]
- Updated rhino and grasshopper dependencies to 9.0.25350.305-wip

## [9.0.9]
- Allow resolving Microsoft.macOS assembly

## [9.0.8]
- Do not build net9.0-windows or net48 framework targets on Linux

## [9.0.7]
- Support two versions of the RhinoAPIVersion to allow Linux to use the Rhino.Inside nuget package

## [9.0.6]
- Updated rhino and grasshopper dependencies to 9.0.25252.12305-wip
- Added linux rhino install path

## [9.0.5]
- Added linux plugin search path to Resolver_NetCore.cs

## [9.0.4]
- Added linux path to Resover_NetCore.cs

## [9.0.3]
- Improved Resolver (use load context api)

## [9.0.2]
- Improved Resolver

## [9.0.1]
- Storng-named the library

## [9.0.0]
- Initial release for Rhino 9 on Windows (no macOS or linux yet)
