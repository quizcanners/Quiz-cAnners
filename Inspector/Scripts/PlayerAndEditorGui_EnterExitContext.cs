using System;
using System.Collections.Generic;
using QuizCanners.Migration;
using QuizCanners.Utils;
using UnityEngine;

namespace QuizCanners.Inspect
{
    public static partial class pegi
    {
        // A page host can keep only the current Back/title row without changing navigation or readouts.
        public readonly struct CurrentPageHeaderScope : IDisposable
        {
            private readonly bool _previous;
            private static bool s_active;
            public CurrentPageHeaderScope(bool enabled)
            {
                _previous = s_active;
                s_active = enabled;
            }
            public void Dispose() => s_active = _previous;
            internal static bool IsActive => s_active;
            // Page content can follow the same Layout decision as its Back/title row.
            public static bool IsAncestorPage => Context.HideAncestorHeader;
        }

        public class EnterExitContext : ICfgCustom, IPEGI
        {
            internal static bool TryGetCurrent(out EnterExitContext cnt) => s_contexts.TryGetLast(out cnt);
            internal static List<EnterExitContext> s_contexts = new();
            [NonSerialized] internal int _currentIndex = -1;
            [HideInInspector] [SerializeField] private int _currentlyEntered = -1;
            [HideInInspector] [SerializeField] private string _enteredKey;
            [NonSerialized] private string _currentKey;
            [NonSerialized] private bool _enteredKeySeen, _enteredKeyAmbiguous;
            private Dictionary<string, int> _keyIndices;
            [NonSerialized] internal bool contextUsed;
            private sealed class ChildContext
            {
                internal EnterExitContext context;
                internal int index, visited;
                internal string key;
            }
            [NonSerialized] private List<ChildContext> _childContexts;
            [NonSerialized] private int _childVisit;
            [NonSerialized] internal bool ancestorHeaderInLayout;
            [NonSerialized] private int _scrollEntryRevision;
            private readonly PlayerPrefValue.Int _playerPref = null;
            private readonly PlayerPrefValue.String _keyPlayerPref;
            private readonly LogicWrappers.Request checkPlayerPrefs = new();
            private bool insideUsinglock;

            internal static void Clear()
            {
                if (s_contexts.Count > 0)
                {
                    Debug.LogError("Some Contexts were not cleared: " + s_contexts.Count);
                    s_contexts.Clear();
                }
            }

            private void CheckUsingBlock(string function) 
            {
                if (!insideUsinglock)
                {
                    QcLog.ChillLogger.LogErrorOnce("Calling {0} outside of the Context Using() block".F(function), key: "CtxBlck"+ function);
                }
            }

            private int GetCurrentlyEnteredInternal() 
            {
                if (Readout.Active)
                {
                    if (Readout.EnterAll)
                        return _currentIndex;
                    int level = s_contexts.IndexOf(this);
                    return Readout.EnteredFor(level < 0 ? s_contexts.Count : level);
                }
                if (checkPlayerPrefs.TryUseRequest())
                {
                    _currentlyEntered = _playerPref.GetValue();
                    _enteredKey = _keyPlayerPref.GetValue();
                }
                return !string.IsNullOrEmpty(_enteredKey) && _currentlyEntered < 0 ? -2 : _currentlyEntered;
            }

            public string EnteredKey => _enteredKey;

