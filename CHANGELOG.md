# Changelog
All notable changes to this project will be documented in this file.


## [unreleased]
### Added
* Official net11.0 support, including a native net11.0 build.
* WebAssembly support, tested on .NET 11's Mono (interpreted, AOT, and AOT with threads) and its experimental CoreCLR interpreter. Deeply nested data has limits there; see the WebAssembly documentation page.
* recorder_enumerator: LINQ iterators from WebAssembly's size-optimized System.Linq.
* recorder_enumerator: net11.0 support.
* Modding: New extra with mod manifests, dependency resolution, automatic load order, mod assembly loading, and mods replacing the game's files with their own copies.
* `Config.TypeCachesClear()`, making Dec pick up converters and types from assemblies loaded after it last looked, such as plugins.
* `[Dec.Setup]`, `[Dec.SetupAfter]`, and `[Dec.SetupBefore]` attributes, enabling an attribute-driven setup graph that generalizes ConfigErrors/PostLoad.
* `Reflection.Enumerate()`, used to inspect every position a `Recorder.Write()` of an object would serialize, including `ConverterRecord` and `ConverterFactory` bodies, or every field a `Composer` write of a Dec would.
* `Reflection.SetByPath()`, setting a value at a position reported by `Enumerate` by replaying the `Record()` bodies that lead to it, or by writing a Dec's fields through reflection.
* `Dec.Path` now supports `Equals` and `GetHashCode`.
* `IRefName`, letting an object name its own entry in a Recorder's reference block instead of accepting a generated `ref00000`-style name.
* `IRefForce`, hoisting an object into the reference block even when only one reference to it exists. This requires `.Shared()` positions, just like any other reference.
* `ConverterFactoryFields`, a converter base that records a type as a list of its fields (`RecordField`), compiled to code once per converter; useful for types you can't give a `Record()` function. Unlike `Record()`, reading resets every listed field to its default first, so a field missing from the data ends up default.
* `Config.SetEnvironmentLimits()`, choosing the stack limits Dec works within. Desktop needs no choice; in a web browser, Dec refuses to work until one is made. Under browser limits, Clone warns about unshared nesting past 12 nodes and errors past 24; Read, Write, Checksum, dec parsing, and `Reflection.Enumerate` report data nested past 32 where they can't split it, and Write writes null in its place.

### Breaking
* `SetupDependsOnAttribute` removed, replaced with `[Dec.SetupAfter]`.
* `Dec.Path` can no longer be subclassed outside the library; it gained an internal abstract member. Let me know if you needed that.
* It is now an error to use a shared class that overrides `GetHashCode()` as a dictionary key or hash set element. Sharing value-hashed keys has never worked properly; this adds an error to it. Classes without GetHashCode() still work; shared identity-hashed keys continue to be supported. If you have a shared class overriding GetHashCode() just to reimplement identity hashing then it will now break, but also, that's weird? Why were you doing that? Let me know if you need a workaround. 
* Using a Recorder outside the `Record()` call it was passed to is now reported as an error in most cases. That covers a Recorder kept past its call, one used from another thread, and an enclosing object's Recorder used while a nested `Record()` is running. None of these ever worked reliably and I hope nobody was doing them; if you were, come pester me on Discord.
* `Recorder.Clone` copies a boxed struct reached from two places into two boxes, as Write and Read always have, instead of sharing one.
* Recorders and dec-path lookups now track references by identity instead of `Equals()`; this should always have been the case, sorry. As always, if you were relying on this, come talk to me.
* `Record()`, `Create()`, and `Read()` of an object that several layers of an inherited or modded dec set now run once over all the layers, instead of once per layer.

### Obsoleted
* `ConfigErrors` and `PostLoad` are now marked `[Obsolete]` in favor of `[Dec.Setup]` functions. They'll be removed in the future.

