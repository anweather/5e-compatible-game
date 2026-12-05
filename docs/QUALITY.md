# Code quality checks

Automatic checks on our C#, so problems get caught without anyone needing to
read the code. There are two layers:

| Layer | Where you see it | What runs | Blocks anything? |
|---|---|---|---|
| 1. Analyzers | Unity's **Console**, as yellow warnings, every time scripts compile | Sonar, Unity and .NET analyzers on our code | No. Warnings never stop the game compiling |
| 2. Quality gate | GitHub, the **quality** check on every push and PR | Build of `Game.Core` (warnings fail), its 146 tests, formatting, duplicate code | Yes. A red check means fix before merging |

Only our code is checked: `unity/Assets/Prototype/` and `sandbox/src/`. The
Asset Store packs (`Starter Assets`, `UnityTechnologies`) are never analyzed,
with one exception noted below.

## Layer 1: analyzers in Unity

The analyzers are DLLs in `unity/Assets/Prototype/Analyzers/`, labelled
`RoslynAnalyzer` so Unity hands them to its compiler:

| Analyzer | Version | Finds |
|---|---|---|
| SonarAnalyzer.CSharp | 10.35.0.4138 | Bugs, code smells, unused code, methods that are too complex (cognitive complexity over 15), too many parameters (over 7) |
| Microsoft.Unity.Analyzers | 1.28.0 | Unity mistakes: `?.`/`??` on Unity objects, wrong message signatures, slow APIs in `Update` |
| Microsoft.CodeAnalysis.NetAnalyzers | 10.0.402 | .NET mistakes, including culture-dependent string calls that could break the deterministic core |

Unity 6.3's compiler is Roslyn 4.3, so an analyzer must be built against
Microsoft.CodeAnalysis 4.3 or older. All three are built against 3.11 or older.
Sonar's licence (source-available, free to use) is next to its DLL.

**Scope.** Unity runs an analyzer that sits next to an `.asmdef` only on that
assembly and on the assemblies that reference it. `Prototype.Analyzers.asmdef`
(made real by the comment-only `AnalyzerScope.cs`) is referenced by
`Chemistry.Tests`, `Prototype.AssetPacks.Editor` and the game's
`Prototype.Game`, `Prototype.Game.Editor` and `Prototype.Game.Tests` (which
hold `Scripts/`, `Scripts/Editor/` and the Unity-only tests), the probes'
`Prototype.Probes`, `Prototype.Probes.Editor` and `Prototype.Probes.Tests`
(`Scripts/Probes/`), and
automatically by `Assembly-CSharp` and `Assembly-CSharp-Editor`. Packs with their own `.asmdef` and Unity
packages don't reference it, so they aren't analyzed. Nor is the core's package
(`com.anweather.chemistry-core`, since chem-core 0.1.1): the boat game vendors it without our `Assets/`, so its
asmdefs name no analyzer assembly. Its sources get the same Sonar and .NET analyzers, at the same versions and
severities, from `dotnet build core -c Release -warnaserror` (layer 2 below and CI), where a warning fails the build. The exception is
two Starter Assets tutorial files that have no `.asmdef`
(`TutorialInfo/Scripts/Readme.cs` and `Editor/ReadmeEditor.cs`). They compile
into `Assembly-CSharp`, so they get 2 warnings. Ignore those, or see
"Recommendations".

**Severities** are in `unity/Assets/Default.globalconfig`. Unity 6.3 reads
that file for every assembly. It does not read `.editorconfig`. Each rule
that is switched off or turned up has its reason written next to it. The
core/ build reads the same file, so Unity and CI agree.

**Reading a warning:**

```
Assets/Prototype/Scripts/Kit/EventLog.cs(68,28): warning UNT0008: Unity objects should not use null propagation.
          file                         line,column      rule        what is wrong
```

Look the rule up by its ID: `S…` at `rules.sonarsource.com/csharp/RSPEC-<number>`,
`UNT…` at `github.com/microsoft/Microsoft.Unity.Analyzers/blob/main/doc/<ID>.md`,
and `CA…`/`IDE…` at `learn.microsoft.com/dotnet/fundamentals/code-analysis/`.

## Layer 2: the CI quality gate

`.github/workflows/quality.yml` runs when C#, rules or this tooling changes
(NuGet's packages cached, keyed on core's `.csproj` files):

