using System;
using System.Collections.Generic;

namespace Dec
{
    public partial class Recorder
    {
        /// <summary>
        /// Returns a fully-formed XML document starting at an object. Supports non-tree layouts with shared objects, including loops and self-referencing objects.
        /// </summary>
        public static string Write<T>(T target, bool pretty = false, IUserSettings userSettings = null)
        {
            Config.EnvironmentLimitsRequire();

            Serialization.Initialize();

            using (var _ = new CultureInfoScope(Config.CultureInfo))
            {
                var writerContext = new WriterXmlRecord(userSettings);

                Serialization.ComposeElement(writerContext.StartRecord(typeof(T)), target, typeof(T));

                return writerContext.Finish(pretty);
            }
        }

        /// <summary>
        /// Returns a fully-formed XML document starting at an object. Supports tree layouts only; no shared objects, no loops, no self-referencing objects.
        /// </summary>
        public static string WriteSimple<T>(T target, string rootTag, IUserSettings userSettings = null)
        {
            Config.EnvironmentLimitsRequire();

            Serialization.Initialize();

            using (var _ = new CultureInfoScope(Config.CultureInfo))
            {
                var writerContext = new WriterXmlSimple(rootTag, userSettings);

                Serialization.ComposeElement(writerContext.StartRecord(typeof(T), rootTag), target, typeof(T));

                // right now I'm just assuming "always pretty"
                return writerContext.Finish(true);
            }
        }

        /// <summary>
        /// Returns C# validation code starting at an option.
        /// </summary>
        internal static string WriteValidation<T>(T target, Recorder.IUserSettings userSettings = null)
        {
            Serialization.Initialize();

            using (var _ = new CultureInfoScope(Config.CultureInfo))
            {
                var writerContext = new WriterValidationRecord(userSettings);

                Serialization.ComposeElement(writerContext.StartValidation(), target, typeof(T));

                return writerContext.Finish();
            }
        }

        /// <summary>
        /// Parses the output of Write, generating an object and all its related serialized data.
        /// </summary>
        /// <remarks>
        /// Data nested too deeply for the current thread's stack, or past the limit Config.SetEnvironmentLimits chose, is reported as an error and the whole read is abandoned, returning default; this mostly happens in web browsers, whose stacks are small. Write data with `.Shared()` links to keep it shallow.
        /// </remarks>
        public static T Read<T>(string input, string stringName = "input", IUserSettings userSettings = null)
        {
            Config.EnvironmentLimitsRequire();

            var guard = new StackGuardState();
            try
            {
                return ReadUnguarded<T>(input, stringName, userSettings, guard);
            }
            catch (StackGuardException)
            {
                return ReadAbandoned<T>(guard);
            }
        }