### Improved
* `Recorder.Checksum` splits deeply nested records the way Write and Clone do, so their depth no longer runs it out of stack; checksums of deep data change.
* Performance improvements to `Recorder.Clone`, `Recorder.Checksum`, `Recorder.Read`, `Recorder.Write`, and dec parsing. Some of these need .NET 6 or later, or runtime code generation, so the netstandard2.1 build (Unity), IL2CPP, and NativeAOT get less of them.
  * Changes:
    * `Recorder.Clone` and `Recorder.Checksum` reuse their internal state within a call, and their reference tables between calls on the same thread. Those tables can keep up to around 12 MB per thread when one thread runs both on very large graphs.
    * `Recorder.Clone` copies dictionaries, and primitive, enum, and copy-as-is struct fields, without boxing them.
    * `Recorder.Checksum` hashes primitive and enum fields without boxing them.
    * `IRecordable` structs are cloned and checksummed without boxing.
    * `Recorder.Write`, `Recorder.Clone`, and `Recorder.Checksum` do less work in projects that use `DecLookup` or `DecRegister`, and on objects with few fields.
    * RecorderEnumerator records user iterators and closures through generated code instead of reflection, and creates iterators faster.
    * XML reading does much less redundant work per element, and large `Record()` objects are no longer quadratic.
    * `Dag.CalculateOrder` is no longer quadratic on large inputs.
  * Synthetic benchmarks (Dec's own suite) on .NET 10, against v0.11.1:
    * `Recorder.Clone`:
      * large class graphs: 40-70% less time and 75-95% less allocation;
      * small objects: 15-40% less time;
      * dictionaries: 25-85% less time and 75-80% less allocation;
      * struct-heavy data: 78-94% less time and 97-99% less allocation. Struct collections that hit the quadratic case listed under Fixed save up to 99%.
      * arrays and hash sets of primitives: unchanged.
    * `Recorder.Checksum`: 20-70% less time, usually with 80-99% less allocation.
    * `Recorder.Read`: 25-55% less time with about half the allocation. Dec parsing: about 25% less time.
    * RecorderEnumerator coroutines:
      * Clone and Checksum: about 80% less time and 97% less allocation;
      * Write and Read: about 45% less time.
    * `Recorder.Write` otherwise: mostly unchanged, with up to 15% less time in projects that use `DecLookup` or `DecRegister`.
  * A real game's save with 150 live critters, on .NET 10, against an unreleased build from just before the Clone/Checksum work, since v0.11.1 can't build the game. Clone and Checksum on that build match v0.11.1 in synthetic benchmarks.
    * `Recorder.Clone`: from 19.5 ms and 27.1 MB allocated to 2.6 ms and 1.1 MB.
    * `Recorder.Checksum`: from 7.2 ms and 13.6 MB allocated to 2.1 ms and 0.8 MB.
    * Over 1000 back-to-back calls, gen2 collections went from 16 to 0 for Clone and from 6 to 0 for Checksum, and 99th-percentile Clone time fell from about 39 ms to under 9 ms.
    * `Recorder.Read` and `Recorder.Write` of the save took the same time. Read allocated 31% less. That build already had the first XML-reading improvement, worth about 25% of synthetic Read time, and most of this Read time is spent in the game's own code.
* RecorderEnumerator: Skip `<>l__initialThreadId` and reset it to an invalid value on deserialization, making behavior and checksums slightly more reliable.
* `Recorder.WithFactory` leaves its factory dictionary unmodified, so one dictionary can be shared between concurrent Recorder calls.
* `Dec.Path` is now somewhat more specific.
* Duplicate reference IDs in a Record are now reported instead of silently overwriting each other.
* A reference ID that is also a dec path is now reported.
* Some write errors now embed the error into the output itself, so it can be reported accurately on read.
* A Recorder reference that can't be written now reads back as null instead of as a default-constructed object.
* A non-`.Shared()` reference to an object that was already written as shared is still an error, but is now written as a working reference instead of being lost.
* Simplified Checksum-related Paths.
* RecorderEnumerator: Recording the state machine of an async method or async iterator now reports that `[RecordableEnumerable]` supports only synchronous iterators, instead of asking for the attribute or failing on the async machinery's own fields.
* When several layers of an inherited dec give a `class` for the same member, the most-derived one now wins; previously a child naming a class for an object its parent had already set up was an error. A layer that replaces the member, with `mode="replace"` or as a container written with no mode, now discards earlier layers' class along with their contents, and a container's class no longer has to match a C# default that it replaces, in decs and in `Recorder.Read` alike.

### Fixed
* NullReferenceException serializing tuples in trimmed builds, such as WebAssembly and NativeAOT publishes.
* Duplicate dictionary keys compared with default equality instead of the dictionary's comparer in trimmed builds.
* Process-killing stack overflow reading, parsing, writing, or checksumming deeply nested data, even a few dozen levels deep in Safari's Web Workers.
* Spurious `Recorder.Clone` depth warnings for unshared fields deep inside `.Shared()` structures.
* Recorder.Read crash on a `<Ref>` element with invalid `class`.
* Deep shared objects at exactly the wrong depth could end up corrupted.
* Typo in the shared-reference mismatch error message.
* The error for two non-`.Shared()` references to one object no longer claims that the second was shared.
* Warnings for serializing a type that can't be constructed were incorrectly formatted.
* Spurious "cannot be constructed" warning for an `IRecordable` without a parameterless constructor that a `Recorder.WithFactory` factory builds.
* Stale "cannot be constructed" warnings, or missing ones, for converted types after `Config.ConverterFactory` changed.
* A gnarly error caused when checksumming a multidimensional array holding both RecordAsThis() elements and nulls.
* `Recorder.Clone` of an object whose `Record()` reads fields but writes none crashed with a NullReferenceException.
* `Recorder.Clone` could crash with a NullReferenceException in deep stacks when an object failed to construct, or when a `Tuple` field started out null.
* `Recorder.Clone` was quadratic on collections of structs with a common first field.
* `Database.DecLookupEnable` on an object the dec database didn't create threw an exception.
* RecorderEnumerator: A closure capturing variables from more than one nested scope, such as a method local and a loop local, couldn't be written to XML.
* A `T?` whose `T` has a Dynamic converter failed with an exception.
* Redundant parse issues with deep dec inheritance from non-abstract parents.
* The error for a missing parent named the dec at the bottom of the inheritance chain instead of the dec whose parent was missing.
* A cycle of `parent` attributes hung `Parser.Finish()` forever; it's now reported as an error.
* Every dec inheriting via a dec with a missing parent reports it separately.
* A missing parent or parent cycle among abstract decs went unreported unless some concrete dec inherited from them.
* A container member written with `mode="replace"` and a `class` kept the type of its C# default value instead of taking the named class.
* An object patched by more than one layer, such as a parent and child dec both setting fields on it, was registered with `Index<T>` once per layer.
* Contents of a parent dec or base mod that a later layer replaced were still built, so they took `[Dec.Index]` slots and stayed referenced by internal lookup tables forever. That included dictionary values a `mode="patch"` layer replaced, and members of `IRecordable` and converter-based objects.
* A `Record()` that reads into a freshly created container lost the parent dec's entries.
* A `mode="patch"` dictionary with a custom key comparer didn't report keys its comparer considered duplicates.
* Awkward error report interactions with Record(), indentation, and unknown fields.
* Parse issues with arrays containing nothing but whitespace getting confused with base64 arrays.
* Stray text was reported only in the first node.
* Stray text between decs silently ignored.
* Values split by an XML comment or CDATA section were read only up to the split; a byte array's base64 after a comment read as empty.
* A carriage return written to XML came back as a line feed when read.
* `Recorder.Checksum` crashed on an enum not backed by `int`.


## [v0.11.1]
### Added
* Support for IList/IDictionary/ISet containers, besides the "standard" examples of those.
* Threading contract documentation in ARCHITECTURE.md.
* `[Dec.FactoryOnly]` attribute for Converter classes that must be produced on demand instead of auto-registered.

### Breaking
* Recorder.WriteValidation(), Composer.ComposeValidation(), Config.UnitTestParameters, and Index.Clear() are now internal. These were testing-only APIs not intended for external use. If you were using these, let me know!
* Removed netcoreapp2.1/netstandard2.0 targets. Unity is on netstandard2.1 and that's basically the only reason I'm going this far back, no point in making my life even harder, I'd just thought netstandard2.1 implied netcoreapp2.1. Also, Microsoft, your numbering system sucks. Let me know if you were for whatever reason relying on these. 
* Changed user type discovery to look for assemblies depending on Dec instead of a hand-maintained substring blocklist. This should result in much faster loads and much less chance of error; if you're doing something weird, it *might* end up having trouble finding your assembly. Let me know if this happens and we'll fix it.

### Changed
* Reading the same-named field twice now generates a warning and provides the same data twice.

### Improved
* Dictionary checksums can now deal with shared objects introduced in the Value (though still not in the Key).
* Added support for runtime-IL-emitted array creation functions, which are about 2.5x faster on very small arrays. This degrades smoothly to a non-IL-emitted solution on systems that don't support it.
* Added caching for part of the XML reflection system, improving some benchmarks by up to 100%.
* Added caching for sharability testing, improving general performance by around 5%.
* Added caching for object construction, improving general performance by around 2%.
* Added caching for compose decisions, improving write performance by around 5% in some cases (and reducing it in others that will be solved through other methods.)
* Added caching for clone decisions and reflection targets, improving clone performance by up to 60% when dealing with small objects.
* Reorganized structures for cloning, generally improving clone performance by 10-20%.
* Added delegate caching for Set/Stack/Queue, increasing performance by a few percent for reads and by 50%+ for clones.
* A bunch of diagnostic messages rephrased to reduce confusion.
* Too-many-types-found error message now gives a lot more diagnostic info.
* Actually provide a native net10 build, whoops.
* Do a better job of detecting backing fields.
* Removed the workaround for the .NET Core 2.1 float-roundtrip bug since we no longer support that target.
* Distinguished Set element paths from dictionary key paths.
* Error messages when you're trying to use a generic of a missing arity.
* Various type-parsing error messages.
* Error messages given by accessing StaticReferencesAttribute at the wrong time.
* Logging documentation.

### Fixed
* Race condition in Serialization.Initialize().
* Missing converter initialization in Composer.
* Race condition in type-hierarchy caches.
* Thrown exception and parse failure if given a StaticReferences class with readonly members.
* Deserialization failure on Nullable IRecordable value types whose Record uses textual content.
* CloneClassAsSharedRef missing the Attribute suffix. This is technically breaking but it'd be really weird to rely on the exact class name.
* Obsolete documentation on StaticReferencesAttribute.Initialized(), along with a related anti-optimization.
* User-type discovery could crash when a user assembly had a broken dependency.
* Changing `Config.ConverterFactory` would not update caches properly.
* `Recorder.Ignore()` could generate errors instead of suppressing them.
* Primitive-parse errors leak obscure exception messages.
* XML parse errors leak obscure exception messages.
* Types not discovered if placed in the Dec namespace (which is weird, why are you doing that, but okay fine.)
* Default Unity and Godot handlers don't work when Dec is consumed as a NuGet package.


## [v0.11.0]
### Added
* Official net10.0 support (nothing changed aside from adding a build target.)
* Config.CompatDecLookup for remapping old Dec names to new Dec names during lookup, useful for backwards compatibility when renaming Decs.
* recorder_enumerator: net7.0, net8.0, net9.0, and net10.0 support.
* Added Database.DecRegisterForbid() to forbid certain objects from being serialized. This also might end up changing at some point in the future, though the basic functionality will remain in some form.

### Breaking
* Stop ignoring whitespace. I . . . actually don't remember why I did this. It's not necessary for numbers, and it just makes it impossible to store strings with prefix/suffix whitespace, which breaks the guaranteed roundtrip requirements. If you're reading this in to-be-released notes then let me know if it breaks your workflow, otherwise this is probably going live.
* recorder_enumerator: Changed setup system to validate .net version.

### Improved
* Error message with multiple nodes of a single name.
* RecorderEnumerator: Support for SelectIPartitionIterator, enabling OrderByDescending().Select() chains.

### Fixed
* String roundtripping with leading/trailing whitespace.
* Exceptions thrown in Recorder could propagate outside Dec.
* Issues with running in test environments on .NET 9.
* Parse error in Loaf example.
* recorder_enumerator: Incorrect cloning of Delegates with a target.
* Concurrency issue with Converter factories.


## [v0.10.0]
### Added
* Initial support for Recorder backwards-compatibility type replacement.
* Default Godot support for error reporting, though right now it works only if the source is embedded in the project.

### Breaking
* Okay I kinda screwed up the Dec Ref thing. Sorry about that. The system should not have been enabled by default; it turns out this causes a bunch of weird unexpected issues. Dec Refs are now disabled by default, and need to be opted-in per-object in PostLoad(). This is a breaking change, although I suspect if you notice any change in your own project, it's likely to be "oh, that was broken before, and now it isn't".
* Also the interface to opt-in to Dec Refs has changed; look at Database.DecLookupEnable() and Database.DecLookupRegisterCustom().
* This is probably not the final form of this feature. I do promise to include this basic functionality in the future, but the actual shape of it might differ considerably.

### Improved
* Added support for RecordAsThis() after a class tag.
* Special-case behavior to convert byte[] input into a Base64-encoded string in XML.
* Special-case error when hitting a shared-object error while recording an empty Array.
* Preemptive warning messages when recording an object that cannot be instantiated.
* Error messages on fatally malformed XML.
* Performance for cloning small arrays improved significantly (~20% in a semi-realistic test case).
* Performance for cloning generic objects improved somewhat (~10% in a semi-realistic test case).
* Warning message attached to the default Error exception-throw behavior.
* More documentation regarding error log exception behavior.
* Error message for unused text content in XML nodes handled by Recorders.

### Fixed
* Thread contention error when running Dec on multiple threads simultaneously.
* Error when cloning a ConverterString-driven class without a parameterless constructor.
* Parsing a class tag of UnknownClass[] results in an unhandled exception.
* Parsing generics with multirank arrays as parameters.
* Overly verbose output when serializing primitive array types.
* Thrown exception when parsing a generic with an invalid parameter.


## [v0.9.0]
### Added
* Initial implementation of Record.Checksum(), intended for easy and fast comparison of recordable objects.
* Initial implementation of Record.ChecksumDiff(), intended for easy and fast detection of how recordable objects differ.
* Added Intent property to Recorder to indicate Serialization/Cloning/Checksum purpose.
* Official support for nullable value types.

### Breaking
* Fixing "Recorded Types could be stored as Dec Refs if the right type showed up in the Dec system" may result in v0.8.0 savegames being broken, sometimes unexpectedly. If this is a problem for you, let me know and I'll come up with a fix. I admit I'm kinda hoping nobody cares.

### Improved
* Exception messages for ConfigErrors() and PostLoad() now include the Dec name.
* Error messages for trying to clone an object into a different object type.
* Remove unnecessary class tag on Recorder nullable fields.

### Fixed
* Reading recorder files with objects with a missing Converter could result in an unhandled exception.
* Cloning objects with children with missing Converters could result in an unhandled exception.
* Recorded Types could be stored as Dec Refs if the right type showed up in the Dec system.


## [v0.8.0]
### Added
* SetupDependsOnAttribute, which allows you to define ConfigErrors/PostLoad dependencies between Dec classes. This is a prototype and will probably change in the future.
* A general-purpose stable dag evaluator, which is exposed mostly because it's often convenient.
* Recorder.InputContext, which gives contextual diagnostic information useful for reporting Recorder issues.
* Debug-log functions to Context and Recorder, making it easier to report issues.
* The ability to reference class objects contained within Decs. Right now the path generation works only for members, lists, arrays, and values of dictionaries that are input with non-`li` keys; this will probably be improved later.
* Added Database.RegisterLookup() to manually add global lookup references. No guarantee this interface keeps existing in this form. But it's there, and one way or another I'll continue to support similar functionality.

### Breaking
* Dec doesn't guarantee what order Decs are initialized in, and it still doesn't . . . but it was *pretty consistent*, and boy, did the above change seriously scramble the order they tend to get initialized in! If you have load dependencies, even if you don't realize that you do, don't be surprised if stuff breaks. Future versions of Dec might include a Dev Mode that intentionally randomizes load order (within the bounds of dependencies) to help catch these issues.
* PostLoad() no longer runs after *all* ConfigErrors(), but only after its own ConfigError(). This was never guaranteed either but you might have been relying on it. This entire system really needs a revamp. Sorry. Come pester me on Discord if you have a strong opinion on how it should work.
* Rename Dec.InputContext to Dec.Context, since it will now also apply to things that aren't input. Sorry about this one too - it'll take some renaming.
* Split CloneWithAssignmentAttribute into CloneStructPiecewiseAttribute and CloneClassAsSharedRef, because the description of CloneWithAssignmentAttribute was just plain confusing.  I don't think anyone's using Clone besides me. If you are, come talk to me on Discord so I can make sure it's doing what you need.

### Improved
* Error messages regarding Shared/Unshared conflicts now report the actual location of those conflicts. This is a first revision; please give feedback.
* Clone performance on Dictionaries with asymmetrical clone-as-valuelike parameters.
* General Clone performance regarding asymmetrical clone-as-valuelike parameters.

### Made Worse
* The new Path system is probably a performance and memory hit. For now, I'm just living with it; if it's a problem for you, please report it so I can work on it with actual numbers.

### Fixed
* Several Clone pathways that would incorrectly Record objects with a TreatAsValuelike converter.


## [v0.7.1]
### Added
* Proper support for Nullable.
* Bespoke_KeyTypeDict() parameter for Recorder which allows dictionary key fields to be implicitly treated as `class` tags for their values. This will be removed once I've figured out a more general way to support this.

### Fixed
* Type parse cache bug that could cause non-arrays to be incorrectly parsed as arrays.
* Cloning an object with a factory that depends on a non-shared recorded object can, if the stack depth is too deep, result in the non-shared recorded object not yet being ready.
* Decs that are also IRecordable cause errors when referenced in other Decs.
* Security issue: XML documents could cause arbitrary HTTP requests.


## [v0.7.0]
### Added
* New Recorder.WriteSimple()/ReadSimple() modes that produce much simpler XML, at the cost of no references.
* Type parsing now accepts curly braces in place of generic angle braces, in order to make XML easier to write.
* Decs can now include `class` tags, if you need to specify a type that doesn't work as an XML node name.

### Breaking
* Bespoke.IgnoreRecordDuringParserAttribute has been removed in favor of IConditionalRecorder. If you want a version that supports both for ease of porting, check out v0.6.0.

### Improved
* Documentation regarding Recorder load order.

### Fixed
* RecorderEnumerator: List<T>.Enumerator would not properly serialize if the enumerator was empty.
* RecorderEnumerator: Recordable Closures did not serialize properly if they were created in a generic function.

### Testing
* Added a small test.


## [v0.6.0]
### Added
* Added IUserSettings, which is passed throughout the Dec system and can be used to change the behavior of Parser and Recorder.
* Added IConditionalRecorder, which can be used to conditionally record objects.
* CloneWithAssignmentAttribute can now be used to specify that objects can be cloned with basic assignment, speeding up array cloning considerably.
* IPostCloneOriginal/IPostCloneNew interfaces that can be used to perform post-clone operations on objects.
* Converter.TreatAsValuelike() which can be used to treat any type like a valuelike. See documentation for details.

### Breaking
* Ignoring provided fields in a Recorder is now considered a warning. Use the new recorder.Ignore() method to explicitly suppress this warning for a field.
* Extra RecorderEnumerator's RecordableClosures attribute now needs to be applied to the class instead of the function (but you weren't using this yet, right?)