1. **Build and test.** `core/Game.Core` (netstandard2.1, C# 9: D3's
   engine-free core) compiles `packages/com.anweather.chemistry-core/Runtime/*.cs` from
   where Unity keeps them. The `core/Chem.<Module>.Tests` projects run the same NUnit tests
   Unity runs in EditMode (`-s core/sweep.runsettings`: all of them). Every warning is an error, except cognitive
   complexity (`S3776`, see the baseline). The build also runs .NET's
   `latest-recommended` rules and the naming and code-style rules in the root
   `.editorconfig`.
2. **Format.** `dotnet format core --verify-no-changes` fails if spacing,
   braces or other style in Chemistry doesn't match `.editorconfig`.
3. **Duplicates** (`duplicates.yml`, apart because it scans the sandbox too, so a
   sandbox change runs it and not the dotnet jobs). `jscpd` (4.0.5, pinned in
   `tools/jscpd/package-lock.json`; `tools/jscpd/run.sh` runs it) looks for copy-pasted blocks (50 tokens
   and 5 lines or more) in `unity/Assets/Prototype` and `sandbox/src`. It
   fails if more than 2% of the code is duplicated. The settings are in
   `.jscpd.json`. C# and TypeScript are counted apart, so the sandbox was
   never checked against the core; it is frozen now and only adds 0% to the total.

The sandbox's own tests stay in `sandbox.yml`.

`Scripts/` (the MonoBehaviours) can't build outside Unity, so CI doesn't
cover it. Its only checks are the Unity console warnings.

**Reading a failure:** open the red **quality** check on the commit (or PR), then
the failed job:

- *build-and-test*: an `error XX1234:` line gives file, line and rule, read it
  as above. A `Failed <TestName>` line is a broken test.
- *format*: each line names a file and line that isn't formatted. Running
  `dotnet format core` fixes them all.
- *duplicates*: jscpd lists each clone as two file:line ranges. Move the
  shared code into one method.

## Running it locally

```sh
export PATH="$HOME/.dotnet:$PATH"          # .NET 8 SDK
dotnet build core -c Release -warnaserror  # analyzers, warnings fail
dotnet test core                           # the chemistry and live-mod tests
dotnet format core --verify-no-changes     # drop --verify-no-changes to fix
tools/jscpd/run.sh unity/Assets/Prototype sandbox/src   # jscpd, pinned in tools/jscpd/package-lock.json
```

In Unity: change any script (or **Assets → Refresh**). The warnings appear in
the Console once compiling finishes.

## Baseline (2026-11-09)

A cold `dotnet build core -c Release -warnaserror` reports **no warnings**: Chemistry's S3776 are gone
(`react-split`, 2026-11-03, split `World.React.cs`'s `Apply`, `RunEffect` and `Matches` into named steps, each
under 15; the others went with the chunked tick and later splits). The architecture the code follows is in
`docs/ARCHITECTURE.md`. `S3776` is still in `WarningsNotAsErrors` (`core/Directory.Build.props`); taking it out
would make a new over-complex method fail the build.

The 2026-10-25 baseline, after the clean-up, was **Scripts/ 0**, **Chemistry/ 6** (S3776: `World.React.cs`
×3 at 18, 28 and 69, `World.Terraform.cs` 23, `World.Spells.cs` ×2), pack 2.

Before the clean-up (2026-10-25, the code had grown since the first baseline
of 39) it was **Scripts/ 65**, **Chemistry/ 8**, pack 2: S3776 21, UNT0039 10,
S3358 9, S3973 8, CA1310 6, UNT0024 5, S2325 4, UNT0022 3, UNT0026 2, and
UNT0038, UNT0017, UNT0008, S1905 and S1121 once each. All of them in
`Scripts/` were fixed in the code, by splitting methods and files
(`ChemGrid.Visuals.cs` became `ChemGrid.Visuals.cs`, `ChemGrid.Effects.cs`,
`GridTileBuilder.cs`, `MaterialCache.cs` and `FireLightPool.cs`), ordinal string
comparisons, `RequireComponent`/`TryGetComponent`, and braces. One rule was
swapped rather than fixed: Sonar's S2325 ("make it static") flags Unity
messages such as `OnDestroy`, which Unity calls on an instance, so it is off and
.NET's identical CA1822 is on instead, which the Unity analyzers know to skip
for Unity messages (see `Default.globalconfig`). Naming rules (`IDE1006`) find
nothing in our code. jscpd finds one 5-line clone (the rules-folder lookup in
`ChemGrid` and the tests), 0.08% of the C#.