        private static T ReadUnguarded<T>(string input, string stringName, IUserSettings userSettings, StackGuardState guard)
        {
            Serialization.Initialize();

            using (var _ = new CultureInfoScope(Config.CultureInfo))
            {
                ReaderFileRecorder reader = ReaderFileRecorderXml.Create(input, stringName, userSettings);
                if (reader == null)
                {
                    return default;
                }

                var refs = reader.ParseRefs();

                // First, we need to make the instances for all the references, so they can be crosslinked appropriately
                // We'll be doing a second parse to parse *many* of these, but not all
                var furtherParsing = new List<Action>();
                var refDict = new Dictionary<string, object>();
                var readerGlobals = new ReaderGlobals() { allowReflection = false, allowRefs = true, setupCollection = new Setup.Collection(excludeDatabaseOwned: true), stackGuard = guard };

                foreach (var reference in refs)
                {
                    if (refDict.ContainsKey(reference.id))
                    {
                        Dbg.Err($"{reference.node.GetContext()}: Duplicate reference ID `{reference.id}`; ignoring this definition and keeping the first one");
                        continue;
                    }

                    object refInstance = null;
                    if (Serialization.ConverterFor(reference.type) is Converter converter)
                    {
                        if (converter is ConverterString converterString)
                        {
                            try
                            {
                                refInstance = converterString.ReadObj(reference.node.GetText(), reference.node.GetContext());
                            }
                            catch (Exception e) when (!(e is StackGuardException))
                            {
                                Dbg.Ex(new ConverterReadException(reference.node.GetContext(), converter, e));

                                refInstance = Serialization.GenerateResultFallback(refInstance, reference.type);
                            }

                            // this does not need to be queued for parsing
                        }
                        else if (converter is ConverterRecord converterRecord)
                        {
                            // create the basic object
                            refInstance = reference.type.CreateInstanceSafe("object", reference.node);

                            // the next parse step
                            furtherParsing.Add(() =>
                            {
                                var recorderReader = new RecorderReader(reference.node, readerGlobals, trackUsage: true);
                                try
                                {
                                    recorderReader.BodyRecord(converterRecord, refInstance);
                                    recorderReader.ReportUnusedFields();
                                }
                                catch (Exception e) when (!(e is StackGuardException))
                                {
                                    Dbg.Ex(new ConverterReadException(reference.node.GetContext(), converter, e));
                                }
                            });
                        }
                        else if (converter is ConverterFactory converterFactory)
                        {
                            // create the basic object
                            try
                            {
                                var recorderReader = new RecorderReader(reference.node, readerGlobals, disallowShared: true, trackUsage: true);
                                refInstance = recorderReader.BodyCreate(converterFactory);

                                // the next parse step, if we have one
                                furtherParsing.Add(() =>
                                {
                                    recorderReader.AllowShared(readerGlobals);
                                    try
                                    {
                                        recorderReader.BodyRead(converterFactory, refInstance);
                                        recorderReader.ReportUnusedFields();
                                    }
                                    catch (Exception e) when (!(e is StackGuardException))
                                    {
                                        Dbg.Ex(new ConverterReadException(reference.node.GetContext(), converter, e));
                                    }
                                });
                            }
                            catch (Exception e) when (!(e is StackGuardException))
                            {
                                Dbg.Ex(new ConverterReadException(reference.node.GetContext(), converter, e));
                            }
                        }
                        else
                        {
                            Dbg.Err($"Somehow ended up with an unsupported converter {converter.GetType()}");
                        }
                    }
                    else
                    {
                        // Create a stub so other things can reference it later
                        refInstance = reference.type.CreateInstanceSafe("object", reference.node);

                        // Whoops, failed to construct somehow. CreateInstanceSafe() has already made a report
                        if (refInstance != null)
                        {
                            furtherParsing.Add(() =>
                            {
                                // Do our actual parsing
                                // We know this *was* shared or it wouldn't be a ref now, so we tag it again in case it's a List<SomeClass> so we can share its children as well.
                                var refInstanceOutput = Serialization.ParseElement(new List<ReaderNodeParseable>() { reference.node }, refInstance.GetType(), refInstance, readerGlobals, new Recorder.Settings() { shared = Settings.Shared.Allow }, hasReferenceId: true);

                                if (refInstance != refInstanceOutput)
                                {
                                    Dbg.Err($"{reference.node.GetContext()}: Internal error, got the wrong object back from ParseElement. Things are probably irrevocably broken. Please report this as a bug in Dec.");
                                }
                            });
                        }
                    }

                    refDict[reference.id] = refInstance;
                }

                // link up the ref dict; we do this afterwards so we can verify that the object creation code is not using refs
                // note: I sort of feel like this shouldn't work, because we're stashing readerContext in some inline functions that we're adding to a list
                // it's important that they be updated by this line, so they can link up the refs properly
                // but this is a struct; does it not get copied? how does this work? is it boxed, somehow? is it actually referring to the stack?
                // if I exit this context while leaving those functions around, then change readerContext within one of them, does that change propogate?
                // if not, then when does this behavior switch?
                // if so, then are we filling up the heap with stuff?
                // gotta look into this someday
                // anyway the good news is that the test suite is testing this pretty extensively, so at least it works right now, even if it's not fast
                readerGlobals.refs = refDict;

                // finish up our second-stage ref parsing
                foreach (var action in furtherParsing)
                {
                    action();
                }

                var parseNode = reader.ParseNode();
                if (parseNode == null)
                {
                    // error has already been reported
                    return default;
                }

                // And now, we can finally parse our actual root element!
                // (which accounts for a tiny percentage of things that need to be parsed)
                var result = Serialization.ParseElementTyped<T>(new List<ReaderNodeParseable>() { parseNode }, typeof(T), null, readerGlobals, new Recorder.Settings() { shared = Settings.Shared.Flexible });

                // Register the ref objects for setup now rather than at creation time; three of the four creation branches above never pass through ParseElement's hook, and registering pre-population stubs would probe user GetHashCode/Equals on default-fields objects. By this point everything is populated, and dedup absorbs whatever the hook already caught.
                // User code may have caught the stack guard's exception; the parse is truncated all the same.
                guard.ThrowIfTripped();

                foreach (var reference in refs)
                {
                    readerGlobals.setupCollection.RegisterInstance(refDict[reference.id], reference.node);
                }

                Setup.ExecuteRecorder(readerGlobals.setupCollection);

                return result;
            }
        }

