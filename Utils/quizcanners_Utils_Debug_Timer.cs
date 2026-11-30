using QuizCanners.Inspect;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace QuizCanners.Utils
{
    public static partial class QcDebug
    {
        public static class FrameRate
        {
            private static bool _initialized;
            private static int _framesAtStart = 0;
            private static float _timeAtStart = 0.0f;
            private static float _resetInterval = 1f;

            public static int GetTotalFrames() => Time.frameCount - _framesAtStart;

            public static float GetTotalTime() => (0.00001f + Time.realtimeSinceStartup - _timeAtStart);

            public static float FrameRatePerSecond
            {
                get
                {
                    if (!_initialized) 
                    {
                        ResetTimer();
                        return 1;
                    }

                    var totalTime = GetTotalTime();

                    var result = GetTotalFrames() / totalTime;

                    if (totalTime > _resetInterval) 
                    {
                        ResetTimer();
                    }

                   return result;
                }
            }

            public static void ResetTimer(float resetInterval = 1)
            {
                _initialized = true;
                _resetInterval = resetInterval;
                _framesAtStart = Time.frameCount;
                _timeAtStart = Time.realtimeSinceStartup;
            }

            public static void Inspect() 
            {
                "Framerate: {0}".F(Mathf.RoundToInt(FrameRatePerSecond)).PL().Write();

                if (Icon.Refresh.Click())
                    ResetTimer();
            }
        }

        public static partial class TimeProfiler
        {
            public class DisposableTimer : IDisposable
            {
                private Action _onDispose;
                private readonly Stopwatch _timer;
                private readonly TimerCollectionElements.Base _element;

                public double ElapsedMiliseconds => _timer.ElapsedMilliseconds;

                public string Description 
                {
                    set 
                    {
                        if (_element != null)
                            _element.details = value;
                    }
                }

                public void Dispose()
                {
                    try 
                    {
                        _onDispose?.Invoke();
                    } catch (Exception ex) 
                    {
                        UnityEngine.Debug.LogException(ex);
                    }
                    _onDispose = null;
                }

                internal DisposableTimer(TimerCollectionElements.Base element, Stopwatch timer, Action onDone) 
                {
                    _onDispose = onDone;
                    _element = element;
                    _timer = timer;
                }
            }

            public static Timer Start(string measurementName) => new Timer().Start(measurementName);

            public static DictionaryOfParallelTimers Instance = new();

            [ThreadStatic] public static FrameMeasurement CurrentFrameMeasurement_Optional;

            // A named child row of the measurement running now, timed until disposed; nothing when timing is off.
            public static TimerCollectionElements.TimestampTimer CurrentChild(string label)
            {
                if (!CollectionEnabled) return default;
                var parent = CurrentFrameMeasurement_Optional;
                return parent?.IsEnabled == true ? parent.Child(label).StartTimestamp() : default;
            }

            // A measurement belongs to its caller. Resolve its name only when it first meets a parent;
            // the normal recording path uses the already bound node directly.
            public sealed class ChildMeasurement
            {
                private sealed class Binding
                {
                    public readonly FrameMeasurement Parent, Node;
                    public Binding(FrameMeasurement parent, FrameMeasurement node) { Parent = parent; Node = node; }
                }

                private readonly string _key;
                private volatile Binding _last;
                private List<Binding> _bindings;

                public ChildMeasurement(string key) => _key = key ?? throw new ArgumentNullException(nameof(key));

                public TimerCollectionElements.TimestampTimer Start(FrameMeasurement parent)
                {
                    if (!CollectionEnabled || parent?.IsEnabled != true) return default;
                    var binding = _last;
                    if (binding == null || !ReferenceEquals(parent, binding.Parent)) binding = Bind(parent);
                    return binding.Node.StartTimestamp();
                }

                public TimerCollectionElements.TimestampTimer StartCurrent() => Start(CurrentFrameMeasurement_Optional);

                // For work already timed by its owner, reuse the same parent binding without starting another clock.
                public void Record(FrameMeasurement parent, long ticks)
                {
                    if (!CollectionEnabled || parent?.IsEnabled != true) return;
                    var binding = _last;
                    if (binding == null || !ReferenceEquals(parent, binding.Parent)) binding = Bind(parent);
                    binding.Node.RecordElapsedTicks(ticks);
                }

                private Binding Bind(FrameMeasurement parent)
                {
                    // Only the first registration or a parent switch takes the lock. Scopes retain
                    // their resolved node even if another thread binds the owner to a different parent.
                    lock (this)
                    {
                        if (_last != null && ReferenceEquals(_last.Parent, parent)) return _last;
                        if (_bindings != null)
                            for (int i = 0; i < _bindings.Count; i++)
                                if (ReferenceEquals(_bindings[i].Parent, parent)) return _last = _bindings[i];
                        var binding = new Binding(parent, parent.Child(_key));
                        if (_last != null)
                        {
                            _bindings ??= new() { _last };
                            _bindings.Add(binding);
                        }
                        return _last = binding;
                    }
                }
            }
            private static readonly List<FrameMeasurement> _frameMeasurements = new();
            private static int _measurementFrame = -1;
            // The containing application owns collection policy. Other library clients collect by default.
            public static volatile bool CollectionEnabled = true;

            // Capture-only allocation counter (an all-thread "GC Allocated In Frame" recorder owned by the debug capture).
            // While it is set, stages and timestamp scopes add their main-thread-scoped byte delta to their FrameMeasurement.
            public static bool AllocationCaptureActive;
            public static long AllocationCaptureStartedTimestamp;
            // -1 preserves standalone capture; a nonnegative frame bounds an explicitly coupled window.
            public static int AllocationCaptureFrame = -1;
            public static Unity.Profiling.ProfilerRecorder AllocationRecorder;
            // Set by the capture when GC.GetAllocatedBytesForCurrentThread counts on this platform (it reads zero in the Editor).
            // Then each scope measures only its own thread: the all-thread recorder charged other threads' garbage to whichever
            // long main-thread scope was open (Strong tablet, 2026-10-19).
            public static bool AllocationPerThread;
            public static long ReadAllocatedBytes() => !DeepProfiling || !AllocationCaptureActive ? 0
                : AllocationPerThread ? GC.GetAllocatedBytesForCurrentThread() : AllocationRecorder.CurrentValue;

            // Call once at the beginning of the application frame, before measured work.
            // It only moves each root's frame clock. Nodes finish their own frames lazily (see FrameMeasurement.Touch/Catchup).
            public static void BeginFrame(int frame)
                => BeginFrame(frame, true);

            public static void BeginFrame(int frame, bool enabled)
            {
                bool changed = CollectionEnabled != enabled;
                CollectionEnabled = enabled;
                if (!enabled && !changed || _measurementFrame == frame && !changed)
                    return;
                _measurementFrame = frame;
                for (int i = 0; i < _frameMeasurements.Count; i++)
                    _frameMeasurements[i].BeginFrame(frame, enabled);
                if (!enabled) CurrentFrameMeasurement_Optional = null;
            }

            // Fixed rolling sums shared by frame timers and sampled traffic counters.
            public sealed class SampleWindow
            {
                public readonly long[] Values;
                public long Sum;
                public int Count, Next;

                public SampleWindow(int length)
                {
                    if (length <= 0)
                        throw new ArgumentOutOfRangeException(nameof(length));
                    Values = new long[length];
                }

                public void Add(long value)
                {
                    ReplaceAt(Next, value);
                    Next++;
                    if (Next == Values.Length) Next = 0;
                    if (Count != Values.Length) Count = Math.Min(Count + 1, Values.Length);
                }

                // Aligned windows may use a cursor owned by their common clock.
                public void ReplaceAt(int index, long value)
                {
                    long remaining = Sum - Values[index];
                    Values[index] = value;
                    Sum = remaining + value;
                }

                public void Reset()
                {
                    Array.Clear(Values, 0, Values.Length);
                    Sum = 0;
                    Count = Next = 0;
                }
            }

            // Counts completed elapsed frames, not individual timer calls. Shared by managed
            // measurements and owners that publish an already-aligned native frame sample.
            public sealed class FrameOverruns
            {
                public const int ThresholdMilliseconds = 50;
                private static readonly long ThresholdTicks = Stopwatch.Frequency * ThresholdMilliseconds / 1000;
                public static int PriorityRevision;
                public long Count;
                private int _lastFrame = -1;

                public void RecordFrame(int frame, long ticks)
                {
                    if (frame == _lastFrame) return;
                    _lastFrame = frame;
                    if (ticks <= ThresholdTicks) return;
                    Count++;
                    if (Count == 11) PriorityRevision++;
                }

                public void Reset()
                {
                    if (Count > 10) PriorityRevision++;
                    Count = 0;
                    _lastFrame = -1;
                }
            }

            // The gap row: a node with its own scope publishes the time outside its named children under this name,
            // so time no child accounts for is always visible (quiz, 2026-11-09). "Gap" says it is unmeasured, not work.
            public const string OtherWorkName = "Gap (no timer)";

            public class FrameMeasurement : TimerCollectionElements.ValueBase, IPEGI
            {
                public const int AverageFrameCount = 100;
                public readonly FrameMeasurement Parent_Optional;
                public readonly List<FrameMeasurement> Children = new();
                private readonly Dictionary<string, FrameMeasurement> _childrenByName = new(StringComparer.Ordinal);
                private readonly SampleWindow _history = new(AverageFrameCount);
                private readonly int[] _slots;
                private long _frameTicks;
                // The frame this node is collecting for. Every frame before it is already published.
                private int _frame = -1;
                private bool _hasDirectMeasurement;
                private long _frameMeasurements;
                private FrameMeasurement _otherWork_Optional;
                // One clock per tree: the frame number the application says is running now.
                private sealed class FrameClock { public int Frame = -1; }
                private readonly FrameClock _clock;
                // Frame in which this node last signed in with its parent; the parent keeps the list of children that have numbers to publish.
                private int _touchFrame = int.MinValue;
                private readonly List<FrameMeasurement> _touchedChildren = new();
                private readonly pegi.CollectionInspectorMeta _childrenMeta = new("Measurements", allowDeleting: false, allowReordering: false, showAddButton: false);

                public bool IsEnabled = true;
                // Published values. A read first lets the node publish the zero-work frames it missed since it was last touched,
                // so an idle node shows the same numbers as if it had been visited every frame.
                private float _latestMilliseconds, _averageMilliseconds, _smoothedMilliseconds;
                public float LatestMilliseconds { get { Catchup(); return _latestMilliseconds; } set { Catchup(); _latestMilliseconds = value; } }
                public float AverageMilliseconds { get { Catchup(); return _averageMilliseconds; } set { Catchup(); _averageMilliseconds = value; } }
                public float SmoothedMilliseconds { get { Catchup(); return _smoothedMilliseconds; } set { Catchup(); _smoothedMilliseconds = value; } }
                // Slot assignment and the highest child cost are diagnostics: they are recomputed from the current
                // smoothed costs when read, not every frame.
                private bool _slotsDirty;
                private float _highestSmoothedMilliseconds;
                public float HighestSmoothedMilliseconds
                {
                    get { Catchup(); SelectSlotsIfDirty(); return _highestSmoothedMilliseconds; }
                }
                // Exact previous-frame values for owner diagnostics. No retained frame history here.
                private long _latestCompletedTicks, _latestCompletedSelfTicks, _latestCompletedCalls;
                public long LatestCompletedTicks { get { Catchup(); return _latestCompletedTicks; } set { Catchup(); _latestCompletedTicks = value; } }
                public long LatestCompletedSelfTicks { get { Catchup(); return _latestCompletedSelfTicks; } set { Catchup(); _latestCompletedSelfTicks = value; } }
                public long LatestCompletedCalls { get { Catchup(); return _latestCompletedCalls; } set { Catchup(); _latestCompletedCalls = value; } }
                private readonly FrameOverruns _overruns = new();
                public FrameOverruns Overruns { get { Catchup(); return _overruns; } }
                // Filled only while AllocationCaptureActive; the per-frame counter resets each frame, so a negative delta is skipped.
                public long CapturedAllocatedBytes, CapturedAllocationMaxBytes, CapturedAllocationCalls;
                public long CapturedElapsedTicks, CapturedMaximumTicks, CapturedMaximumStartedTicks, CapturedTimingCalls;
                public void RecordCapturedAllocation(long bytes)
                {
                    if (bytes < 0) return;
                    CapturedAllocatedBytes += bytes;
                    CapturedAllocationCalls++;
                    if (bytes > CapturedAllocationMaxBytes) CapturedAllocationMaxBytes = bytes;
                }
                public void ResetCapturedAllocations()
                {
                    CapturedAllocatedBytes = CapturedAllocationMaxBytes = CapturedAllocationCalls = 0;
                    CapturedElapsedTicks = CapturedMaximumTicks = CapturedMaximumStartedTicks = CapturedTimingCalls = 0;
                    for (int i = 0; i < Children.Count; i++) Children[i].ResetCapturedAllocations();
                }
                public void RecordCapturedTiming(long ticks, long startedTicks)
                {
                    if (ticks < 0) return;
                    CapturedElapsedTicks += ticks;
                    CapturedTimingCalls++;
                    if (CapturedTimingCalls == 1 || ticks > CapturedMaximumTicks)
                    {
                        CapturedMaximumTicks = ticks;
                        CapturedMaximumStartedTicks = startedTicks;
                    }
                }
                private int _latestCompletedFrame = -1;
                public int LatestCompletedFrame { get { Catchup(); return _latestCompletedFrame; } set { Catchup(); _latestCompletedFrame = value; } }
                public int ResetRevision;

#if MAV_DEVICE_DEBUG || UNITY_EDITOR
                // Optional observer of a real timestamp scope. Summed laps have no single interval.
                public event Action<long, long> TimestampScopeClosed;
                internal void ReportTimestampScope(long started, long completed)
                    => TimestampScopeClosed?.Invoke(started, completed);
#endif

                // Optional per-frame count shown beside the time (draws, rebuilt groups): the read that names the cause of a cost.
                private long _frameCount;
                private long _latestCount;
                public long LatestCount { get { Catchup(); return _latestCount; } set { Catchup(); _latestCount = value; } }
                public string CountLabel;

                public bool IsRecordingFrame(int frame) => IsEnabled && CollectionEnabled && _clock.Frame == frame;

                public (long Ticks, long Calls, long Count)? ReadFrameSample(int frame)
                {
                    Catchup();
                    if (frame < 0 || !IsEnabled || !CollectionEnabled) return null;
                    if (frame == _frame) return (_frameTicks, _frameMeasurements, _frameCount);
                    if (frame == _latestCompletedFrame) return (_latestCompletedTicks, _latestCompletedCalls, _latestCount);
                    return null;
                }
                public void RecordCount(long count, string label)
                {
                    if (!IsEnabled) return;
                    Touch();
                    _frameCount += count; CountLabel = label;
                }

                public FrameMeasurement(string name, int slotCount = 10, FrameMeasurement parent = null) : base(name)
                {
                    Parent_Optional = parent;
                    _clock = parent?._clock ?? new FrameClock();
                    _slots = new int[slotCount];
                    for (int i = 0; i < _slots.Length; i++)
                        _slots[i] = -1;
                }

                // Call sites pass literals, and a literal is one string object, so a reference match finds its row
                // without hashing. A name built at run time misses here and takes the dictionary.
                private const int RecentChildCount = 8;
                private readonly string[] _recentNames = new string[RecentChildCount];
                private readonly FrameMeasurement[] _recentChildren = new FrameMeasurement[RecentChildCount];
                private int _recentNext;

                public FrameMeasurement Child(string name)
                {
                    for (int i = 0; i < RecentChildCount; i++)
                        if (ReferenceEquals(_recentNames[i], name) && name != null)
                            return _recentChildren[i];
                    var found = ChildByName(name);
                    _recentNames[_recentNext] = name;
                    _recentChildren[_recentNext] = found;
                    _recentNext = (_recentNext + 1) % RecentChildCount;
                    return found;
                }

                // An attribution row can describe time that another branch already includes.
                public bool IsAttribution { get; private set; }
                public bool IsCountMeasurement { get; private set; }
                public float AverageCount
                {
                    get { Catchup(); return IsCountMeasurement && _history.Count > 0 ? (float)_history.Sum / _history.Count : 0f; }
                }

                public FrameMeasurement Attribution(string name) => ChildByName(name, attribution: true);

                public FrameMeasurement CountChild(string name, string label, bool attribution = false)
                {
                    var child = ChildByName(name, attribution);
                    child.IsCountMeasurement = true;
                    child.CountLabel = label;
                    return child;
                }

                private FrameMeasurement ChildByName(string name, bool attribution = false)
                {
                    if (_childrenByName.TryGetValue(name, out var child))
                        return child;
                    Catchup(); // a new row copies this node's history length, so this node must be current first
                    child = new FrameMeasurement(name, _slots.Length, this)
                    {
                        _frame = _frame, IsEnabled = IsEnabled, IsAttribution = attribution,
                        _history = { Count = _history.Count, Next = _history.Next }
                    };
                    _childrenByName.Add(name, child);
                    Children.Add(child);
                    return child;
                }

                protected override void OnComplete(long ticks, string details, int operationsCount)
                {
                    if (!IsEnabled)
                        return;
                    Touch();
                    _frameTicks += Math.Max(0, ticks);
                    _hasDirectMeasurement = true;
                    _frameMeasurements++;
                }

                protected override long GetTotalFromActiveRuns()
                    => (long)(AverageMilliseconds * Stopwatch.Frequency / 1000d);

                // Moves the tree's frame clock. Nothing is walked unless collection was switched on or off (or the frame went
                // backwards): every node publishes its finished frames itself, the next time it is touched or read.
                public void BeginFrame(int frame, bool enabled)
                {
                    _clock.Frame = frame;
                    if (_frame == frame && IsEnabled == enabled)
                        return;
                    if (_frame >= 0 && IsEnabled == enabled && _frame <= frame)
                        return;
                    CatchupSubtree();
                    SetEnabled(enabled, frame);
                }

                private void SetEnabled(bool enabled, int frame)
                {
                    // Only enable/disable changes (and the first frame) walk the whole tree.
                    if (IsEnabled == enabled && _frame == frame) return;
                    if (IsEnabled != enabled) ResetRevision++;
                    if (!enabled) { _frameTicks = _frameMeasurements = _frameCount = 0; _touchedChildren.Clear(); }
                    IsEnabled = enabled;
                    _frame = frame;
                    _touchFrame = int.MinValue;
                    for (int i = 0; i < Children.Count; i++)
                        Children[i].SetEnabled(enabled, frame);
                }

                // A node with something to publish calls this before it records. It publishes its finished frames,
                // then signs in with its parent for the current frame, so the parent knows which children carry numbers.
                // One int compare when it was already touched this frame.
                private void Touch()
                {
                    int now = _clock.Frame;
                    if (_touchFrame == now) return;
                    Parent_Optional?.Touch();   // the parent publishes first, which also publishes this node's old frame
                    CatchupSelf();              // only zero-work frames are left for this node
                    _touchFrame = now;
                    // The parent publishes its synthetic remainder after computing self time.
                    if (!IsAttribution && Parent_Optional is { } parent && !ReferenceEquals(parent._otherWork_Optional, this))
                        parent._touchedChildren.Add(this);
                }

                // Publishes the frames this node and its parents missed since they were last touched, as zero-work frames.
                // Last frame 10, clock 15: frame 10 publishes what was recorded, 11..14 publish zero. Frame 15 is still running.
                private void Catchup()
                {
                    Parent_Optional?.Catchup();
                    CatchupSelf();
                }

                private void CatchupSelf()
                {
                    int now = _clock.Frame;
                    if (_frame < 0 || _frame >= now) return;
                    if (!IsEnabled) { _frame = now; return; }
                    int previousFrame = _frame;
                    int elapsedFrames = now - previousFrame;
                    int samples = Math.Min(elapsedFrames, AverageFrameCount + 1);
                    for (int i = 0; i < samples; i++)
                        CompleteFrame(i == samples - 1 ? now - 1 : previousFrame + i);
                    if (elapsedFrames > samples)
                    {
                        float decay = (float)Math.Pow(0.99, elapsedFrames - samples);
                        DecaySmoothing(decay);
                        _otherWork_Optional?.DecaySmoothing(decay);
                    }
                }

                // Rare: enabling/disabling collection needs every row current before its flag flips.
                private void CatchupSubtree()
                {
                    CatchupSelf();
                    for (int i = 0; i < Children.Count; i++)
                        Children[i].CatchupSubtree();
                }

                private long CompleteFrame(int completedFrame)
                {
                    // Already published (by its own catch-up or by the parent's): give back that frame's total.
                    if (_frame > completedFrame)
                        return _latestCompletedFrame == completedFrame ? _latestCompletedTicks : 0;

                    if (IsCountMeasurement)
                    {
                        for (int i = 0; i < _touchedChildren.Count; i++)
                        {
                            var child = _touchedChildren[i];
                            child.CompleteFrame(completedFrame);
                            if (child.IsCountMeasurement && child._latestCompletedFrame == completedFrame)
                                _frameCount += child._latestCount;
                        }
                        _touchedChildren.Clear();
                        _history.Add(_frameCount);
                        _latestCount = _frameCount;
                        _frameCount = 0;
                        _latestCompletedFrame = completedFrame;
                        _frame = completedFrame + 1;
                        return 0;
                    }

                    // Only children touched in this frame have ticks; the others published zero and catch up on their own.
                    long childrenTicks = 0;
                    for (int i = 0; i < _touchedChildren.Count; i++)
                        childrenTicks += _touchedChildren[i].CompleteFrame(completedFrame);
                    _touchedChildren.Clear();
                    return PublishFrame(completedFrame, childrenTicks);
                }

                private long PublishFrame(int completedFrame, long childrenTicks)
                {

                    long total = _hasDirectMeasurement ? _frameTicks : childrenTicks;
                    long selfTicks = Math.Max(0, total - childrenTicks);
                    // Inclusive measurements count children once. The remainder is visible,
                    // including overhead between scopes and work without a named timer.
                    if (_hasDirectMeasurement && Children.Count > 0 && _otherWork_Optional == null)
                    {
                        _otherWork_Optional = new FrameMeasurement(OtherWorkName, _slots.Length, this)
                        {
                            _frame = _frame, _history = { Count = _history.Count, Next = _history.Next }
                        };
                        Children.Add(_otherWork_Optional);
                    }
                    if (_otherWork_Optional != null)
                    {
                        _otherWork_Optional._frameTicks = selfTicks;
                        _otherWork_Optional._hasDirectMeasurement = true;
                        // Usually a synthetic leaf; preserve nested consumers if one has been attached explicitly.
                        if (_otherWork_Optional.Children.Count == 0) _otherWork_Optional.PublishFrame(completedFrame, 0);
                        else _otherWork_Optional.CompleteFrame(completedFrame);
                    }

                    _history.Add(total);
                    _latestCompletedTicks = total;
                    _latestCompletedSelfTicks = selfTicks;
                    _latestCompletedCalls = _frameMeasurements;
                    _latestCompletedFrame = completedFrame;
                    _overruns.RecordFrame(completedFrame, total);
                    _latestMilliseconds = total == 0 ? 0 : (float)StopwatchTicksToMilliseconds(total);
                    _averageMilliseconds = _history.Sum == 0 ? 0 : (float)(StopwatchTicksToMilliseconds(_history.Sum) / _history.Count);
                    if (_smoothedMilliseconds != 0 || _latestMilliseconds != 0)
                        _smoothedMilliseconds = Mathf.Lerp(_smoothedMilliseconds, _latestMilliseconds, 0.01f);
                    _frameTicks = 0;
                    _frameMeasurements = 0;
                    _latestCount = _frameCount; _frameCount = 0;
                    _frame = completedFrame + 1;
                    _slotsDirty = true;
                    return total;
                }

                private void DecaySmoothing(float decay)
                {
                    _smoothedMilliseconds *= decay;
                    _slotsDirty = true;
                }

                private void SelectSlotsIfDirty()
                {
                    if (!_slotsDirty)
                        return;
                    _slotsDirty = false;
                    SelectSlots();
                }

                private void SelectSlots()
                {
                    _highestSmoothedMilliseconds = 0;
                    for (int child = 0; child < Children.Count; child++)
                    {
                        float cost = Children[child].SmoothedMilliseconds;
                        _highestSmoothedMilliseconds = Mathf.Max(_highestSmoothedMilliseconds, cost);
                        if (cost <= 0)
                            continue;
                        int weakest = -1;
                        bool assigned = false;
                        for (int slot = 0; slot < _slots.Length; slot++)
                        {
                            int held = _slots[slot];
                            if (held == child) { assigned = true; break; }
                            if (weakest < 0 || (held < 0 && _slots[weakest] >= 0)
                                || (held >= 0 && _slots[weakest] >= 0
                                    && Children[held].SmoothedMilliseconds < Children[_slots[weakest]].SmoothedMilliseconds))
                                weakest = slot;
                        }
                        if (!assigned && weakest >= 0 && (_slots[weakest] < 0
                            || cost > Children[_slots[weakest]].SmoothedMilliseconds))
                            _slots[weakest] = child;
                    }
                }

                public bool TryGetSlot(int index, out FrameMeasurement measurement)
                {
                    Catchup();
                    SelectSlotsIfDirty();
                    if (index < 0 || index >= _slots.Length || _slots[index] < 0)
                    {
                        measurement = null;
                        return false;
                    }
                    measurement = Children[_slots[index]];
                    return true;
                }

                public void Reset()
                {
                    ResetRevision++;
                    _overruns.Reset();
                    _history.Reset();
                    _frameTicks = 0;
                    _frameMeasurements = 0;
                    _frameCount = _latestCount = 0;
                    _latestCompletedTicks = _latestCompletedSelfTicks = _latestCompletedCalls = 0;
                    _latestCompletedFrame = -1;
                    _latestMilliseconds = _averageMilliseconds = _smoothedMilliseconds = _highestSmoothedMilliseconds = 0;
                    // The window restarts here: no zero frames are owed for the time before the reset.
                    if (_frame >= 0) _frame = Math.Max(_frame, _clock.Frame);
                    _touchFrame = int.MinValue;
                    _touchedChildren.Clear();
                    for (int i = 0; i < Children.Count; i++)
                        Children[i].Reset();
                }

                public void ResetOverruns()
                {
                    _overruns.Reset();
                    for (int i = 0; i < Children.Count; i++) Children[i].ResetOverruns();
                }

                public override string ToString() => IsCountMeasurement ? "{0}: {1:0.00} {2}/frame".F(Key, AverageCount, CountLabel)
                    : CountLabel == null ? "{0}: {1:0.00} ms/frame".F(Key, AverageMilliseconds)
                    : "{0}: {1:0.00} ms/frame, {2} {3}".F(Key, AverageMilliseconds, LatestCount, CountLabel);

                public override void InspectInList(ref int edited, int index)
                {
                    if (Icon.Enter.Click())
                        edited = index;
                    ToString().PL().Write();
                }

                // True when the last AverageFrameCount completed frames (this node's whole window) all had zero work.
                // The tree shows only what costs time now, so such rows are not drawn.
                public bool IdleForWindow { get { Catchup(); return _history.Sum == 0; } }
                private readonly List<FrameMeasurement> _shownChildren = new();

                void IPEGI.Inspect()
                {
                    if (!_childrenMeta.IsAnyEntered)
                    {
                        ToString().PL().NL();
                        "Average of {0} completed frames; latest {1:0.00} ms".F(_history.Count, LatestMilliseconds).PL().Write_Hint().NL();
                        // Rebuilt only in the chooser: while a branch is entered the list keeps its indices (CR-47DF-01).
                        _shownChildren.Clear();
                        for (int i = 0; i < Children.Count; i++)
                            if (!Children[i].IdleForWindow) _shownChildren.Add(Children[i]);
                    }
                    _childrenMeta.Edit_List(_shownChildren).NL();
                }
            }

            public class Timer : IDisposable
            {
                protected readonly Stopwatch StopWatch = new();
                protected string _timerStartLabel;
                public float LogTreshold;
                public bool IsFinished;

                public Timer SetLogTreshold(float logTreshold)
                {
                    LogTreshold = logTreshold;
                    return this;
                }

                public Timer Start(string label)
                {
                    _timerStartLabel = label;
                    StopWatch.Restart();
                    return this;
                }

                public string End(string label = null, bool logInEditor = true, bool logInPlayer = false)
                {
                    StopWatch.Stop();
                    IsFinished = true;
                    label ??= _timerStartLabel;

                    _timerStartLabel = null;

                    var text = label + (label.IsNullOrEmpty() ? "" : ": ") + GetElapsedTimeString();

                    if ((Math.Abs(LogTreshold) < float.Epsilon || ((StopWatch.ElapsedTicks / TimeSpan.TicksPerSecond) > LogTreshold)) &&
                        ((Application.isEditor && logInEditor) || (!Application.isEditor && logInPlayer)))
                        UnityEngine.Debug.Log(text);

                    StopWatch.Reset();

                    return text;
                }

                public string GetElapsedTimeString()
                {
                    var text = (!_timerStartLabel.IsNullOrEmpty()) ? (_timerStartLabel + "->") : "";

                    text += QcSharp.TicksToReadableString(StopWatch.ElapsedTicks);

                    return text;
                }

                public override string ToString() => GetElapsedTimeString();

                public virtual void Dispose() => End();
            }
            
            public class ListOfTimers : IPEGI, IPEGI_ListInspect
            {
                private List<TimerCollectionElements.Base> _timings = new();
                private List<TimerCollectionElements.Base> _sortedTimings = new();
                protected readonly Stopwatch StopWatch = new();

                private readonly Gate.Frame _tickRecalculateGate = new();
                private long _totalTicks;

                internal long TotalTicks()
                {
                    if (_tickRecalculateGate.TryConsume())
                    {
                        _totalTicks = 0;
                        foreach (var el in _timings)
                            _totalTicks += el.GetTotalTicksDuration();
                    }

                    return _totalTicks;
                }

                public TimerCollectionElements.SumValue Sum(string name)
                {
                    var val = new TimerCollectionElements.SumValue(name);
                    _timings.Add(val);
                    _sortedTimings = null;
                    
                    return val;
                }

                public TimerCollectionElements.AvgValue Avarage(string name)
                {
                    var val = new TimerCollectionElements.AvgValue(name);
                    _timings.Add(val);
                    _sortedTimings = null;

                    return val;
                }

                public TimerCollectionElements.MaxValue Max(string name)
                {
                    var val = new TimerCollectionElements.MaxValue(name);
                    _timings.Add(val);
                    _sortedTimings = null;

                    return val;
                }

                public TimerCollectionElements.LastValue Last(string name)
                {
                    var val = new TimerCollectionElements.LastValue(name);
                    _timings.Add(val);
                    _sortedTimings = null;

                    return val;
                }

                #region Inspector

                public override string ToString() => "List";

                private readonly pegi.CollectionInspectorMeta collectionMeta = new("Timings");
                private bool _sortByDuration;

                void IPEGI.Inspect()
                {
                    if (_timings.IsNullOrEmpty())
                    {
                        "No timings".PL().Write_Hint();
                        return;
                    }

                    if (collectionMeta.IsAnyEntered == false)
                    {
                        if (_timings.Count > 500)
                            "Maximum Timings Count reached".PL().WriteWarning();

                        pegi.NL();

                        if (_timings.Count > 1)
                            "Sort by duration.".PL().ToggleIcon(ref _sortByDuration);

                        if (_timings.Count > 0)
                            if ("Clear".PL().ClickConfirm(confirmationTag: "clLog"))
                                Clear();

                        pegi.NL();
                    }

                    var percentages = QcMath.NormalizeToPercentage(_timings, el => el.GetTotalTicksDuration());

                    for (int i = 0; i < percentages.Count; i++)
                        _timings[i].Percentage = percentages[i];

                    if (!_sortByDuration)
                        collectionMeta.Edit_List(_timings).NL();
                    else
                    {
                        if (_sortedTimings == null)
                        {
                            _sortedTimings = new List<TimerCollectionElements.Base>(_timings);
                            _sortedTimings.Sort((a, b) => (int)(b.GetTotalTicksDuration() - a.GetTotalTicksDuration()));
                        }

                        collectionMeta.Edit_List(_sortedTimings).NL();
                    }
                }

                public void InspectInList(ref int edited, int index)
                {
                    "{0} [{1}]".F(QcSharp.TicksToReadableString(TotalTicks()), _timings.Count).PL().Write();

                    if (Icon.Enter.Click())
                        edited = index;
                }

                #endregion

                public void Clear()
                {
                    _timings = new List<TimerCollectionElements.Base>();
                    _sortedTimings = null;
                }
            }

            public class DictionaryOfParallelTimers : IPEGI, IPEGI_ListInspect
            {
                private Dictionary<string, TimerCollectionElements.Base> _timings = new();
                private List<TimerCollectionElements.Base> _sortedTimings = new();

                private readonly Gate.Frame _tickRecalculateGate = new();
                private long _totalTicks;

                public FrameMeasurement Frames(string key)
                {
                    if (!TryGetElement(key, out FrameMeasurement measurement))
                    {
                        measurement = new FrameMeasurement(key);
                        _timings[key] = measurement;
                        _sortedTimings = null;
                        if (_measurementFrame >= 0)
                            measurement.BeginFrame(_measurementFrame, CollectionEnabled);
                        else measurement.IsEnabled = CollectionEnabled;
                        _frameMeasurements.Add(measurement);
                    }
                    return measurement;
                }

                internal long TotalTicks()
                {
                    if (_tickRecalculateGate.TryConsume())
                    {
                        _totalTicks = 0;
                        foreach (var el in _timings)
                            _totalTicks += el.Value.GetTotalTicksDuration();
                    }

                    return _totalTicks;
                }

                public TimerCollectionElements.SumValue Sum(string key)
                {
                    if (!TryGetElement(key, out TimerCollectionElements.SumValue val))
                    {
                        val = new TimerCollectionElements.SumValue(key);
                        _timings[key] = val;
                        _sortedTimings = null;
                    }

                    return val;
                }

                public TimerCollectionElements.AvgValue Avg(string key)
                {
                    if (!TryGetElement(key, out TimerCollectionElements.AvgValue val))
                    {
                        val = new TimerCollectionElements.AvgValue(key);
                        _timings[key] = val;
                        _sortedTimings = null;
                    }

                    return val; 
                }

                public TimerCollectionElements.MaxValue Max(string key)
                {
                    if (!TryGetElement(key, out TimerCollectionElements.MaxValue val))
                    {
                        val = new TimerCollectionElements.MaxValue(key);
                        _timings[key] = val;
                        _sortedTimings = null;
                    }

                    return val;
                }

                public TimerCollectionElements.LastValue Last(string key)
                {
                    if (!TryGetElement(key, out TimerCollectionElements.LastValue val))
                    {
                        val = new TimerCollectionElements.LastValue(key);
                        _timings[key] = val;
                        _sortedTimings = null;
                    }

                    return val; 
                }

                public ListOfTimers List(string key) 
                {
                    if (!TryGetElement(key, out TimerCollectionElements.NestedCollection el))
                    {
                        el = new TimerCollectionElements.NestedCollection(key);
                        _timings[key] = el;
                        _sortedTimings = null;
                    }

                    return el.collection;
                }

                public DictionaryOfParallelTimers this[string key]
                {
                    get
                    {
                        if (!TryGetElement(key, out TimerCollectionElements.NestedDictionary el))
                        {
                            el = new TimerCollectionElements.NestedDictionary(key);
                            _timings[key] = el;
                            _sortedTimings = null;
                        }

                        return el.collection;
                    }
                }

                private bool TryGetElement<T>(string key, out T existing) where T : TimerCollectionElements.Base
                {
                    if (_timings.TryGetValue(key, out var el))
                    {
                        existing = el as T;
                        if (existing == null)
                        {
                            UnityEngine.Debug.LogError("Collection already contains timer with Key {0}, but type is {1} not {2}. Returning dummy.".F(key, el.GetType(), typeof(T).ToPegiStringType()));
                            return false;
                        }

                        return true;
                    }

                    existing = null;

                  
                    return false;
                }

                public void Clear()
                {
                    // Frame collectors are held by their owners. Clear their samples while
                    // preserving those references and the frame clock's registered roots.
                    var keys = new List<string>(_timings.Keys);
                    for (int i = 0; i < keys.Count; i++)
                    {
                        var timing = _timings[keys[i]];
                        if (timing is FrameMeasurement frames)
                            frames.Reset();
                        else if (timing is TimerCollectionElements.NestedDictionary nested)
                        {
                            nested.collection.Clear();
                            if (nested.collection._timings.Count == 0)
                                _timings.Remove(keys[i]);
                        }
                        else
                            _timings.Remove(keys[i]);
                    }
                    _sortedTimings = null;
                }

                #region Inspector

                public override string ToString() => "Dictionary";

                private bool _sortByDuration = true;
                private readonly pegi.CollectionInspectorMeta _listMeta = new("Timings", allowDeleting: false, showAddButton: false, showDictionaryKey: false);

                void IPEGI.Inspect()
                {
                    if (_timings.Count == 0)
                    {
                        "No timings".PL().Write_Hint();
                        return;
                    }

                    if (_listMeta.IsAnyEntered == false)
                    {
                        if (_timings.Count > 500)
                            "Maximum Timings Count reached".PL().WriteWarning();

                        pegi.NL();

                        if (_timings.Count > 1)
                            "Sort by duration.".PL().ToggleIcon(ref _sortByDuration);

                        pegi.NL();

                        if (_timings.Count > 0)
                            if (Icon.Clear.ClickConfirm(confirmationTag: "clLog", toolTip: "Clear timings"))
                                Clear();

                        if (_timings.Count > 1) 
                        {
                            "Total: {0} ".F(QcSharp.TicksToReadableString(TotalTicks())).PL().Write();
                        }

                        pegi.NL();


                    }

                    var vals = new List<TimerCollectionElements.Base>(_timings.Values);

                    var percentages = QcMath.NormalizeToPercentage(vals, el => el.GetTotalTicksDuration());

                    for (int i = 0; i < percentages.Count; i++)
                        vals[i].Percentage = percentages[i];

                    if (!_sortByDuration)
                        _listMeta.Edit_Dictionary(_timings).NL();
                    else
                    {
                        if (_sortedTimings == null)
                        {
                            _sortedTimings = new List<TimerCollectionElements.Base>(vals);
                            _sortedTimings.Sort((a, b) => (int)(b.GetTotalTicksDuration() - a.GetTotalTicksDuration()));
                        }

                        _listMeta.Edit_List(_sortedTimings).NL();
                    }
                }

                public void InspectInList(ref int edited, int index)
                {
                    "{0} [{1}]".F(QcSharp.TicksToReadableString(TotalTicks()), _timings.Count).PL().Write();

                    if (Icon.Enter.Click())
                        edited = index;
                }

                #endregion
            }

            public class TimerCollectionElements
            {
                public struct TimestampTimer : IDisposable
                {
                    private ValueBase _element;
                    private readonly long _startedAtTimestamp;
                    private readonly string _details;
                    private readonly int _operationsCount;
                    private readonly FrameMeasurement _previousFrameMeasurement_Optional;
                    private readonly int _measurementRevision;
                    private readonly long _startedAllocatedBytes;
                    private readonly int _captureFrame;

                    public double ElapsedMiliseconds => _element == null ? 0 : QcDebug.StopwatchTicksToMilliseconds(
                        Stopwatch.GetTimestamp() - _startedAtTimestamp);

                    internal TimestampTimer(ValueBase element, string details, int operationsCount)
                    {
                        if (!CollectionEnabled || element is FrameMeasurement disabled && !disabled.IsEnabled)
                        {
                            this = default;
                            return;
                        }
                        _element = element;
                        _details = details;
                        _operationsCount = operationsCount;
                        _previousFrameMeasurement_Optional = CurrentFrameMeasurement_Optional;
                        _measurementRevision = element is FrameMeasurement timed ? timed.ResetRevision : 0;
                        if (element is FrameMeasurement measurement)
                            CurrentFrameMeasurement_Optional = measurement;
                        _startedAllocatedBytes = ReadAllocatedBytes();
                        _captureFrame = AllocationCaptureFrame;
                        _startedAtTimestamp = Stopwatch.GetTimestamp();
                    }

                    public void Dispose()
                    {
                        ValueBase element = _element;
                        if (element == null)
                            return;

                        _element = null;
                        var timed = element as FrameMeasurement;
                        if (timed == null || timed.ResetRevision == _measurementRevision)
                        {
                            long completed;
                            if (AllocationCaptureActive && _startedAtTimestamp >= AllocationCaptureStartedTimestamp
                                && (_captureFrame < 0 || _captureFrame == AllocationCaptureFrame && _captureFrame == Time.frameCount)
                                && timed != null)
                            {
                                timed.RecordCapturedAllocation(ReadAllocatedBytes() - _startedAllocatedBytes);
                                completed = Stopwatch.GetTimestamp();
                                timed.RecordCapturedTiming(completed - _startedAtTimestamp, _startedAtTimestamp);
                            }
                            else completed = Stopwatch.GetTimestamp();
#if MAV_DEVICE_DEBUG || UNITY_EDITOR
                            timed?.ReportTimestampScope(_startedAtTimestamp, completed);
#endif
                            element.RecordElapsedTicks(completed - _startedAtTimestamp, _details, _operationsCount);
                        }
                        if (timed != null && CurrentFrameMeasurement_Optional == element)
                            CurrentFrameMeasurement_Optional = CollectionEnabled ? _previousFrameMeasurement_Optional : null;
                    }
                }

                public abstract class Base
                {
                    internal string details;
                    public int Percentage { get; set; }
                    public abstract long GetTotalTicksDuration();

                    public TimeSpan ElapsedTime => TimeSpan.FromSeconds(GetTotalTicksDuration() / (double)Stopwatch.Frequency);

                }

                public abstract class ValueBase : Base, IPEGI_ListInspect
                {
                    protected long _totalTicksDuration;
                    public string Key;
                    public double OperationsCount = -1;
                    protected int totalRuns;
                    public bool IsFinished;

                    protected List<Stopwatch> activeRuns = new();

                    public sealed override long GetTotalTicksDuration()
                    {
                        for (int i = activeRuns.Count - 1; i >= 0; i--)
                            if (!activeRuns[i].IsRunning)
                                activeRuns.RemoveAt(i);

                        return GetTotalFromActiveRuns();
                    }
                    protected virtual long GetTotalFromActiveRuns() => _totalTicksDuration;

                    public void Measure(Action actionToTime, string details = "") 
                    {
                        DisposableTimer disp = Start(details);

                        try 
                        {
                            actionToTime?.Invoke();
                        } catch (Exception ex) 
                        {
                            details = ex.ToString();
                        }
                        finally 
                        {
                            disp.Dispose();
                        }
                    }

                    public DisposableTimer Start(string details = "", int operationsCount = -1)
                    {
                        Stopwatch stopWatch = new();
                        stopWatch.Start();

                        activeRuns.Add(stopWatch);

                        if (activeRuns.Count > 128) 
                        {
                            UnityEngine.Debug.LogError("You are not disposing of the Stop Watches: {0} : {1} ".F(Key, details));
                        }

                        totalRuns++;

                        return new DisposableTimer(this, stopWatch, ()=>
                        {
                            RecordCompletedElapsedTicks(stopWatch.ElapsedTicks, details, operationsCount);
                            stopWatch.Stop();
                            activeRuns.Remove(stopWatch);
                        });
                    }

                    public TimestampTimer StartTimestamp(string details = "", int operationsCount = -1)
                        => new(this, details, operationsCount);

                    public void RecordElapsedTicks(long elapsedTicks, string details = "", int operationsCount = -1)
                    {
                        if (!CollectionEnabled || this is FrameMeasurement measurement && !measurement.IsEnabled) return;
                        totalRuns++;
                        RecordCompletedElapsedTicks(elapsedTicks, details, operationsCount);
                    }

                    private void RecordCompletedElapsedTicks(long elapsedTicks, string details, int operationsCount)
                    {
                        IsFinished = true;

                        try
                        {
                            OnComplete(elapsedTicks, details, operationsCount);
                        }
                        catch (Exception ex)
                        {
                            UnityEngine.Debug.LogException(ex);
                        }
                    }

                    protected abstract void OnComplete(long ticks, string details, int operationsCount);

                    #region Inspector
                    public virtual void InspectInList(ref int edited, int index)
                    {
                        if (activeRuns.Count > 0) 
                        {
                            Icon.Wait.Draw();
                        }

                        ToString().PL().Write();
                    }

                    public override string ToString()
                    {
                        string keyParameter;

                        if (OperationsCount > 0 && _totalTicksDuration > 0)
                        {
                            var perSecond = Math.Round(OperationsCount / ElapsedTime.TotalSeconds);
                            keyParameter = "{0} / sec".F(perSecond.ToReadableString());
                        } else 
                        {
                            keyParameter = QcSharp.TicksToReadableString(GetTotalTicksDuration());
                        }

                        var val = "{0}%: {1}{2}{3} - {4}".F(
                            Percentage,
                            QcSharp.AddSpacesToSentence(Key),
                            activeRuns.Count > 0 ? "[{0} ({1})]".F(activeRuns.Count, totalRuns) : "",
                            details.IsNullOrEmpty() ? "" : " ({0}) ".F(details),
                            keyParameter
                            );

                        return val;
                    }

                    #endregion

                    protected ValueBase (string key) 
                    {
                        Key = key;
                    }
                }

                public class SumValue : ValueBase
                {
                    protected override long GetTotalFromActiveRuns()
                    {
                        var tmp = _totalTicksDuration;

                        foreach (var el in activeRuns)
                            tmp += el.ElapsedTicks;

                        return tmp;
                    }

                    protected override void OnComplete(long elapsed, string details, int operationsCount)
                    {
                        _totalTicksDuration += elapsed;
                        base.details = details;
                        OperationsCount += operationsCount;
                    }

                    public override string ToString() => "Sum " + base.ToString(); 

                    public SumValue( string key) : base(key) { }
                }

                public class LastValue : ValueBase
                {
                    protected override long GetTotalFromActiveRuns()
                    {
                        var tmp = _totalTicksDuration;

                        foreach (var el in activeRuns)
                            tmp = Math.Max(tmp, el.ElapsedTicks);

                        return tmp;
                    }

                    protected override void OnComplete(long elapsed, string details, int operationsCount)
                    {
                        _totalTicksDuration = elapsed;
                        base.details = details;
                        OperationsCount = operationsCount;
                    }


                    public override string ToString() => "Val " + base.ToString(); // {0} {1}".F(QcSharp.AddSpacesToSentence(Key), _details.IsNullOrEmpty() ? "" : " ({0}) ".F(_details));

                    public LastValue(string key) : base(key) { }
                }

                public class AvgValue : ValueBase
                {
                    private long total;
                    private int count;
                    private double totalOperations;

                    protected override long GetTotalFromActiveRuns()
                    {
                        var tmp = total;

                        foreach (var el in activeRuns)
                            tmp += el.ElapsedTicks;

                        int runs = count + activeRuns.Count;
                        return runs > 0 ? tmp / runs : 0;
                    }

                    protected override void OnComplete(long elapsed, string details, int operationsCount)
                    {
                        totalOperations += operationsCount;
                        total += elapsed;
                        count++;
                        _totalTicksDuration = total / count;
                        OperationsCount = Math.Floor(totalOperations / count);
                        base.details = details;
                    }

                    public override string ToString() => "Avg " + base.ToString(); // {0} {1}".F(QcSharp.AddSpacesToSentence(Key), _details.IsNullOrEmpty() ? "" : " ({0}) ".F(_details));

                    public AvgValue(string key) : base(key) { }
                }

                public class MaxValue : ValueBase
                {

                    protected override long GetTotalFromActiveRuns()
                    {
                        var tmp = _totalTicksDuration;

                        foreach (var el in activeRuns)
                            tmp = Math.Max(tmp, el.ElapsedTicks);

                        return tmp;
                    }

                    protected override void OnComplete(long elapsed, string details, int operationsCount)
                    {
                        if (elapsed > _totalTicksDuration)
                        {
                            _totalTicksDuration = elapsed;
                            base.details = details;
                            OperationsCount = operationsCount;
                        }
                    }

                    public override string ToString() => "Max " + base.ToString();

                    public MaxValue(string key) : base(key) { }
                }

                public class NestedCollection : Base, IPEGI_ListInspect, IPEGI
                {
                    public string Name;

                    public ListOfTimers collection = new();

                    public override long GetTotalTicksDuration() => collection.TotalTicks();

                    public NestedCollection(string name)
                    {
                        Name = name;
                    }

                    #region Inspector
                    public void InspectInList(ref int edited, int index)
                    {
                        if (QcSharp.AddSpacesToSentence(Name).PL().ClickLabel())
                            edited = index;

                        "{0} %".F(Percentage).PL(65).Write();

                        collection.InspectInList(ref edited, index);
                    }

                    public override string ToString() => Name + " " + collection.GetNameForInspector();

                    void IPEGI.Inspect()
                    {
                        collection.Nested_Inspect();
                    }
                    #endregion
                }

                public class NestedDictionary : Base, IPEGI_ListInspect, IPEGI
                {
                    public string Name;

                    public DictionaryOfParallelTimers collection = new();

                    public override long GetTotalTicksDuration() => collection.TotalTicks();

                    public NestedDictionary(string name)
                    {
                        Name = name;
                    }

                    #region Inspector
                    public void InspectInList(ref int edited, int index)
                    {
                        if (QcSharp.AddSpacesToSentence(Name).PL().ClickLabel())
                            edited = index;

                        "{0} %".F(Percentage).PL(65).Write();

                        collection.InspectInList(ref edited, index);
                    }

                    public override string ToString() => Name + " " + collection.GetNameForInspector();

                    void IPEGI.Inspect()
                    {
                        collection.Nested_Inspect();
                    }
                    #endregion
                }
            }

        }
    }
}
