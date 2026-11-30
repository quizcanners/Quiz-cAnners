using QuizCanners.Inspect;
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace QuizCanners.Utils
{
    public  static partial class QcDebug 
    {
        public static readonly PlayerPrefValue.Bool PerformanceLoggingEnabled = new("PerformanceLoggingEnabled", defaultValue: true);
        public const double SlowTimingThresholdMs = 100;

        // Deep profiling (allocation deltas, Unity profiler markers, native and GPU timer queries) exists only where someone
        // can read it. A const, so release builds drop every `if (DeepProfiling)` body at compile time.
        // Release keeps the flat enum-stage timing that the operator's performance screens read.
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION || MAV_DEVICE_DEBUG
        public const bool DeepProfiling = true;
#else
        public const bool DeepProfiling = false;
#endif

        public static double StopwatchTicksToMilliseconds(long elapsedTicks)
            => elapsedTicks * 1000d / Stopwatch.Frequency;

        public static void LogMeasuredTime(string message, double elapsedMilliseconds)
        {
            Debug.LogFormat(
                elapsedMilliseconds > SlowTimingThresholdMs ? LogType.Warning : LogType.Log,
                LogOption.NoStacktrace,
                context: null,
                "{0}",
                message);
        }

        public class EnumeratedUpdateLoopTracker<T> : IPEGI where T : struct, Enum
        {
            private T _currentStage;
            private bool _stageActive;
            private TimeProfiler.FrameMeasurement _activeTimer;
            private TimeProfiler.FrameMeasurement _previousTimer_Optional;
            private TimeProfiler.FrameMeasurement _lastMeasurements_Optional;
            private long _stageStartedTimestamp;
            private long _stageStartedAllocatedBytes;
            private int _measurementRevision;
            private int _activeStageVersion;
            private long _heavyWorkSequenceAtStageStart;
            private int _longUpdateReportVersionAtStageStart;
            private T _lastLongUpdateStage;
            private double _lastLongUpdateMilliseconds;
            private int _longUpdateCount;
#if UNITY_EDITOR
            private long _contextStartedTimestamp;
            private int _contextReportVersionAtStart;
            private T _contextSlowestStage;
            private double _contextSlowestMilliseconds;
#endif
            // Stage tables indexed by the enum's integer value: a stage change reads arrays, never a dictionary or a string.
            // Null when the enum is not a small non-negative int, which falls back to the named lookups.
            private readonly string[] _stageNames;
            private TimeProfiler.FrameMeasurement[] _nodeByStage;
            private Dictionary<T, string> _namedFallback;
            private TimeProfiler.FrameMeasurement _nodeParent;
            private TimeProfiler.FrameMeasurement _resolvedFrom, _resolvedParent;
            private QcDebug.TimeProfiler.DictionaryOfParallelTimers _standaloneTimer;
            private TimeProfiler.FrameMeasurement _standaloneRoot;
            private static readonly bool IntBacked = Unity.Collections.LowLevel.Unsafe.UnsafeUtility.SizeOf<T>() == sizeof(int);
            private const int MaxIndexedStages = 256;

            private static int IndexOf(T stage) => IntBacked
                ? Unity.Collections.LowLevel.Unsafe.UnsafeUtility.As<T, int>(ref stage) : -1;

            private readonly string _key;
            public QcDebug.TimeProfiler.DictionaryOfParallelTimers Timer; // => 

            public bool Enabled;
            public double LongUpdateThresholdMs = 100;

#if ENABLE_PROFILER
            // Opt-in Unity Profiler sample per stage, named "<key>.<Stage>", so a native capture
            // attributes the owner's stages under its update marker. Stages close
            // before the next one opens and at context end, so samples always nest.
            private readonly Unity.Profiling.ProfilerMarker[] _stageMarkers_Optional;
            private Unity.Profiling.ProfilerMarker _openMarker;
            private bool _markerOpen;
#endif

            public EnumeratedUpdateLoopTracker(string key, bool enabled, bool profilerMarkers = false)
            {
                _key = key;
                Enabled = enabled;
                var values = (T[])Enum.GetValues(typeof(T));
                int highest = -1;
                if (IntBacked)
                    foreach (T stage in values)
                    {
                        int index = IndexOf(stage);
                        if (index < 0 || index >= MaxIndexedStages) { highest = -1; break; }
                        if (index > highest) highest = index;
                    }
                if (highest >= 0)
                {
                    _stageNames = new string[highest + 1];
                    _nodeByStage = new TimeProfiler.FrameMeasurement[highest + 1];
#if ENABLE_PROFILER
                    if (DeepProfiling && profilerMarkers) _stageMarkers_Optional = new Unity.Profiling.ProfilerMarker[highest + 1];
#endif
                    foreach (T stage in values)
                    {
                        int index = IndexOf(stage);
                        _stageNames[index] = HeavyWork.HumanizeIdentifier(stage.ToString());
#if ENABLE_PROFILER
                        if (_stageMarkers_Optional != null) _stageMarkers_Optional[index] = new Unity.Profiling.ProfilerMarker(key + "." + stage);
#endif
                    }
                }
                else
                {
                    _namedFallback = new();
                    foreach (T stage in values)
                        _namedFallback[stage] = HeavyWork.HumanizeIdentifier(stage.ToString());
                }
            }

            public double ElapsedMiliseconds => !_stageActive
                ? 0
                : StopwatchTicksToMilliseconds(Stopwatch.GetTimestamp() - _stageStartedTimestamp);

            public void End()
            {
                if (!_stageActive) return;
                CompleteActiveStage(Stopwatch.GetTimestamp());
            }

            private void End(int stageVersion)
            {
                if (_stageActive && _activeStageVersion == stageVersion)
                    End();
            }

            public ContextScope StartContext()
            {
                if (!Enabled || !TimeProfiler.CollectionEnabled) return default;
#if UNITY_EDITOR
                _contextStartedTimestamp = Stopwatch.GetTimestamp();
                _contextReportVersionAtStart = HeavyWork.LongUpdateReportVersion;
                _contextSlowestMilliseconds = 0;
#endif
                return new ContextScope(this);
            }

            // A context over the slow threshold with no stage over it has no named cause; the Editor
            // log names the slowest stage. A separate line keeps the enclosing report's text unchanged.
            private void EndContext()
            {
                End();
#if UNITY_EDITOR
                if (_contextSlowestMilliseconds <= 0 || !PerformanceLoggingEnabled.GetValue() || !Debug.unityLogger.logEnabled)
                    return;

                double total = StopwatchTicksToMilliseconds(Stopwatch.GetTimestamp() - _contextStartedTimestamp);
                if (total > SlowTimingThresholdMs && HeavyWork.LongUpdateReportVersion == _contextReportVersionAtStart)
                    Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}: slowest stage {1} took {2:0}ms of {3:0}ms.",
                        HeavyWork.HumanizeIdentifier(_key), HeavyWork.HumanizeIdentifier(_contextSlowestStage.ToString()), _contextSlowestMilliseconds, total);
#endif
            }

            public StageScope MeasureStage(T stage)
            {
                if (!Enabled || !TimeProfiler.CollectionEnabled)
                {
                    End();
                    return default;
                }

                // One clock read closes the previous stage and opens this one, so stages tile the context with no gap.
                long now = Stopwatch.GetTimestamp();
                CompleteActiveStage(now);
                _currentStage = stage;
                var enclosing = TimeProfiler.CurrentFrameMeasurement_Optional;
                _previousTimer_Optional = enclosing;
                if (enclosing == null)
                {
                    Timer ??= TimeProfiler.Instance[_key];
                    if (_standaloneTimer != Timer)
                    {
                        _standaloneTimer = Timer;
                        _standaloneRoot = Timer.Frames("Per frame");
                    }
                    _lastMeasurements_Optional = _standaloneRoot;
                }
                else if (string.Equals(enclosing.Key, _key, StringComparison.Ordinal))
                    _lastMeasurements_Optional = enclosing;
                else
                {
                    // The same enclosing row repeats every stage; its named child is looked up once.
                    if (_resolvedFrom != enclosing) { _resolvedParent = enclosing.Child(_key); _resolvedFrom = enclosing; }
                    _lastMeasurements_Optional = _resolvedParent;
                }

                int index = IndexOf(stage);
                if (_nodeByStage != null && (uint)index < (uint)_nodeByStage.Length)
                {
                    if (_nodeParent != _lastMeasurements_Optional)
                    {
                        System.Array.Clear(_nodeByStage, 0, _nodeByStage.Length);
                        _nodeParent = _lastMeasurements_Optional;
                    }
                    _activeTimer = _nodeByStage[index] ??= _lastMeasurements_Optional.Child(_stageNames[index] ?? stage.ToString());
                }
                else
                    _activeTimer = _lastMeasurements_Optional.Child(
                        _namedFallback != null && _namedFallback.TryGetValue(stage, out var name) ? name : stage.ToString());
                _measurementRevision = _activeTimer.ResetRevision;
                TimeProfiler.CurrentFrameMeasurement_Optional = _activeTimer;

                _heavyWorkSequenceAtStageStart = HeavyWork.CaptureSequence;
                _longUpdateReportVersionAtStageStart = HeavyWork.LongUpdateReportVersion;
                _stageActive = true;
#if ENABLE_PROFILER
                if (DeepProfiling && _stageMarkers_Optional != null && (uint)index < (uint)_stageMarkers_Optional.Length)
                {
                    _openMarker = _stageMarkers_Optional[index];
                    _openMarker.Begin();
                    _markerOpen = true;
                }
#endif
                if (DeepProfiling) _stageStartedAllocatedBytes = TimeProfiler.ReadAllocatedBytes();
                _stageStartedTimestamp = now;
                _activeStageVersion++;
                return new StageScope(this, _activeStageVersion);
            }

            private void CompleteActiveStage(long completedAtTimestamp)
            {
                if (!_stageActive)
                    return;
#if ENABLE_PROFILER
                if (_markerOpen)
                {
                    _openMarker.End();
                    _markerOpen = false;
                }
#endif

                long elapsedTicks = completedAtTimestamp - _stageStartedTimestamp;
                double elapsedMilliseconds = StopwatchTicksToMilliseconds(elapsedTicks);

                bool record = TimeProfiler.CollectionEnabled && _activeTimer?.ResetRevision == _measurementRevision;
                if (record) _activeTimer.RecordElapsedTicks(elapsedTicks);
                if (DeepProfiling && record && TimeProfiler.AllocationCaptureActive)
                    _activeTimer.RecordCapturedAllocation(TimeProfiler.ReadAllocatedBytes() - _stageStartedAllocatedBytes);
                if (TimeProfiler.CurrentFrameMeasurement_Optional == _activeTimer)
                    TimeProfiler.CurrentFrameMeasurement_Optional = TimeProfiler.CollectionEnabled ? _previousTimer_Optional : null;
                _previousTimer_Optional = null;
                _activeTimer = null;
                _stageActive = false;
                if (!record) return;

#if UNITY_EDITOR
                if (elapsedMilliseconds > _contextSlowestMilliseconds)
                {
                    _contextSlowestMilliseconds = elapsedMilliseconds;
                    _contextSlowestStage = _currentStage;
                }
#endif

                if (elapsedMilliseconds > LongUpdateThresholdMs
                    && HeavyWork.LongUpdateReportVersion == _longUpdateReportVersionAtStageStart)
                {
                    _lastLongUpdateStage = _currentStage;
                    _lastLongUpdateMilliseconds = elapsedMilliseconds;
                    _longUpdateCount++;

                    // Keep short overruns in diagnostics without printing or suppressing
                    // a genuinely slow enclosing scope.
                    if (elapsedMilliseconds <= SlowTimingThresholdMs)
                        return;

#if UNITY_EDITOR
                    if (PerformanceLoggingEnabled.GetValue() && Debug.unityLogger.logEnabled)
                        HeavyWork.LogLongUpdate(
                            context: "{0} — {1}".F(HeavyWork.HumanizeIdentifier(_key), HeavyWork.HumanizeIdentifier(_currentStage.ToString())),
                            elapsedMilliseconds: elapsedMilliseconds,
                            sequenceAtStart: _heavyWorkSequenceAtStageStart);
                    else
#endif
                        HeavyWork.RecordLongUpdate(_heavyWorkSequenceAtStageStart);
                }
            }

            public readonly struct ContextScope : IDisposable
            {
                private readonly EnumeratedUpdateLoopTracker<T> _tracker;

                internal ContextScope(EnumeratedUpdateLoopTracker<T> tracker) => _tracker = tracker;

                public void Dispose() => _tracker?.EndContext();
            }

            public readonly struct StageScope : IDisposable
            {
                private readonly EnumeratedUpdateLoopTracker<T> _tracker;
                private readonly int _stageVersion;

                internal StageScope(EnumeratedUpdateLoopTracker<T> tracker, int stageVersion)
                {
                    _tracker = tracker;
                    _stageVersion = stageVersion;
                }

                public void Dispose() => _tracker?.End(_stageVersion);
            }

            public override string ToString() => _key;

            public void Inspect()
            {
                "Enabled".PL().ToggleIcon(ref Enabled).NL();

                if (_longUpdateCount > 0)
                    "Latest slow stage: {0}, {1:0.#} ms ({2} observed)".F(
                        _lastLongUpdateStage, _lastLongUpdateMilliseconds, _longUpdateCount).PL().NL();

                Timer ??= QcDebug.TimeProfiler.Instance[_key];
                (_lastMeasurements_Optional ?? Timer.Frames("Per frame")).Nested_Inspect().NL();
            }
        }

        public static class HeavyWork
        {
            [ThreadStatic] private static long _sequence;
            [ThreadStatic] private static long _lastAttributedSequence;
            [ThreadStatic] private static int _longUpdateReportVersion;
            [ThreadStatic] private static Type _lastOperationEnumType;
            [ThreadStatic] private static int _lastOperationEnumValue;
            [ThreadStatic] private static Type _activeDetailEnumType;
            [ThreadStatic] private static int _activeDetailEnumValue;
            [ThreadStatic] private static Type _lastDetailEnumType;
            [ThreadStatic] private static int _lastDetailEnumValue;

            public static long CaptureSequence => _sequence;
            public static int LongUpdateReportVersion => _longUpdateReportVersion;

            // Retain only the latest enum identity, without boxing or formatting on
            // recording. Detailed operation history belongs to an explicit capture.
            public static void Record()
            {
                _sequence++;
                _lastOperationEnumType = null;
                RecordDetail();
            }

            public static void Record(Type operationEnumType, int operationEnumValue)
            {
                _sequence++;
                _lastOperationEnumType = operationEnumType;
                _lastOperationEnumValue = operationEnumValue;
                RecordDetail();
            }

            private static void RecordDetail()
            {
                _lastDetailEnumType = _activeDetailEnumType;
                _lastDetailEnumValue = _activeDetailEnumValue;
            }

            // Attach typed owner context to the latest marker, not an operation history.
            // A struct scope restores nested context even on early returns or exceptions.
            public static DetailScope WithDetail(Type detailEnumType, int detailEnumValue)
                => new(detailEnumType, detailEnumValue);

            public readonly struct DetailScope : IDisposable
            {
                private readonly Type _previousType;
                private readonly int _previousValue;

                internal DetailScope(Type enumType, int enumValue)
                {
                    _previousType = _activeDetailEnumType;
                    _previousValue = _activeDetailEnumValue;
                    _activeDetailEnumType = enumType;
                    _activeDetailEnumValue = enumValue;
                }

                public void Dispose()
                {
                    _activeDetailEnumType = _previousType;
                    _activeDetailEnumValue = _previousValue;
                }
            }

            public static void Record(string author, string action, string context) => Record();

            public static bool HasUnattributedHeavyWorkSince(long sequenceAtStart)
                => _sequence > sequenceAtStart && _sequence > _lastAttributedSequence;

            public static void RecordLongUpdate(long sequenceAtStart)
            {
                _longUpdateReportVersion++;
                if (_sequence > sequenceAtStart)
                    _lastAttributedSequence = _sequence;
            }

            // Automatic callers format reports only in the Editor. Player stage
            // completion retains scalar records; explicit reporting remains available.
            public static string FormatLongUpdate(string context, double elapsedMilliseconds, long sequenceAtStart)
            {
                long operations = Math.Max(0, _sequence - sequenceAtStart);
                RecordLongUpdate(sequenceAtStart);
                string elapsed = QcSharp.TicksToReadableString((long)(elapsedMilliseconds * TimeSpan.TicksPerMillisecond));
                if (operations == 0)
                    return $"{context} took {elapsed}.";

                string detail = _lastDetailEnumType == null ? string.Empty
                    : $" [{_lastDetailEnumType.Name}.{Enum.GetName(_lastDetailEnumType, _lastDetailEnumValue)}]";
                string operation = _lastOperationEnumType == null ? null
                    : Enum.GetName(_lastOperationEnumType, _lastOperationEnumValue);
                if (operations == 1 && operation != null)
                    return $"{context} took {elapsed}; recorded heavy operation: {operation}{detail}.";

                string last = operation == null
                    ? (detail.Length == 0 ? string.Empty : $"; last operation context:{detail}")
                    : $"; last recorded heavy operation: {operation}{detail}";
                return $"{context} took {elapsed} during {operations} recorded heavy operations{last}.";
            }

            public static void LogLongUpdate(string context, double elapsedMilliseconds, long sequenceAtStart)
            {
                if (elapsedMilliseconds <= SlowTimingThresholdMs || !PerformanceLoggingEnabled.GetValue())
                    return;

                LogMeasuredTime(
                    FormatLongUpdate(context, elapsedMilliseconds, sequenceAtStart),
                    elapsedMilliseconds);
            }

            public static string HumanizeIdentifier(string identifier)
            {
                if (identifier.IsNullOrEmpty())
                    return "Unnamed update";

                StringBuilder result = new(identifier.Length + 8);
                for (int index = 0; index < identifier.Length; index++)
                {
                    char current = identifier[index];
                    if (current == '_')
                    {
                        if (result.Length > 0 && result[^1] != ' ')
                            result.Append(' ');
                        continue;
                    }

                    if (index > 0 && char.IsUpper(current))
                    {
                        char previous = identifier[index - 1];
                        bool previousIsLower = char.IsLower(previous) || char.IsDigit(previous);
                        bool nextIsLower = index + 1 < identifier.Length && char.IsLower(identifier[index + 1]);
                        if (previous != '_' && (previousIsLower || (char.IsUpper(previous) && nextIsLower)))
                            result.Append(' ');
                    }

                    result.Append(current);
                }

                result[0] = char.ToUpperInvariant(result[0]);
                return result.ToString();
            }

        }

        public static class PerformanceTurnTable 
        {
            private static float longestWaitLastFrame = 0;
            private static float longestWaitThisFrame = 0;
            internal static bool _permissionGrantedThisFrame;
            private static readonly Gate.Frame _newFrameGate = new();

            public static bool TryGetMyTurn(Gate.TimeGeneric<float> ticket, float minDelay = 0.01f) 
            {


               if (!ticket.TryConsume_IfElapsedOrFirst(minDelay)) //delta < minDelay)
                    return false;

                if (_newFrameGate.TryConsume()) 
                    ResetFrame();
            
                if (!_permissionGrantedThisFrame) 
                {
                    if (ticket.TryConsume_IfElapsedOrFirst(longestWaitLastFrame))
                    {
                        _permissionGrantedThisFrame = true;
                        return true;
                    }
                } else if (ticket.TryConsume_IfElapsedOrFirst(longestWaitLastFrame * 3))
                {
                    return true;
                }

                float delay = (float)ticket.Peek_OrFirstStart();

                longestWaitThisFrame = Mathf.Max(longestWaitThisFrame, delay);

                return false;

                static void ResetFrame()
                {
                    _permissionGrantedThisFrame = false;
                    longestWaitLastFrame = longestWaitThisFrame;
                    longestWaitThisFrame = 0;
                }

            }

            public class CollectionIndexToken 
            {
                private readonly Gate.Frame _frameGate = new();
                int max_Index;
                int max_Count_Previous;
                int next_Index;

                private bool loopInProgress;

                public bool TryGetMyTurn(int index, Gate.TimeBase sinceLastLoopGate, float delay)
                {
                    if (index < max_Index && _frameGate.TryConsume())    
                        OnNextLoop();

                    max_Index = Mathf.Max(max_Index, index);

                    return loopInProgress && index == next_Index;

                    void OnNextLoop()
                    {
                        max_Count_Previous = max_Index + 1;
                        max_Index = 0;

                        next_Index++;

                        if (!loopInProgress || next_Index >= max_Count_Previous)
                        {
                            TryRestartLoop();

                            void TryRestartLoop()
                            {
                                loopInProgress = sinceLastLoopGate.TryConsume_IfElapsedOrFirst(delay);
                                if (loopInProgress)
                                    next_Index = 0;
                            }

                            return;
                        }
                  
                        loopInProgress = true;
                        sinceLastLoopGate.Start();
                    }
                }

                public bool TryGetMyTurn(int index) 
                {
                    if (index < max_Index && _frameGate.TryConsume())
                        OnNextFrame();

                    max_Index = Mathf.Max(max_Index, index);

                    return index == next_Index;

                    void OnNextFrame()
                    {
                        max_Count_Previous = max_Index + 1;
                        max_Index = 0;
                        if (max_Count_Previous > 0)
                            next_Index = (next_Index + 1) % max_Count_Previous;
                        else
                            next_Index = 0;
                    }
                }
            }

            public class Token 
            {
                private readonly float _delay;
                private readonly Gate.UnityTimeUnScaled _checkVisibilityDelta;
                private readonly string _name;
                private readonly bool _gotName;
                private int permissionGrantedFrame = -1;

                public void Reset() => _checkVisibilityDelta.ValueIsDefined = false;

                public void OnFrameResourcesNotUsed() 
                {
                    if (permissionGrantedFrame == Time.frameCount)
                        _permissionGrantedThisFrame = false;
                }

                public bool TryGetTurn(float delay)
                {
                    if (!TryGetMyTurn(_checkVisibilityDelta, delay))
                        return false;

                    permissionGrantedFrame = Time.frameCount;

                    if (_gotName)
                    {
                        _lastGrantedToken = this;
                        _grantedTokenCount++;
                    }

                    return true;
                }

                public bool Update(bool needsFrameResources) 
                {
                    if (!TryGetTurn())
                        return false;

                    if (!needsFrameResources)
                        OnFrameResourcesNotUsed();

                    return needsFrameResources;
                }

                public bool TryGetTurn(bool shouldBlockOthersPermission) 
                {
                    if (!TryGetTurn())
                        return false;

                    if (!shouldBlockOthersPermission)
                        OnFrameResourcesNotUsed();

                    return true;
                }

                public bool TryGetTurn() 
                {
                    if (!TryGetMyTurn(_checkVisibilityDelta, _delay))
                        return false;

                    permissionGrantedFrame = Time.frameCount;

                    if (_gotName) 
                    {
                        _lastGrantedToken = this;
                        _grantedTokenCount++;
                    }

                    return true;
                }

                public Token(float delay) 
                {
                    _delay = delay;
                    _checkVisibilityDelta = new();
                }

                public Token(string name, float delay)
                {
                    _name = name;
                    _delay = delay;
                    _checkVisibilityDelta = new();
                    _gotName = true;
                }

                private static Token _lastGrantedToken;
                private static long _grantedTokenCount;

                public static void InspectTokenStack() 
                {
                    "Named token grants: {0}".F(_grantedTokenCount).PL().NL();
                    if (_lastGrantedToken != null)
                        "Latest token: {0}".F(_lastGrantedToken._name).PL().NL();
                    "Previous frame's longest wait: {0:0.###} s".F(longestWaitLastFrame).PL().NL();
                }

         
            }
        }
    }
}