### Obsoleted
* Bespoke.IgnoreRecordDuringParserAttribute has been obsoleted in favor of IConditionalRecorder. It remains in the codebase for now but will be removed in the future.

### Improved
* Major revamp of Recorder.Clone functionality to dramatically improve performance (approx 200x in one real-life test case.)
* Recorder no longer depends on Parser.Finish() to find Converters.
* Better support for parallel operations in multiple threads (but not Parser.)
* Fleshed out an error message.

### Fixed
* Inconsistent behavior in Extra RecorderEnumerator Delegate deserialization. (Hopefully.)
* Improper storage of `this` with Extra RecorderEnumerator iterators.
* Unexpected shrapnel caused by the above two fixes.

### Testing
* Improved consistency of a few tests.


## [v0.5.3]
### Added
* Proper support for multidimensional arrays.

### Possibly Breaking
* Changed default culture from `en-US` to `InvariantCulture`. I don't think this should have any effects given the manual string parsing for Infinity, but I may be missing something; report problems, please.

### Improved
* Error messages for database queries interacting with AbstractAttribute.
* Error message for inappropriately-timed StaticReferences initialization.
* More consistent usage of the Dec.Config culture.
* Support case-insensitive nan/infinity float/double parsing.

### Testing
* Added proper testing for AbstractAttribute.
* Add a self-reference test that might be redundant.
 