            // Stable keys are authored identities. Labels, numeric indices and paths are not accepted as keys.
            public static bool IsStableKey(string key)
            {
                if (string.IsNullOrEmpty(key) || key.Length > 96) return false;
                foreach (char c in key)
                    if (!(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '_' && c != '-') return false;
                return true;
            }

            public bool TryEnterKey(string key)
            {
                if (Readout.Active || !IsStableKey(key)) return false;
                ScrollState.Current?.CaptureNavigationScroll();
                _scrollEntryRevision++;
                _enteredKey = key;
                _currentlyEntered = -1;
                checkPlayerPrefs.TryUseRequest();
                OnChanged();
                return true;
            }

            internal void BindKey(string key)
            {
                if (Readout.Active) return;
                _currentKey = IsStableKey(key) ? key : null;
                if (_currentKey == null) return;
                _keyIndices ??= new Dictionary<string, int>(StringComparer.Ordinal);
                if (_keyIndices.TryGetValue(_currentKey, out int previous) && previous != _currentIndex)
                {
                    if (_enteredKey == _currentKey) _enteredKeyAmbiguous = true;
                    return;
                }
                _keyIndices[_currentKey] = _currentIndex;
                if (string.IsNullOrEmpty(_enteredKey))
                {
                    if (_currentlyEntered != _currentIndex) return;
                    _enteredKey = _currentKey;
                    OnChanged();
                }
                if (_enteredKey != _currentKey) return;
                _enteredKeySeen = true;
                if (_currentlyEntered == _currentIndex) return;
                _currentlyEntered = _currentIndex;
                OnChanged();
            }

            public void ExitAll()
            {
                CurrentlyEntered = -1;
            }

            internal int CurrentlyEntered
            {
                get
                {
                    CheckUsingBlock(nameof(CurrentlyEntered));
                    return GetCurrentlyEnteredInternal();
                }
                set
                {
                    if (Readout.Active)
                        return;
                    if (_currentlyEntered != value)
                    {
                        ScrollState.Current?.CaptureNavigationScroll();
                        _scrollEntryRevision++;
                    }
                    _currentlyEntered = value;
                    _enteredKey = value < 0 ? null : _currentKey;
                    if (value >= 0 && !string.IsNullOrEmpty(_currentKey)) _enteredKeySeen = true;
                    checkPlayerPrefs.TryUseRequest();
                    OnChanged();
                }
            }

            public EnterExitContext(string playerPrefId = null)
            {
                if (!playerPrefId.IsNullOrEmpty())
                {
                    _playerPref = new PlayerPrefValue.Int("pegi/EntExit/" + playerPrefId, defaultValue: -1);
                    _keyPlayerPref = new PlayerPrefValue.String("pegi/EntExitKey/" + playerPrefId, "");
                    checkPlayerPrefs.CreateRequest();
                }
            }

            internal void OnChanged()
            {
                if (Readout.Active) return;
                _playerPref?.SetValue(_currentlyEntered);
                _keyPlayerPref?.SetValue(_enteredKey ?? "");
            }

            internal void Increment() { _currentIndex++; _currentKey = null; }
            
            internal bool CanSkipCurrent => Readout.Active || string.IsNullOrEmpty(_enteredKey)
                ? IsAnyEntered && GetCurrentlyEnteredInternal() != _currentIndex
                : _enteredKeyAmbiguous || !string.Equals(_enteredKey, _currentKey, StringComparison.Ordinal);

            public StateToken IsAnyEntered => new(GetCurrentlyEnteredInternal() != -1);

            public StateToken IsPreviousEntered
            {
                get
                {
                    CheckUsingBlock(nameof(IsPreviousEntered));
                    return new StateToken(!CanSkipCurrent && _currentIndex == CurrentlyEntered);
                }
                set => CurrentlyEntered = value ? _currentIndex : -1;

            }

            public bool IndentHandled;

            internal void ObserveHeaderLayout(EventType phase)
            {
                // Hiding controls must stay identical across Layout and its input/Repaint events.
                if (phase == EventType.Layout) ancestorHeaderInLayout = HasEnteredChild;
            }

            internal bool HasEnteredChild
            {
                get
                {
                    if (_childContexts == null || !IsAnyEntered) return false;
                    foreach (var child in _childContexts)
                    {
                        bool matches = !string.IsNullOrEmpty(_enteredKey)
                            ? string.Equals(child.key, _enteredKey, StringComparison.Ordinal)
                            : string.IsNullOrEmpty(child.key) && child.index == _currentlyEntered;
                        if (matches && child.context.IsAnyEntered) return true;
                    }
                    return false;
                }
            }

            private void VisitChild(EnterExitContext child)
            {
                if (_currentIndex != _currentlyEntered || _currentlyEntered < 0) return;
                RememberChild(child, _currentIndex, _enteredKey);
            }

            internal void RememberPlannedChild(EnterExitContext child, string key) => RememberChild(child, -1, key);

            private void RememberChild(EnterExitContext child, int index, string key)
            {
                _childContexts ??= new List<ChildContext>();
                foreach (var entry in _childContexts)
                {
                    if (entry.context != child || entry.key != key || (key == null && entry.index != index)) continue;
                    entry.index = index;
                    entry.visited = _childVisit;
                    return;
                }
                _childContexts.Add(new ChildContext { context = child, index = index, key = key, visited = _childVisit });
            }

            public IDisposable StartContext()
            {
                if (Readout.Active)
                {
                    int previousIndex = _currentIndex;
                    bool previousLock = insideUsinglock;
                    bool previousUsed = contextUsed;
                    _currentIndex = -1;
                    contextUsed = false;
                    s_contexts.Add(this);
                    insideUsinglock = true;
                    return QcSharp.DisposableAction(() =>
                    {
                        s_contexts.RemoveAt(s_contexts.Count - 1);
                        _currentIndex = previousIndex;
                        contextUsed = previousUsed;
                        insideUsinglock = previousLock;
                    });
                }
                _currentIndex = -1;
                _currentKey = null;
                _enteredKeySeen = _enteredKeyAmbiguous = false;
                _keyIndices?.Clear();
                _childVisit++;
                var guiEvent = Event.current;
                if (guiEvent != null) ObserveHeaderLayout(guiEvent.type);
                if (s_contexts.TryGetLast(out var parent))
                    parent.VisitChild(this);
                var scroll = ScrollState.Current;
                int scrollSlot = scroll?.RecordEntered(this, GetCurrentlyEnteredInternal(), _scrollEntryRevision) ?? -1;
                // Only an actual GUI event owns indentation. Publish the navigation scope after
                // layout setup, so a failed GUI scope cannot change the depth of later readouts.
                IDisposable indent = guiEvent != null && s_contexts.Count > 0
                    ? pegi.Indent(width: currentMode == PegiPaintingMode.GameViewGUI ? 5 : 1)
                    : null;
                s_contexts.Add(this);
                insideUsinglock = true;
                IndentHandled = false;

                return QcSharp.DisposableAction(() =>
                {
                    IndentHandled = true;
                    s_contexts.Remove(this);
                    try
                    {
                        indent?.Dispose();
                        if (!string.IsNullOrEmpty(_enteredKey) && (!_enteredKeySeen || _enteredKeyAmbiguous))
                            CurrentlyEntered = -1;
                        else if (CurrentlyEntered > _currentIndex)
                        {
                            Debug.LogWarning("Entered is outside the range, exiting");
                            CurrentlyEntered = -1;
                        }
                        if (_childContexts != null)
                            for (int i = _childContexts.Count - 1; i >= 0; i--)
                                if (_childContexts[i].visited != _childVisit) _childContexts.RemoveAt(i);
                        scroll?.UpdateEntered(scrollSlot, GetCurrentlyEnteredInternal(), _scrollEntryRevision);
                    }
                    finally { insideUsinglock = false; }
                });
            }

            #region Inspector
            void IPEGI.Inspect()
            {
                "Currently Entered".PL().Edit(ref _currentlyEntered).NL();
                "Current Index".PL().Edit(ref _currentIndex).NL();
            }
            #endregion

            #region Save & Load

            public CfgEncoder Encode() => new CfgEncoder().Add_IfNotNegative("i", GetCurrentlyEnteredInternal())
                .Add_IfNotEmpty("key", _enteredKey);

            public void DecodeTag(string key, CfgData data)
            {
                switch (key)
                {
                    case "i": if (!Readout.Active) _currentlyEntered = data.ToInt(); break;
                    case "key": if (!Readout.Active) _enteredKey = IsStableKey(data.ToString()) ? data.ToString() : null; break;
                }
            }

            public void DecodeInternal(CfgData data)
            {
                if (Readout.Active) return;
                CurrentlyEntered = -1;
                this.DecodeTagsFrom(data);
                OnChanged();
            }

            #endregion
        }

