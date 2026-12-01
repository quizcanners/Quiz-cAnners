using QuizCanners.Utils;
using System;
using System.Collections.Generic;
//using UnityEditor.PackageManager;
using UnityEngine;
//using static QuizCanners.Inspect.pegi;
using Object = UnityEngine.Object;

// ReSharper disable InconsistentNaming
#pragma warning disable IDE1006 // Naming Styles
#pragma warning disable IDE0034 // Simplify 'default' expression
#pragma warning disable IDE0019 // Use pattern matching
#pragma warning disable IDE0018 // Inline variable declaration
#pragma warning disable IDE0011 // Add braces
#pragma warning disable IDE0008 // Use explicit type

namespace QuizCanners.Inspect
{
    public static partial class pegi
    {
        

        public static class SYMBOLS
        {
            public static char IsSuccess(bool condition) => condition ? CHECK : CROSS;

//#if UNITY_IOS
            public const char X_SYMBOL = 'x';                // Multiplication or close symbol
            public const char BOX_TICKED = 'y';             // Checked box
            public const char BOX_CROSSED = 'x';            // Crossed box
            public const char BOX_EMPTY = 'o';               // Empty box
            public const char CROSS = 'x';               // Cross symbol
            public const char CHECK = 'y';               // Check symbol

            /*
#else
            public const char X_SYMBOL = '×';                // Multiplication or close symbol
            public const char BOX_TICKED = '✅';             // Checked box
            public const char BOX_CROSSED = '❌';            // Crossed box
            public const char BOX_EMPTY = '□';               // Empty box
            public const char CROSS = '✖';               // Cross symbol
            public const char CHECK = '✔';               // Check symbol
#endif*/
        }

        public static StateToken Toggle_Enter(this TextLabel exitLabel, ref bool toggle, bool hideTextWhenTrue = false, bool hideEnterOptionWhenOff = false) =>
            exitLabel.Toggle_Enter(ref toggle, target: null, hideTextWhenTrue: hideTextWhenTrue, hideEnterOptionWhenOff: hideEnterOptionWhenOff);

        public static StateToken Toggle_Enter(this TextLabel exitLabel, ref bool toggle, object target, bool hideTextWhenTrue = false, bool hideEnterOptionWhenOff = false) =>
            exitLabel.Toggle_Enter(ref toggle, target, sprite: null, hideTextWhenTrue: hideTextWhenTrue, hideEnterOptionWhenOff: hideEnterOptionWhenOff);

        public static StateToken Toggle_Enter(this TextLabel exitLabel, ref bool toggle, object target, Sprite sprite, bool toggleOnLabel = false, bool hideTextWhenTrue = false, bool hideEnterOptionWhenOff = false)
        {
            using (Context.IncrementDisposible(out bool canSkip, exitLabel.key))
            {
                if (canSkip)
                    return StateToken.False;

                bool entered = Context.IsEnteredCurrent;
                if (Context.HideAncestorHeader) return StateToken.True;
                using var exitHeader = new BlurButton.JoinedScope(join: false, exit: entered);
                bool showEnterOption = entered || toggle || !hideEnterOptionWhenOff;
                if (entered)
                {
                    bool dataChanged = GlobChanged;
                    bool guiChanged = GUI.changed;
                    try
                    {
                        if (Icon.Exit.ClickUnFocus(exitLabel.label))
                        {
                            GameView.LatestEvent = LatestInteractionEvent.Exit;
                            Context.OnExitClick();
                        }
                    }
                    finally
                    {
                        GlobChanged = dataChanged;
                        GUI.changed = guiChanged;
                    }
                }
                ToggleIcon(ref toggle, exitLabel.toolTip);

                if (sprite)
                    Draw(sprite, 24);
                else if (!target.IsNullOrDestroyed_Obj() && target is IHaveIcon withIcon
                    && withIcon.TryGetIcon(out Sprite targetSprite, out Icon fallbackIcon))
                {
                    if (targetSprite)
                        Draw(targetSprite, 24);
                    else if (fallbackIcon != Icon.NO_ICON)
                        fallbackIcon.Draw(24);
                }

                // The legacy toggleOnLabel argument remains source-compatible; captions navigate.
                if (!showEnterOption)
                {
                    exitLabel.style = Styles.ToggleLabel(toggle);
                    exitLabel.Write();
                }
                if (showEnterOption)
                {
                    bool dataChanged = GlobChanged;
                    bool guiChanged = GUI.changed;
                    try
                    {
                        exitLabel.style = entered ? Context.ExitLabelStyle : Styles.Text.EnterLabel;
                        if ((!entered || !hideTextWhenTrue) && exitLabel.ClickLabel())
                        {
                            GameView.LatestEvent = entered ? LatestInteractionEvent.Exit : LatestInteractionEvent.Enter;
                            if (entered) Context.OnExitClick();
                            else Context.OnEnterClick();
                        }

                        if (!entered)
                        {
                            CheckLine();
                            GUILayout.FlexibleSpace();
                            if (ClickInspectEnterButton(exitLabel.label))
                            {
                                GameView.LatestEvent = LatestInteractionEvent.Enter;
                                Context.OnEnterClick();
                            }
                        }
                    }
                    finally
                    {
                        GlobChanged = dataChanged;
                        GUI.changed = guiChanged;
                    }
                }

                return Context.IsEnteredCurrent;
            }
        }

