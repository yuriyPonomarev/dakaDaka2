#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using DakaDaka.CryptDemo;
using Emberdelve.Authoring;
using Emberdelve.Combat;
using Emberdelve.Components;
using Emberdelve.Core;
using Emberdelve.Feedback;
using Emberdelve.Level;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    internal interface ITableTransfer<T> where T : unmanaged
    {
        void Transfer(ref T root);
    }

    // Only the migration adapter reads legacy types. The same field list can read back a streamed
    // blob against freshly loaded sources. The gate also checks coverage against serialized fields.
    internal sealed partial class LegacyTableImporter : ITableImporter
    {
        private Object[] _inputs;
        private BlobBuilder _builder;
        private bool _verify;
        private string _table;
        private readonly Dictionary<uint, string> _keys = new();
        private readonly Dictionary<Object, uint> _ids = new();
        public int Checks { get; private set; }

        public void Read(Object[] inputs)
        {
            if (inputs == null || inputs.Any(x => !x)) throw new InvalidDataException("Missing game table source");
            _inputs = inputs;
            _keys.Clear();
            _ids.Clear();
            Checks = 0;
            foreach (var asset in inputs) Id(asset);
        }

        public BlobAssetReference<T> Build<T>() where T : unmanaged
        {
            _table = typeof(T).Name;
            _verify = false;
            _builder = new BlobBuilder(Allocator.Temp);
            try
            {
                ref T root = ref _builder.ConstructRoot<T>();
                ((ITableTransfer<T>)(ITableImporter)this).Transfer(ref root);
                return _builder.CreateBlobAssetReference<T>(Allocator.Persistent);
            }
            finally { _builder.Dispose(); }
        }

        public void Verify<T>(BlobAssetReference<T> blob) where T : unmanaged
        {
            _table = typeof(T).Name;
            if (!blob.IsCreated) throw new InvalidDataException("Missing " + _table);
            _verify = true;
            ((ITableTransfer<T>)(ITableImporter)this).Transfer(ref blob.Value);
        }

        private T[] All<T>() where T : Object => _inputs.OfType<T>().ToArray();
        private T One<T>() where T : Object => _inputs.OfType<T>().Single();

        private uint Id(Object asset)
        {
            if (!asset) return 0;
            if (_ids.TryGetValue(asset, out var saved)) return saved;
            string key = AssetIdentity.Key(asset);
            uint id = AssetIdentity.Number(key);
            if (_keys.TryGetValue(id, out string previous) && previous != key)
                throw new InvalidDataException($"Content ID collision: {key} and {previous}");
            _keys[id] = key;
            _ids.Add(asset, id);
            return id;
        }

        private void Value<T>(ref T target, T expected, [CallerLineNumber] int line = 0, [CallerFilePath] string file = "")
            where T : unmanaged
        {
            if (!_verify) { target = expected; return; }
            Checks++;
            if (!EqualityComparer<T>.Default.Equals(target, expected))
                throw new InvalidDataException($"{_table} {Path.GetFileName(file)}:{line} expected {expected}, got {target}");
        }

        private void Scalar<T>(ref T target, T source) where T : unmanaged => Value(ref target, source);

        private delegate void Field<T, in S>(ref T value, S source) where T : unmanaged;

        private void Rows<T, S>(ref BlobArray<T> array, IReadOnlyList<S> inputs, Field<T, S> copy)
            where T : unmanaged
        {
            int length = inputs?.Count ?? 0;
            if (_verify)
            {
                Checks++;
                if (array.Length != length)
                    throw new InvalidDataException($"{_table} {typeof(T).Name} expected {length} rows, got {array.Length}");
                for (int i = 0; i < length; i++) copy(ref array[i], inputs[i]);
            }
            else if (length != 0)
            {
                var rows = _builder.Allocate(ref array, length);
                for (int i = 0; i < length; i++) copy(ref rows[i], inputs[i]);
            }
        }

        private void StringValue(ref BlobString value, string source)
        {
            source ??= string.Empty;
            if (!_verify) { _builder.AllocateString(ref value, source); return; }
            Checks++;
            if (!string.Equals(value.ToString(), source, StringComparison.Ordinal))
                throw new InvalidDataException(_table + " string mismatch");
        }

        private void Vector(ref float3 d, Vector3 s) => Value(ref d, (float3)s);
        private void ColorValue(ref float4 d, Color s) => Value(ref d, new float4(s.r, s.g, s.b, s.a));
        private void Cell(ref int2 d, Vector2Int s) => Value(ref d, new int2(s.x, s.y));
        private void Mask(ref int d, LayerMask s) => Value(ref d, s.value);
        private void Reference(ref uint d, Object s) => Value(ref d, Id(s));

        private void Anchor(ref AnchorBlob d, Transform s)
        {
            Reference(ref d.Id, s);
            if (s == null) return;
            Vector(ref d.Position, s.root.InverseTransformPoint(s.position));
            Value(ref d.Rotation, (quaternion)(Quaternion.Inverse(s.root.rotation) * s.rotation));
        }

        private void Curve(ref TravelCurveBlob d, AnimationCurve s)
        {
            Value(ref d.PreWrap, (int)(s?.preWrapMode ?? WrapMode.Default));
            Value(ref d.PostWrap, (int)(s?.postWrapMode ?? WrapMode.Default));
            Rows(ref d.Keys, s?.keys, Key);
        }

        private void Key(ref TravelKeyBlob d, Keyframe s)
        {
            Value(ref d.Time, s.time);
            Value(ref d.Value, s.value);
            Value(ref d.InTangent, s.inTangent);
            Value(ref d.OutTangent, s.outTangent);
            Value(ref d.InWeight, s.inWeight);
            Value(ref d.OutWeight, s.outWeight);
            Value(ref d.WeightedMode, (int)s.weightedMode);
        }

        private WeaponContactPath[] Paths() =>
            JsonUtility.FromJson<WeaponContactPath.Library>(One<TextAsset>().text).paths;

        private DungeonModuleDefinition[] Modules() =>
            All<DungeonModuleCatalog>().SelectMany(c => c.Modules).Distinct().ToArray();

        private MiniMapModuleData[] Rooms() =>
            Modules().Select(m => m.GetComponent<MiniMapModuleData>()).Where(m => m != null).ToArray();

        private static void CheckModule(DungeonModuleDefinition module)
        {
            if (module.WidthCells <= 0 || module.HeightCells <= 0 || string.IsNullOrEmpty(module.ModuleId))
                throw new InvalidDataException("Invalid module " + module.name);
        }

        private DungeonModuleCatalog[] Floors()
        {
            var floors = All<DungeonModuleCatalog>();
            return Enumerable.Range(1, 3).Select(i =>
                floors.Single(c => c.name == Path.GetFileName(RoyaleFloorCatalogs.ResourceFor(i)))).ToArray();
        }

        private static WorldSound[] Cues() => (WorldSound[])Enum.GetValues(typeof(WorldSound));

        private void Sound(ref SoundCueBlob d, WorldSound cue)
        {
            Value(ref d.Cue, (int)cue);
            var variants = new AudioClip[GameSoundBank.VariantCount(cue)];
            for (int i = 0; i < variants.Length; i++)
            {
                string name = cue + "_" + (i + 1).ToString("00");
                variants[i] = _inputs.OfType<AudioClip>().Single(c => c.name == name);
            }
            Rows(ref d.Clips, variants, Reference);
        }
    }
}
#endif
