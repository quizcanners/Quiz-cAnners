using QuizCanners.Inspect;
using System;
using UnityEngine;

namespace QuizCanners.Utils
{
    public static class Gate
    {
        public abstract class GateBase 
        {
            public virtual bool ValueIsDefined { get; set; }

            public bool IsUndefined => !ValueIsDefined;
        }

        public abstract class GenericBase<T> : GateBase
        {
            protected T previousValue;

            public T CurrentValue => _valueIsDefined ? previousValue : default;

            private bool _valueIsDefined;
            public override bool ValueIsDefined 
            { 
                get => _valueIsDefined; 
                set
                {
                    _valueIsDefined = value;
                    if (!value)
                        previousValue = default;
                } 
            }

            public override string ToString() => ValueIsDefined ? previousValue.ToString() : "UNDEFINED {0}".F(typeof(T));

            protected void SetValue(T val) 
            {
                previousValue = val;
                ValueIsDefined = true;
            }

            protected abstract bool IsSameAsPrevious(T newValue);

            public bool IsDefinedAs(T value) => ValueIsDefined && IsSameAsPrevious(value);

            public bool IsDirty(T comparedTo) => !IsDefinedAs(comparedTo); //ValueIsDefined && IsSameAsPrevious(comparedTo));

            public virtual bool TryChange(T value)
            {
                if (!ValueIsDefined)
                {
                    SetValue(value);
                    return true;
                }

                if (IsSameAsPrevious(value))
                    return false;

                previousValue = value;

                return true;
            }

            public virtual bool TryChange(T value, out bool wasInitialized)
            {
                wasInitialized = ValueIsDefined;
                return TryChange(value);
            }
        }

        public class GenericValue<T> : GenericBase<T>
        {
            // Classified once per closed generic type. Enums and value types with a typed Equals(T) compare
            // through the default comparer, which takes both values by value; the object overload boxes the argument.
            private static readonly bool UsesTypedComparer = HasTypedEquality();

            // A double3 or double4x4 with a NaN component never counts as unchanged: the typed Equals treats NaN
            // as unequal, the same as the object path did.
            private static bool HasTypedEquality()
            {
                var type = typeof(T);

                if (!type.IsValueType)
                    return false;

                if (type.IsEnum)
                    return true;

                var underlying = Nullable.GetUnderlyingType(type);

                if (underlying == null)
                    return default(T) is IEquatable<T>;

                // A nullable enum stays on the object path: its default comparer boxes as well.
                foreach (var implemented in underlying.GetInterfaces())
                {
                    if (implemented.IsGenericType
                        && implemented.GetGenericTypeDefinition() == typeof(IEquatable<>)
                        && implemented.GetGenericArguments()[0] == underlying)
                        return true;
                }

                return false;
            }

            protected override bool IsSameAsPrevious(T newValue) 
            {
                if (UsesTypedComparer)
                    return System.Collections.Generic.EqualityComparer<T>.Default.Equals(newValue, previousValue);
                // Preserve the existing Equals/null contract for shared-library callers,
                // including Unity objects with custom equality semantics.
                if (newValue == null)
                    return previousValue == null;
                return newValue.Equals(previousValue);
            }
        }

        // A nullable enum on GenericValue takes the object path and allocates three times per check (measured on the Mac
        // Editor, GATE-VALUE-EQUALITY-ALLOC-IL2CPP). This closed generic compares presence, then the enum through its own
        // comparer: no boxing, and no runtime generic construction for IL2CPP.
        public class NullableEnum<TEnum> : GenericBase<TEnum?> where TEnum : struct, Enum
        {
            protected override bool IsSameAsPrevious(TEnum? newValue) =>
                newValue.HasValue == previousValue.HasValue
                && (!newValue.HasValue || System.Collections.Generic.EqualityComparer<TEnum>.Default.Equals(newValue.GetValueOrDefault(), previousValue.GetValueOrDefault()));
        }