## [v0.5.2]
### Added
* Now properly serializes NaN-boxed floats and doubles without loss of information.

### Improved
* Error messages when passing null or empty strings to Parser.
* Project configuration revamp to follow established standards for framework choice.
* Better error reporting for Converter read exceptions.
* Tagged an internal-error message as an internal error.
* Error message when attempting to use a class that doesn't inherit from Dec as a Dec.

### Fixed
* A lot of warnings.
* TypeSerialization.Overloaded test inconsistencies.


## [v0.5.1]
### Notes
* Despite the length of this changelog, this is mostly minor bugfixes and documentation. The "big feature" is an Extra package that I do not recommend using in production until it has a *lot* more work.

### Added
* Converters now support generic arguments; they must be converting a generic with the same number of arguments in the same order. This might get changed later.
* Recorder.Clone() function to duplicate objects.
* Added the first extra package, recorder_enumerator, capable of serializing and deserializing both Linq and user-defined enumerators mid-iteration.
* Added support for Stack and Queue.

### Breaking
* Type parsing system no longer supports + separator for nested types, but it never wrote these in the first place, so this shouldn't be a big problem. If you have to edit some xml files, sorry 'bout that, this was an oversight.

### Improved
* Improved error message when trying to initialize a composite with a string.
* First-time Parser startup speed now faster.
* Type parsing system now properly supports generic nested types of generics.
* User-types now don't include anything under the Dec namespace.