        #region Enter & Exit

        public static StateToken IsEntered_Heartbeat_Toggle(
            this TextLabel label,
            ref bool enabled,
            HeartbeatState heartbeatState,
            float timeSinceLastOne,
            Icon heartbeatIcon = Icon.Link,
            bool showLabelIfTrue = true)
        {
            using (Context.IncrementDisposible(out bool canSkip, label.key))
            {
                if (canSkip)
                    return StateToken.False;

                bool entered = Context.IsEnteredCurrent;
                if (Context.HideAncestorHeader) return StateToken.True;
                using var exitHeader = new BlurButton.JoinedScope(join: false, exit: entered);

                if (entered)
                {
                    using (Styles.Background.ExitLabel.SetDisposible())
                    {
                        if (Icon.Exit.ClickUnFocus(label.label)
                            .IgnoreChanges(LatestInteractionEvent.Exit))
                            Context.OnExitClick();
                    }
                }
                else if (currentMode != PegiPaintingMode.GameViewGUI)
                {
                    if (Icon.Enter.ClickUnFocus(label.label)
                        .IgnoreChanges(LatestInteractionEvent.Enter))
                        Context.OnEnterClick();
                }

                ToggleIcon(ref enabled, label.toolTip);
                if (enabled)
                    HeartBeat(heartbeatState, timeSinceLastOne, heartbeatIcon);

                if (!entered || showLabelIfTrue)
                {
                    label.style = entered ? Context.ExitLabelStyle : Styles.Text.EnterLabel;
                    if (label.ClickLabel().IgnoreChanges(
                        entered ? LatestInteractionEvent.Exit : LatestInteractionEvent.Enter))
                    {
                        if (entered)
                            Context.OnExitClick();
                        else
                            Context.OnEnterClick();
                    }
                }

                if (!entered && currentMode == PegiPaintingMode.GameViewGUI)
                {
                    GUILayout.FlexibleSpace();
                    if (Icon.Enter.ClickUnFocus(label.label).IgnoreChanges(LatestInteractionEvent.Enter))
                        Context.OnEnterClick();
                }

                return Context.IsEnteredCurrent;
            }
        }

        public static StateToken IsEntered(this Icon icon)
        {
            using (Context.IncrementDisposible(out bool canSkip))
            {
                if (canSkip)
                    return StateToken.False;
                if (Context.HideAncestorHeader) return StateToken.True;

                using var exitHeader = new BlurButton.JoinedScope(join: false, exit: Context.IsEnteredCurrent);
                if (Context.IsEnteredCurrent)
                {
                    using (Styles.Background.ExitLabel.SetDisposible())
                    {
                        Icon.Exit.ClickUnFocus("{0} {1}".F(Icon.Exit.GetText())).IgnoreChanges(LatestInteractionEvent.Exit).OnChanged(Context.OnExitClick);
                    }
                }
                else
                {
                    icon.ClickUnFocus().IgnoreChanges(LatestInteractionEvent.Enter).OnChanged(() => Context.OnEnterClick());
                }
            }

            return Context.IsEnteredCurrent;
        }

        public struct CanSkipEnteredToken 
        {
            public IDisposable disposible;
        }

        public readonly struct EnterToken
        {
            public readonly bool Entered;
            public readonly bool Changed;
            public EnterToken(bool entered, bool changed) { Entered = entered; Changed = changed; }
            public static implicit operator bool(EnterToken value) => value.Entered;
            public EnterToken OnChanged(System.Action action)
            {
                if (Changed) action?.Invoke();
                return this;
            }
            public EnterToken NL_ifEntered() { pegi.NL_ifEntered(); return this; }
            public EnterToken NL() { pegi.NL(); return this; }
        }

