# CopperPlay

Game-independent planning and control learning for .NET 8 hosts. The host supplies observations, input execution, persistence and simulator access.

- [Library usage and search contracts](CopperPlay/README.md)
- [Navigation, learning and evaluation](CopperPlay/NAVIGATION.md)
- [AutoMapper for scrolling games](tools/AutoMapper/README.md) and [the Superfrog 1–1 comparison](benchmarks/Superfrog/README.md)
- [Passage discovery and the autonomous Superfrog 1–1 benchmark](benchmarks/PassageDiscovery/README.md)
- [Checkpoint planning](CopperPlay/README.md#checkpoint-planning) and [the optional Stryx emulator benchmark](benchmarks/Stryx/README.md)

Use the .NET 10 SDK with .NET 8 targeting packs.

```sh
dotnet restore CopperPlay.slnx --locked-mode
dotnet build CopperPlay.slnx -c Release --no-restore
dotnet test CopperPlay.slnx -c Release --no-build
dotnet pack CopperPlay/CopperPlay.csproj -c Release --no-build -o artifacts/packages
```

For offline restore add `--source <local-package-feed> -p:NuGetAudit=false` to the restore command. Stage the resulting development package in the consuming host's local feed. Use a fresh version for changed packages.

The imported commits carry CopperScreen-Commit trailers recording the original IDs from both lines of development. CopperScreen owns emulator integration, gameplay recordings and native replay checks. Keep private checkpoints and media outside this repository.

## Publishing

After the main branch CI succeeds, create an annotated `copperplay-vX.Y.Z` tag
at the tested commit. Dispatch `publish-copperplay.yml` on main with the stable
version and CI run ID. The workflow checks both archives against the tag and
uses the nuget environment and NuGet trusted publishing to upload them.
Never rebuild a published version.