### Fixed
* Type caching system no longer results in silent errors.
* Missing Mode property on Recorder.Parameters.
* `bool` not recognized as a primitive type.

### Testing
* Made test harness more durable regarding errors happening during parsing.
* Fixed a test that was accidentally testing the wrong thing.
* Detect internal errors and report them as true test failures, even if a failure was expected.
* Added an integration-unified test for the case where people are just copypasting source files into their project.
* Improved testing of locale issues.
* Reduced compiler warnings in test suite.


## [v0.5.0]
### Added
* ParserModular, a more complicated parser that supports game mods.
* A *large* number of new merge modes intended for game modding.

### Breaking
* Minor changes to Parser API to cleanly support more file types.

### Documentation
* Picked a more modern and less awkwardly stifling visual style.

### Fixed
* Minor errors in several error messages.
* Comment typos in unit tests.

### Testing
* Added internal validation checks.
* Better coverage in various areas.


## [v0.4.0]
### Breaking
* Recorder no longer shares class references by default. The new `.Shared()` recorder decorator can be used to allow this, although it will error on non-null defaults.
* Converter has been split into ConverterString, ConverterRecord, and ConverterFactory.

### Improved
* RecordAsThis() does not (and currently cannot) work on a polymorphic object; document this and explicitly report it as an error.

