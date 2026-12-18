using System;
using System.Collections.Generic;
using System.Linq;
using BenchmarkDotNet.Attributes;
using Dec;

namespace DecBenchmark
{
    // ───────────────────────────────────────────────
    // Data types
    // ───────────────────────────────────────────────

    public enum SimpleEnum
    {
        Alpha,
        Beta,
        Gamma,
        Delta,
        Epsilon,
    }

    public class PrimitivesRecordable : IRecordable
    {
        public int intValue;
        public float floatValue;
        public double doubleValue;
        public bool boolValue;
        public string stringValue;
        public SimpleEnum enumValue;

        public void Record(Recorder recorder)
        {
            recorder.Record(ref intValue, "intValue");
            recorder.Record(ref floatValue, "floatValue");
            recorder.Record(ref doubleValue, "doubleValue");
            recorder.Record(ref boolValue, "boolValue");
            recorder.Record(ref stringValue, "stringValue");
            recorder.Record(ref enumValue, "enumValue");
        }

        public static PrimitivesRecordable Create(int seed)
        {
            return new PrimitivesRecordable
            {
                intValue = seed * 17,
                floatValue = seed * 1.5f,
                doubleValue = seed * 2.718281828,
                boolValue = seed % 2 == 0,
                stringValue = $"string_value_{seed}",
                enumValue = (SimpleEnum)(seed % 5),
            };
        }
    }

    public class NestedRecordable : IRecordable
    {
        public PrimitivesRecordable child;
        public int[] intArray;
        public List<string> stringList;
        public Dictionary<string, int> stringIntDict;

        public void Record(Recorder recorder)
        {
            recorder.Record(ref child, "child");
            recorder.Record(ref intArray, "intArray");
            recorder.Record(ref stringList, "stringList");
            recorder.Record(ref stringIntDict, "stringIntDict");
        }

        public static NestedRecordable Create(int seed, int collectionSize)
        {
            var result = new NestedRecordable
            {
                child = PrimitivesRecordable.Create(seed),
                intArray = Enumerable.Range(seed, collectionSize).ToArray(),
                stringList = Enumerable.Range(seed, collectionSize).Select(i => $"item_{i}").ToList(),
                stringIntDict = new Dictionary<string, int>(),
            };
            for (int i = 0; i < collectionSize; i++)
            {
                result.stringIntDict[$"key_{seed}_{i}"] = seed + i;
            }
            return result;
        }
    }

    public class DeeplyNestedRecordable : IRecordable
    {
        public int value;
        public DeeplyNestedRecordable inner;

        public void Record(Recorder recorder)
        {
            recorder.Record(ref value, "value");
            recorder.Record(ref inner, "inner");
        }

        public static DeeplyNestedRecordable Create(int depth, int seed = 0)
        {
            var result = new DeeplyNestedRecordable { value = seed };
            if (depth > 1)
            {
                result.inner = Create(depth - 1, seed + 1);
            }
            return result;
        }
    }

    public class ManyFieldsRecordable : IRecordable
    {
        public int f0, f1, f2, f3, f4, f5, f6, f7, f8, f9;
        public int f10, f11, f12, f13, f14, f15, f16, f17, f18, f19;

        public void Record(Recorder recorder)
        {
            recorder.Record(ref f0, "f0");
            recorder.Record(ref f1, "f1");
            recorder.Record(ref f2, "f2");
            recorder.Record(ref f3, "f3");
            recorder.Record(ref f4, "f4");
            recorder.Record(ref f5, "f5");
            recorder.Record(ref f6, "f6");
            recorder.Record(ref f7, "f7");
            recorder.Record(ref f8, "f8");
            recorder.Record(ref f9, "f9");
            recorder.Record(ref f10, "f10");
            recorder.Record(ref f11, "f11");
            recorder.Record(ref f12, "f12");
            recorder.Record(ref f13, "f13");
            recorder.Record(ref f14, "f14");
            recorder.Record(ref f15, "f15");
            recorder.Record(ref f16, "f16");
            recorder.Record(ref f17, "f17");
            recorder.Record(ref f18, "f18");
            recorder.Record(ref f19, "f19");
        }

        public static ManyFieldsRecordable Create()
        {
            return new ManyFieldsRecordable
            {
                f0 = 100, f1 = 101, f2 = 102, f3 = 103, f4 = 104,
                f5 = 105, f6 = 106, f7 = 107, f8 = 108, f9 = 109,
                f10 = 110, f11 = 111, f12 = 112, f13 = 113, f14 = 114,
                f15 = 115, f16 = 116, f17 = 117, f18 = 118, f19 = 119,
            };
        }
    }

    // A Record() with however many int fields it's built with, labeled f0, f1, and so on; the labels come from a table so recording them allocates nothing.
    public class WideRecordable : IRecordable
    {
        public static readonly string[] Labels = Enumerable.Range(0, 64).Select(i => "f" + i).ToArray();

        public int count;
        public int[] values;

        public void Record(Recorder recorder)
        {
            recorder.Record(ref count, nameof(count));
            if (values == null)
            {
                values = new int[count];
            }

            for (int i = 0; i < count; ++i)
            {
                recorder.Record(ref values[i], Labels[i]);
            }
        }

        public static WideRecordable Create(int count, int seed)
        {
            return new WideRecordable { count = count, values = Enumerable.Range(seed, count).ToArray() };
        }
    }

    // Plain class with no IRecordable — exercises the reflection fallback path during Dec parsing
    public class ReflectionData
    {
        public int intVal = 0;
        public float floatVal = 0;
        public double doubleVal = 0;
        public bool boolVal = false;
        public string strVal = "";
        public SimpleEnum enumVal = SimpleEnum.Alpha;
        public int extra1 = 0;
        public int extra2 = 0;
        public int extra3 = 0;
        public string extra4 = "";
    }

    public class ReflectionDec : Dec.Dec
    {
        public ReflectionData data;
        public List<ReflectionData> dataList;
    }

