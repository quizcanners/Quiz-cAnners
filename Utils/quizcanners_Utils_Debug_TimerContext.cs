using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace QuizCanners.Utils
{
    public static partial class QcDebug
    {
        public static partial class TimeProfiler
        {
            // a context owner caches one node set per parent branch, so one logical owner reached through two parents
            // keeps two independent measurement states and returning to a parent reuses its nodes.

            /// <summary>Identifies an exact measurement node. Default is an invalid branch: nested calls become no-ops.</summary>
            public readonly struct ProfilerBranch
            {
                public readonly FrameMeasurement Node;
                public ProfilerBranch(FrameMeasurement node) { Node = node; }
                public bool IsValid => Node != null;

                public static ProfilerBranch Root(string key) => new(Instance.Frames(key));

                public ProfilerBinding<TStage> CheckNested<TStage>(ProfilerContext<TStage> context) where TStage : struct, Enum
                    => context.Bind(this);
            }

            public sealed class ProfilerContext<TStage> where TStage : struct, Enum
            {
                public readonly string Name;
                private readonly TStage[] _stages;
                private readonly string[] _stageNames;
                private sealed class Binding
                {
                    internal readonly FrameMeasurement Parent, Owner;
                    internal readonly FrameMeasurement[] Nodes;
                    internal Binding(FrameMeasurement parent, FrameMeasurement owner, FrameMeasurement[] nodes)
                    { Parent = parent; Owner = owner; Nodes = nodes; }
                }
                private readonly List<Binding> _bindings = new();
                private volatile Binding _lastBinding;

                /// <summary>Distinct parents bound so far. A count that keeps growing means unexpected topology growth.</summary>
                public int BoundParents => _bindings.Count;

                public ProfilerContext(string name)
                {
                    Name = name;
                    _stages = (TStage[])Enum.GetValues(typeof(TStage));
                    _stageNames = new string[_stages.Length];
                    for (int i = 0; i < _stages.Length; i++)
                        _stageNames[i] = _stages[i].ToString();
                }

                internal ProfilerBinding<TStage> Bind(ProfilerBranch parent)
                {
                    if (!parent.IsValid) return default;
                    var binding = _lastBinding;
                    if (binding == null || !ReferenceEquals(binding.Parent, parent.Node))
                    {
                        binding = null;
                        for (int i = 0; i < _bindings.Count; i++)
                            if (ReferenceEquals(_bindings[i].Parent, parent.Node)) { binding = _bindings[i]; break; }
                        if (binding == null)
                        {
                            var owner = parent.Node.Child(Name);
                            var nodes = new FrameMeasurement[_stages.Length];
                            for (int i = 0; i < nodes.Length; i++) nodes[i] = owner.Child(_stageNames[i]);
                            binding = new Binding(parent.Node, owner, nodes);
                            _bindings.Add(binding);
                        }
                        _lastBinding = binding;
                    }
                    return new ProfilerBinding<TStage>(this, binding.Nodes);
                }

                internal int SlotOf(TStage stage)
                {
                    var comparer = EqualityComparer<TStage>.Default;
                    for (int i = 0; i < _stages.Length; i++)
                        if (comparer.Equals(_stages[i], stage)) return i;
                    return -1;
                }

                public ProfilerBranch OwnerBranch(ProfilerBranch parent)
                {
                    if (parent.IsValid)
                        for (int i = 0; i < _bindings.Count; i++)
                            if (ReferenceEquals(_bindings[i].Parent, parent.Node)) return new ProfilerBranch(_bindings[i].Owner);
                    return default;
                }
            }

            /// <summary>Value handle for one parent/context pair. The binding holds its nodes directly, so rebinding cannot redirect a started scope.</summary>
            public readonly struct ProfilerBinding<TStage> where TStage : struct, Enum
            {
                private readonly ProfilerContext<TStage> _context;
                private readonly FrameMeasurement[] _nodes;

                internal ProfilerBinding(ProfilerContext<TStage> context, FrameMeasurement[] nodes)
                {
                    _context = context;
                    _nodes = nodes;
                }

                public bool IsValid => _nodes != null;

                public ProfilerScope Start(TStage stage)
                {
                    if (_nodes == null || !CollectionEnabled) return default;
                    int slot = _context.SlotOf(stage);
                    if (slot < 0) return default;
                    var node = _nodes[slot];
                    return node.IsEnabled ? new ProfilerScope(node) : default;
                }

                /// <summary>Records an already measured interval (deterministic callers, tests).</summary>
                public void Record(TStage stage, long elapsedTicks)
                {
                    if (_nodes == null) return;
                    int slot = _context.SlotOf(stage);
                    if (slot >= 0) _nodes[slot].RecordElapsedTicks(elapsedTicks);
                }
            }

            /// <summary>Concrete value-type scope: captures its node, start timestamp and reset revision. Disabled scopes are no-ops.</summary>
            public readonly struct ProfilerScope : IDisposable
            {
                private readonly FrameMeasurement _node;
                private readonly long _start;
                private readonly int _resetRevision;

                internal ProfilerScope(FrameMeasurement node)
                {
                    _node = node;
                    _start = Stopwatch.GetTimestamp();
                    _resetRevision = node.ResetRevision;
                }

                /// <summary>This stage's branch: callees attach beneath it.</summary>
                public ProfilerBranch Context => new(_node);

                public void Dispose()
                {
                    // A Reset or disable while the scope was open invalidates it: it must not add time to the new window.
                    if (_node != null && _node.ResetRevision == _resetRevision)
                        _node.RecordElapsedTicks(Stopwatch.GetTimestamp() - _start);
                }
            }


        }
    }
}