### Changed
* Recorder now defaults to not doing pretty-print.

### Fixed
* Failed ref instantiations can later cause unhandled exceptions.
* Recorder breaks when trying to deal with multiply referenced Array objects.
* Various problems with both Visual Studio compatibility and VS Code compatibility.
* Fixed a variety of obscure errors with shared objects.

### Documentation
* Fixed typos.
* Suppressed index pages for things that aren't really meant to be used.
* Cleaned up example of InputContext.
 
### Testing
* Better diagnostic output on missing expected errors.
* Added more thorough tests for sharing.


## [v0.3.5]
### Added
* Added `Bespoke.IgnoreRecordDuringParserAttribute`, which provides special-purpose functionality that will be rolled into an eventual Converter redesign.
* Added system-wide CultureInfo support so your games stop breaking in France.

### Improved
* Better text quoting among many error messages.
* Dec.ToString() now returns type data as well.
* Better error message if attempting to Record a never-registered Dec.
* Better error messages and recovery on errors with `key` and `value` elements in <li> Dictionary lists.
* Better error message for capitalization in <li> tags.

### Fixed
* Parser.LoadDirectory's prefix filtering breaks if given a directory that includes `.` or `..`.
* RecordAsThis documentation refers to code that is no longer an example.

### Documentation
* Fixed broken relative links.
* Fixed commandline parameter that docfx originally misspelled and finally dropped support for.