    public class SharedRefHolder : IRecordable
    {
        public PrimitivesRecordable refA;
        public PrimitivesRecordable refB;

        public void Record(Recorder recorder)
        {
            recorder.Shared().Record(ref refA, "refA");
            recorder.Shared().Record(ref refB, "refB");
        }
    }

    // Converter types

    public struct ConverterStringTarget
    {
        public int x;
        public int y;
    }

    public class ConverterStringImpl : ConverterString<ConverterStringTarget>
    {
        public override string Write(ConverterStringTarget input)
        {
            return $"{input.x},{input.y}";
        }

        public override ConverterStringTarget Read(string input, Dec.Context context)
        {
            var parts = input.Split(',');
            return new ConverterStringTarget
            {
                x = int.Parse(parts[0]),
                y = int.Parse(parts[1]),
            };
        }
    }

    public struct ConverterRecordTarget
    {
        public int value;
        public string name;
    }

    public class ConverterRecordImpl : ConverterRecord<ConverterRecordTarget>
    {
        public override void Record(ref ConverterRecordTarget input, Recorder recorder)
        {
            recorder.Record(ref input.value, "value");
            recorder.Record(ref input.name, "name");
        }
    }

    public class ConverterFactoryTarget
    {
        public int id;
        public string label;
    }

    public class ConverterFactoryImpl : ConverterFactory<ConverterFactoryTarget>
    {
        public override void Write(ConverterFactoryTarget input, Recorder recorder)
        {
            recorder.Record(ref input.id, "id");
            recorder.Record(ref input.label, "label");
        }

        public override ConverterFactoryTarget Create(Recorder recorder)
        {
            var result = new ConverterFactoryTarget();
            recorder.Record(ref result.id, "id");
            return result;
        }

        public override void Read(ref ConverterFactoryTarget input, Recorder recorder)
        {
            recorder.Record(ref input.label, "label");
        }
    }

    public class ConverterHolder : IRecordable
    {
        public ConverterStringTarget stringTarget;
        public ConverterRecordTarget recordTarget;
        public ConverterFactoryTarget factoryTarget;

        public void Record(Recorder recorder)
        {
            recorder.Record(ref stringTarget, "stringTarget");
            recorder.Record(ref recordTarget, "recordTarget");
            recorder.Record(ref factoryTarget, "factoryTarget");
        }
    }

    public class SampleDec : Dec.Dec
    {
        public int hitPoints = 100;
        public string displayName = "Sample";
    }

    // A struct with a reference first field and no GetHashCode of its own, many of which share that first field; a default-equality lookup hashes and compares these by reflection, and piles them into a handful of buckets.
    public struct EntityLookup : IRecordable
    {
        public SampleDec dec;
        public int index;
        public int gen;

        public void Record(Recorder recorder)
        {
            recorder.Record(ref dec, "dec");
            recorder.Record(ref index, "index");
            recorder.Record(ref gen, "gen");
        }
    }

    public class ComplexGraph : IRecordable
    {
        public List<NestedRecordable> nestedList;
        public HashSet<int> intHashSet;
        public Queue<int> intQueue;
        public Stack<int> intStack;
        public PrimitivesRecordable sharedA;
        public PrimitivesRecordable sharedB; // same instance as sharedA
        public Tuple<int, string> tuple;
        public (int, string, float) valueTuple;
        public int? nullableWithValue;
        public int? nullableNull;
        public Type typeRef;
        public byte[] byteArray;
        public SampleDec decRef;

        public void Record(Recorder recorder)
        {
            recorder.Record(ref nestedList, "nestedList");
            recorder.Record(ref intHashSet, "intHashSet");
            recorder.Record(ref intQueue, "intQueue");
            recorder.Record(ref intStack, "intStack");
            recorder.Shared().Record(ref sharedA, "sharedA");
            recorder.Shared().Record(ref sharedB, "sharedB");
            recorder.Record(ref tuple, "tuple");
            recorder.Record(ref valueTuple, "valueTuple");
            recorder.Record(ref nullableWithValue, "nullableWithValue");
            recorder.Record(ref nullableNull, "nullableNull");
            recorder.Record(ref typeRef, "typeRef");
            recorder.Record(ref byteArray, "byteArray");
            recorder.Record(ref decRef, "decRef");
        }

        public static ComplexGraph Create(SampleDec dec)
        {
            var shared = PrimitivesRecordable.Create(42);
            var result = new ComplexGraph
            {
                nestedList = Enumerable.Range(0, 50).Select(i => NestedRecordable.Create(i, 20)).ToList(),
                intHashSet = new HashSet<int>(Enumerable.Range(0, 500)),
                intQueue = new Queue<int>(Enumerable.Range(0, 200)),
                intStack = new Stack<int>(Enumerable.Range(0, 200)),
                sharedA = shared,
                sharedB = shared,
                tuple = Tuple.Create(42, "hello"),
                valueTuple = (99, "world", 3.14f),
                nullableWithValue = 123,
                nullableNull = null,
                typeRef = typeof(string),
                byteArray = Enumerable.Range(0, 1000).Select(i => (byte)(i % 256)).ToArray(),
                decRef = dec,
            };
            return result;
        }
    }

    // ───────────────────────────────────────────────
    // Base class
    // ───────────────────────────────────────────────

    [JsonExporterAttribute.Full]
    public abstract class BenchmarkBase
    {
        protected void SetupDec(Type[] explicitTypes = null, Type[] explicitConverters = null)
        {
            Dec.Config.TestParameters = new Dec.Config.UnitTestParameters
            {
                explicitTypes = explicitTypes ?? Type.EmptyTypes,
                explicitConverters = explicitConverters ?? Type.EmptyTypes,
            };

            // Silence info/warnings but throw on errors so broken benchmarks fail loudly
            Dec.Config.InfoHandler = _ => { };
            Dec.Config.WarningHandler = _ => { };
            Dec.Config.ErrorHandler = str => throw new Exception($"Dec error: {str}");
            Dec.Config.ExceptionHandler = ex => throw ex;
        }

