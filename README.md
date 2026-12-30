# Rhino.Inside®

[![Discourse users](https://img.shields.io/discourse/https/discourse.mcneel.com/users.svg)](https://discourse.mcneel.com/c/rhino-inside/110)

The Rhino.Inside® technology allows Rhino and Grasshopper to be embedded within other products.  It may be possible to:

* Starting Rhino and Grasshopper as an add in another product.
* Call directly into the host's native APIs from a Grasshopper or Rhino plugin.
* Access Rhino's APIs through the host application.
* Grasshopper definitions can be opened and previewed in Rhino within the same process as the parent.
* Object can be natively created by Rhino or Grasshopper within the parent product.

## Finding Rhino

Call `Resolver.Initialize` once, before using any Rhino types:

```csharp
// use the installed Rhino with the same major version as Rhino.Inside
RhinoInside.Resolver.Initialize();

// or use the newest installed Rhino
RhinoInside.Resolver.Initialize(useLatest: true);

// or use a specific Rhino
RhinoInside.Resolver.Initialize("/Applications/Rhino 9.app");
```

On .NET Framework, set `Resolver.UseLatest = true` before calling `Initialize()` instead of passing `useLatest`.

### Rhino WIP and BETA on macOS

`RhinoWIP.app` and `RhinoBETA.app` are also found in `/Applications` and `~/Applications`. When more than one Rhino is installed:

- By default, only the same major version as Rhino.Inside is used. A released Rhino (e.g. `Rhino 9.app`) is used first, then BETA, then WIP.
- With `useLatest`, the highest major version is used. If the versions are the same, the order is also released, BETA, then WIP.

For example, with Rhino.Inside 9:

| Installed | Default | `useLatest` |
| --- | --- | --- |
| `Rhino 9.app` + `RhinoBETA.app` (v9) | `Rhino 9.app` | `Rhino 9.app` |
| `Rhino 9.app` + `RhinoWIP.app` (v10) | `Rhino 9.app` | `RhinoWIP.app` |

## Examples:
  - [Rhino 9 (dotnet core)](https://github.com/mcneel/rhino-developer-samples/tree/9/rhino.inside/dotnet-netcore)
  - [Rhino 9](https://github.com/mcneel/rhino-developer-samples/tree/9/rhino.inside/dotnet)