        // One call owns the caption, inline controls and navigation hit region.
        public static EnterToken Enter(this CanSkipEnteredToken token, TextLabel label,
            Icon icon = Icon.NO_ICON, object target = null, System.Action beforeArrow = null, bool beforeArrowInteractive = false)
        {
            using (token.disposible)
            {
                if (Readout.Active)
                {
                    Readout.EnterSite(label);
                    return new EnterToken(Context.IsEnteredCurrent, false);
                }
                if (Context.BindKeyAndCanSkip(label.key)) return new EnterToken(false, false);
                if (Context.HideAncestorHeader) return new EnterToken(true, false);
                bool wasEntered = Context.IsEnteredCurrent;
                bool clicked;
                if (currentMode == PegiPaintingMode.UI_Toolkit)
                {
                    clicked = (wasEntered ? Icon.Exit : Icon.Enter).ClickUnFocus(label.label);
                    label.Write();
                    if (!wasEntered) beforeArrow?.Invoke();
                }
                else
                    // Navigation rows are listed and pressed by scripted input like text buttons.
                    clicked = BlurButton.NavigationRow(label, wasEntered, icon, target, beforeArrow, beforeArrowInteractive)
                        | ScriptedInput.OnButton(label.label);
                if (clicked)
                {
                    GameView.LatestEvent = wasEntered ? LatestInteractionEvent.Exit : LatestInteractionEvent.Enter;
                    if (wasEntered) Context.OnExitClick(); else Context.OnEnterClick();
                }
                return new EnterToken(Context.IsEnteredCurrent, clicked);
            }
        }

        public static bool SkipNot(out CanSkipEnteredToken token) 
        {
            token = new CanSkipEnteredToken
            {
                disposible = Context.IncrementDisposible(out bool canSkip, deferKey: true)
            };

            if (canSkip)
                token.disposible.Dispose();

            return !canSkip;
        }

        public static StateToken IsEntered(this CanSkipEnteredToken token, string labelText, bool showLabelIfTrue = true, Styles.PegiGuiStyle enterLabelStyle = null, Icon enterIcon = Icon.Enter, Sprite enterSprite = null)
        {
            using (token.disposible)
            {
                if (Context.BindKeyAndCanSkip(null)) return StateToken.False;
                if (Context.HideAncestorHeader) return StateToken.True;
                using var joined = new BlurButton.JoinedScope(join: true, exit: Context.IsEnteredCurrent);
                TextLabel label = new TextLabel(labelText);

                if (Context.IsEnteredCurrent)
                {
                    using (Styles.Background.ExitLabel.SetDisposible())
                    {
                        Icon.Exit.ClickUnFocus("{0} {1}".F(Icon.Exit.GetText(), label)).IgnoreChanges(LatestInteractionEvent.Exit).OnChanged(Context.OnExitClick);
                    }

                    if (showLabelIfTrue)
                    {
                        label.style = Context.ExitLabelStyle;
                        if (label.ClickLabel().IgnoreChanges(LatestInteractionEvent.Exit))
                            Context.OnExitClick();
                    }
                }
                else
                {
                    label.style = enterLabelStyle ?? Styles.Text.EnterLabel;
                    // Optional sprite retains this exact icon hit size, unfocus and entry path.
                    var iconClick = enterSprite ? Click(enterSprite, label.label).UnfocusOnChange()
                        : enterIcon.ClickUnFocus(label.label);
                    (iconClick.IgnoreChanges(LatestInteractionEvent.Enter)
                      | label.ClickLabel().IgnoreChanges(LatestInteractionEvent.Enter))
                    .OnChanged(() => Context.OnEnterClick());
                }
            }

            return Context.IsEnteredCurrent;
        }


        public static ChangesToken Enter_Hertbeat(HeartbeatState heartbeatState, float timeSinceLastOne,
            Icon icon = Icon.Link, string hint = null) =>
            Enter_Hertbeat(heartbeatState, timeSinceLastOne, icon.GetIcon(), hint);

        public static ChangesToken Enter_Hertbeat(HeartbeatState heartbeatState, float timeSinceLastOne,
            Icon icon, Color heartbeatColor, string hint = null) =>
            Enter_Hertbeat(heartbeatState, timeSinceLastOne, icon.GetIcon(), heartbeatColor, hint);

        public static ChangesToken Enter_Hertbeat(HeartbeatState heartbeatState, float timeSinceLastOne,
            Sprite icon, string hint = null) =>
            Enter_Hertbeat(heartbeatState, timeSinceLastOne, icon, Color.green, hint);

        public static ChangesToken Enter_Hertbeat(HeartbeatState heartbeatState, float timeSinceLastOne,
            Sprite icon, Color heartbeatColor, string hint = null)
        {
            var enterClicked = Icon.Enter.ClickUnFocus(hint).IgnoreChanges(LatestInteractionEvent.Enter);
            HeartBeat(heartbeatState, timeSinceLastOne, icon, heartbeatColor);
            return enterClicked;
        }