        protected void FinishParser(string xml = null)
        {
            var parser = new Dec.Parser();
            if (xml != null)
            {
                parser.AddString(Dec.Parser.FileType.Xml, xml);
            }
            parser.Finish();
        }

        protected void CleanupDec()
        {
            Dec.Database.Clear();
            Dec.Config.TestParameters = null;
        }
    }

    // AI-shaped state as RecorderEnumerator records it: each agent runs an iterator over its own fields and a beacon it shares with other agents, and scores through a closure.
    public class CoroutineBeacon : IRecordable
    {
        public int signal;

        public void Record(Recorder recorder)
        {
            recorder.Record(ref signal, nameof(signal));
        }
    }

    [Dec.RecorderEnumerator.RecordableClosures]
    public class CoroutineAgent : IRecordable
    {
        public int energy;
        public CoroutineBeacon beacon;
        public IEnumerator<int> behavior;
        public Func<int, int> scoring;

        [Dec.RecorderEnumerator.RecordableEnumerable]
        public IEnumerable<int> Behave(int patience)
        {
            var visited = new List<int>();
            float urgency = 0.5f;
            for (int step = 0; ; ++step)
            {
                visited.Add(step);
                urgency += 0.25f;
                energy -= 1;
                yield return beacon.signal + patience + visited.Count + (int)urgency;
            }
        }

        public void Start(int patience, int weight, string tag)
        {
            behavior = Behave(patience).GetEnumerator();
            scoring = value => value * weight + tag.Length + energy;
        }

        public void Record(Recorder recorder)
        {
            recorder.Record(ref energy, nameof(energy));
            recorder.Shared().Record(ref beacon, nameof(beacon));
            recorder.Record(ref behavior, nameof(behavior));
            recorder.Record(ref scoring, nameof(scoring));
        }
    }

    public class CoroutineWorld : IRecordable
    {
        public List<CoroutineAgent> agents;

        public void Record(Recorder recorder)
        {
            // Shared, so the agents' own iterators and closures can refer back to them.
            recorder.Shared().Record(ref agents, nameof(agents));
        }
    }

    // Components as an entity system stores them: many small recordables, each one constructed afresh by Read and Clone.
    public class ConstructionComponent : IRecordable
    {
        public int value;

        private ConstructionComponent()
        {
        }

        public static ConstructionComponent Create(int value)
        {
            return new ConstructionComponent { value = value };
        }

        public void Record(Recorder recorder)
        {
            recorder.Record(ref value, nameof(value));
        }
    }

    public struct ConstructionComponentStruct : IRecordable
    {
        public int value;

        public void Record(Recorder recorder)
        {
            recorder.Record(ref value, nameof(value));
        }
    }

    // A grid coordinate as a game uses it for a dictionary key: a small struct Clone copies as-is.
    [CloneStructPiecewise]
    public struct DictionaryKey : IEquatable<DictionaryKey>
    {
        public int x;
        public int y;

        public bool Equals(DictionaryKey other)
        {
            return x == other.x && y == other.y;
        }

        public override bool Equals(object obj)
        {
            return obj is DictionaryKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(x, y);
        }
    }

    [CloneClassAsSharedRef]
    public class DictionaryValue
    {
    }

    [CloneStructPiecewise]
    public struct ValueFieldPoint
    {
        public int x;
        public int y;
    }

    // A component as a game stores many of: value-type fields only, each one Clone copies as-is.
    public class ValueFieldComponent : IRecordable
    {
        public int count;
        public long stamp;
        public bool active;
        public SimpleEnum kind;
        public ValueFieldPoint position;

        public void Record(Recorder recorder)
        {
            recorder.Record(ref count, nameof(count));
            recorder.Record(ref stamp, nameof(stamp));
            recorder.Record(ref active, nameof(active));
            recorder.Record(ref kind, nameof(kind));
            recorder.Record(ref position, nameof(position));
        }
    }

    // ───────────────────────────────────────────────
    // Benchmark classes
    // ───────────────────────────────────────────────

    [MemoryDiagnoser]
    public class PrimitiveBenchmarks : BenchmarkBase
    {
        private PrimitivesRecordable data;
        private string serialized;

        [GlobalSetup]
        public void Setup()
        {
            SetupDec();
            FinishParser();
            data = PrimitivesRecordable.Create(42);
            serialized = Recorder.Write(data);
        }

        [GlobalCleanup]
        public void Cleanup() => CleanupDec();

        [Benchmark]
        public string Write() => Recorder.Write(data);

        [Benchmark]
        public PrimitivesRecordable Read() => Recorder.Read<PrimitivesRecordable>(serialized);

        [Benchmark]
        public PrimitivesRecordable Clone() => Recorder.Clone(data);
    }

    [MemoryDiagnoser]
    public class ComplexGraphBenchmarks : BenchmarkBase
    {
        private ComplexGraph data;
        private string serialized;

        [GlobalSetup]
        public void Setup()
        {
            SetupDec(
                explicitTypes: new[] { typeof(SampleDec) }
            );
            FinishParser(@"
                <Decs>
                    <SampleDec decName=""TestDec"">
                        <hitPoints>250</hitPoints>
                        <displayName>Benchmark Dec</displayName>
                    </SampleDec>
                </Decs>");

            data = ComplexGraph.Create(Dec.Database<SampleDec>.Get("TestDec"));
            serialized = Recorder.Write(data);
        }

        [GlobalCleanup]
        public void Cleanup() => CleanupDec();

        [Benchmark]
        public string Write() => Recorder.Write(data);

        [Benchmark]
        public ComplexGraph Read() => Recorder.Read<ComplexGraph>(serialized);

        [Benchmark]
        public ComplexGraph Clone() => Recorder.Clone(data);
    }