### Testing
* Added tests for a few edge cases (none of which were actually broken, as it turned out.)


## [v0.3.4]
### Fixed
* Recording a referenced object that would otherwise need a class tag results in an invalid (but still readable) file.
* Errors when multiple Decs inherit from a Dec with attributes on its members.
* Documentation crosslink error.

### Improved
* Better error message when failing to find a Dec.
* Better error messages when failing to load StaticReferences.
* Better error message when parsing a Dec without a decName.

### Changed
* Private constructors are now considered valid to use.

### Documentation
* Fix incorrect tl;dr instructions.
* Improve tl;dr instructions.
* Connect the Inheritance documentation to the Merge Mode documentation.
* Rewrite Index documentation.
* Added clarity regarding the interaction between NonSerialized and Recorder.

### Breaking
* Parser.LoadDirectory no longer loads files or directories with . prefixes.


## [v0.3.3]
### Added
* Added a `mode` attribute that lets you specify how things are updated through inheritance.

### Fixed
* Internal parser error when encountering refs in Parser XML.

### Improved
* Proper support for fields with abstract Dec types.
* Slight improvement to error handling behavior when dealing with a ref tag in Parser input.

### Documentation
* Various small error message improvements.

### Testing
* Minor test cleanup and augmentation.
* Improved code coverage.