        /// <summary>
        /// Parses the output of WriteSimple, generating an object and all its related serialized data.
        /// </summary>
        /// <remarks>
        /// Data nested too deeply for the current thread's stack, or past the limit Config.SetEnvironmentLimits chose, is reported as an error and the whole read is abandoned, returning default; this mostly happens in web browsers, whose stacks are small.
        /// </remarks>
        public static T ReadSimple<T>(string input, string rootTag, string stringName = "input", IUserSettings userSettings = null)
        {
            Config.EnvironmentLimitsRequire();

            var guard = new StackGuardState();
            try
            {
                return ReadSimpleUnguarded<T>(input, rootTag, stringName, userSettings, guard);
            }
            catch (StackGuardException)
            {
                return ReadAbandoned<T>(guard);
            }
        }

        // A read the stack guard stopped is abandoned whole: the deep part never finished, and setup functions mustn't run on what did. The guard keeps the first trip, which is where the data first ran too deep, whatever was thrown since.
        private static T ReadAbandoned<T>(StackGuardState guard)
        {
            Dbg.Err(guard.Tripped.Report("the read"));
            return default;
        }

        private static T ReadSimpleUnguarded<T>(string input, string rootTag, string stringName, IUserSettings userSettings, StackGuardState guard)
        {
            Serialization.Initialize();

            using (var _ = new CultureInfoScope(Config.CultureInfo))
            {
                var reader = ReaderFileXmlSimple.Create(input, rootTag, stringName, userSettings);
                if (reader == null)
                {
                    return default;
                }

                var readerContext = new ReaderGlobals() { allowReflection = false, allowRefs = false, setupCollection = new Setup.Collection(excludeDatabaseOwned: true), stackGuard = guard };

                // And now, we can finally parse our actual root element!
                // (which accounts for a tiny percentage of things that need to be parsed)
                var result = Serialization.ParseElementTyped<T>(new List<ReaderNodeParseable>() { reader }, typeof(T), null, readerContext, new Recorder.Settings() { shared = Settings.Shared.Flexible });

                // User code may have caught the stack guard's exception; the parse is truncated all the same.
                guard.ThrowIfTripped();

                Setup.ExecuteRecorder(readerContext.setupCollection);

                return result;
            }
        }

        /// <summary>
        /// Makes a copy of an object.
        /// </summary>
        /// <remarks>
        /// This is logically equivalent to Write(Read(obj)), but much faster (approx 200x in one real-world testcase.)
        ///
        /// Clone() is guaranteed to accept everything that Write(Read(obj)) does, but the reverse is not true; Clone is sometimes more permissive than the disk serialization system. Don't expect to use this as complete validation for Write.
        ///
        /// This is a new feature and should be considered experimental. It is currently undertested, and I cannot stress this enough, Dec is a library full of weird edge cases and extremely carefully chosen behaviors, I *guarantee* many of those are handled wrong with Clone. If performance is not critical I currently strongly recommend using Write(Read(obj)).
        ///
        /// Each thread keeps the tables this uses to track references from one call to the next, up to around 12 MB per thread when it runs both Clone and Checksum on very large object graphs; a graph of more than 100,000 objects doesn't keep them.
        /// </remarks>
        public static T Clone<T>(T obj, IUserSettings userSettings = null)
        {
            Config.EnvironmentLimitsRequire();

            Serialization.Initialize();

            using (var _ = new CultureInfoScope(Config.CultureInfo))
            {
                using (var writerContext = new WriterClone(userSettings))
                {
                    var writerNode = writerContext.StartClone(typeof(T));

                    Serialization.ComposeElement(writerNode, obj, typeof(T));
                    var output = writerNode.GetResult(false, typeof(T));

                    writerContext.FinalizePendingWrites();

                    return (T)output;
                }
            }
        }

        /// <summary>
        /// Returns a checksum of the object. This is a non-cryptographic hash of the serialized data, and is not guaranteed to be unique or safe against malicious tampering.
        /// </summary>
        /// <remarks>
        /// This returns a checksum of input data. Traversing the data is done through the Record system and it will pick up all data that Write() or Clone() will see.
        ///
        /// This does not rely on GetHashCode() and is guaranteed to return the same number across runs, even if object hashes have changed or non-ordered containers like HashSet or Dictionary have chosen to store things in a different "order". This also guarantees the same result on different platforms.
        ///
        /// This does not guarantee immutability between versions of Dec; the result may change on library update. Also, unlike normal Dec serialization, Checksum is very sensitive to underlying types. As an example, it will generate different results for SomeEnum.SomeValue and "SomeValue". In general, permanent storage of Checksums is not recommended; this is designed for runtime comparisons only.
        ///
        /// The Checksum system does not currently have a working solution for shared objects. If you need this in your project, please ask on Discord.
        ///
        /// Deeply nested records are split off and checksummed later from a shallow stack, at a fixed depth that doesn't depend on Config, so the result is the same on every platform. Nesting that can't be split, such as containers inside containers, is reported as an error once it's too deep for the stack or past the limit Config.SetEnvironmentLimits chose, and the checksum throws rather than return a value.
        ///
        /// Each thread keeps the tables this uses to track references from one call to the next, up to around 12 MB per thread when it runs both Clone and Checksum on very large object graphs; a graph of more than 100,000 objects doesn't keep them.
        /// </remarks>
        public static ulong Checksum<T>(T target, IUserSettings userSettings = null)
        {
            Config.EnvironmentLimitsRequire();

            Serialization.Initialize();

            using (var _ = new CultureInfoScope(Config.CultureInfo))
            {
                using (var writerChecksum = new WriterChecksum(userSettings))
                {
                    ComposeGuarded(writerChecksum, target);
                    return writerChecksum.FinishChecksum();
                }
            }
        }