    [MemoryDiagnoser]
    public class LargeArrayBenchmarks : BenchmarkBase
    {
        [Params(100, 1000, 10000)]
        public int Size;

        private int[] intArray;
        private string intArraySerialized;

        private string[] stringArray;
        private string stringArraySerialized;

        private byte[] byteArray;
        private string byteArraySerialized;

        [GlobalSetup]
        public void Setup()
        {
            SetupDec();
            FinishParser();

            intArray = Enumerable.Range(0, Size).ToArray();
            intArraySerialized = Recorder.Write(intArray);

            stringArray = Enumerable.Range(0, Size).Select(i => $"element_{i}").ToArray();
            stringArraySerialized = Recorder.Write(stringArray);

            byteArray = Enumerable.Range(0, Size).Select(i => (byte)(i % 256)).ToArray();
            byteArraySerialized = Recorder.Write(byteArray);
        }

        [GlobalCleanup]
        public void Cleanup() => CleanupDec();

        [Benchmark] public string WriteIntArray() => Recorder.Write(intArray);
        [Benchmark] public int[] ReadIntArray() => Recorder.Read<int[]>(intArraySerialized);
        [Benchmark] public int[] CloneIntArray() => Recorder.Clone(intArray);

        [Benchmark] public string WriteStringArray() => Recorder.Write(stringArray);
        [Benchmark] public string[] ReadStringArray() => Recorder.Read<string[]>(stringArraySerialized);
        [Benchmark] public string[] CloneStringArray() => Recorder.Clone(stringArray);

        [Benchmark] public string WriteByteArray() => Recorder.Write(byteArray);
        [Benchmark] public byte[] ReadByteArray() => Recorder.Read<byte[]>(byteArraySerialized);
        [Benchmark] public byte[] CloneByteArray() => Recorder.Clone(byteArray);
    }

    [MemoryDiagnoser]
    public class LargeDictionaryBenchmarks : BenchmarkBase
    {
        [Params(100, 1000, 10000)]
        public int Size;

        private Dictionary<string, int> flatDict;
        private string flatDictSerialized;

        private Dictionary<int, List<int>> nestedDict;
        private string nestedDictSerialized;

        private Dictionary<DictionaryKey, DictionaryValue> structKeyDict;

        [GlobalSetup]
        public void Setup()
        {
            SetupDec();
            FinishParser();

            flatDict = new Dictionary<string, int>();
            for (int i = 0; i < Size; i++)
            {
                flatDict[$"key_{i}"] = i;
            }
            flatDictSerialized = Recorder.Write(flatDict);

            nestedDict = new Dictionary<int, List<int>>();
            for (int i = 0; i < Size; i++)
            {
                nestedDict[i] = Enumerable.Range(i, 5).ToList();
            }
            nestedDictSerialized = Recorder.Write(nestedDict);

            structKeyDict = new Dictionary<DictionaryKey, DictionaryValue>();
            for (int i = 0; i < Size; i++)
            {
                structKeyDict[new DictionaryKey { x = i % 100, y = i / 100 }] = new DictionaryValue();
            }
        }

        [GlobalCleanup]
        public void Cleanup() => CleanupDec();

        [Benchmark] public string WriteFlatDict() => Recorder.Write(flatDict);
        [Benchmark] public Dictionary<string, int> ReadFlatDict() => Recorder.Read<Dictionary<string, int>>(flatDictSerialized);
        [Benchmark] public Dictionary<string, int> CloneFlatDict() => Recorder.Clone(flatDict);

        [Benchmark] public string WriteNestedDict() => Recorder.Write(nestedDict);
        [Benchmark] public Dictionary<int, List<int>> ReadNestedDict() => Recorder.Read<Dictionary<int, List<int>>>(nestedDictSerialized);
        [Benchmark] public Dictionary<int, List<int>> CloneNestedDict() => Recorder.Clone(nestedDict);

        [Benchmark]
        public Dictionary<DictionaryKey, DictionaryValue> CloneStructKeyDict()
        {
            return Recorder.Clone(structKeyDict);
        }
    }

    [MemoryDiagnoser]
    public class LargeListBenchmarks : BenchmarkBase
    {
        [Params(100, 1000, 10000)]
        public int Size;

        private List<NestedRecordable> data;
        private string serialized;

        [GlobalSetup]
        public void Setup()
        {
            SetupDec();
            FinishParser();

            data = Enumerable.Range(0, Size).Select(i => NestedRecordable.Create(i, 10)).ToList();
            serialized = Recorder.Write(data);
        }

        [GlobalCleanup]
        public void Cleanup() => CleanupDec();

        [Benchmark] public string Write() => Recorder.Write(data);
        [Benchmark] public List<NestedRecordable> Read() => Recorder.Read<List<NestedRecordable>>(serialized);
        [Benchmark] public List<NestedRecordable> Clone() => Recorder.Clone(data);
    }

    [MemoryDiagnoser]
    public class StructListBenchmarks : BenchmarkBase
    {
        [Params(100, 1000)]
        public int Size;

        private List<EntityLookup> data;

        [GlobalSetup]
        public void Setup()
        {
            SetupDec(
                explicitTypes: new[] { typeof(SampleDec) }
            );
            FinishParser(@"
                <Decs>
                    <SampleDec decName=""Alpha"" />
                    <SampleDec decName=""Beta"" />
                    <SampleDec decName=""Gamma"" />
                    <SampleDec decName=""Delta"" />
                </Decs>");

            // Every sixth slot is freed, with a null dec, the rest cycle through four decs.
            var decs = Dec.Database<SampleDec>.List;
            data = Enumerable.Range(0, Size).Select(i => new EntityLookup { dec = i % 6 == 5 ? null : decs[i % decs.Length], index = i, gen = i / 7 }).ToList();
        }

        [GlobalCleanup]
        public void Cleanup()
        {
            CleanupDec();
        }

        [Benchmark]
        public string Write()
        {
            return Recorder.Write(data);
        }

        [Benchmark]
        public List<EntityLookup> Clone()
        {
            return Recorder.Clone(data);
        }

        [Benchmark]
        public ulong Checksum()
        {
            return Recorder.Checksum(data);
        }
    }

