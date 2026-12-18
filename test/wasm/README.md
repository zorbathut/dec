# WebAssembly test cells

Dec's unit suite (`test/unit`) and recorder_enumerator's suite (`extra/recorder_enumerator/test`) run in-process on browser-wasm, in four cells:

| Variant | Runtime | Runs under |
|---|---|---|
| `mono-interp` | Mono, interpreted | Node |
| `mono-aot` | Mono, AOT-compiled (trimmed, `TrimMode=partial`) | Node |
| `mono-aot-threads` | Mono, AOT-compiled, multithreaded | headless Chrome |
| `coreclr-interp` | CoreCLR (.NET 11, interpreter only) | Node |

`util/wasm/run.py [variant ...] [--suite unit|recorder_enumerator] [--list]` publishes and runs them; CI's `wasm` job runs one variant per matrix entry. The threaded cell needs a browser because .NET's threaded wasm runtime refuses Node, and a cross-origin-isolated page, which the script's local server provides.

Prerequisites: the `wasm-tools` workload in the .NET 11 SDK on PATH (`dotnet workload install wasm-tools`; it bundles Emscripten and both runtimes), Node 24 or later (exnref exceptions), and for the threaded cell Chrome (`--chrome`, `$DEC_CHROME`, PATH, or else the script downloads its pinned chrome-for-testing into `.tools/`).

## Layout

* `Variant.props`: everything that differs between cells, derived from `DecWasmVariant` and `DecWasmSuite`, including each cell's own `obj/` and `bin/`. Cells must never share incremental state: a publish over another cell's output reuses its fingerprinted or AOT files.
* `unit/`, `recorder_enumerator/`: the suites' sources compiled as plain libraries, under their desktop assembly names, without the desktop projects' test SDK, which can't run in wasm. Each embeds its `data/` directory as `testdata:` resources.
* `host/`: the wasm executable. `Program.cs` extracts the suite's data into the in-memory filesystem, checks that the cultures the suite uses have real ICU data, and runs the suite with NUnit's own engine on the calling thread, printing a `START` line per case (so a crash names its test), failures, skip counts, and a final `DEC-TEST-EXIT:<failures>` sentinel the drivers read.

## Capabilities

Some cells lack things parts of the suite need. Those tests call `DecUtilLib.Capabilities.Require(Capability.X)` (or `Present`, to pick a fallback) instead of checking the platform themselves, and the cell declares what it lacks in `Variant.props` (`DecWasmMissingCapabilities`, compiled into the host as assembly metadata). A declared-missing capability skips the test with a `Capability unavailable: X` reason the runner tallies. A capability that's missing without being declared, or declared but present, fails the test, so a misdetection can't silently shrink the suite; desktop declares nothing, so there everything must be present.

| Capability | Missing on | Why |
|---|---|---|
| `RuntimeCompile` | every cell | Roslyn needs assemblies on disk; this skips Validation modes and Golden |
| `Threads` | all but `mono-aot-threads` | single-threaded runtimes |
| `SourceTree` | every cell | meta-tests that scan `src/` |
| `DeepStack` | interpreters | the suite's deliberately deep data overflows them; Dec's stack guard refuses it, which `StackGuard` tests cover |
| `GuardReliable` | `coreclr-interp` | CoreCLR's interpreter overflows even after the guard trips (ARCHITECTURE.md "Stack Exhaustion"). The AOT cells run out of the JavaScript engine's own stack, which .NET can't see, but the browser limits' ceiling stops Dec first there |
| `PreciseGc` | AOT cells | conservative stack scanning can keep a dropped object alive |

A new test needing one of these calls `Require`; a new gap gets a new `Capability`, declared where it applies.

## Comparing against desktop

`run.py --list` also prints every discovered case as `LIST <full name>` before running them; compare it with the desktop `dotnet test --list-tests -- NUnit.DisplayName=FullName` to see that no case went missing from a cell. The runner also fails a run whose executed count differs from its discovered count.

Each cell builds into its own `obj/` and `bin/` under `test/wasm/host/` (all eight together take about 3 GB); delete them when done.
