using System;
using System.Linq;
using System.Reflection;

namespace Dec.RecorderEnumerator
{
    [FactoryOnly]
    public class System_Delegate_Converter : ConverterFactory<Delegate>
    {
        public static bool IsGenericDelegate(Type type)
        {
            return type == typeof(Func<>) || type == typeof(Func<,>) || type == typeof(Func<,,>) || type == typeof(Func<,,,>) || type == typeof(Func<,,,,>) || type == typeof(Func<,,,,,>) || type == typeof(Func<,,,,,,>) || type == typeof(Func<,,,,,,,>) || type == typeof(Action) || type == typeof(Action<>) || type == typeof(Action<,>) || type == typeof(Action<,,>) || type == typeof(Action<,,,>) || type == typeof(Action<,,,,>) || type == typeof(Action<,,,,,>) || type == typeof(Action<,,,,,,>) || type == typeof(Action<,,,,,,,>);
        }

        public static bool IsNonGenericDelegate(Type type)
        {
            return type == typeof(Action);
        }

        // Can't be valuelike if it has a _Target; technically could be if it doesn't!

        private Type localType;
        private MethodInfo localReturnDefault;

        // Every internal field of Delegate and MulticastDelegate, for in-place modification. Taken wholesale rather than by name because .NET reshapes them between versions (.NET 11 replaced _methodBase and MulticastDelegate's fields with _helperObject and _extraData); copying them all carries over every piece of a delegate's state on any of them.
        private static readonly FieldInfo[] DelegateFields = new[] { typeof(Delegate), typeof(MulticastDelegate) }
            .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .OrderBy(f => f.DeclaringType == typeof(Delegate) ? 0 : 1)
            .ThenBy(f => f.Name, StringComparer.Ordinal)
            .ToArray();

        private static MethodInfo[] ReturnDefaultLookup = typeof(System_Delegate_Converter)
            .GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
            .Where(m => m.Name == "ReturnDefault" && m.IsGenericMethod)
            .OrderBy(m => m.GetGenericArguments().Length)
            .ToArray();

        private static MethodInfo[] DoNothingLookup = typeof(System_Delegate_Converter)
            .GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
            .Where(m => m.Name == "DoNothing")
            .OrderBy(m => m.IsGenericMethod ? m.GetGenericArguments().Length : 0)
            .ToArray();

        public System_Delegate_Converter(Type type)
        {
            localType = type;

            // Find the appropriate ReturnDefault
            if (type.Name.Contains("Func"))
            {
                // Func<>
                var genericArguments = type.GetGenericArguments();
                localReturnDefault = ReturnDefaultLookup[genericArguments.Length - 1].MakeGenericMethod(genericArguments);
            }
            else if (type.IsGenericType)
            {
                // Action<>
                var genericArguments = type.GetGenericArguments();
                localReturnDefault = DoNothingLookup[genericArguments.Length].MakeGenericMethod(genericArguments);
            }
            else
            {
                // Action (no parameters)
                localReturnDefault = DoNothingLookup[0];
            }
        }

        public override void Write(Delegate input, Recorder recorder)
        {
            var method = input.Method;
            var target = input.Target;
            recorder.Record(ref method, "method");
            recorder.Shared().Record(ref target, "target");
        }

        static Result ReturnDefault<Result>() { return default; }
        static Result ReturnDefault<T0, Result>(T0 t0) { return default; }
        static Result ReturnDefault<T0, T1, Result>(T0 t0, T1 t1) { return default; }
        static Result ReturnDefault<T0, T1, T2, Result>(T0 t0, T1 t1, T2 t2) { return default; }
        static Result ReturnDefault<T0, T1, T2, T3, Result>(T0 t0, T1 t1, T2 t2, T3 t3) { return default; }
        static Result ReturnDefault<T0, T1, T2, T3, T4, Result>(T0 t0, T1 t1, T2 t2, T3 t3, T4 t4) { return default; }
        static Result ReturnDefault<T0, T1, T2, T3, T4, T5, Result>(T0 t0, T1 t1, T2 t2, T3 t3, T4 t4, T5 t5) { return default; }
        static Result ReturnDefault<T0, T1, T2, T3, T4, T5, T6, Result>(T0 t0, T1 t1, T2 t2, T3 t3, T4 t4, T5 t5, T6 t6) { return default; }
        static Result ReturnDefault<T0, T1, T2, T3, T4, T5, T6, T7, Result>(T0 t0, T1 t1, T2 t2, T3 t3, T4 t4, T5 t5, T6 t6, T7 t7) { return default; }

        static void DoNothing() { }
        static void DoNothing<T0>(T0 t0) { }
        static void DoNothing<T0, T1>(T0 t0, T1 t1) { }
        static void DoNothing<T0, T1, T2>(T0 t0, T1 t1, T2 t2) { }
        static void DoNothing<T0, T1, T2, T3>(T0 t0, T1 t1, T2 t2, T3 t3) { }
        static void DoNothing<T0, T1, T2, T3, T4>(T0 t0, T1 t1, T2 t2, T3 t3, T4 t4) { }
        static void DoNothing<T0, T1, T2, T3, T4, T5>(T0 t0, T1 t1, T2 t2, T3 t3, T4 t4, T5 t5) { }
        static void DoNothing<T0, T1, T2, T3, T4, T5, T6>(T0 t0, T1 t1, T2 t2, T3 t3, T4 t4, T5 t5, T6 t6) { }
        static void DoNothing<T0, T1, T2, T3, T4, T5, T6, T7>(T0 t0, T1 t1, T2 t2, T3 t3, T4 t4, T5 t5, T6 t6, T7 t7) { }

        public override Delegate Create(Recorder recorder)
        {
            // We need to create an appropriate Delegate, but this is hard to do; Delegate refuses to play nice with GetUninitializedObject and its constructor does a lot of error checking.
            // So instead, we just create a Delegate straight out of a MethodInfo with the appropriate prototype.
            // We'll replace the Delegate later.
            return localReturnDefault.CreateDelegate(localType, null);
        }

        public override void Read(ref Delegate input, Recorder recorder)
        {
            MethodInfo method = null;
            object target = null;
            recorder.Record(ref method, "method");
            recorder.Shared().Record(ref target, "target");

            // Create a correctly-configured delegate, then copy its internals to input.
            // This preserves the identity of `input` (important for shared references)
            // while updating its behavior to point to the correct method and target.
            var correctDelegate = method.CreateDelegate(localType, target);

            foreach (var field in DelegateFields)
            {
                field.SetValue(input, field.GetValue(correctDelegate));
            }
        }
    }
}