    // RecorderEnumerator's converters for user iterators and closures, which record every field of a compiler-generated class.
    [MemoryDiagnoser]
    public class CoroutineBenchmarks : BenchmarkBase
    {
        private CoroutineWorld world;
        private string serialized;

        [GlobalSetup]
        public void Setup()
        {
            SetupDec();
            Dec.RecorderEnumerator.Config.Setup();
            FinishParser();

            var beacons = Enumerable.Range(0, 10).Select(i => new CoroutineBeacon { signal = i }).ToList();
            world = new CoroutineWorld { agents = new List<CoroutineAgent>() };
            for (int i = 0; i < 200; ++i)
            {
                var agent = new CoroutineAgent { energy = 1000 + i, beacon = beacons[i % beacons.Count] };
                agent.Start(patience: i % 7, weight: i % 5 + 1, tag: "agent" + (i % 3));
                for (int step = 0; step < i % 4; ++step)
                {
                    agent.behavior.MoveNext();
                }
                world.agents.Add(agent);
            }

            serialized = Recorder.Write(world);
        }

        [GlobalCleanup]
        public void Cleanup()
        {
            Dec.Config.ConverterFactory = null;
            CleanupDec();
        }

        [Benchmark]
        public string Write()
        {
            return Recorder.Write(world);
        }

        [Benchmark]
        public CoroutineWorld Read()
        {
            return Recorder.Read<CoroutineWorld>(serialized);
        }

        [Benchmark]
        public CoroutineWorld Clone()
        {
            return Recorder.Clone(world);
        }

        [Benchmark]
        public ulong Checksum()
        {
            return Recorder.Checksum(world);
        }
    }

    // A component holding IRecordable structs as fields, which Clone and Checksum record in place.
    public class RecordedStructComponent : IRecordable
    {
        public EntityLookup owner;
        public EntityLookup target;
        public EntityLookup source;
        public EntityLookup parent;

        public void Record(Recorder recorder)
        {
            recorder.Record(ref owner, nameof(owner));
            recorder.Record(ref target, nameof(target));
            recorder.Record(ref source, nameof(source));
            recorder.Record(ref parent, nameof(parent));
        }
    }

    [MemoryDiagnoser]
    public class RecordedStructFieldBenchmarks : BenchmarkBase
    {
        private List<RecordedStructComponent> components;

        [GlobalSetup]
        public void Setup()
        {
            SetupDec(
                explicitTypes: new[] { typeof(SampleDec) }
            );
            FinishParser(@"
                <Decs>
                    <SampleDec decName=""Alpha"" />
                    <SampleDec decName=""Beta"" />
                </Decs>");

            var decs = Dec.Database<SampleDec>.List;
            EntityLookup Lookup(int i)
            {
                return new EntityLookup { dec = i % 3 == 2 ? null : decs[i % decs.Length], index = i, gen = i / 7 };
            }
            components = Enumerable.Range(0, 1000).Select(i => new RecordedStructComponent { owner = Lookup(i), target = Lookup(i + 1), source = Lookup(i + 2), parent = Lookup(i + 3) }).ToList();
        }

        [GlobalCleanup]
        public void Cleanup()
        {
            CleanupDec();
        }

        [Benchmark]
        public List<RecordedStructComponent> Clone()
        {
            return Recorder.Clone(components);
        }

        [Benchmark]
        public ulong Checksum()
        {
            return Recorder.Checksum(components);
        }
    }

    public class ReferenceGraphNode : IRecordable
    {
        public int value;
        public ReferenceGraphNode link;

        public void Record(Recorder recorder)
        {
            recorder.Record(ref value, nameof(value));
            recorder.Shared().Record(ref link, nameof(link));
        }
    }

    // Enough distinct objects that Clone's and Checksum's reference tables outgrow the large-object-heap threshold.
    [MemoryDiagnoser]
    public class ReferenceGraphBenchmarks : BenchmarkBase
    {
        [ThreadStatic] private static bool Primed;

        private List<ReferenceGraphNode> large;
        private List<ReferenceGraphNode> small;

        private static List<ReferenceGraphNode> Make(int count)
        {
            var nodes = Enumerable.Range(0, count).Select(i => new ReferenceGraphNode { value = i }).ToList();
            for (int i = 0; i < count; ++i)
            {
                nodes[i].link = nodes[(i * 7 + 1) % count];
            }

            return nodes;
        }

        [GlobalSetup]
        public void Setup()
        {
            SetupDec();
            FinishParser();

            large = Make(20000);
            small = Make(4);
        }

        [GlobalCleanup]
        public void Cleanup()
        {
            CleanupDec();
        }

        [Benchmark]
        public List<ReferenceGraphNode> Clone()
        {
            return Recorder.Clone(large);
        }

        [Benchmark]
        public ulong Checksum()
        {
            return Recorder.Checksum(large);
        }

        // Small calls on a thread that has already made a large one.
        private void Prime()
        {
            if (!Primed)
            {
                Recorder.Clone(large);
                Recorder.Checksum(large);
                Primed = true;
            }
        }

        [Benchmark]
        public List<ReferenceGraphNode> SmallAfterLargeClone()
        {
            Prime();
            return Recorder.Clone(small);
        }

        [Benchmark]
        public ulong SmallAfterLargeChecksum()
        {
            Prime();
            return Recorder.Checksum(small);
        }
    }

    [MemoryDiagnoser]
    public class ValueFieldBenchmarks : BenchmarkBase
    {
        private List<ValueFieldComponent> components;

        [GlobalSetup]
        public void Setup()
        {
            SetupDec();
            FinishParser();

            components = Enumerable.Range(0, 4000).Select(i => new ValueFieldComponent { count = i, stamp = i * 1000L, active = i % 2 == 0, kind = (SimpleEnum)(i % 5), position = new ValueFieldPoint { x = i % 100, y = i / 100 } }).ToList();
        }

