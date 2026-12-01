using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace QuizCanners.Utils
{
    public static partial class QcDebug
    {
        public static partial class TimeProfiler
        {
            // The hardcoded timing tree (quiz, 2026-11-09: "Have Fable rework our Diagnostics to be a hardcoded tree. We can even
            // create a special classes for Diagnostics. The point is to enforce tree-like behaviour where no manual reshuffling
            // leaves room for error."). A FixedNode's parent is given once, in code, when its owner is built. Recording into it
            // never asks which measurement happens to be open, so the sample lands on the same row whatever scope, callback
            // or thread-static state the caller was in. Where the open scope used to decide the parent (push/pop of
            // CurrentFrameMeasurement_Optional), a wrong or missing push sent the time to another tree or to nothing.
            //
            // Time inside a parent that no child row covers is the parent's gap row (FrameMeasurement.OtherWorkName), published
            // by the parent itself; a fixed tree makes that gap mean one thing: work that has no timer yet.
            public sealed class FixedNode
            {
                public readonly FrameMeasurement Node;

                public FixedNode(FrameMeasurement parent, string name)
                {
                    if (parent == null) throw new ArgumentNullException(nameof(parent));
                    Node = parent.Child(name ?? throw new ArgumentNullException(nameof(name)));
                }

                public FixedNode(FixedNode parent, string name) : this(parent?.Node, name) { }

                public bool IsEnabled => CollectionEnabled && Node.IsEnabled;

                // While the scope is open this row is the current measurement, so callers that still attach to
                // "the current measurement" (CurrentChild, ChildMeasurement.StartCurrent) land under it.
                public TimerCollectionElements.TimestampTimer Measure() => Node.StartTimestamp();

                // Work the owner clocked itself (laps inside one loop, a sum of many short calls).
                public void Record(long ticks)
                {
                    if (ticks > 0 && IsEnabled) Node.RecordElapsedTicks(ticks);
                }

                public void RecordCount(long count, string label) => Node.RecordCount(count, label);
            }

            // One fixed row per value of an enum, all under one parent given once. The rows are the parts of one
            // owner's update; a Run tiles them: Next(part) closes the open part and opens the next with one clock read,
            // Dispose closes the last. What the parent does outside its parts stays in the parent's gap row.
            public sealed class FixedNodes<T> where T : struct, Enum
            {
                private static readonly bool IntBacked = Unity.Collections.LowLevel.Unsafe.UnsafeUtility.SizeOf<T>() == sizeof(int);
                public readonly FrameMeasurement Parent;
                private readonly T[] _values;
                private readonly FixedNode[] _nodes;
                private readonly FixedNode[] _byOrdinal_Optional;

                // Rows directly under parent, named after the enum values ("MaskPages" becomes "Mask Pages").
                public FixedNodes(FrameMeasurement parent)
                {
                    Parent = parent ?? throw new ArgumentNullException(nameof(parent));
                    _values = (T[])Enum.GetValues(typeof(T));
                    _nodes = new FixedNode[_values.Length];
                    int highest = -1;
                    for (int i = 0; i < _values.Length; i++)
                    {
                        _nodes[i] = new FixedNode(parent, HeavyWork.HumanizeIdentifier(_values[i].ToString()));
                        int ordinal = Ordinal(_values[i]);
                        if (ordinal < 0 || ordinal > 255) { highest = -1; break; }
                        if (ordinal > highest) highest = ordinal;
                    }
                    if (highest < 0) return;
                    _byOrdinal_Optional = new FixedNode[highest + 1];
                    for (int i = 0; i < _values.Length; i++) _byOrdinal_Optional[Ordinal(_values[i])] = _nodes[i];
                }

                public FixedNodes(FixedNode parent) : this(parent?.Node) { }

                private static int Ordinal(T value) => IntBacked ? Unity.Collections.LowLevel.Unsafe.UnsafeUtility.As<T, int>(ref value) : -1;

                public bool IsEnabled => CollectionEnabled && Parent.IsEnabled;

                public FixedNode this[T part]
                {
                    get
                    {
                        if (_byOrdinal_Optional != null)
                        {
                            int ordinal = Ordinal(part);
                            if ((uint)ordinal < (uint)_byOrdinal_Optional.Length && _byOrdinal_Optional[ordinal] != null)
                                return _byOrdinal_Optional[ordinal];
                        }
                        var comparer = EqualityComparer<T>.Default;
                        for (int i = 0; i < _values.Length; i++)
                            if (comparer.Equals(_values[i], part)) return _nodes[i];
                        throw new ArgumentOutOfRangeException(nameof(part), part, "Not a value of " + typeof(T).Name);
                    }
                }

                public TimerCollectionElements.TimestampTimer Measure(T part) => this[part].Measure();

                // A default Run (no owner, or an owner whose parent is disabled) records nothing.
                public Run Start() => IsEnabled ? new Run(this) : default;

                public struct Run : IDisposable
                {
                    private readonly FixedNodes<T> _owner;
                    private FrameMeasurement _open, _previousCurrent;
                    private long _started;
                    private int _revision;

                    internal Run(FixedNodes<T> owner) { _owner = owner; _open = _previousCurrent = null; _started = 0; _revision = 0; }

                    public void Next(T part)
                    {
                        if (_owner == null) return;
                        long now = Stopwatch.GetTimestamp();
                        Close(now);
                        var node = _owner[part].Node;
                        if (!CollectionEnabled || !node.IsEnabled) return;
                        _open = node;
                        _started = now;
                        _revision = node.ResetRevision;
                        _previousCurrent = CurrentFrameMeasurement_Optional;
                        CurrentFrameMeasurement_Optional = node;
                    }

                    private void Close(long now)
                    {
                        if (_open == null) return;
                        // A Reset or disable while the part was open invalidates it: it must not add time to the new window.
                        if (_open.ResetRevision == _revision)
                        {
#if MAV_DEVICE_DEBUG || UNITY_EDITOR
                            _open.ReportTimestampScope(_started, now);
#endif
                            _open.RecordElapsedTicks(now - _started);
                        }
                        if (ReferenceEquals(CurrentFrameMeasurement_Optional, _open))
                            CurrentFrameMeasurement_Optional = CollectionEnabled ? _previousCurrent : null;
                        _open = null;
                        _previousCurrent = null;
                    }

                    public void Dispose() => Close(Stopwatch.GetTimestamp());
                }
            }
        }
    }
}