## [v0.3.2]
### Added
* Added an optional factory callback for Recorder functionality, allowing contextual default options for deserialization.
* Added native Tuple and ValueTuple support.

### Documentation
* Various small documentation improvements and error message improvements.

### Breaking
* Removed the Null writer, which was intended for benchmarking and testing but which was a giant pain and frankly not worth the effort.

### Testing
* Fix several test bugs that could generate false passes (but weren't.)


## [v0.3.1]
### Fixed
* Passing derived classes to Recorder.Write() resulted in the wrong type when deserialized.
* Misleading error messages when attempting to Record an unsupported derived class.
* Converter detection fails if applied to an unsupported base class with a supported derived class.


## [v0.3.0]
### Added
* Added Recorder.RecordAsThis(), which allows objects to turn over their entire node to a child object.

### Fixed
* Incorrect error message on duplicate decs.

### Improved
* 10-20% performance improvement for Recorder serialization.

### Breaking
* Removed user-facing XML exposure, including Converter.ToXml, Converter.FromXml, and Recorder.Xml. This functionality wasn't being used by anyone I could find, was reducing performance, and was seriously complicating development. There is currently no replacement planned.

### Testing
* Add small tests.


## [v0.2.0]
### Added
* Implemented HashSet support in both Dec and Record.

### Fixed
* Parser.AddDirectory was not reading recursively.
* structs could not be created via constructor (which happens if you have a List<> of them.)
* A Converter returning an incompatible type would result in a null field even if a valid default existed.
* Many things did not serialize properly if stored in `object` fields.

### Improved
* Filtered out more non-user assemblies for a minor startup performance gain.

### Breaking
* Parser.AddDirectory is now recursive.
* StaticReferences will no longer work if your project is named "dec" or "netstandard".

### Documentation
* Various small documentation improvements and error message improvements.

### Testing
* Significant improvements to Validation testing on containers.
* Significant improvements to Dec testing on containers.
* Added lots of small tests.


## [v0.1.0]
### Added
* Initial release.

 
# Notes

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/).

This project does not currently adhere to Semantic Versioning.