The Chemistry methods ported line by line from the TS sandbox have been split since (the sandbox is frozen, J-042).

## Windows PC check (2026-10-25)

First setup of the Windows PC (Ryzen 7 7700X, RTX 4080 Super) from
`docs/DEV_SETUP_WINDOWS.md`, on `feat/chunked-valley` at 4c35755, Unity 6000.3.27f1.

- `dotnet test core`: 124 passed. Editor EditMode tests: 124 passed.
  0 compile errors after Restore Asset Packs and Build Chemistry Yard.
- Play mode in the yard: walking, all 8 Elements spells, the Earth page and
  the mods panel work, with 0 console errors or warnings.
- First Windows player build (Prototype → Build → Windows): OK, 0 errors,
  14 warnings, 541 MB, 849 s.
- `SpellChemistryValley.exe -fps-probe`, 3840×2160 with the Editor still open:
  5979 frames over 45.3 s, mean 7.6 ms (132 fps), 95th percentile 9.9 ms
  (101 fps), worst 318.8 ms. No errors in the player log.
- Known pack error, ignored: importing the Unity URP Terrain pack logs a
  `NullReferenceException` in Shader Graph's `GraphData.GetPromotedInputs` for
  `Assets/TerrainDemoScene_URP/ShaderGraphs/SpeedTreeURP_Branch.shadergraph`.
  It is in the pack's own Shader Graph, not our code, and the Mac logs it too.

## Mac check (2026-10-25)

macOS player build on the M2 Pro, `-fps-probe` at 1600×900, at the
chunked-valley slice 2 commit 53df5de. Not comparable with the PC's 4K
numbers above: different machine, different resolution.

| Run | Mean | 95th percentile | Worst |
|---|---|---|---|
| Slice 2, run 1 | 16.7 ms | 23.7 ms | 612 ms |
| Slice 2, run 2 | 16.3 ms | 24.1 ms | 363 ms |
| Slice 2, run 3 | 16.3 ms | 23.7 ms | 288 ms |
| Slice 1 baseline, re-run in the same session | 15.7 ms | 23.0 ms | 269 ms |

So slice 2 costs about +0.6 ms mean and +1 ms at the 95th percentile.
Not profiled yet.

## Two-machine online check (2026-10-25)

The first online game between two real machines (`DEV_SETUP_WINDOWS.md`
step 4.5): the Windows player on the PC and the macOS player (universal
build) on the Mac, both built at c11083e, over Unity Relay.

- The PC hosted with `-host-online` (join code C7TT98), the Mac joined with
  `-join-code C7TT98` (`NetCommandLine`). Both logged the same
  `NET CONFIG: 10529554600652847332`.
- Both reported `players=2` and `desync=False` (the client checks the host's
  cells, rules and things checksum every 30 ticks) for the whole run, over
  1,100 ticks, with no exceptions on either side. Both advanced 60 ticks
  every 10 s.
- Andrew played on both: walking, casting and the chemistry looked the same
  on each, with no issues.
- What it took: the first attempt (50bc917) failed with "Failed to start the
  network manager" on the Mac. The network prefabs (`Generated/Things/`) and
  the in-scene `NetChem` object got different GUIDs on each machine, so the
  NetworkConfig hashes differed and the host refused the join, silently,
  since Netcode's warnings are compiled out of release builds. c11083e pins
  those ids (`StableNetworkIds`), and builds now log `NET CONFIG` to compare.
- Found on the way, fixed after: going online while a solo spell was in
  flight left its projectile throwing `MissingReferenceException` every
  frame (784 in 4 s); now the projectile fizzles when its caster is gone.

## Recommendations

- `Scripts/` has its own asmdefs now (a layer each, `Prototype.Kit` to
  `Prototype.Shell`, and the Editor and test assemblies), so `Prototype.Analyzers` could stop being
  auto-referenced: then `Assembly-CSharp` (now only the two pack tutorial
  files) would no longer be analyzed.