        [GlobalCleanup]
        public void Cleanup()
        {
            CleanupDec();
        }

        [Benchmark]
        public List<ValueFieldComponent> Clone()
        {
            return Recorder.Clone(components);
        }
    }

    // Object construction on its own, and in the Reads and Clones that do one per element.
    [MemoryDiagnoser]
    public class ConstructionBenchmarks : BenchmarkBase
    {
        private List<ConstructionComponent> classes;
        private string classesSerialized;
        private List<ConstructionComponentStruct> structs;
        private string structsSerialized;
        private Dec.RecorderEnumerator.UserCreatedEnumerableConverter iteratorConverter;

        [GlobalSetup]
        public void Setup()
        {
            SetupDec();
            FinishParser();

            classes = Enumerable.Range(0, 4000).Select(ConstructionComponent.Create).ToList();
            classesSerialized = Recorder.Write(classes);
            structs = Enumerable.Range(0, 4000).Select(i => new ConstructionComponentStruct { value = i }).ToList();
            structsSerialized = Recorder.Write(structs);

            iteratorConverter = new Dec.RecorderEnumerator.UserCreatedEnumerableConverter(new CoroutineAgent().Behave(0).GetType());
        }

        [GlobalCleanup]
        public void Cleanup()
        {
            CleanupDec();
        }

        [Benchmark]
        public object CreateClass()
        {
            return typeof(ConstructionComponent).CreateInstanceSafe("object", null);
        }

        [Benchmark]
        public object CreateStruct()
        {
            return typeof(ConstructionComponentStruct).CreateInstanceSafe("object", null);
        }

        [Benchmark]
        public object CreateIterator()
        {
            return iteratorConverter.Create(null);
        }

        [Benchmark]
        public List<ConstructionComponent> ClassRead()
        {
            return Recorder.Read<List<ConstructionComponent>>(classesSerialized);
        }

        [Benchmark]
        public List<ConstructionComponent> ClassClone()
        {
            return Recorder.Clone(classes);
        }

        [Benchmark]
        public List<ConstructionComponentStruct> StructRead()
        {
            return Recorder.Read<List<ConstructionComponentStruct>>(structsSerialized);
        }

        [Benchmark]
        public List<ConstructionComponentStruct> StructClone()
        {
            return Recorder.Clone(structs);
        }
    }

    // The dec-path and forbid tables populated, as they are in a project that uses DecLookupRegisterCustom or DecRegisterForbid; every composed value is checked against them.
    [MemoryDiagnoser]
    public class PopulatedTablesBenchmarks : BenchmarkBase
    {
        [Params(false, true)]
        public bool Populated;

        private List<EntityLookup> structs;
        private List<NestedRecordable> nested;
        private ComplexGraph graph;

        [GlobalSetup]
        public void Setup()
        {
            SetupDec(
                explicitTypes: new[] { typeof(SampleDec) }
            );
            FinishParser(@"
                <Decs>
                    <SampleDec decName=""Alpha"" />
                    <SampleDec decName=""Beta"" />
                    <SampleDec decName=""Gamma"" />
                    <SampleDec decName=""Delta"" />
                </Decs>");

            if (Populated)
            {
                for (int i = 0; i < 1000; i++)
                {
                    Dec.Database.DecLookupRegisterCustom(PrimitivesRecordable.Create(i), new PathRoot($"custom{i}"));
                    Dec.Database.DecRegisterForbid(PrimitivesRecordable.Create(i));
                }
            }

            var decs = Dec.Database<SampleDec>.List;
            structs = Enumerable.Range(0, 1000).Select(i => new EntityLookup { dec = i % 6 == 5 ? null : decs[i % decs.Length], index = i, gen = i / 7 }).ToList();
            nested = Enumerable.Range(0, 200).Select(i => NestedRecordable.Create(i, 10)).ToList();
            graph = ComplexGraph.Create(decs[0]);
        }

        [GlobalCleanup]
        public void Cleanup()
        {
            CleanupDec();
        }

        [Benchmark]
        public string StructWrite()
        {
            return Recorder.Write(structs);
        }

        [Benchmark]
        public List<EntityLookup> StructClone()
        {
            return Recorder.Clone(structs);
        }

        [Benchmark]
        public ulong StructChecksum()
        {
            return Recorder.Checksum(structs);
        }

        [Benchmark]
        public string NestedWrite()
        {
            return Recorder.Write(nested);
        }

        [Benchmark]
        public List<NestedRecordable> NestedClone()
        {
            return Recorder.Clone(nested);
        }

        [Benchmark]
        public ulong NestedChecksum()
        {
            return Recorder.Checksum(nested);
        }

        [Benchmark]
        public string GraphWrite()
        {
            return Recorder.Write(graph);
        }

        [Benchmark]
        public ComplexGraph GraphClone()
        {
            return Recorder.Clone(graph);
        }

        [Benchmark]
        public ulong GraphChecksum()
        {
            return Recorder.Checksum(graph);
        }
    }

    [MemoryDiagnoser]
    public class RecordableBenchmarks : BenchmarkBase
    {
        private NestedRecordable nested;
        private string nestedSerialized;

        private DeeplyNestedRecordable deep;
        private string deepSerialized;

        private ManyFieldsRecordable manyFields;
        private string manyFieldsSerialized;

        [GlobalSetup]
        public void Setup()
        {
            SetupDec();
            FinishParser();

            nested = NestedRecordable.Create(0, 100);
            nestedSerialized = Recorder.Write(nested);

            deep = DeeplyNestedRecordable.Create(50);
            deepSerialized = Recorder.Write(deep);

            manyFields = ManyFieldsRecordable.Create();
            manyFieldsSerialized = Recorder.Write(manyFields);
        }

        [GlobalCleanup]
        public void Cleanup() => CleanupDec();