        internal static class Context
        {
            internal static bool HideAncestorHeader => CurrentPageHeaderScope.IsActive
                && currentMode == PegiPaintingMode.GameViewGUI && !Readout.Active
                && IsEnteredCurrent && EnterExitContext.TryGetCurrent(out var context) && context.ancestorHeaderInLayout;

            /// <summary>Entered header style: the innermost entered context is drawn Active (bold yellow), one with an entered child keeps the normal style.</summary>
            internal static Styles.PegiGuiStyle ExitLabelStyle => EnterExitContext.TryGetCurrent(out var cnt)
                && (currentMode == PegiPaintingMode.GameViewGUI ? cnt.ancestorHeaderInLayout : cnt.HasEnteredChild)
                ? Styles.Text.ExitLabel : Styles.Text.ActiveExitLabel;

            internal static void OnExitClick() 
            {
                if (TryGet(out var context))
                    context.IsPreviousEntered = StateToken.False;


                Focus.OnContextChange(); // = 0;
            }

            internal static void OnEnterClick()
            {
                if (TryGet(out var context))
                    context.IsPreviousEntered = StateToken.True;


                Focus.OnContextChange(); // = 0;
            }

            internal static StateToken IsEnteredCurrent
            {
                get => TryGet(out var context) ? context.IsPreviousEntered : StateToken.False;
            }