        // A state enum that starts undefined: the first TryChange always answers true, whatever the value, so the first
        // frame applies its state instead of matching an uninitialized default (quiz, 2026-11-12: "Gate.Enum helps avoid the
        // 'Non initialized' state."). Compared through the enum's own comparer: no boxing.
        public class Enum<TEnum> : GenericBase<TEnum> where TEnum : struct, System.Enum
        {
            protected override bool IsSameAsPrevious(TEnum newValue) =>
                System.Collections.Generic.EqualityComparer<TEnum>.Default.Equals(newValue, previousValue);
        }

        public class OncePerFrameUpdate<T>
        {
            private readonly Gate.Frame _check = new();
            private T _cached;
            public T Value
            {
                get => _cached;
                set
                {
                    _cached = value;
                    _check.TryConsume();
                }
            }

            public bool TryEnter() => _check.TryConsume();
        }

        public class Frame : GateBase
        {
            private int _startFrame;
            private readonly SystemTime _editorGateTime = new();
            private int _editorFrames;

            public bool DoneThisFrame
            {
                get
                {
                    if (!ValueIsDefined)
                        return false;

                    return _startFrame == CurrentFrame;
                }
            }

            public void Start()
            {
                ValueIsDefined = true;
                _startFrame = CurrentFrame;
            }

            // TRUE / CHECK / CHECK
            public bool TryConsume_IfElapsedOrFirst(int frames)
            {
                if (!ValueIsDefined)
                {
                    Start();
                    return true;
                }

                if ((CurrentFrame - _startFrame) < frames)
                    return false;

                Start();
                return true;
            }

            // FALSE / CHECK / CHECK
            public bool TryConsume_RestartIfFirst(float frames)
            {
                if (!ValueIsDefined)
                {
                    Start();
                    return false;
                }

                if ((CurrentFrame - _startFrame) < frames)
                    return false;

                Start();
                return true;
            }

            public bool TryPeekElapsed(out int frames)
            {
                if (!ValueIsDefined)
                {
                    frames = 0;
                    return false;
                }
                frames = CurrentFrame - _startFrame;
                return true;
            }

            public int Consume()
            {
                var passed = (CurrentFrame - _startFrame);
                Start();
                return passed;
            }

            public bool TryConsume()
            {
                if (DoneThisFrame)
                    return false;

                Start();
                return true;
            }

            public bool IsFramesPassed_SinceStart(int frameCount)
            {
                if (!ValueIsDefined)
                    return false;

                return (CurrentFrame - _startFrame) >= frameCount;
            }

            public bool IsFramesPassed_OrNotStarted(int frameCount)
            {
                if (!ValueIsDefined)
                    return true;

                return (CurrentFrame - _startFrame) >= frameCount;
            }

            public bool IsStartedWithin(int frameCount)
            {
                if (!ValueIsDefined)
                    return false;

                return (CurrentFrame - _startFrame) < frameCount;
            }

            private int CurrentFrame
            {
                get
                {
#if UNITY_EDITOR
                    if (Application.isPlaying)
                        return Time.frameCount;

                    if (_editorGateTime.TryConsume_IfElapsedOrFirst(0.01f))
                        _editorFrames++;
                        
                    return Time.frameCount + _editorFrames;
#else
                    return Time.frameCount;
#endif
                }
            }

            public Frame() { }
        }

        public abstract class TimeBase : GateBase, IPEGI
        {
            public abstract void Start();

            // TRUE / CHECK / CHECK
            public bool TryConsume_IfElapsedOrFirst(float secondsPassed)
            {
                if (!ValueIsDefined)
                {
                    Start();
                    return true;
                }

                if (ElapsedSeconds_Internal() < secondsPassed)
                    return false;

                Start();
                return true;
            }

            // FALSE / CHECK / CHECK
            public bool TryConsume_RestartIfFirst(float secondsPassed)
            {
                if (!ValueIsDefined)
                {
                    Start();
                    return false;
                }

                if (ElapsedSeconds_Internal() < secondsPassed)
                    return false;

                Start();
                return true;
            }

            public bool IsStartedWithin(float secondsPassed)
            {
                if (!ValueIsDefined)
                    return false;

                return ElapsedSeconds_Internal() < secondsPassed;
            }

            public bool IsPassed_OrNeverStarted(float secondsPassed)
            {
                if (!ValueIsDefined)
                    return true;

                return ElapsedSeconds_Internal() >= secondsPassed;
            }

