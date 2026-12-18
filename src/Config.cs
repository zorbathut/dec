using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Dec
{
    /// <summary>
    /// Contains global configuration data that may be needed before parsing.
    /// Initialize as soon as possible.
    /// </summary>
    public static class Config
    {
        /// <summary>
        /// Callback for informational messages.
        /// </summary>
        /// <remarks>
        /// This should be made visible in debug mode.
        ///
        /// If you're using any multithreading, this must be threadsafe.
        /// </remarks>
        public static Action<string> InfoHandler { get; set; }

        /// <summary>
        /// Callback for warning messages.
        /// </summary>
        /// <remarks>
        /// This should be made visible to developers and testers.
        ///
        /// If you're using any multithreading, this must be threadsafe.
        /// </remarks>
        public static Action<string> WarningHandler { get; set; }

        /// <summary>
        /// Callback for error messages.
        /// </summary>
        /// <remarks>
        /// This should be made unmissably visible to developers and testers, ideally with a popup or a modal dialog.
        ///
        /// Can be made to throw an exception. If it does, the exception will propagate to the caller. Otherwise, dec will attempt to recover from the error.
        ///
        /// If you're using any multithreading, this must be threadsafe.
        /// </remarks>
        public static Action<string> ErrorHandler { get; set; }

        /// <summary>
        /// Callback for unhandled exceptions.
        /// </summary>
        /// <remarks>
        /// This should be made unmissably visible to developers and testers, ideally with a popup or a modal dialog.
        ///
        /// Can be made to rethrow the exception or throw a new exception. If it does, the exception will propagate to the caller. Otherwise, dec will attempt to recover from the error.
        ///
        /// If you're using any multithreading, this must be threadsafe.
        /// </remarks>
        public static Action<Exception> ExceptionHandler { get; set; }

        public enum DefaultExceptionBehavior
        {
            Never,
            ErrorOnly,
            ErrorAndWarning,
        }

        /// <summary>
        /// Tells the default handlers when to throw exceptions.
        /// </summary>
        /// <remarks>
        /// Ignored if you're not using the default handlers.
        ///
        /// Dec is intended to work without exceptions; it's good at recovering from errors. This is very important if you have mods, as mods frequently have minor conflicts.
        ///
        /// However, many developers don't configure the error reporting when first installing the library, often running into bizarre issues because of it.
        ///
        /// This is set to be as loud and intrusive as possible just to get developers over that initial hump. I strongly recommend changing this to DefaultExceptionBehavior.Never, then ensuring that your errors and warnings are shown in a place you can't miss (like a popup or a modal dialog.)
        /// </remarks>
        public static DefaultExceptionBehavior DefaultHandlerThrowExceptions = DefaultExceptionBehavior.ErrorAndWarning;

        /// <summary>
        /// Tells the default handlers to attach a note to every exception saying that this behavior can be changed.
        /// </summary>
        /// <remarks>
        /// Ignored if you're not using the default handlers.
        /// </remarks>
        public static bool DefaultHandlerShowConfigOnException = true;

        /// <summary>
        /// The culture to use for parsing and writing values.
        /// </summary>
        /// <remarks>
        /// This must be set statically, rather than loaded from the user's system, or parsing might break unpredictably. Recommend leaving this set to InvariantCulture for compatibility with the general Dec ecosystem; other options may have bugs (but report them and I'll fix them!)
        ///
        /// Changing this while Dec is running is undefined behavior. Don't do that. Dec may be unable to read files written under a different CultureInfo; if you don't want that to be a problem, well, choose today, and choose wisely.
        ///
        /// (just leave it set to its default for christ's sake)
        /// </remarks>
        public static System.Globalization.CultureInfo CultureInfo = System.Globalization.CultureInfo.InvariantCulture;

        /// <summary>
        /// The list of namespaces that dec can access transparently.
        /// </summary>
        /// <remarks>
        /// Generally this should consist of your project's primary namespace. If your project lives in multiple namespaces, you may wish to include them all.
        ///
        /// Should not be changed while a Parser or Composer object exists.
        /// </remarks>
        /// <example>
        /// Config.UsingNamespaces = new string[] { "LegendOfAmethystFuton" };
        /// </example>
        public static IEnumerable<string> UsingNamespaces
        {
            get => UsingNamespaceBacking;
            set
            {
                UsingNamespaceBacking = value.ToArray();
                UtilType.ClearCache();
            }
        }
        private static string[] UsingNamespaceBacking = new string[0];

        /// <summary>
        /// A remapping of old type names to actual types, for compatibility with older files.
        /// </summary>
        /// <remarks>
        /// This will do reasonable things with generic parameters and arrays and the like. As of this writing, it's whitespace-sensitive, but this is not guaranteed to remain the case, although if it changes it will print warnings on whitespace-related ambiguity.
        ///
        /// This should not be changed while a Parser or Composer object exists, or while Recorder is active.
        /// </remarks>
        /// <example>
        /// Config.CompatTypeLookup = new Dictionary&lt;string, Type&gt;() { { "OldNamespace.OldTypeName", typeof(NewNamespace.NewTypeName) } };
        /// </example>
        public static Dictionary<string, Type> CompatTypeLookup
        {
            get => CompatTypeLookupBacking ?? new Dictionary<string, Type>();
            set
            {
                CompatTypeLookupBacking = value;
                UtilType.ClearCache();
            }
        }

        private static Dictionary<string, Type> CompatTypeLookupBacking;

        /// <summary>
        /// A remapping of old Dec names to new Dec names, scoped per Dec type, for compatibility with older files.
        /// </summary>
        /// <remarks>
        /// The outer dictionary key is the Dec type. The inner dictionary maps old DecName strings to new DecName strings.
        ///
        /// When looking up a Dec by name, if the name is not found, this lookup is checked.
        /// The lookup walks up the type hierarchy to find applicable remappings.
        ///
        /// This should not be changed while a Parser or Composer object exists, or while Recorder is active. You may get weird results by changing it after Parser has finished; you should probably just be setting it early, then not touching it.
        /// </remarks>
        /// <example>
        /// Config.CompatDecLookup = new Dictionary&lt;Type, Dictionary&lt;string, string&gt;&gt;()
        /// {
        ///     { typeof(WeaponDec), new Dictionary&lt;string, string&gt;() { { "OldSword", "NewSword" } } },
        /// };
        /// </example>
        public static Dictionary<Type, Dictionary<string, string>> CompatDecLookup
        {
            get => CompatDecLookupBacking ?? new Dictionary<Type, Dictionary<string, string>>();
            set => CompatDecLookupBacking = value;
        }

        private static Dictionary<Type, Dictionary<string, string>> CompatDecLookupBacking;

        /// <summary>
        /// A factory function that can be used to provide custom converters.
        /// </summary>
        /// <remarks>
        /// This is a tool of last resort; in most cases you should just be inheriting from ConverterString'1 et al. This is intended for converters from non-public classes, which can be access through (ab)use of reflection.
        ///
        /// Assigning a new factory here invalidates Dec's internal converter cache so that previously-queried types see the new factory on their next lookup. As with other Config mutations, this must not race with Recorder operations on other threads.
        /// </remarks>
        public static Func<Type, Converter> ConverterFactory
        {
            get => ConverterFactoryBacking;
            set
            {
                if (ReferenceEquals(ConverterFactoryBacking, value))
                {
                    return;
                }
                ConverterFactoryBacking = value;
                // Invalidate every Serialization-level cache that could have baked in the old factory's output
                Serialization.Clear();
            }
        }
        private static Func<Type, Converter> ConverterFactoryBacking;

        /// <summary>
        /// Which stack limits Dec works within. See <see cref="SetEnvironmentLimits"/>.
        /// </summary>
        /// <remarks>
        /// See webassembly.md for details.
        /// </remarks>
        public enum EnvironmentLimits
        {
            /// <summary>
            /// No choice made. Dec uses desktop limits on desktop, and refuses to work in a web browser.
            /// </summary>
            Unspecified,

            /// <summary>
            /// This doesn't run in web browsers. Dec uses desktop limits on desktop, and refuses to work in a web browser.
            /// </summary>
            BrowserDisallowed,

            /// <summary>
            /// Desktop limits everywhere, including web browsers.
            /// </summary>
            /// <remarks>
            /// Only for apps that know their browsers have room.
            /// </remarks>
            DesktopLimitsForced,

            /// <summary>
            /// Desktop limits on desktop, browser limits in a web browser.
            /// </summary>
            /// <remarks>
            /// Not recommended; invites release-only bugs. 
            /// </remarks>
            PlatformLimitsOptimal,

            /// <summary>
            /// Browser limits everywhere, so that development on desktop runs into the same limits a browser will.
            /// </summary>
            /// <remarks>
            /// Recommended for any app that ships in a web browser.
            /// </remarks>
            BrowserLimitsForced,
        }

        /// <summary>
        /// Chooses the stack limits Dec works within.
        /// </summary>
        /// <remarks>
        /// Web browsers give WebAssembly much less stack than desktop runtimes, and .NET can't measure how much of it is left, so Dec limits how deeply it nests instead. Desktop runtimes need no choice; in a web browser, Dec refuses to work until one is made. See the WebAssembly documentation page.
        ///
        /// Call this once at startup, before using Dec. Changing it later can make data saved under the earlier choice unreadable. As with other Config mutations, this must not race with Parser or Recorder operations on other threads.
        /// </remarks>
        public static void SetEnvironmentLimits(EnvironmentLimits limits)
        {
            if (!Enum.IsDefined(typeof(EnvironmentLimits), limits))
            {
                Dbg.Err($"Config.SetEnvironmentLimits called with {limits}, which isn't an EnvironmentLimits value; keeping {environmentLimits}");
                return;
            }

            environmentLimits = limits;
        }

        /// <summary>
        /// The stack limits chosen through <see cref="SetEnvironmentLimits"/>.
        /// </summary>
        public static EnvironmentLimits GetEnvironmentLimits()
        {
            return environmentLimits;
        }
        private static EnvironmentLimits environmentLimits = EnvironmentLimits.Unspecified;

        // How many nested nodes Write and Clone handle on the stack before deferring the rest; Clone derives its lower limits from it. Browsers are sized for Safari's Web Workers, about 450 KB, which ran out after roughly 40 to 60 nodes.
        internal const int StackSplitDepthDesktop = 100;
        internal const int StackSplitDepthBrowser = 24;

        // How deeply nested data may be where Dec can't split it, before it's reported as too deep. Desktop has no limit, since Dec detects exhaustion there directly. Browsers are sized for Safari's Web Workers, where reading a chain of unshared records ran out at 44 nodes through a ConverterRecord and at 52 to 56 otherwise.
        internal const int StackCeilingDepthDesktop = int.MaxValue;
        internal const int StackCeilingDepthBrowser = 32;

        private static readonly bool PlatformBrowser = RuntimeInformation.IsOSPlatform(OSPlatform.Create("BROWSER"));

        // Every public operation that can recurse calls this first, before any side effect and outside any catch-all, so a refusal stops the whole operation cleanly.
        internal static void EnvironmentLimitsRequire()
        {
            LimitsBrowser();
        }

        // Whether the browser limits apply. Throws, after reporting, if Dec mustn't run here, whatever the error handler does: there are no limits it could safely carry on with.
        private static bool LimitsBrowser()
        {
            bool browser = TestPlatformBrowser ?? PlatformBrowser;
            switch (environmentLimits)
            {
                case EnvironmentLimits.PlatformLimitsOptimal:
                    return browser;
                case EnvironmentLimits.BrowserLimitsForced:
                    return true;
                case EnvironmentLimits.DesktopLimitsForced:
                    return false;
                default:
                    if (!browser)
                    {
                        return false;
                    }

                    string message = environmentLimits == EnvironmentLimits.BrowserDisallowed
                        ? "Dec is running in a web browser, but this app called Config.SetEnvironmentLimits(Config.EnvironmentLimits.BrowserDisallowed), so Dec refuses to work. To run in browsers, choose Config.EnvironmentLimits.BrowserLimitsForced instead."
                        : "Dec is running in a web browser, where it can't measure how much stack is left, and Config.SetEnvironmentLimits() hasn't been called, so Dec refuses to work. Call Config.SetEnvironmentLimits(Config.EnvironmentLimits.BrowserLimitsForced) at startup, before using Dec; https://zorbathut.github.io/dec/release/documentation/webassembly.html explains the choices.";
                    Dbg.Err(message);
                    throw new InvalidOperationException(message);
            }
        }

        // Each operation reads these once, at its start. See ARCHITECTURE.md "Stack Exhaustion".
        internal static int StackSplitDepth()
        {
            bool browser = LimitsBrowser();
            return TestStackSplitDepth ?? (browser ? StackSplitDepthBrowser : StackSplitDepthDesktop);
        }

        internal static int StackCeilingDepth()
        {
            bool browser = LimitsBrowser();
            return TestStackCeilingDepth ?? (browser ? StackCeilingDepthBrowser : StackCeilingDepthDesktop);
        }

        /// <summary>
        /// Makes Dec rediscover converters and types on next use, picking up assemblies loaded since it last looked.
        /// </summary>
        /// <remarks>
        /// Dec finds converters and types the first time it needs them. Call this after loading more assemblies, such as plugins, before using Dec with their types.
        ///
        /// As with other Config mutations, this must not race with Parser, Recorder, or Composer activity on other threads.
        /// </remarks>
        public static void TypeCachesClear()
        {
            Serialization.Clear();
            UtilType.ClearCache();
        }

        internal class UnitTestParameters
        {
            public Type[] explicitTypes = null;
            public Type[] explicitStaticRefs = null;
            public Type[] explicitConverters = null;
            public Type[] explicitSetupScanTypes = null;
        }
        internal static UnitTestParameters TestParameters = null;
        internal static bool TestRefEverything = false;
        internal static bool TestForceFallbackEmit = false;
        internal static int? TestChecksumSplitDepth = null;
        internal static int? TestStackSplitDepth = null;
        internal static int? TestStackCeilingDepth = null;
        internal static bool? TestPlatformBrowser = null;

        static Config()
        {
            string ExceptionSuffix()
            {
                if (DefaultHandlerShowConfigOnException)
                {
                    return "\n\nGo read https://zorbathut.github.io/dec/release/documentation/logging.html . It is extremely important.\n\nIf you don't want errors to be critical exceptions, this can be modified in Dec.Config; change DefaultHandlerThrowExceptions to avoid exceptions, or replace WarningHandler, ErrorHandler, and ExceptionHandler with your own handlers. Doing this is STRONGLY RECOMMENDED. Dec can recover smoothly from most error cases, but it's still important that you see the error.\n\nIf you want the current behavior but don't want to see this message, set DefaultHandlerShowConfigOnException to false.\n\nGo read https://zorbathut.github.io/dec/release/documentation/logging.html . It is extremely important.\n\n";
                }
                else
                {
                    return "";
                }
            }

            // initialize defaults so we can at least pretend to send errors somewhere if something goes wrong
            InfoHandler = (str) =>
            {
                System.Diagnostics.Debug.Print(str);
            };
            WarningHandler = (str) =>
            {
                System.Diagnostics.Debug.Print(str);
                Console.WriteLine(str);
                if (DefaultHandlerThrowExceptions >= DefaultExceptionBehavior.ErrorAndWarning)
                {
                    throw new ArgumentException(str + ExceptionSuffix());
                }
            };
            ErrorHandler = (str) =>
            {
                System.Diagnostics.Debug.Print(str);
                Console.WriteLine(str);
                if (DefaultHandlerThrowExceptions >= DefaultExceptionBehavior.ErrorOnly)
                {
                    throw new ArgumentException(str + ExceptionSuffix());
                }
            };
            ExceptionHandler = (e) =>
            {
                System.Diagnostics.Debug.Print(e.ToString());
                Console.WriteLine(e.ToString());
                if (DefaultHandlerThrowExceptions >= DefaultExceptionBehavior.ErrorOnly)
                {
                    throw e;
                }
            };

            // Engine detection via reflection; we build a single version via nuget that needs to be able to handle multiple hosts, so we can't do this via ifdef
            // well okay we sort of can on unity because unity doesn't support nuget but I'm not gonna jump through those hoops
            Type unityDebug = null;
            Type godotGd = null;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    unityDebug ??= asm.GetType("UnityEngine.Debug", throwOnError: false);
                    godotGd ??= asm.GetType("Godot.GD", throwOnError: false);
                }
                catch (Exception e) when (!(e is StackGuardException))
                {
                    // Some assemblies throw on GetType() if a dependency is missing. If the engine type lives in such an assembly, the engine isn't really usable anyway.
                }
                if (unityDebug != null && godotGd != null) break;
            }

            if (unityDebug != null)
            {
                var log = BindStaticStringMethod(unityDebug, "Log");
                var logWarning = BindStaticStringMethod(unityDebug, "LogWarning");
                var logError = BindStaticStringMethod(unityDebug, "LogError");
                var logException = BindStaticExceptionMethod(unityDebug, "LogException");

                if (log != null && logWarning != null && logError != null && logException != null)
                {
                    InfoHandler = log;
                    WarningHandler = (str) =>
                    {
                        logWarning(str);
                        if (DefaultHandlerThrowExceptions >= DefaultExceptionBehavior.ErrorAndWarning)
                        {
                            throw new ArgumentException(str + ExceptionSuffix());
                        }
                    };
                    ErrorHandler = (str) =>
                    {
                        logError(str);
                        if (DefaultHandlerThrowExceptions >= DefaultExceptionBehavior.ErrorOnly)
                        {
                            throw new ArgumentException(str + ExceptionSuffix());
                        }
                    };
                    // Unity's exception handler rethrows unconditionally, ignoring DefaultHandlerThrowExceptions.
                    ExceptionHandler = (e) =>
                    {
                        logException(e);
                        throw e;
                    };
                    return;
                }
                else
                {
                    Dbg.Wrn("Dec detected UnityEngine.Debug but was unable to bind to its logging methods; falling back to default handlers. If you're seeing this message, please report it to the developer so they can add support for your version of Unity.");

                    // misshapen silver star labeled "you tried"
                }
            }

            if (godotGd != null)
            {
                var print = BindStaticStringMethod(godotGd, "Print");
                var pushWarning = BindStaticStringMethod(godotGd, "PushWarning");
                var pushError = BindStaticStringMethod(godotGd, "PushError");

                if (print != null && pushWarning != null && pushError != null)
                {
                    InfoHandler = print;
                    WarningHandler = (str) =>
                    {
                        pushWarning(str);
                        if (DefaultHandlerThrowExceptions >= DefaultExceptionBehavior.ErrorAndWarning)
                        {
                            throw new ArgumentException(str + ExceptionSuffix());
                        }
                    };
                    ErrorHandler = (str) =>
                    {
                        pushError(str);
                        if (DefaultHandlerThrowExceptions >= DefaultExceptionBehavior.ErrorOnly)
                        {
                            throw new ArgumentException(str + ExceptionSuffix());
                        }
                    };
                    ExceptionHandler = (e) =>
                    {
                        pushError(e.ToString());
                        if (DefaultHandlerThrowExceptions >= DefaultExceptionBehavior.ErrorOnly)
                        {
                            throw e;
                        }
                    };
                    return;
                }
                else
                {
                    Dbg.Wrn("Dec detected Godot.GD but was unable to bind to its logging methods; falling back to default handlers. If you're seeing this message, please report it to the developer so they can add support for your version of Godot.");

                    // a repeat of the misshapen silver star
                }
            }
        }

        // Probes for a public static method on `type` named `methodName` taking exactly one parameter of `string`, then `object`, then `object[]`. The `object[]` branch is what reaches Godot 4's `GD.Print(params object[])` — reflection lookup does NOT auto-expand `params`, so the parameter type really is `object[]`.
        private static Action<string> BindStaticStringMethod(Type type, string methodName)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;

            var m = type.GetMethod(methodName, flags, null, new[] { typeof(string) }, null);
            if (m != null)
            {
                return (str) => m.Invoke(null, new object[] { str });
            }

            m = type.GetMethod(methodName, flags, null, new[] { typeof(object) }, null);
            if (m != null)
            {
                return (str) => m.Invoke(null, new object[] { str });
            }

            m = type.GetMethod(methodName, flags, null, new[] { typeof(object[]) }, null);
            if (m != null)
            {
                return (str) => m.Invoke(null, new object[] { new object[] { str } });
            }

            return null;
        }

        private static Action<Exception> BindStaticExceptionMethod(Type type, string methodName)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
            var m = type.GetMethod(methodName, flags, null, new[] { typeof(Exception) }, null);
            if (m == null) return null;
            return (e) => m.Invoke(null, new object[] { e });
        }
    }
}