        [Benchmark] public string WriteNested() => Recorder.Write(nested);
        [Benchmark] public NestedRecordable ReadNested() => Recorder.Read<NestedRecordable>(nestedSerialized);
        [Benchmark] public NestedRecordable CloneNested() => Recorder.Clone(nested);

        [Benchmark] public string WriteDeep() => Recorder.Write(deep);
        [Benchmark] public DeeplyNestedRecordable ReadDeep() => Recorder.Read<DeeplyNestedRecordable>(deepSerialized);
        [Benchmark] public DeeplyNestedRecordable CloneDeep() => Recorder.Clone(deep);

        [Benchmark] public string WriteManyFields() => Recorder.Write(manyFields);
        [Benchmark] public ManyFieldsRecordable ReadManyFields() => Recorder.Read<ManyFieldsRecordable>(manyFieldsSerialized);
        [Benchmark] public ManyFieldsRecordable CloneManyFields() => Recorder.Clone(manyFields);
    }

    // Reading objects with many Record() fields, where each field is looked up among all of the object's elements.
    [MemoryDiagnoser]
    public class WideRecordableBenchmarks : BenchmarkBase
    {
        [Params(4, 8, 16, 32, 64)]
        public int Fields;

        private string serialized;

        [GlobalSetup]
        public void Setup()
        {
            SetupDec();
            FinishParser();

            serialized = Recorder.Write(Enumerable.Range(0, 200).Select(i => WideRecordable.Create(Fields, i)).ToList());
        }

        [GlobalCleanup]
        public void Cleanup()
        {
            CleanupDec();
        }

        [Benchmark]
        public List<WideRecordable> Read()
        {
            return Recorder.Read<List<WideRecordable>>(serialized);
        }
    }

    [MemoryDiagnoser]
    public class ReflectionBenchmarks : BenchmarkBase
    {
        [Params(10, 100)]
        public int Count;

        private string xml;

        private static string GenerateXml(int count)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("<Decs>");
            for (int i = 0; i < count; i++)
            {
                sb.AppendLine($"  <ReflectionDec decName=\"Dec{i}\">");
                sb.AppendLine("    <data>");
                sb.AppendLine($"      <intVal>{i * 17}</intVal>");
                sb.AppendLine($"      <floatVal>{i * 1.5f}</floatVal>");
                sb.AppendLine($"      <doubleVal>{i * 2.718}</doubleVal>");
                sb.AppendLine($"      <boolVal>{(i % 2 == 0).ToString().ToLower()}</boolVal>");
                sb.AppendLine($"      <strVal>string_{i}</strVal>");
                sb.AppendLine($"      <enumVal>{(SimpleEnum)(i % 5)}</enumVal>");
                sb.AppendLine($"      <extra1>{i * 10}</extra1>");
                sb.AppendLine($"      <extra2>{i * 20}</extra2>");
                sb.AppendLine($"      <extra3>{i * 30}</extra3>");
                sb.AppendLine($"      <extra4>extra_{i}</extra4>");
                sb.AppendLine("    </data>");
                sb.AppendLine("    <dataList>");
                for (int j = 0; j < 5; j++)
                {
                    sb.AppendLine("      <li>");
                    sb.AppendLine($"        <intVal>{i * 100 + j}</intVal>");
                    sb.AppendLine($"        <strVal>list_{i}_{j}</strVal>");
                    sb.AppendLine("      </li>");
                }
                sb.AppendLine("    </dataList>");
                sb.AppendLine("  </ReflectionDec>");
            }
            sb.AppendLine("</Decs>");
            return sb.ToString();
        }

        [GlobalSetup]
        public void Setup()
        {
            xml = GenerateXml(Count);

            // Do an initial parse so Compose benchmark has data
            SetupDec(explicitTypes: new[] { typeof(ReflectionDec) });
            FinishParser(xml);
        }

        [GlobalCleanup]
        public void Cleanup() => CleanupDec();

        [Benchmark]
        public void Parse()
        {
            CleanupDec();
            SetupDec(explicitTypes: new[] { typeof(ReflectionDec) });
            FinishParser(xml);
        }

        [Benchmark]
        public string Compose() => new Composer().ComposeXml(false);
    }

    [MemoryDiagnoser]
    public class ChecksumBenchmarks : BenchmarkBase
    {
        private List<NestedRecordable> largeList;
        private Dictionary<string, NestedRecordable> largeDict;
        private HashSet<int> largeHashSet;
        private ComplexGraph complexGraph;
        private DeeplyNestedRecordable deepNest;

        [GlobalSetup]
        public void Setup()
        {
            SetupDec(
                explicitTypes: new[] { typeof(SampleDec) }
            );
            FinishParser(@"
                <Decs>
                    <SampleDec decName=""TestDec"">
                        <hitPoints>250</hitPoints>
                        <displayName>Benchmark Dec</displayName>
                    </SampleDec>
                </Decs>");

            // Large list of nested recordables: 500 items, each with collections of size 20
            largeList = Enumerable.Range(0, 500).Select(i => NestedRecordable.Create(i, 20)).ToList();

            // Large dictionary: 1000 entries with nested recordable values
            largeDict = new Dictionary<string, NestedRecordable>();
            for (int i = 0; i < 1000; i++)
            {
                largeDict[$"key_{i}"] = NestedRecordable.Create(i, 10);
            }

            // Large hash set: 10000 entries (exercises unordered accumulation)
            largeHashSet = new HashSet<int>(Enumerable.Range(0, 10000));

            // Complex graph with shared references, multiple collection types, etc.
            complexGraph = ComplexGraph.Create(Dec.Database<SampleDec>.Get("TestDec"));

            // Deep nesting: 100 levels
            deepNest = DeeplyNestedRecordable.Create(100);
        }

        [GlobalCleanup]
        public void Cleanup() => CleanupDec();

        [Benchmark]
        public ulong LargeList() => Recorder.Checksum(largeList);

        [Benchmark]
        public ulong LargeDict() => Recorder.Checksum(largeDict);

        [Benchmark]
        public ulong LargeHashSet() => Recorder.Checksum(largeHashSet);

        [Benchmark]
        public ulong Complex() => Recorder.Checksum(complexGraph);

        [Benchmark]
        public ulong DeepNest() => Recorder.Checksum(deepNest);
    }