            public bool IsPassed_SinceStart(float secondsPassed)
            {
                if (!ValueIsDefined)
                    return false;

                return ElapsedSeconds_Internal() >= secondsPassed;
            }

            // Start if Unstarted?
            // Return true if unstarted?
            // Start if returning true?
            // True if time passed?

            public float ElapsedSeconds
            {
                get
                {
                    if (!ValueIsDefined)
                        return 0;

                    return ElapsedSeconds_Internal();
                }
            }

            public bool TryPeekElapsed(out float time)
            {
                if (!ValueIsDefined)
                {
                    time = default;
                    return false;
                }
                time = ElapsedSeconds_Internal();
                return true;
            }

            // 0 / DELTA / 2 x DELTA

            public float Peek_OrFirstStart()
            {
                if (!ValueIsDefined)
                {
                    Start();
                    return 0;
                }

                return ElapsedSeconds_Internal();
            }

            // 0 / DELTA / DELTA
            public float Consume()
            {
                if (!ValueIsDefined)
                {
                    Start();
                    return 0;
                }

                var delta = ElapsedSeconds_Internal();
                Start();

                return delta;
            }

            // FALSE / EXT_START / INV_CHECK / 2xINV_CHECK

  

            protected abstract float ElapsedSeconds_Internal();

            #region Inspector

            public override string ToString() => TryPeekElapsed(out var elapsed) ?  "{0} ago".F(QcSharp.SecondsToReadableString(elapsed)) : "NOT STARTED";

            void IPEGI.Inspect()
            {
                ToString().PL().NL();
            }

            #endregion

            public TimeBase()
            {

            }
        }

        public abstract class TimeGeneric<T> : TimeBase
        {
            protected T _lastTime;
           
            protected abstract T GetCurrent { get; }

            public override void Start()
            {
                ValueIsDefined = true;
                _lastTime = GetCurrent;
            }

            public TimeGeneric() : base() { }
        }

        public class SystemTime : TimeGeneric<DateTime>
        {
            protected override DateTime GetCurrent => DateTime.UtcNow;
            protected override float ElapsedSeconds_Internal() => (float)((GetCurrent - _lastTime).TotalSeconds);

            public bool TryStartAt(DateTime receivedUtc)
            {
                if (ValueIsDefined && receivedUtc < _lastTime) return false;
                ValueIsDefined = true;
                _lastTime = receivedUtc;
                return true;
            }
        }

        public class UnityTimeScaled : TimeGeneric<float>, IPEGI
        {
            protected override float GetCurrent => Time.time;
            protected override float ElapsedSeconds_Internal() => (GetCurrent - _lastTime);

        }

        public class UnityTimeUnScaled : TimeGeneric<float>, IPEGI
        {
            protected override float GetCurrent => Time.unscaledTime;
            protected override float ElapsedSeconds_Internal() => (GetCurrent - _lastTime);

            public bool IsStartedWithin(float secondsPassed, float frameTime)
                => ValueIsDefined && frameTime - _lastTime < secondsPassed;

            // Keeps whichever start is more recent, e.g. when merging two records of the same source.
            public void TakeLatestStart(UnityTimeUnScaled other)
            {
                if (other == null || !other.ValueIsDefined || (ValueIsDefined && _lastTime >= other._lastTime))
                    return;
                ValueIsDefined = true;
                _lastTime = other._lastTime;
            }

            public UnityTimeUnScaled() : base() { }
        }

        public class UnityTimeSinceStartup : TimeGeneric<float>, IPEGI
        {
            protected override float GetCurrent => (float)QcUnity.TimeSinceStartup();
            protected override float ElapsedSeconds_Internal() => (GetCurrent - _lastTime);

        }

      

        public class Bool : GenericBase<bool>
        {
            protected override bool IsSameAsPrevious(bool newValue) => newValue == previousValue;

            public Bool() { }

            public Bool (bool initialValue) 
            {
                SetValue(initialValue);
            }
        }

        public class Integer : GenericBase<int>
        {
            protected override bool IsSameAsPrevious(int newValue) => newValue == previousValue;

            public Integer() {}
            public Integer(int initialValue)
            {
                SetValue(initialValue);
            }