        public static StateToken IsEntered_StatusIcon(this TextLabel label, Icon icon,
            HeartbeatState heartbeatState, float timeSinceLastOne, bool showLabelIfTrue = true) =>
            label.IsEntered_StatusIcon(icon.GetIcon(), heartbeatState, timeSinceLastOne, showLabelIfTrue);

        public static StateToken IsEntered_StatusIcon(this TextLabel label, Sprite icon,
            HeartbeatState heartbeatState, float timeSinceLastOne, bool showLabelIfTrue = true)
        {
            using (Context.IncrementDisposible(out bool canSkip, label.key))
            {
                if (canSkip)
                    return StateToken.False;

                if (Context.IsEnteredCurrent)
                    return label.IsEntered(showLabelIfTrue);

                using var joined = new BlurButton.JoinedScope(join: true);
                label.style = Styles.Text.EnterLabel;
                var enterClicked = Enter_Hertbeat(heartbeatState, timeSinceLastOne, icon, label.label);
                (enterClicked | label.ClickLabel().IgnoreChanges(LatestInteractionEvent.Enter))
                    .OnChanged(Context.OnEnterClick);

                return Context.IsEnteredCurrent;
            }
        }

        public static StateToken IsEntered(this TextLabel label, bool showLabelIfTrue = true, Styles.PegiGuiStyle enterLabelStyle = null) =>
            label.IsEntered(target: null, showLabelIfTrue: showLabelIfTrue, enterLabelStyle: enterLabelStyle);

        public static StateToken IsEntered(this TextLabel label, object target, bool showLabelIfTrue = true, Styles.PegiGuiStyle enterLabelStyle = null)
        {
            using (Context.IncrementDisposible(out bool canSkip, label.key))
            {
                if (canSkip)
                    return StateToken.False;
                if (Readout.Active) return new StateToken(Context.Internal_isEntered(label, target: target));
                if (Context.HideAncestorHeader) return StateToken.True;

                using var joined = new BlurButton.JoinedScope(join: true, exit: Context.IsEnteredCurrent);
                if (Context.IsEnteredCurrent)
                {
                    using (Styles.Background.ExitLabel.SetDisposible())
                    {
                        Icon.Exit.ClickUnFocus("{0} {1}".F(Icon.Exit.GetText(), label)).IgnoreChanges(LatestInteractionEvent.Exit).OnChanged(Context.OnExitClick);
                    }

                    if (showLabelIfTrue)
                    {
                        label.style = Context.ExitLabelStyle;
                        if (label.ClickLabel().IgnoreChanges(LatestInteractionEvent.Exit))
                            Context.OnExitClick();
                    }
                }
                else
                {
                    label.style = enterLabelStyle ?? Styles.Text.EnterLabel;
                    (target.Click_Enter(label.label).IgnoreChanges(LatestInteractionEvent.Enter)
                      | label.ClickLabel().IgnoreChanges(LatestInteractionEvent.Enter))
                    .OnChanged(() => Context.OnEnterClick());
                }
            }

            return Context.IsEnteredCurrent;
        }
     
        public static StateToken IsEntered(this TextLabel txt, ref int entered, int thisOne, bool showLabelIfTrue = true, Styles.PegiGuiStyle enterLabelStyle = null) =>
            txt.IsEntered(ref entered, thisOne, target: null, showLabelIfTrue: showLabelIfTrue, enterLabelStyle: enterLabelStyle);

        public static StateToken IsEntered(this TextLabel txt, ref int entered, int thisOne, object target, bool showLabelIfTrue = true, Styles.PegiGuiStyle enterLabelStyle = null)
        {
            if (!EnterInternal.OptionsDrawn(ref entered, thisOne))
                return StateToken.False;

            using var joined = new BlurButton.JoinedScope(join: true, exit: entered == thisOne);
            var outside = entered == -1;

            var IsCurrent = entered == thisOne;

            if (IsCurrent)
                ScrollState.Current?.RecordEntered(inspectedTarget, thisOne);
 
            if (IsCurrent)
            {
                using (Styles.Background.ExitLabel.SetDisposible())
                {
                    if (Icon.Exit.ClickUnFocus("{0} {1}".F(Icon.Exit.GetText(), txt)).IgnoreChanges(LatestInteractionEvent.Exit))
                        entered = -1;
                }
            }
            else if (outside && target.Click_Enter(txt.label).IgnoreChanges(LatestInteractionEvent.Enter))
                entered = thisOne;


            if ((showLabelIfTrue && IsCurrent) || outside) 
            {
                txt.style = outside ? enterLabelStyle ?? Styles.Text.EnterLabel : Context.ExitLabelStyle;
                if (txt.ClickLabel().IgnoreChanges(outside ? LatestInteractionEvent.Enter : LatestInteractionEvent.Exit))
                    entered = outside ? thisOne : -1;
            }


            FoldoutManager.isFoldedOutOrEntered = new StateToken(entered == thisOne);

            return FoldoutManager.isFoldedOutOrEntered;
        }

