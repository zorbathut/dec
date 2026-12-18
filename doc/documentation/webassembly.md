# WebAssembly

Dec's test suite runs on .NET 11's browser WebAssembly runtimes: Mono interpreted, Mono AOT-compiled, Mono AOT-compiled with threads, and the experimental CoreCLR interpreter. This can take some configuration to tune properly.

## Deeply nested data

Browsers give WebAssembly much less stack than desktop runtimes, and Safari's threaded Web Workers least of all, at about 450 KB. With AOT compilation, .NET can't see how much of the browser's own stack is left, so Dec can't detect exhaustion before the browser kills the call with "Maximum call stack size exceeded", thereby irrevocably corrupting the .NET runtime.

Dec therefore counts depth instead. `Recorder.Write`, `Recorder.Clone`, and `Recorder.Checksum` are limited to a fixed number of nested nodes on the stack and resume the rest from a shallow stack later. Where Dec can't split, as with deep unshared data in `Recorder.Read`, it reports the data as too deeply nested rather than crash. Clone can only do this at `.Shared()` objects, so record long chains with `.Shared()` links.

There is, as near as I can tell, no way to reliably detect the stack size from within .NET besides "run up against it (and irrevocably corrupt the .NET runtime)", which is obviously not a good solution. Dec autodetects running in a browser, and refuses to work there until you tell it which limits to use with `Config.SetEnvironmentLimits`.

You've got two choices:

* Explicitly limit Dec to browser limits everywhere. If this config change is made on all platforms then it will limit the depth available on desktop. On the other hand, you'll also be (more) assured that anything that works on desktop will also work on mobile.
* Tell Dec to set browser limits based on platform. This allows it to take advantage of the desktop's further stack depth but - if you're doing most of your development on desktop - invites an entire class of release-only bugs.

We recommend the first, which is:

`Dec.Config.SetEnvironmentLimits(Dec.Config.EnvironmentLimits.BrowserLimitsForced);`

and you can find the other options in the EnvironmentLimits enum.

Be aware that Dec's limits cover its own recursion and reasonable common Record() functions, but a `Record()` function that itself uses a lot of stack between calls into Dec can still overflow. If Safari-with-aot-threading is a deployment target, we highly recommend explicitly testing on Safari.

If you're not planning to use threading, or are but know it won't be run on Safari, or Safari has increased its limits since this writing, you are *to the best of our knowledge* safe to turn on desktop limits everywhere, with Dec.Config.EnvironmentLimits.DesktopLimitsForced. Use this at your own risk.

If future web browsers are even more restrictive and it breaks your code, well, sorry.

Better solutions appreciated.

## Trimming

A wasm release publish is trimmed. Dec carries a trimmer descriptor that keeps what it reaches by reflection in the framework (tuple members and dictionary comparers); Dec's test suite passes trimmed with `TrimMode=partial`, which trims only the framework, though that only shows what the suite exercises. With `TrimMode=full`, the trimmer also removes members of your own types that only Dec's reflection reaches; root your assemblies (`TrimmerRootAssembly`) or describe what to keep.

Tuple fields serialize under the element names from their `TupleElementNamesAttribute`. If a trimmer removed that attribute, the same data would be written with `li` elements instead, so keep it if you configure more aggressive trimming.

## Cultures

A wasm app loads only part of ICU's culture data by default. A `Config.CultureInfo` outside it silently falls back to invariant formatting, which changes how numbers parse. Set `BlazorWebAssemblyLoadAllGlobalizationData` to `true` in your project to load all of it, or pick a culture in the default set.