            public override string ToString() => ValueIsDefined ? previousValue.ToString() : "NOT INIT";
        }

        public class UnsignedInteger : GenericBase<uint>
        {
            protected override bool IsSameAsPrevious(uint newValue) => newValue == previousValue;

            public UnsignedInteger() { }
            public UnsignedInteger(uint initialValue)
            {
                SetValue(initialValue);
            }

            public override string ToString() => ValueIsDefined ? previousValue.ToString() : "NOT INIT";
        }

        public class Double : GenericBase<double>
        {
            protected override bool IsSameAsPrevious(double newValue) => Math.Abs(newValue - previousValue) <= double.Epsilon * 10;

            protected virtual bool DifferentFromPrevious(double newValue, double changeTreshold) => Math.Abs(newValue - previousValue) >= changeTreshold;

            public virtual bool IsDirty(double newValue, double changeTreshold) => (!ValueIsDefined) || DifferentFromPrevious(newValue, changeTreshold); // (Math.Abs(newValue - previousValue) >= changeTreshold);

            public bool TryChange(double value, double changeTreshold)
            {
                if (!ValueIsDefined)
                {
                    SetValue(value);
                    return true;
                }

                if (DifferentFromPrevious(value, changeTreshold: changeTreshold)) //Math.Abs(value - previousValue) >= changeTreshold)
                {
                    previousValue = value;
                    return true;
                }

                return false;
            }

            public bool TryChange(double value, double changeTreshold, out bool wasInitialized)
            {
                wasInitialized = ValueIsDefined;
                return TryChange(value, changeTreshold);
            }

            // Changes only when the shift exceeds `relative` of the larger magnitude: sized so a text built by
            // ToReadableString (3 significant digits) shows the same. Equal values, including 0 to 0, never change.
            public bool TryChangeRelative(double value, double relative = 0.001)
            {
                if (!ValueIsDefined)
                {
                    SetValue(value);
                    return true;
                }

                if (Math.Abs(value - previousValue) > relative * Math.Max(Math.Abs(value), Math.Abs(previousValue)))
                {
                    previousValue = value;
                    return true;
                }

                return false;
            }

            public Double()
            {

            }
            public Double(double initialValue)
            {
                SetValue(initialValue);
            }
        }

        public class Float : GenericBase<float>
        {
            protected override bool IsSameAsPrevious(float newValue) => Math.Abs(newValue - previousValue) <= float.Epsilon * 10;

            public bool TryChange(float value, float changeTreshold)
            {
                if (!ValueIsDefined)
                {
                    SetValue(value);
                    return true;
                }

                if (Math.Abs(value - previousValue) >= changeTreshold)
                {
                    previousValue = value;
                    return true;
                }

                return false;
            }

            public bool TryChange(float value, float changeTreshold, out bool wasInitialized)
            {
                wasInitialized = ValueIsDefined;
                return TryChange(value, changeTreshold);
            }

            // Changes only when the shift exceeds `relative` of the larger magnitude: sized so a text built by
            // ToReadableString (3 significant digits) shows the same. Equal values, including 0 to 0, never change.
            public bool TryChangeRelative(float value, float relative = 0.001f)
            {
                if (!ValueIsDefined)
                {
                    SetValue(value);
                    return true;
                }

                if (Math.Abs(value - previousValue) > relative * Math.Max(Math.Abs(value), Math.Abs(previousValue)))
                {
                    previousValue = value;
                    return true;
                }

                return false;
            }

            public Float()
            {

            }
            public Float(float initialValue)
            {
                SetValue(initialValue);
            }
        }

        public class String : GenericBase<string>
        {
            protected override bool IsSameAsPrevious(string newValue)
            {
                var newIsNull = newValue.IsNullOrEmpty();
                var oldIsNull = previousValue.IsNullOrEmpty();

                if (newIsNull && oldIsNull) // Both are null - same
                    return true;

                if (newIsNull || oldIsNull) // One is null - different
                    return false;

                return newValue.Equals(previousValue);
            }
            public String()
            {

            }

            public String(string initialValue)
            {
                SetValue(initialValue);
            }
        }


        public class ColorValue : GenericBase<Color>
        {
            protected override bool IsSameAsPrevious(Color newValue) => newValue.Equals(previousValue);