        public static StateToken IsConditionally_Entered(this TextLabel exitLabel, bool canEnter, bool showLabelIfTrue = true)
        {
            using (Context.IncrementDisposible(out bool canSkip, exitLabel.key))
            {
                if (canSkip)
                    return StateToken.False;

                if (!canEnter && Context.IsEnteredCurrent)
                    Context.OnExitClick();

                Context.Internal_isConditionally_Entered(exitLabel, canEnter: canEnter, showLabelIfTrue: showLabelIfTrue);

                return Context.IsEnteredCurrent;
            }
        }


        public static ChangesToken Enter_Inspect(this TextLabel label, object target)
        {
            using (Context.IncrementDisposible(out bool canSkip, label.key))
            {
                if (canSkip)
                    return ChangesToken.False;

                var change = ChangeTrackStart();

                Context.Internal_isEntered(label, target: target);

                if (Context.IsEnteredCurrent)
                {
                    try
                    {
                        Nested_Inspect_OrFallback(target);
                    }
                    catch (Exception ex)
                    {
                        WriteOrThrow_Exception(ex);
                    }
                }

                return change;
            }
        }


        public static ChangesToken Enter_Inspect(this TextLabel label, Action inspectFunction)
        {
            using (Context.IncrementDisposible(out bool canSkip, label.key))
            {
                if (canSkip)
                    return ChangesToken.False;

                var change = ChangeTrackStart();

                Context.Internal_isEntered(label);

                if (Context.IsEnteredCurrent)
                {
                    try
                    {
                        inspectFunction.Invoke();
                    } catch (Exception ex) 
                    {
                        WriteOrThrow_Exception(ex);
                    }
                }

                return change;
            }
        }

        public static ChangesToken Conditionally_Enter_Inspect(this TextLabel label, bool canEnter, IPEGI val, bool showLabelIfTrue = true)
        {
            using (Context.IncrementDisposible(out bool canSkip, label.key))
            {
                if (canSkip)
                    return ChangesToken.False;

                if (!canEnter && Context.IsEnteredCurrent)
                    Context.OnExitClick();

                if (val == null)
                    label.label = "NULL ({0})".F(label.label);

                if (Context.Internal_isConditionally_Entered(label, canEnter: canEnter, showLabelIfTrue: showLabelIfTrue, target: val))
                {
                    return val.Nested_Inspect();
                }

                return ChangesToken.False;
            }
        }

        public static ChangesToken Conditionally_Enter_Inspect(this IPEGI val, bool canEnter) 
        {
            using (Context.IncrementDisposible(out bool canSkip))
            {
                if (canSkip)
                    return ChangesToken.False;

                if (!canEnter && Context.IsEnteredCurrent)
                    Context.OnExitClick();

                TextLabel label = (val.IsNullOrDestroyed_Obj() ? "NULL" : val.ToString()).PL();

                if (!Context.Internal_isConditionally_Entered(label, canEnter: canEnter, showLabelIfTrue: true, target: val))
                    return ChangesToken.False;

                return val.Nested_Inspect();
            }
        }

        public static ChangesToken Enter_Inspect(this TextLabel label, IPEGI val)
        {
            using (Context.IncrementDisposible(out bool canSkip, label.key))
            {
                if (canSkip)
                    return ChangesToken.False;

                if (val == null)
                    label.label = "NULL ({0})".F(label.label);
  
                var change = ChangeTrackStart();

                Context.Internal_isEntered(label, target: val);

                if (Context.IsEnteredCurrent)//label.isEntered())
                    val.Nested_Inspect();

                return change;
            }
        }


        public static ChangesToken Enter_Inspect<T>(this TextLabel label, ref T val) where T : struct, IPEGI
        {
            using (Context.IncrementDisposible(out bool canSkip, label.key))
            {
                if (canSkip)
                    return ChangesToken.False;

                var change = ChangeTrackStart();

                if (!Context.IsEnteredCurrent && val is IPEGI_ListInspect lst) 
                {
                    return Context.Internal_Enter_Inspect_AsList(lst, exitLabel: label.label);
                }

                Context.Internal_isEntered(label, target: val);
                Nested_Inspect(ref val);
                return change;
            }
        }