            internal static IDisposable IncrementDisposible(out bool canSkip, string key = null, bool deferKey = false)
            {
            
                if (!TryGet(out var context)) 
                {
                    canSkip = true;
                    NL();
                    Icon.Copy.Click(toolTip: "Log").OnChanged(()=> Debug.LogError("Check out this Stack Trace!")); ;
                    "You have forgotten to use Context".PL().WriteWarning().NL();
                    return null;
                }

                if (!context.contextUsed)
                {
                    context.contextUsed = true;
                    context.Increment();
                    context.BindKey(key);
                    if (Readout.Active && !string.IsNullOrEmpty(key))
                        Readout.EnterSite(new TextLabel(key) { key = key });
                    canSkip = deferKey && (Readout.Active || !string.IsNullOrEmpty(context.EnteredKey))
                        ? false : context.CanSkipCurrent;

                    return QcSharp.DisposableAction(() =>
                    {
                        context.contextUsed = false;
                        IsFoldedOutOrEntered = IsEnteredCurrent;
                        if (IsEnteredCurrent)
                            EndGroup();
                    });
                }

                context.BindKey(key);
                if (Readout.Active && !string.IsNullOrEmpty(key))
                    Readout.EnterSite(new TextLabel(key) { key = key });
                canSkip = context.CanSkipCurrent;
                return null;
            }

            internal static bool BindKeyAndCanSkip(string key)
            {
                if (!EnterExitContext.TryGetCurrent(out var context)) return true;
                context.BindKey(key);
                return context.CanSkipCurrent;
            }

            private static bool TryGet(out EnterExitContext context)
            {
                if (!EnterExitContext.TryGetCurrent(out context)) //context == null)
                {
                    "Indexer unset. wrap section in  using(EnterExitIndexes.StartContext()) {  }".PL().WriteWarning();
                    return false;
                }
                return true;
            }

            internal static bool Internal_isConditionally_Entered(TextLabel label, bool canEnter, bool showLabelIfTrue = true, object target = null)
            {
                if (canEnter)
                    Internal_isEntered(label, showLabelIfTrue: showLabelIfTrue, target: target);
                else
                if (IsEnteredCurrent)
                    OnExitClick();//IsEnteredCurrent = StateToken.False;

                return IsEnteredCurrent;
            }

            internal static void Internal_isEntered_ListIcon<Tkey, TValue>(TextLabel txt, Dictionary<Tkey,TValue> list, ref int inspected)
            {
                if (collectionInspector.CollectionIsNull(list))
                {
                    if (IsEnteredCurrent)
                        OnExitClick();
                    return;
                }

                var before = IsEnteredCurrent;

                var label = txt.AddCount(list, IsEnteredCurrent);

                Internal_isEntered(label, showLabelIfTrue: false);

                if (IsEnteredCurrent)
                {
                    if (!before && IsEnteredCurrent)
                        inspected = -1;
                }
               // else
            }

            internal static void Internal_isEntered_ListIcon<T>(TextLabel txt, List<T> list, ref int inspected)
            {
                if (collectionInspector.CollectionIsNull(list))
                {
                    if (IsEnteredCurrent)
                        OnExitClick();
                    return;
                }

                var before = IsEnteredCurrent;

                var label = txt.AddCount(list, IsEnteredCurrent);

                Internal_isEntered(label, showLabelIfTrue: false);

                if (IsEnteredCurrent) 
                { 
                    if (!before && IsEnteredCurrent)
                        inspected = -1;
                } //else 
            }

            internal static void Internal_exitOptionOnly(TextLabel txt, bool showLabelIfTrue = true)
            {
                if (IsEnteredCurrent)
                    ExitClick(txt, showLabelIfTrue: showLabelIfTrue);
            }