            public bool TryChange32(Color32 value) => TryChange(value);

            public bool TryChange(Color32 value, out bool wasInitialized)
            {
                wasInitialized = ValueIsDefined;
                return TryChange(value);
            }

            public ColorValue() { }
            public ColorValue(Color32 initialValue)
            {
                SetValue(initialValue);
            }
            public ColorValue(Color initialValue)
            {
                SetValue(initialValue);
            }

            public override string ToString() => ValueIsDefined ? previousValue.ToString() : "NOT INIT";
        }

        public class Vector2Value : GenericBase<Vector2>
        {
            protected override bool IsSameAsPrevious(Vector2 newValue) => newValue == previousValue;

            public bool TryChange(Vector2 value, double changeTreshold)
            {
                if (!ValueIsDefined)
                {
                    SetValue(value);
                    return true;
                }

                var thresholdSqr = changeTreshold * changeTreshold;
                if ((value - previousValue).sqrMagnitude > thresholdSqr)
                {
                    previousValue = value;
                    return true;
                }

                return false;
            }

            public bool TryChange(Vector2 value, double changeTreshold, out bool wasInitialized)
            {
                wasInitialized = ValueIsDefined;
                return TryChange(value, changeTreshold);
            }

            public Vector2Value()
            {

            }
            public Vector2Value(Vector2 initialValue)
            {
                SetValue(initialValue);
            }
        }

        public class Vector3 : GenericBase<UnityEngine.Vector3>
        {
            protected override bool IsSameAsPrevious(UnityEngine.Vector3 newValue) => newValue == previousValue;

            public bool TryChange(UnityEngine.Vector3 value, double changeTreshold)
            {
                if (!ValueIsDefined)
                {
                    SetValue(value);
                    return true;
                }

                var thresholdSqr = changeTreshold * changeTreshold;
                if ((value - previousValue).sqrMagnitude > thresholdSqr)
                {
                    previousValue = value;
                    return true;
                }

                return false;
            }

            public bool TryChange(UnityEngine.Vector3 value, double changeTreshold, out bool wasInitialized)
            {
                wasInitialized = ValueIsDefined;
                return TryChange(value, changeTreshold);
            }

            public Vector3()
            {

            }
            public Vector3(UnityEngine.Vector3 initialValue)
            {
                SetValue(initialValue);
            }
        }

        public class Vector3Value : Vector3
        {
            public Vector3Value() { }
            public Vector3Value(UnityEngine.Vector3 initialValue) : base(initialValue) { }
        }

        public class Vector4Value : GenericBase<Vector4>, IPEGI
        {
            protected override bool IsSameAsPrevious(Vector4 newValue) => newValue == previousValue;

            public bool TryChange(Vector4 value, double changeTreshold)
            {
                if (!ValueIsDefined)
                {
                    SetValue(value);
                    return true;
                }

                if (Vector4.Distance(value, previousValue) > changeTreshold)
                {
                    previousValue = value;
                    return true;
                }

                return false;
            }

            public bool TryChange(Vector4 value, double changeTreshold, out bool wasInitialized)
            {
                wasInitialized = ValueIsDefined;
                return TryChange(value, changeTreshold);
            }

            void IPEGI.Inspect()
            {
                "Previous: {0}".F(previousValue).PL().Write();
            }

            public Vector4Value()
            {

            }
            public Vector4Value(Vector4 initialValue)
            {
                SetValue(initialValue);
            }
        }

        public class QuaternionValue : GenericBase<Quaternion>
        {
            protected override bool IsSameAsPrevious(Quaternion newValue) => newValue == previousValue;

            public bool TryChange(Quaternion value, double changeTreshold)
            {
                if (!ValueIsDefined)
                {
                    SetValue(value);
                    return true;
                }

                if (Quaternion.Angle(value, previousValue) > changeTreshold)
                {
                    previousValue = value;
                    return true;
                }

                return false;
            }

            public bool TryChange(Quaternion value, double changeTreshold, out bool wasInitialized)
            {
                wasInitialized = ValueIsDefined;
                return TryChange(value, changeTreshold);
            }