        public static ChangesToken Enter_Inspect<T>(ref T var) where T : struct, IPEGI
        {
            using (Context.IncrementDisposible(out bool canSkip))
            {
                if (canSkip)
                    return ChangesToken.False;

                var change = ChangeTrackStart();

                var lst = var as IPEGI_ListInspect;

                if (lst != null)
                {
                    if (Context.Internal_Enter_Inspect_AsList(ref lst))
                        var = (T)lst;
                }
                else
                {
                    var label = var.ToString().PL();

                    Context.Internal_isEntered(label, target: var);

                    if (Context.IsEnteredCurrent)
                        Nested_Inspect(ref var);
                }

                return change;
            }
        }

        public static ChangesToken Enter_Inspect<T>(this T var) where T : class, IPEGI
        {
            using (Context.IncrementDisposible(out bool canSkip))
            {
                if (canSkip)
                    return ChangesToken.False;

                var change = ChangeTrackStart();

                var lst = var as IPEGI_ListInspect;

                if (lst != null)
                    Context.Internal_Enter_Inspect_AsList(lst);
                else
                {
                    var label = var.GetNameForInspector().PL();

                    Context.Internal_isEntered(label, target: var);

                    if (Context.IsEnteredCurrent)
                        var.Nested_Inspect();
                }

                return change;
            }
        }

        internal static ChangesToken Try_Enter_Inspect(this TextLabel label, object target, ref int entered, int thisOne) 
        {
            if (!EnterInternal.OptionsDrawn(ref entered, thisOne))
                return ChangesToken.False;

            var lst = target as IPEGI_ListInspect;

            if (lst != null)
            {
                return lst.Enter_Inspect_AsList(ref entered, thisOne);
            }

            var IPEGI = target as IPEGI;

            if (IPEGI == null) 
            {
                if (entered == thisOne)
                    ScrollState.Current?.RecordEntered(inspectedTarget, thisOne);
                if (entered == thisOne && Icon.Back.Click().IgnoreChanges(LatestInteractionEvent.Exit))
                    entered = -1;

                "{0} : {1}".F(label, (target == null) ? "NULL" : "No IPEGI").PL().Write();

                return ChangesToken.False;
            }

            if (!EnterInternal.OptionsDrawn(ref entered, thisOne))
                return ChangesToken.False;

            if (IPEGI == null)
                label.label += " (NULL)";

            if (label.IsEntered(ref entered, thisOne, target: target))
                return IPEGI.Nested_Inspect();

            return ChangesToken.False;
        }

        public static ChangesToken Enter_Inspect_AsList(this IPEGI_ListInspect var, string exitLabel = null)
        {
            using (Context.IncrementDisposible(out bool canSkip))
            {
                if (canSkip)
                    return ChangesToken.False;

                var changed = ChangeTrackStart();

                Context.Internal_Enter_Inspect_AsList(var, exitLabel);

                return changed;
            }
        }

        internal static ChangesToken Enter_Inspect_AsList(this IPEGI_ListInspect var, ref int entered, int thisOne, string exitLabel = null)
        {
            using var confirmationScope = new ConfirmationDialogue.InspectionScope(var);
            if (!EnterInternal.OptionsDrawn(ref entered, thisOne))
                return ChangesToken.False;

            var changed = ChangeTrackStart();

            var outside = entered == -1;

            if (!var.IsNullOrDestroyed_Obj())
            {
                if (outside)
                {
                    var.InspectInList(ref entered, thisOne);
                    new ChangesToken(entered == thisOne).IgnoreChanges(LatestInteractionEvent.Enter);
                }
                else if (entered == thisOne)
                {
                    ScrollState.Current?.RecordEntered(inspectedTarget, thisOne);
                    using (Styles.Background.ExitLabel.SetDisposible())
                    {
                        using var joined = new BlurButton.JoinedScope(join: true, exit: true);
                        var label =  new TextLabel(exitLabel.IsNullOrEmpty() ? var.GetNameForInspector() : exitLabel, toolTip: Icon.Exit.GetDescription(), style: Context.ExitLabelStyle);

                        if (Icon.Exit.ClickUnFocus("{0} L {1}".F(Icon.Exit.GetText(), var)).IgnoreChanges(LatestInteractionEvent.Exit)
                            | label.ClickLabel().IgnoreChanges(LatestInteractionEvent.Exit))
                            entered = -1;
                    }

                    Nested_Inspect_OrFallback(var);
                }
            }
            else if (entered == thisOne)
                entered = -1;

            IsFoldedOutOrEntered = entered == thisOne;

            return changed;
        }

        #region Internal

        private static class EnterInternal 
        {
            public static bool OptionsDrawn(ref int entered, int thisOne) => entered == -1 || entered == thisOne;


