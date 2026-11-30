using QuizCanners.Inspect;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace QuizCanners.Utils
{
    // Opt-in callers can reject a private deserialized object and report its error on their owning thread.
    // Ordinary Unity serialization retains its existing logging/exception behavior.
    public sealed class SerializableDictionaryErrorScope : IDisposable
    {
        [ThreadStatic] internal static SerializableDictionaryErrorScope Current_Optional;
        private readonly SerializableDictionaryErrorScope _previous_Optional;
        public Exception Error_Optional;
        public int ErrorCount;

        public SerializableDictionaryErrorScope()
        {
            _previous_Optional = Current_Optional;
            Current_Optional = this;
        }

        internal static bool TryRecord(Exception error)
        {
            if (Current_Optional == null) return false;
            Current_Optional.Error_Optional ??= error;
            if (Current_Optional.ErrorCount < int.MaxValue) Current_Optional.ErrorCount++;
            return true;
        }

        public void Dispose() => Current_Optional = _previous_Optional;
    }

    [System.Serializable]
    public class SerializableDictionary<TKey, TValue> : Dictionary<TKey, TValue>, ISerializationCallbackReceiver, IPEGI
    {
        public SerializableDictionary() { }
        public SerializableDictionary(IEqualityComparer<TKey> comparer) : base(comparer) { }

        [HideInInspector] [SerializeField] protected List<TKey> keys;
        [HideInInspector] [SerializeField] protected List<TValue> values;

        protected virtual bool CanAdd => true;
        protected virtual bool ShowDictionaryKey => true;
        protected virtual string DefaultNewItemName => "New "+this.GetNameForInspector();

        public virtual void OnBeforeSerialize()
        {
            keys ??= new List<TKey>(Count);
            values ??= new List<TValue>(Count);

            keys.Clear();
            values.Clear();

            if (keys.Capacity < Count)
                keys.Capacity = Count;
            if (values.Capacity < Count)
                values.Capacity = Count;

            foreach (var pair in this)
            {
                keys.Add(pair.Key);
                values.Add(pair.Value);
            }
        }
        public virtual void OnAfterDeserialize()
        {
            Clear();

            if (keys != null && values != null)
            {
                if (keys.Count != values.Count)
                {
                    if (SerializableDictionaryErrorScope.Current_Optional != null)
                        // Type display formatting owns a main-thread cache; diagnostics captured on a worker use CLR names.
                        SerializableDictionaryErrorScope.TryRecord(new InvalidDataException(
                            "Serialized dictionary " + GetType().FullName + " has " + keys.Count + " keys and " + values.Count + " values."));
                    else
                        Debug.LogError(
                            "there are {0} keys ({3}) and {1} values ({4}) after deserialization in {2}. Make sure that both key and value types are serializable."
                            .F(keys.Count, values.Count, GetType().ToPegiStringType(), typeof(TKey).ToPegiStringType(), typeof(TValue).ToPegiStringType()));
                }
                else
                {
                    for (int i = 0; i < keys.Count; i++)
                    {
                        try { Add(keys[i], values[i]); }
                        catch (Exception ex)
                        {
                            if (!SerializableDictionaryErrorScope.TryRecord(ex)) throw;
                            return;
                        }
                    }
                }
            }

        }

        #region Inspector
        [System.NonSerialized] protected pegi.CollectionInspectorMeta _collectionMeta;
        protected virtual pegi.CollectionInspectorMeta CollectionMeta 
        {
            get 
            {
                _collectionMeta ??= new pegi.CollectionInspectorMeta(labelName: ToString().Replace("Dictionary", ""), showAddButton: CanAdd, showDictionaryKey: ShowDictionaryKey)
                {
                    ElementName = DefaultNewItemName
                };
                return _collectionMeta;
            }
        }

        public bool IsEntered_Inspector => CollectionMeta.IsAnyEntered;

        public virtual void Inspect()
        {
            CollectionMeta.Edit_Dictionary(this).NL();
        }

        public override string ToString() =>
            Count > 0
            ? "{0} {1}{2}".F( QcSharp.AddSpacesToSentence(GetType().ToPegiStringType()), pegi.SYMBOLS.X_SYMBOL, Count)
            : QcSharp.AddSpacesToSentence(GetType().ToPegiStringType())
            ;
        #endregion
    }

    [System.Serializable]
    public abstract class SerializableDictionary_ForEnum<TKey, TValue> : SerializableDictionary<TKey, TValue> where TValue : new()
    {
        private static class EnumCache
        {
            public static readonly TKey[] Keys = (TKey[])System.Enum.GetValues(typeof(TKey));
        }

        public virtual void Create(TKey key)
        {
            this[key] = new TValue();
        }

        protected virtual void InspectElementInList(TKey key, int index) 
        {
            string name = key.ToString().SimplifyTypeName();

            var value = this.GetValueOrDefault(key);

            if (value == null)
            {
                if ("Create {0}".F(name).PL().Click())
                    Create(key);
            }
            else
            {
                if (value is IPEGI_ListInspect pgi)
                {
                    if (name.PL("Click to Copy to Clipboard", width: 90).ClickLabel())
                        pegi.SetCopyPasteBuffer(name);
                    var change = pegi.ChangeTrackStart();

                    pgi.InspectInList(ref CollectionMeta.inspectedElement_Internal, index);
                    if (change)
                    {
                        CollectionMeta.OnChanged();
                        this[key] = (TValue)pgi;
                    }
                }
                else
                {
                    name.PL().Try_Enter_Inspect(value, ref CollectionMeta.inspectedElement_Internal, index).OnChanged(CollectionMeta.OnChanged);
                }
            }
        }

        protected virtual void InspectElement(TKey key)
        {
            TValue element = this.GetValueOrDefault(key);

            if (element == null)
            {
                "NULL".PL().Write();
                return;
            }

            if (element is IPEGI pgi)
                pgi.Nested_Inspect();
            else
                pegi.TryDefaultInspect(element as UnityEngine.Object);
        }

        public override void Inspect()
        {
            var type = typeof(TKey);

            type.ToString().PL(style: pegi.Styles.ListLabel).NL();

            var keys = EnumCache.Keys;

            if (CollectionMeta.IsAnyEntered)
            {
                var key = keys[CollectionMeta.InspectedElement];
                if (key.ToString().SimplifyTypeName().PL().IsEntered(ref CollectionMeta.inspectedElement_Internal, CollectionMeta.InspectedElement).NL())
                {
                    CollectionMeta.OnChanged();
                    InspectElement(key);
                    pegi.NL();
                }
            }
            else
            {
                for (int i = 0; i < keys.Length; i++)
                {
                    InspectElementInList(keys[i], i);
                    pegi.NL();
                }
            }

        }
    }
}