    [MemoryDiagnoser]
    public class CollectionBenchmarks : BenchmarkBase
    {
        [Params(100, 1000, 10000)]
        public int Size;

        private HashSet<int> hashSet;
        private string hashSetSerialized;

        private Stack<int> stack;
        private string stackSerialized;

        private Queue<int> queue;
        private string queueSerialized;

        [GlobalSetup]
        public void Setup()
        {
            SetupDec();
            FinishParser();

            hashSet = new HashSet<int>(Enumerable.Range(0, Size));
            hashSetSerialized = Recorder.Write(hashSet);

            stack = new Stack<int>(Enumerable.Range(0, Size));
            stackSerialized = Recorder.Write(stack);

            queue = new Queue<int>(Enumerable.Range(0, Size));
            queueSerialized = Recorder.Write(queue);
        }

        [GlobalCleanup]
        public void Cleanup() => CleanupDec();

        [Benchmark] public string WriteHashSet() => Recorder.Write(hashSet);
        [Benchmark] public HashSet<int> ReadHashSet() => Recorder.Read<HashSet<int>>(hashSetSerialized);
        [Benchmark] public HashSet<int> CloneHashSet() => Recorder.Clone(hashSet);

        [Benchmark] public string WriteStack() => Recorder.Write(stack);
        [Benchmark] public Stack<int> ReadStack() => Recorder.Read<Stack<int>>(stackSerialized);
        [Benchmark] public Stack<int> CloneStack() => Recorder.Clone(stack);

        [Benchmark] public string WriteQueue() => Recorder.Write(queue);
        [Benchmark] public Queue<int> ReadQueue() => Recorder.Read<Queue<int>>(queueSerialized);
        [Benchmark] public Queue<int> CloneQueue() => Recorder.Clone(queue);
    }

    [MemoryDiagnoser]
    public class ConverterBenchmarks : BenchmarkBase
    {
        private ConverterHolder data;
        private string serialized;

        [GlobalSetup]
        public void Setup()
        {
            SetupDec(
                explicitConverters: new[] { typeof(ConverterStringImpl), typeof(ConverterRecordImpl), typeof(ConverterFactoryImpl) }
            );
            FinishParser();

            data = new ConverterHolder
            {
                stringTarget = new ConverterStringTarget { x = 10, y = 20 },
                recordTarget = new ConverterRecordTarget { value = 42, name = "test" },
                factoryTarget = new ConverterFactoryTarget { id = 7, label = "factory" },
            };
            serialized = Recorder.Write(data);
        }

        [GlobalCleanup]
        public void Cleanup() => CleanupDec();

        [Benchmark] public string Write() => Recorder.Write(data);
        [Benchmark] public ConverterHolder Read() => Recorder.Read<ConverterHolder>(serialized);
        [Benchmark] public ConverterHolder Clone() => Recorder.Clone(data);
    }

    // Shaped like a scene graph: children in a shared list, a shared backlink to the parent, a few fields per node.
    public class SceneNode : IRecordable
    {
        public SceneNode parent;
        public List<SceneNode> children = new List<SceneNode>();
        public int id;
        public float weight;
        public string name;
        public List<int> tags;

        public void Record(Recorder recorder)
        {
            recorder.Shared().Record(ref parent, "parent");
            recorder.Shared().Record(ref children, "children");
            recorder.Record(ref id, "id");
            recorder.Record(ref weight, "weight");
            recorder.Record(ref name, "name");
            recorder.Record(ref tags, "tags");
        }
    }

    public enum SceneShape
    {
        // 4 children per node, 6 levels: 1,365 nodes, 12 nodes deep, so it never reaches a split of 24.
        Wide,
        // 2 children per node, 11 levels: 2,047 nodes, 22 nodes deep.
        Binary,
        // A single chain, 200 levels: 400 nodes deep.
        Chain,
    }

    [MemoryDiagnoser]
    public class DeepTreeBenchmarks : BenchmarkBase
    {
        [Params(SceneShape.Wide, SceneShape.Binary, SceneShape.Chain)]
        public SceneShape Shape;

        // int.MaxValue never splits, which is how Checksum ran before it could split at all.
        [Params(int.MaxValue, 100, 24)]
        public int Split;

        private SceneNode root;

        [GlobalSetup]
        public void Setup()
        {
            SetupDec(explicitTypes: new[] { typeof(SceneNode) });
            FinishParser();

            Dec.Config.TestChecksumSplitDepth = Split;
            Dec.Config.TestStackSplitDepth = Split;

            int nextId = 0;
            SceneNode Build(SceneNode parent, int levels, int branch)
            {
                var node = new SceneNode { parent = parent, id = nextId++, weight = nextId * 0.5f, name = $"node{nextId}", tags = new List<int> { nextId, nextId + 1 } };
                if (levels > 1)
                {
                    for (int i = 0; i < branch; ++i)
                    {
                        node.children.Add(Build(node, levels - 1, branch));
                    }
                }
                return node;
            }

            switch (Shape)
            {
                case SceneShape.Wide: root = Build(null, 6, 4); break;
                case SceneShape.Binary: root = Build(null, 11, 2); break;
                case SceneShape.Chain: root = Build(null, 200, 1); break;
            }
        }

        [GlobalCleanup]
        public void Cleanup()
        {
            Dec.Config.TestChecksumSplitDepth = null;
            Dec.Config.TestStackSplitDepth = null;
            CleanupDec();
        }

        [Benchmark] public ulong Checksum() => Recorder.Checksum(root);
        [Benchmark] public string Write() => Recorder.Write(root);
    }
}