            internal static StateToken IsEntered(Icon ico, TextLabel txt, bool showLabelIfTrue = true)
            {
                using var joined = new BlurButton.JoinedScope(join: true, exit: Context.IsEnteredCurrent);

                if (Context.IsEnteredCurrent)
                {
                    if (Icon.Exit.ClickUnFocus("{0} {1}".F(Icon.Exit.GetText(), txt)).IgnoreChanges(LatestInteractionEvent.Exit))
                        Context.OnExitClick();//state = false;
                }
                else if (ico.ClickUnFocus("{0} {1}".F(Icon.Enter.GetText(), txt)).IgnoreChanges(LatestInteractionEvent.Exit))
                    Context.OnEnterClick();//state = true;

                txt.style = Context.IsEnteredCurrent ? Context.ExitLabelStyle : Styles.Text.EnterLabel;

                if ((showLabelIfTrue || !Context.IsEnteredCurrent) && txt.ClickLabel().IgnoreChanges(LatestInteractionEvent.Exit))
                {
                    if (Context.IsEnteredCurrent)
                        Context.OnExitClick();
                    else
                        Context.OnEnterClick();
                }

                return Context.IsEnteredCurrent;
            }
    
            public static StateToken isEntered_HeaderPart<T, V>(CollectionInspectorMeta meta, Dictionary<T, V> dic, bool showLabelIfTrue = false)
            {
                using (Context.IncrementDisposible(out bool canSkip))
                {
                    if (canSkip)
                        return StateToken.False;

                    var before = Context.IsEnteredCurrent;

                    meta.Label.PL().AddCount(dic, Context.IsEnteredCurrent).IsEntered(showLabelIfTrue);

                    if (Context.IsEnteredCurrent && !before)
                        meta.InspectedElement = -1;


                    return Context.IsEnteredCurrent;
                }
            }

            public static StateToken isEntered_HeaderPart<T>(CollectionInspectorMeta meta, List<T> list, bool showLabelIfTrue = false)
            {
                var before = Context.IsEnteredCurrent;

                Context.Internal_isEntered(meta.Label.AddCount(list, Context.IsEnteredCurrent).PL(), showLabelIfTrue);

                if (!Context.IsEnteredCurrent && before)
                    meta.InspectedElement = -1;


                return Context.IsEnteredCurrent;
            }

            public static StateToken isEntered_HeaderPart<T>(CollectionInspectorMeta meta, T[] array, bool showLabelIfTrue = false)
            {
                var before = Context.IsEnteredCurrent;

                Context.Internal_isEntered(meta.Label.AddCount(array, Context.IsEnteredCurrent).PL(), showLabelIfTrue);

                if (!Context.IsEnteredCurrent && before)
                    meta.InspectedElement = -1;


                return Context.IsEnteredCurrent;
            }

        }

        private static StateToken IsEntered_ListIcon<T>(this TextLabel txt, List<T> list)
        {
            if (collectionInspector.CollectionIsNull(list))
            {
                if (Context.IsEnteredCurrent)
                    Context.OnExitClick();
                return StateToken.False;
            }

            txt.label = txt.label.AddCount(list, entered: Context.IsEnteredCurrent);

            return EnterInternal.IsEntered(Icon.List, txt, showLabelIfTrue: false);
        }

        private static TextLabel AddCount<T>(this TextLabel label, ICollection<T> lst, bool entered = false) 
        {
            label.label = label.label.AddCount(lst, entered);

            return label;
        }

        private static string AddCount<T>(this string txt, ICollection<T> lst, bool entered = false)
        {
            if (entered)
                return txt;

            if (lst == null)
                return "{0} is NULL".F(txt);

            if (lst.Count > 1)
                return "{0} {1}{2}".F(txt, SYMBOLS.X_SYMBOL, lst.Count);

            if (lst.Count == 0)
                return "NO {0}".F(txt);

            var el = lst.GetElementAt(0);

            if (!el.IsNullOrDestroyed_Obj())
            {
                var n = el as IGotStringId;

                if (n != null)
                    return "{0}: {1}".F(txt, n.StringId);

                return "{0}: {1}".F(txt, el.GetNameForInspector());

            }

            return "{0} one Null Element".F(txt);

        }

        #endregion

        #region List 

        public static ChangesToken Enter_List<T>(this CollectionInspectorMeta meta, List<T> list)
        {
            using (Context.IncrementDisposible(out bool canSkip))
            {
                if (canSkip)
                    return ChangesToken.False;

                if (EnterInternal.isEntered_HeaderPart(meta, list))
                    return meta.Edit_List(list).NL();

                return ChangesToken.False;
            }
        }