        /// <summary>
        /// Compares two objects and reports the first point where they differ in their serialized structure.
        /// </summary>
        /// <remarks>
        /// This method identifies the location of the first difference between two objects.
        ///
        /// If the objects are identical according to their serialized representation, no report is made. Otherwise, the report callback will be invoked with a human-readable message indicating the path where the difference was found.
        ///
        /// This uses <see cref="Checksum{T}"/> to compute checksums, and therefore includes all of its notes and remarks.
        ///
        /// This interface is not very good and might be changed without warning.
        /// </remarks>
        public static void ChecksumDiff<T>(T lhs, T rhs, Action<string> report, IUserSettings userSettings = null)
        {
            Config.EnvironmentLimitsRequire();

            Serialization.Initialize();

            using (var _ = new CultureInfoScope(Config.CultureInfo))
            {
                long maxLength;

                {
                    // get a length and bases
                    var passA = ChecksumDiffPass(lhs, -1, userSettings);
                    var passB = ChecksumDiffPass(rhs, -1, userSettings);

                    if (passA.checksum == passB.checksum)
                    {
                        // yes! this is stupid!
                        return;
                    }

                    // max, just in case one of them is a strict append of the other
                    maxLength = Math.Max(passA.tokens, passB.tokens);
                }

                // binsearch time
                long low = 0;
                long high = maxLength;

                while (low < high)
                {
                    long mid = (low + high) / 2;

                    var passA = ChecksumDiffPass(lhs, mid, userSettings);
                    var passB = ChecksumDiffPass(rhs, mid, userSettings);

                    if (passA.checksum == passB.checksum)
                    {
                        // they match, so we need to go higher
                        low = mid + 1;
                    }
                    else
                    {
                        // they don't match, so we need to go lower
                        high = mid;
                    }
                }

                // this can probably be better, but for now, do one last scan so we can get the paths
                var passFinalA = ChecksumDiffPass(lhs, low, userSettings);
                var passFinalB = ChecksumDiffPass(rhs, low, userSettings);

                var pathA = passFinalA.stopPath;
                var pathB = passFinalB.stopPath;

                var pathAString = pathA.Serialize();
                var pathBString = pathB.Serialize();

                if (pathAString == pathBString)
                {
                    report($"Difference found at path `{pathAString}`");
                }
                else
                {
                    report($"Difference found at conflicting paths; `{pathAString}` vs `{pathBString}`");
                }
            }
        }

        // A checksum has no value that means "failed", and returning any value would let two abandoned checksums compare equal, so this throws even when the error handler doesn't. User code may have caught the stack guard's exception on its way out; the checksum is incomplete all the same.
        private static void ComposeGuarded<T>(WriterChecksum writerChecksum, T value)
        {
            try
            {
                Serialization.ComposeElement(writerChecksum.Start(), value, typeof(T));
                writerChecksum.DrainPendingAll();
            }
            catch (StackGuardException)
            {
                // Reported below, from the guard, which also catches a trip that user code swallowed.
            }

            if (writerChecksum.stackGuard.Tripped != null)
            {
                var message = writerChecksum.stackGuard.Tripped.Report("the checksum");
                Dbg.Err(message);
                throw new InvalidOperationException(message);
            }
        }

        // Stops after stopAt tokens, or runs to the end at -1. Each pass finishes before the next starts, so they all reuse the same reference tables.
        private static (ulong checksum, long tokens, Path stopPath) ChecksumDiffPass<T>(T value, long stopAt, IUserSettings userSettings)
        {
            using (var writerChecksum = new WriterChecksum(userSettings))
            {
                writerChecksum.SetStopAt(stopAt);
                ComposeGuarded(writerChecksum, value);

                return (writerChecksum.FinishChecksum(), writerChecksum.GetTokensIfNotStopped(), writerChecksum.GetStopPath());
            }
        }
    }
}