            internal static bool Internal_isEntered(TextLabel txt, bool showLabelIfTrue = true, bool showLabelIfFalse = true, object target = null)
            {
                if (Readout.Active)
                {
                    Readout.EnterSite(txt);
                    return IsEnteredCurrent;
                }

                if (IsEnteredCurrent)
                    ExitClick(txt, showLabelIfTrue: showLabelIfTrue);
                else
                {
                    using var joined = new BlurButton.JoinedScope(join: true);
                    txt.style = Styles.Text.EnterLabel;
                    target.Click_Enter(txt.label).IgnoreChanges(LatestInteractionEvent.Enter).OnChanged(() => OnEnterClick());

                    if (showLabelIfFalse)
                       txt.ClickLabel().IgnoreChanges(LatestInteractionEvent.Enter).OnChanged(() => OnEnterClick());
                }

                if (IsEnteredCurrent)
                    EndGroup();
                return IsEnteredCurrent;
            }

            internal static ChangesToken Internal_Enter_Inspect_AsList<T>(T var, string exitLabel = null) where T : class, IPEGI_ListInspect
            {
                using var confirmationScope = new ConfirmationDialogue.InspectionScope(var);
                var changed = ChangeTrackStart();
                if (var.IsNullOrDestroyed_Obj())
                {
                    if (IsEnteredCurrent)
                        OnExitClick();
                    return changed;
                }

                if (!EnterExitContext.TryGetCurrent(out var cnt))
                {
                    "No Context".PL().WriteWarning().NL();
                    return changed;
                }

                if (!cnt.IsPreviousEntered) //!IsEnteredCurrent)
                {
                    int current = cnt._currentIndex;
                    int entered = cnt.CurrentlyEntered;

                    if (Nested_Inspect(() => var.InspectInList(ref entered, current), var as UnityEngine.Object))
                    {
                        cnt.CurrentlyEntered = entered;
                        new ChangesToken(IsEnteredCurrent).IgnoreChanges(LatestInteractionEvent.Enter);
                    }

                    return changed;
                }
               
                var label = new TextLabel(exitLabel.IsNullOrEmpty() ? var.GetNameForInspector() : exitLabel, style: Context.ExitLabelStyle);
                ExitClick(label, showLabelIfTrue: true);
                Nested_Inspect_OrFallback(var);

                return changed;
            }

            internal static ChangesToken Internal_Enter_Inspect_AsList<T>(ref T var, string exitLabel = null) where T : IPEGI_ListInspect
            {
                using var confirmationScope = new ConfirmationDialogue.InspectionScope(typeof(T).IsValueType ? null : var);
                var changed = ChangeTrackStart();

                if (!EnterExitContext.TryGetCurrent(out var cnt))
                {
                    "No Context".PL().WriteWarning().NL();
                    return changed;
                }

                if (!cnt.IsPreviousEntered)
                {
                    int current = cnt._currentIndex;
                    int entered = cnt.CurrentlyEntered;

                    var.InspectInList(ref entered, current);

                    if (changed)
                    {
                        cnt.CurrentlyEntered = entered;
                        new ChangesToken(IsEnteredCurrent).IgnoreChanges(LatestInteractionEvent.Enter);
                    }

                    return changed;
                }

                var label = new TextLabel(exitLabel.IsNullOrEmpty() ? var.GetNameForInspector() : exitLabel, style: Context.ExitLabelStyle);
                ExitClick(label, showLabelIfTrue: true);

                Nested_Inspect_Value_OrFallback(ref var);

                return changed;
            }

            private static void ExitClick(TextLabel text, bool showLabelIfTrue) 
            {
                if (HideAncestorHeader) return;
                using (Styles.Background.ExitLabel.SetDisposible())
                {
                    using var joined = new BlurButton.JoinedScope(join: true, exit: true);
                    text.FallbackHint = ()=> Icon.Exit.GetDescription();
                    text.style = Context.ExitLabelStyle;
                    (Icon.Exit.ClickUnFocus("{0} L {1}".F(Icon.Exit.GetText(), text)) |
                        (showLabelIfTrue ? text.ClickLabel() : ChangesToken.False)
                        ).OnChanged(() => OnExitClick()).IgnoreChanges(LatestInteractionEvent.Exit);
                }
            }

        }
    }
}
