# WebAssembly

Dec's test suite runs on .NET 11's browser WebAssembly runtimes: Mono interpreted, Mono AOT-compiled, Mono AOT-compiled with threads, and the experimental CoreCLR interpreter. A few things behave differently there.

## Deeply nested data

The wasm interpreters have small stacks. Reading or parsing data nested a few hundred levels deep without `.Shared()` links runs out of stack well before it would on desktop. Dec detects this and reports an error instead of crashing: `Recorder.Read` and `ReadSimple` return default, the parser keeps what it read of that dec, and `Recorder.Checksum` throws rather than return a value. Recording long chains of objects with `.Shared()` lets Dec write them as references, which keeps them shallow.

Some limits remain. Dec's check covers its own recursion, so a `Record()` function that itself uses a lot of stack between calls into Dec can still overflow. On the experimental CoreCLR interpreter the check fires but the runtime overflows anyway, so deep data still crashes there. And with Mono AOT, nesting that `Recorder.Checksum` can't split, such as containers inside containers, runs out of the browser's own stack after about a thousand levels, which Dec can't see, and crashes.

## Trimming

A wasm release publish is trimmed. Dec carries a trimmer descriptor that keeps what it reaches by reflection in the framework (tuple members and dictionary comparers); Dec's test suite passes trimmed with `TrimMode=partial`, which trims only the framework, though that only shows what the suite exercises. With `TrimMode=full`, the trimmer also removes members of your own types that only Dec's reflection reaches; root your assemblies (`TrimmerRootAssembly`) or describe what to keep.

Tuple fields serialize under the element names from their `TupleElementNamesAttribute`. If a trimmer removed that attribute, the same data would be written with `li` elements instead, so keep it if you configure more aggressive trimming.

## Cultures

A wasm app loads only part of ICU's culture data by default. A `Config.CultureInfo` outside it silently falls back to invariant formatting, which changes how numbers parse. Set `BlazorWebAssemblyLoadAllGlobalizationData` to `true` in your project to load all of it, or pick a culture in the default set.