        public static ChangesToken Enter_List<T>(this CollectionInspectorMeta meta, List<T> list, System.Func<T, T> lambda)
        {
            using (Context.IncrementDisposible(out bool canSkip))
            {
                if (canSkip)
                    return ChangesToken.False;

                if (EnterInternal.isEntered_HeaderPart(meta, list))
                    return meta.Edit_List(list, lambda).NL();

                return ChangesToken.False;
            }
        }

        public static ChangesToken Enter_List_UObj<T>(this TextLabel label, List<T> list) where T : Object
        {
            using (Context.IncrementDisposible(out var canSKip, label.key))
            {
                if (canSKip)
                    return ChangesToken.False;

                if (IsEntered_ListIcon(label, list))
                    return label.Edit_List_UObj(list).NL();

                return ChangesToken.False;
            }
        }

        public static ChangesToken Enter_List<T>(this TextLabel label, List<T> list)
        {
            int _inspected = -1;
            return label.Enter_List(list, ref _inspected, out _);
        }

        public static ChangesToken Enter_List<T>(this TextLabel label, List<T> list, ref int inspected) => label.Enter_List(list, ref inspected, out _);
        
        public static ChangesToken Enter_List<T>(this TextLabel label, List<T> list, ref int inspectedElement, out T added)
        {
            added = default(T);

            using (Context.IncrementDisposible(out bool canSkip, label.key))
            {
                if (canSkip)
                    return ChangesToken.False;

                var changes = ChangeTrackStart();

                Context.Internal_isEntered_ListIcon(label, list, ref inspectedElement);
                if (Context.IsEnteredCurrent)
                    label.Edit_List(list, ref inspectedElement, out added);

                return changes;
            }
        }

        #endregion

        #region Array

        public static ChangesToken Enter_Array<T>(this CollectionInspectorMeta meta,ref  T[] array)
        {
            using (Context.IncrementDisposible(out bool canSkip))
            {
                if (canSkip)
                    return ChangesToken.False;

                if (EnterInternal.isEntered_HeaderPart(meta, array))
                    return meta.Edit_Array(ref array).NL();

                return ChangesToken.False;
            }
        }


        #endregion

        #region Dictionary

        private static bool TryDirectToElement<TKey, TValue>(CollectionInspectorMeta meta, Dictionary<TKey, TValue> list, out ChangesToken token) 
        {
            if (meta[CollectionInspectParams.allowEnterDirectlyIntoTheOnlyElement] && list.Count == 1)
            {
                var pair = list.GetElementAt(0);
                var el = pair.Value;
                if (Nested_Inspect_Value_OrFallback(ref el).NL())
                {
                    list[pair.Key] = el;
                    token = ChangesToken.True;
                } else
                    token = ChangesToken.False;

                return true;
            }
            token = ChangesToken.False;
            return false;
        }

        public static ChangesToken Enter_Dictionary<TKey, TValue>(this CollectionInspectorMeta meta, Dictionary<TKey, TValue> list)
        {
            if (EnterInternal.isEntered_HeaderPart(meta, list))
            {
                if (TryDirectToElement(meta, list, out var token))
                    return token;
                else
                    return meta.Edit_Dictionary(list).NL();
            }
            return ChangesToken.False;
        }

        public static ChangesToken Enter_Dictionary<TKey, TValue>(this TextLabel label, Dictionary<TKey, TValue> list, bool showKey = true)
        {
            int _inspected = -1;
            return label.Enter_Dictionary(list, ref _inspected, showKey: showKey);
        }

        public static ChangesToken Enter_Dictionary<TKey, TValue>(this TextLabel label, Dictionary<TKey, TValue> list, ref int inspectedElement, bool showKey = true)
        {
            using (Context.IncrementDisposible(out bool canSkip, label.key))
            {
                if (canSkip)
                    return ChangesToken.False;

                var changes = ChangeTrackStart();

                Context.Internal_isEntered_ListIcon(label, list, ref inspectedElement);
                if (Context.IsEnteredCurrent)
                    label.Edit_Dictionary(list, ref inspectedElement, showKey: showKey);

                return changes;
            }
        }
#endregion

        #endregion

        #region Line

        public static void Line() => Line(PaintingGameViewUI ? Color.white : Color.black);

        public static void Line(Color col)
        {
            NL();

            var c = GUI.color;
            GUI.color = col;
            if (PaintingGameViewUI)
                GUILayout.Box(GUIContent.none, Styles.HorizontalLine.Current, Utils.GuiMaxWidthOption);
            else
                GUILayout.Box(GUIContent.none, Styles.HorizontalLine.Current);

            GUI.color = c;
        }

        #endregion
    }
}
