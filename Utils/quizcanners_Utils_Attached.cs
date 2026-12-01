using System;
using System.Runtime.CompilerServices;

namespace QuizCanners.Utils
{
    // State a system keeps per object it does not own (e.g. a feature's per-peer cursor), held by the feature, not as fields
    // added to the object. It goes away with the owner object, so no removal hook is needed.
    public sealed class QcAttached<TOwner, TValue> where TOwner : class where TValue : class, new()
    {
        private readonly ConditionalWeakTable<TOwner, TValue> _table = new();

        public TValue GetOrCreate(TOwner owner) => _table.GetValue(owner, _ => new TValue());

        public bool TryGet(TOwner owner, out TValue value) => _table.TryGetValue(owner, out value);

        public void Remove(TOwner owner) => _table.Remove(owner);
    }
}