            public QuaternionValue()
            {

            }
            public QuaternionValue(Quaternion initialValue)
            {
                SetValue(initialValue);
            }
        }

        public class ScreenSizeValue
        {
            private int _width;
            private int _height;

            private bool _isSet;

            private static readonly QcDebug.PerformanceTurnTable.Token _performanceToken = new("Screen Size", delay: 0.1f);

            public bool IsDirty => !_isSet || Screen.width != _width || Screen.height != _height;

            private void Change() 
            {
                _width = Screen.width;
                _height = Screen.height;
                _isSet = true;
            }

            public bool TryChange_Now() 
            {
                if (!IsDirty)
                    return false;

                Change();
                return true;
            }

            public void Clear() => _isSet = false;

            public bool TryChange_Performant() 
            {
                if (!IsDirty)
                    return false;

                if (_isSet && !_performanceToken.TryGetTurn())
                    return false;

                Change();

                return true;
            }
        }

        // Several kinds of pending work in one owner (quiz, 2026-10-29: "a generic utility, you put a flag enum there...
        // each process clears its flag if all is done"). Set a flag when its input changed, clear it when that work is
        // done, return early when none is set. ToString names the pending work, so the Inspector and device reports can
        // say which work is on instead of "busy". TEnum is a [Flags] enum with one bit per kind of work.
        public class Flags<TEnum> : IPEGI where TEnum : unmanaged, Enum
        {
            private int _bits;
            private int _lastCleared;

            // Any() answers: how many checks found nothing (the "ran with no change" count) and how many found work.
            public int IdleChecks { get; private set; }
            public int BusyChecks { get; private set; }

            private static int Bit(TEnum work) => Unity.Collections.LowLevel.Unsafe.UnsafeUtility.EnumToInt(work);

            public bool this[TEnum work]
            {
                get => (_bits & Bit(work)) != 0;
                set
                {
                    int bit = Bit(work);
                    if (value) _bits |= bit;
                    else _bits &= ~bit;
                }
            }

            public bool IsEmpty => _bits == 0;

            public bool Any()
            {
                bool any = _bits != 0;
                if (any) BusyChecks++;
                else IdleChecks++;
                return any;
            }

            // Consumes the gate every call: two gates fed through this never short-circuit each other.
            public bool Set<T>(TEnum work, GenericBase<T> gate, T value)
            {
                bool changed = gate.TryChange(value);
                if (changed) _bits |= Bit(work);
                return changed;
            }

            public bool Set(TEnum work, bool condition)
            {
                if (condition) _bits |= Bit(work);
                return condition;
            }

            public bool TryClear(TEnum work)
            {
                int bit = Bit(work);
                bool was = (_bits & bit) != 0;
                if (was) _lastCleared = bit;
                _bits &= ~bit;
                return was;
            }

            public void Clear()
            {
                if (_bits != 0) _lastCleared = _bits;
                _bits = 0;
            }

            public TEnum Pending => (TEnum)Enum.ToObject(typeof(TEnum), _bits);

            // The work most recently cleared: what the last run did.
            public TEnum LastCleared => (TEnum)Enum.ToObject(typeof(TEnum), _lastCleared);

            public override string ToString() => _bits == 0 ? "idle" : Pending.ToString();

            void IPEGI.Inspect()
            {
                "Pending: {0}".F(ToString()).PL().Write().NL();
                if (_lastCleared != 0)
                    "Last done: {0}".F(LastCleared).PL().Write().NL();
                "Checks: {0} idle, {1} with work".F(IdleChecks, BusyChecks).PL().Write().NL();
            }
        }

        public class DirtyVersion 
        {
            private int _clearedVersion = 0;
            public int Version { get; private set; } = 0;

            public bool TryClear() 
            {
                if (IsDirty) 
                {
                    IsDirty = false;
                    return true;
                }

                return false;
            }

            public bool TryClear(int versionDifference)
            {
                if ((Version - _clearedVersion) >= versionDifference)
                {
                    IsDirty = false;
                    return true;
                }

                return false;
            }

            public bool IsDirty
            {
                get =>  Version != _clearedVersion;
                set
                {
                    if (value)
                        Version++;
                    else
                        _clearedVersion = Version;
                }
            }
        }
    }
}
