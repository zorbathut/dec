using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Dec.RecorderEnumerator
{
    internal static class Util
    {
        internal static void RecordPrivate(this Recorder recorder, object obj, FieldInfo field, string name)
        {
            BaseRecorders.GetOrAdd(field.FieldType, BaseRecorderCreate)(recorder, obj, field, name, false);
        }

        internal static void RecordPrivate(this Recorder.Parameters recorder, object obj, FieldInfo field, string name)
        {
            ParamRecorders.GetOrAdd(field.FieldType, ParamRecorderCreate)(recorder, obj, field, name, false);
        }

        // For ConverterRecord bodies, which Reflection.SetByPath enters: it writes through the ref while reporting itself as a writer, so these store the field back after a write as well as after a read.
        internal static void RecordPrivateSettable(this Recorder recorder, object obj, FieldInfo field, string name)
        {
            BaseRecorders.GetOrAdd(field.FieldType, BaseRecorderCreate)(recorder, obj, field, name, true);
        }

        internal static void RecordPrivateSettable(this Recorder.Parameters recorder, object obj, FieldInfo field, string name)
        {
            ParamRecorders.GetOrAdd(field.FieldType, ParamRecorderCreate)(recorder, obj, field, name, true);
        }

        // Delegates rather than MethodInfo.Invoke, per field type: Invoke catches and rewraps whatever the recording throws, and a catch handler runs before the stack unwinds, so a stack-exhaustion abort from deep inside nested records would exhaust the stack again on its way out. Like Invoke, closing over a generic method needs no runtime code generation.
        private static readonly ConcurrentDictionary<Type, Action<Recorder, object, FieldInfo, string, bool>> BaseRecorders = new ConcurrentDictionary<Type, Action<Recorder, object, FieldInfo, string, bool>>();
        private static readonly ConcurrentDictionary<Type, Action<Recorder.Parameters, object, FieldInfo, string, bool>> ParamRecorders = new ConcurrentDictionary<Type, Action<Recorder.Parameters, object, FieldInfo, string, bool>>();

        private static Action<Recorder, object, FieldInfo, string, bool> BaseRecorderCreate(Type fieldType)
        {
            return (Action<Recorder, object, FieldInfo, string, bool>)Delegate.CreateDelegate(typeof(Action<Recorder, object, FieldInfo, string, bool>), RecordBasePrivateInternalMethod.MakeGenericMethod(fieldType));
        }

        private static Action<Recorder.Parameters, object, FieldInfo, string, bool> ParamRecorderCreate(Type fieldType)
        {
            return (Action<Recorder.Parameters, object, FieldInfo, string, bool>)Delegate.CreateDelegate(typeof(Action<Recorder.Parameters, object, FieldInfo, string, bool>), RecordParamPrivateInternalMethod.MakeGenericMethod(fieldType));
        }

        private static MethodInfo RecordParamPrivateInternalMethod = typeof(Util).GetMethod(nameof(RecordParamPrivateInternal), BindingFlags.NonPublic | BindingFlags.Static);
        private static void RecordParamPrivateInternal<T>(this Recorder.Parameters recorder, object obj, FieldInfo field, string name, bool settable)
        {
            if (recorder.Mode == Recorder.Direction.Read)
            {
                T member = default(T);
                recorder.Record(ref member, name);
                field.SetValue(obj, member);
            }
            else
            {
                T member = (T)field.GetValue(obj);
                recorder.Record(ref member, name);
                if (settable)
                {
                    field.SetValue(obj, member);
                }
            }
        }

        private static MethodInfo RecordBasePrivateInternalMethod = typeof(Util).GetMethod(nameof(RecordBasePrivateInternal), BindingFlags.NonPublic | BindingFlags.Static);
        private static void RecordBasePrivateInternal<T>(this Recorder recorder, object obj, FieldInfo field, string name, bool settable)
        {
            if (recorder.Mode == Recorder.Direction.Read)
            {
                T member = default(T);
                recorder.Record(ref member, name);
                field.SetValue(obj, member);
            }
            else
            {
                T member = (T)field.GetValue(obj);
                recorder.Record(ref member, name);
                if (settable)
                {
                    field.SetValue(obj, member);
                }
            }
        }

        // Every instance field in the order GetFields returns them, which is metadata order in practice and which the recorded format depends on; each is labeled with its sanitized name and shared wherever its type allows it.
        internal static IEnumerable<RecordField> RecordFieldsAll(Type type, string excludedName = null)
        {
            return type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(field => field.Name != excludedName)
                .Select(field => new RecordField(field, SanitizeForXMLToken(field.Name), global::Dec.Util.CanBeShared(field.FieldType)));
        }

        internal static string SanitizeForXMLToken(string input)
        {
            return input.Replace("<", "LAB").Replace(">", "RAB").Replace("$", "STR");
        }

        internal static Recorder.Parameters SharedIfPossible<T>(this Recorder recorder)
        {
            if (global::Dec.Util.CanBeShared(typeof(T)))
            {
                return recorder.Shared();
            }
            else
            {
                // okay this is nasty; I'm taking advantage of the fact that I know how the internals work
                // I really should come up with a better approach here
                // admittedly, that better approach might be "structify recorder", I'd love to get rid of that object churn
                return recorder.WithFactory(null);
            }
        }

        internal static FieldInfo GetPrivateFieldInHierarchy(this Type type, string name)
        {
            while (type != null)
            {
                var field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
                if (field != null)
                {
                    return field;
                }
                type = type.BaseType;
            }

            return null;
        }

        /// <summary>
        /// Gets a nested type from System.Linq.Enumerable, trying multiple names for cross-version compatibility.
        /// .NET 9 renamed many iterator types (e.g., WhereArrayIterator -> ArrayWhereIterator).
        /// </summary>
        internal static Type GetLinqIteratorType(params string[] names)
        {
            var enumType = typeof(System.Linq.Enumerable);
            foreach (var name in names)
            {
                var type = enumType.GetNestedType(name, BindingFlags.NonPublic);
                if (type != null)
                {
                    return type;
                }
            }
            return null;
        }

        /// <summary>
        /// Gets a type from the System.Linq assembly, trying multiple names for cross-version compatibility.
        /// </summary>
        internal static Type GetLinqType(params string[] names)
        {
            var asm = typeof(System.Linq.Enumerable).Assembly;
            foreach (var name in names)
            {
                var type = asm.GetType(name);
                if (type != null)
                {
                    return type;
                }
            }
            return null;
        }
    }
}
