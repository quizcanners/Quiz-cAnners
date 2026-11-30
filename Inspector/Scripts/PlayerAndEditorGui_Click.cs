using QuizCanners.Utils;
using UnityEngine;
using Object = UnityEngine.Object;

// ReSharper disable InconsistentNaming
#pragma warning disable IDE1006 // Naming Styles
#pragma warning disable IDE0011 // Add braces
#pragma warning disable IDE0008 // Use explicit type

namespace QuizCanners.Inspect
{
    public static partial class pegi
    {
        public const int DEFAULT_BUTTON_SIZE = 28;
        // The narrowest tap area of a page header's Back arrow (Apple's minimum touch target is 44 points).
        public const int EXIT_TAP_WIDTH = 44;

        public static class EditorView
        {
            public static void RefocusIfLocked(Object current, Object target)
            {
#if UNITY_EDITOR
                var tracker = UnityEditor.ActiveEditorTracker.sharedTracker;
                if (current != target && target && tracker.isLocked)
                {
                    tracker.isLocked = false;
                    using (QcSharp.DisposableAction(onDispose: () => tracker.isLocked = true))
                    {
                        QcUnity.FocusOn(target);
                    }
                }
#endif
            }

            public static void Lock_UnlockClick(Object obj)
            {
#if UNITY_EDITOR
                if (!PaintingGameViewUI)
                {
                    var tracker = UnityEditor.ActiveEditorTracker.sharedTracker;
                    if (!tracker.isLocked)
                        Icon.Unlock.ClickUnFocus("Lock Inspector Window").OnChanged(() =>
                        {
                            QcUnity.FocusOn(PegiEditorOnly.SerObj.targetObject);
                            tracker.isLocked = true;
                        });
                    else
                        Icon.Lock.ClickUnFocus("Unlock Inspector Window").OnChanged(() =>
                        {
                            tracker.isLocked = false;
                            QcUnity.FocusOn(obj);
                        });
                }
#endif
            }
        }

        public static ChangesToken ClickLink(this TextLabel label, string link)
        {
            label.FallbackHint = ()=> "Go To: {0}".F(link);
            return label.ClickText(12).OnChanged(() => Application.OpenURL(link));
        }

        public static class ConfirmationDialogue
        {
            private static string _tag;
            private static object _targetObject;
            private static string _details;
            private static string _caption;
            private static int _controlIndex;
            private static int _requestedControlIndex = -1;
            private static object _inspectionTarget;
            private static object _requestedInspectionTarget;
            private static object _requestedInspector;
            private static PegiPaintingMode _requestedMode;
            private static bool _requestSeen;

            // Count confirmation controls, not their Yes/No buttons, so opening a prompt
            // does not change the identity of subsequent controls.
            internal static void NextControl() => _controlIndex++;

            internal static void BeginInspector()
            {
                _controlIndex = 0;
                _inspectionTarget = null;
                _requestSeen = false;
            }

            internal static void EndInspector()
            {
                if (ReferenceEquals(_requestedInspector, inspectedTarget) && _requestedMode == currentMode && !_requestSeen)
                    Close();

                _inspectionTarget = null;
            }

            // Keep a prompt attached to its record if a list is filtered, reordered or
            // replaced. A struct scope adds no allocations and restores ownership on exceptions.
            internal readonly struct InspectionScope : System.IDisposable
            {
                private readonly object _previous;

                internal InspectionScope(object target)
                {
                    _previous = _inspectionTarget;
                    if (target != null)
                        _inspectionTarget = target;
                }

                public void Dispose() => _inspectionTarget = _previous;
            }

            public static string RequestedTag => _tag;
            // Changes on every Request and Close: a reopened prompt with the same tag is a different request.
            public static int RequestSerial { get; private set; }

            public static string ConfirmationText => _details.IsNullOrEmpty() ? Msg.AreYouSure.GetText() : _details;
            public static string ConfirmationCaption => _caption.IsNullOrEmpty() ? Msg.AreYouSure.GetText() : _caption;

            public static void Request(string tag, object forObject = null, string details = "")
                => Request(tag, forObject, details, caption: null);

            public static void Request(string tag, object forObject, string details, string caption)
            {
                _tag = tag;
                RequestSerial++;
                _targetObject = forObject;
                _details = details;
                _caption = caption?.Replace('\r', ' ').Replace('\n', ' ');
                _requestedControlIndex = _controlIndex;
                _requestedInspectionTarget = _inspectionTarget;
                _requestedInspector = inspectedTarget;
                _requestedMode = currentMode;
                _requestSeen = true;
            }

            public static void Close()
            {
                _tag = null;
                RequestSerial++;
                _targetObject = null;
                _details = null;
                _caption = null;
                _requestedControlIndex = -1;
                _requestedInspectionTarget = null;
                _requestedInspector = null;
            }

            public static bool IsRequestedFor(string tag)
            {
                bool requested = _requestedControlIndex == _controlIndex
                    && string.Equals(tag, _tag)
                    && ReferenceEquals(_requestedInspector, inspectedTarget)
                    && _requestedMode == currentMode
                    && ReferenceEquals(_requestedInspectionTarget, _inspectionTarget);

                _requestSeen |= requested;
                return requested;
            }

            public static bool IsRequestedFor(string confirmationTag, object obj) =>
                Equals(_targetObject, obj) && IsRequestedFor(confirmationTag);
        }
        
        // Debug bridge backdoor: inside a Record() scope, lists the text buttons the last Repaint drew (in order) and
        // presses one by label on its next Repaint, after Layout, so the next pass lays out the changed state as a click does.
        // A press is single-shot and bound to the page it was queued for (its context) and, for a confirmation's buttons,
        // to that exact confirmation request (its serial): the next recorded Repaint consumes or drops it, and it expires
        // after PressFrames frames even if its page never draws again (CR-176D-01: Settings closed before the Repaint), so a
        // press can never land on a later page or prompt.
        public static class ScriptedInput
        {
            private const int PressFrames = 2;
            private static string s_pendingPress;
            private static int s_pressFrame;
            public static string PendingPress => s_pendingPress != null && Time.frameCount - s_pressFrame <= PressFrames ? s_pendingPress : null;
            public static readonly System.Collections.Generic.List<string> Buttons = new();
            private static bool s_recording;
            private static int s_context, s_pendingContext, s_pendingRequest;
            private static bool s_pendingConfirmation;

            public static void Press(string label, int context, string confirmationTag = null)
            {
                s_pendingPress = label;
                s_pressFrame = Time.frameCount;
                s_pendingContext = context;
                s_pendingConfirmation = confirmationTag != null;
                s_pendingRequest = string.Equals(ConfirmationDialogue.RequestedTag, confirmationTag) ? ConfirmationDialogue.RequestSerial : -1;
            }

            public static void CancelPress() => s_pendingPress = null;

            public static bool HasPendingPress(int context) => PendingPress != null && s_pendingContext == context;

            public readonly struct RecordScope : System.IDisposable
            {
                public void Dispose()
                {
                    if (s_recording) s_pendingPress = null;
                    s_recording = false;
                }
            }

            // repaint: the caller's Event.current is a Repaint (presses land after Layout, as a real click's state change does).
            public static RecordScope Record(int context, bool repaint)
            {
                s_recording = repaint;
                if (s_recording)
                {
                    Buttons.Clear();
                    s_context = context;
                }
                return default;
            }

            public static bool OnButton(string label)
            {
                if (!s_recording)
                    return false;
                Buttons.Add(label);
                if (PendingPress == null || s_context != s_pendingContext || !string.Equals(s_pendingPress, label)
                    || (s_pendingConfirmation && s_pendingRequest != ConfirmationDialogue.RequestSerial))
                    return false;
                s_pendingPress = null;
                return true;
            }
        }

        private static ChangesToken ConfirmClick()
        {
            NL();

            System.IDisposable disp = null;

            if (BgColorReplaced)
                disp = SetBgColorDisposable(_previousBgColors[0]);

            using (disp)
            {
                string caption = ConfirmationDialogue.ConfirmationCaption;
                string details = ConfirmationDialogue.ConfirmationText;
                // One line: Cancel before the question, Confirm after it (operator, 2026-10-17). The buttons keep their
                // text, which the debug bridge presses by label, and carry an icon.
                bool cancel = ClickUnFocus(Icon.Close, Msg.Cancel.GetText());
                caption.PL(toolTip: caption, style: Styles.Text.ConfirmationQuestion).Write();
                bool confirm = ClickUnFocus(Icon.Done, Msg.Confirm.GetText());
                NL();
                if (details != caption)
                    details.PL().Write_Hint();

                if (cancel || confirm)
                {
                    ConfirmationDialogue.Close();
                    return confirm && !cancel ? ChangesToken.True : ChangesToken.False;
                }
            }

            NL();

            return ChangesToken.False;
        }

        public static ChangesToken ClickConfirm(this TextLabel label, System.Action action)
        {
            ConfirmationDialogue.NextControl();
            string confirmationTag = "{0}()".F(action.Method.Name);

            if (ConfirmationDialogue.IsRequestedFor(confirmationTag))
            {
                if (ConfirmClick())
                {
                    action.Invoke();
                    return ChangesToken.True;
                }

                return ChangesToken.False;
            }

            if (label.ClickUnFocus())
                ConfirmationDialogue.Request(confirmationTag, null, label.toolTip, label.label);

            return ChangesToken.False;
        }

        public static ChangesToken ClickConfirm(System.Action action)
        {
            ConfirmationDialogue.NextControl();
            string confirmationTag = "{0}()".F(action.Method.Name);

            if (ConfirmationDialogue.IsRequestedFor(confirmationTag))
            {
                if (ConfirmClick()) 
                {
                    action.Invoke();
                    return ChangesToken.True;
                }

                return ChangesToken.False;
            }

            if (confirmationTag.PL().ClickUnFocus())
                ConfirmationDialogue.Request(confirmationTag, null, "Execute {0}".F(confirmationTag), confirmationTag);

            return ChangesToken.False;
        }

        public static ChangesToken ClickConfirm(this TextLabel label, string confirmationTag)
        {
            ConfirmationDialogue.NextControl();
            if (ConfirmationDialogue.IsRequestedFor(confirmationTag))
                return ConfirmClick();

            if (label.ClickUnFocus())
                ConfirmationDialogue.Request(confirmationTag, null, label.toolTip, label.label);

            return ChangesToken.False;
        }

        public static ChangesToken ClickConfirm(this TextLabel label) => label.ClickConfirm(confirmationTag: label.label);

        public static ChangesToken ClickConfirm(this Icon icon, string confirmationTag, string toolTip = "", int width = DEFAULT_BUTTON_SIZE)
        {
            ConfirmationDialogue.NextControl();
            if (ConfirmationDialogue.IsRequestedFor(confirmationTag))
                return ConfirmClick();

            if (icon.ClickUnFocus(toolTip, width))
                ConfirmationDialogue.Request(confirmationTag, null, toolTip.IsNullOrEmpty() ? icon.GetTranslations().text : toolTip, icon.GetTranslations().text);

            return ChangesToken.False;
        }

        public static ChangesToken ClickConfirm(this Icon icon, string confirmationTag, object obj, string toolTip = "", int width = DEFAULT_BUTTON_SIZE)
        {
            ConfirmationDialogue.NextControl();
            if (ConfirmationDialogue.IsRequestedFor(confirmationTag, obj))
                return ConfirmClick();

            if (icon.ClickUnFocus(toolTip, width))
                ConfirmationDialogue.Request(confirmationTag, obj, toolTip.IsNullOrEmpty() ? icon.GetTranslations().text : toolTip, icon.GetTranslations().text);

            return ChangesToken.False;
        }

        public static ChangesToken ClickConfirm(Sprite sprite, string confirmationTag, object obj, string toolTip = "", int width = DEFAULT_BUTTON_SIZE)
            => ClickConfirm(sprite.GetTexture_orEmpty(), confirmationTag: confirmationTag, obj: obj, toolTip: toolTip, width: width);

        public static ChangesToken ClickConfirm(Texture tex, string confirmationTag, object obj, string toolTip = "", int width = DEFAULT_BUTTON_SIZE)
        {
            ConfirmationDialogue.NextControl();
            if (ConfirmationDialogue.IsRequestedFor(confirmationTag, obj))
                return ConfirmClick();

            if (Click(tex, toolTip, width).UnfocusOnChange())
                ConfirmationDialogue.Request(confirmationTag, obj, toolTip.IsNullOrEmpty() ? tex.name : toolTip, tex.name);

            return ChangesToken.False;
        }

        public static ChangesToken UnfocusOnChange(this ChangesToken token) 
        {
            if (token)
                UnFocus();
            return token;

        }

        public static ChangesToken UnfocusOnChange(this ChangesToken token, LatestInteractionEvent evnt)
        {
            if (token)
                UnFocus();
            return FeedChanges_Internal(token, evnt);
        }

        public static ChangesToken ClickUnFocus(this TextLabel text)
        {
            if (Readout.Active) { Readout.Action(text.label); return ChangesToken.False; }
            var cntnt = TextAndTip(text);
            bool scripted = ScriptedInput.OnButton(text.label);

#if UNITY_EDITOR
            if (!PaintingGameViewUI)
                return new ChangesToken(PegiEditorOnly.Click(cntnt) | scripted).UnfocusOnChange(LatestInteractionEvent.Click);
#endif
            CheckLine();
            return new ChangesToken(BlurButton.Layout(cntnt, GUI.skin.button, false, Utils.GuiMaxWidthOptionFrom(text.label)) | scripted).UnfocusOnChange(LatestInteractionEvent.Click);
        }

        public static ChangesToken ClickText(this TextLabel label, int fontSize)
        {
            if (Readout.Active) { Readout.Action(label.label); return ChangesToken.False; }
            var textAndTip = TextAndTip(label);

            var style = Styles.ScalableBlueText(fontSize);

#if UNITY_EDITOR
            if (!PaintingGameViewUI)
                return PegiEditorOnly.Click(textAndTip, style.Current);
#endif
            CheckLine();
            return  BlurButton.Layout(textAndTip, style.Current, false, Utils.GuiMaxWidthOptionFrom(textAndTip, style: style)).FeedChanges_Internal(LatestInteractionEvent.Click);
        }

        public static ChangesToken ClickLabelConfirm(this TextLabel label, string confirmationTag)
        {
            ConfirmationDialogue.NextControl();
            if (ConfirmationDialogue.IsRequestedFor(confirmationTag))
                return ConfirmClick();

            if (label.ClickLabel())
                ConfirmationDialogue.Request(confirmationTag, null, label.toolTip, label.label);

            return ChangesToken.False;
        }
        
        public static ChangesToken ClickEnter(this TextLabel label, ref int edited, int ind) 
        {
            if (!label.GotStyle)
                label.style = Styles.Text.EnterLabel;

            using var joined = new BlurButton.JoinedScope(join: true);
            if (Icon.Enter.Click() | label.ClickLabel())
            {
                edited = ind;
                return ChangesToken.True;
            }

            return ChangesToken.False;
        }

        public static ChangesToken ClickLabel(this TextLabel label)
        {
            if (Readout.Active) { Readout.Action(label.label); return ChangesToken.False; }
            using (SetBgColorDisposable(Color.clear))
            using (TintLabel())
            {
                GUIStyle st = label.GotStyle ? label.style.Current : Styles.Text.ClickableText.Current;

                var textAndTip = TextAndTip(label);

#if UNITY_EDITOR
                if (!PaintingGameViewUI)
                {
                    var changes = (label.GotWidth ? PegiEditorOnly.Click(textAndTip, label.width, st) : PegiEditorOnly.Click(textAndTip, st)).UnfocusOnChange();
                    RestoreBGColor();
                    return changes;
                }
#endif

                bool plain = currentMode == PegiPaintingMode.GameViewGUI && label.GotStyle
                    && (label.style == Styles.ToggleLabel(false) || label.style == Styles.ToggleLabel(true)
                        || label.style == Styles.Text.EnterLabel || label.style == Styles.Text.ExitLabel
                        || label.style == Styles.ListLabel || Styles.InList);
                CheckLine();

                int width = label.GotWidth ? label.WidthForStyle(st, ellipsisMargin: true)
                    : Utils.ContentWidth(textAndTip, st, ellipsisMargin: true);

                bool clicked = plain
                    ? BlurButton.LayoutPlain(textAndTip, st, GUILayout.MaxWidth(width))
                    : BlurButton.Layout(textAndTip, st, false, GUILayout.MaxWidth(width));
                // Clickable labels (entered-section rows among them) are listed and pressed by scripted input like text buttons.
                clicked |= ScriptedInput.OnButton(label.label);
                return new ChangesToken(clicked).UnfocusOnChange(LatestInteractionEvent.Click);
            }
        }

        private static ChangesToken ClickImage(this GUIContent content, int width, GUIStyle style)
        {
            if (Readout.Active) { Readout.Action(content.tooltip); return ChangesToken.False; }

#if UNITY_EDITOR
            if (!PaintingGameViewUI)
                return PegiEditorOnly.ClickImage(content, width, style);
#endif
            CheckLine();

            return BlurButton.Layout(content, GUI.skin.button, false, GUILayout.MaxWidth(width + 5), GUILayout.MaxHeight(width)).FeedChanges_Internal(LatestInteractionEvent.Click);
        }


        public static ChangesToken Click(System.Action action)
        {
            string name = "{0}()".F(QcSharp.AddSpacesInsteadOfCapitals(action.Method.Name));

            return name.PL().Click(action);
        }

        public static ChangesToken Click(this TextLabel text, System.Action onClick)
        {
            text.FallbackHint = () => onClick.Method.Name;

            return text.Click().OnChanged(onClick); 
        }

        public static ChangesToken Click(this TextLabel text)
        {
            switch (currentMode) 
            {

#if UNITY_EDITOR
                case PegiPaintingMode.EditorInspector:
                    return PegiEditorOnly.Click(text);
#endif
                case PegiPaintingMode.GameViewGUI:
                    CheckLine();
                    using (TintLabel())
                        return (BlurButton.Layout(TextAndTip(text), GUI.skin.button, false, Utils.GuiMaxWidthOptionFrom(text.label))
                            | ScriptedInput.OnButton(text.label)).FeedChanges_Internal(LatestInteractionEvent.Click);

                case PegiPaintingMode.UI_Toolkit:

                    return Toolkit.Click(text);

                case PegiPaintingMode.Readout:
                    Readout.Action(text.label);
                    return ChangesToken.False;

                default: Debug.LogError(QcLog.CaseNotImplemented(currentMode)); return ChangesToken.False;
            }
        }

        private static Texture GetTexture_orEmpty(this Sprite sp) => sp ? sp.texture : Icon.Empty.GetIcon().texture;

        private static class IconTextButton
        {
            internal static GUIStyle Style;
            internal static readonly GUIContent Content = new();
        }

        // A text button with its icon at the left: the text keeps its label for ScriptedInput and the Editor inspector.
        private static ChangesToken ClickUnFocus(Icon icon, string label)
        {
            if (Readout.Active) { Readout.Action(label); return ChangesToken.False; }
            bool scripted = ScriptedInput.OnButton(label);
#if UNITY_EDITOR
            if (!PaintingGameViewUI)
                return new ChangesToken(PegiEditorOnly.Click(TextAndTip(label)) | scripted).UnfocusOnChange(LatestInteractionEvent.Click);
#endif
            CheckLine();
            GUIStyle style = IconTextButton.Style ??= new GUIStyle(GUI.skin.button)
            {
                padding = new RectOffset(GUI.skin.button.padding.left + DEFAULT_BUTTON_SIZE, GUI.skin.button.padding.right,
                    GUI.skin.button.padding.top, GUI.skin.button.padding.bottom),
            };
            IconTextButton.Content.text = label;
            IconTextButton.Content.tooltip = null;
            bool clicked = BlurButton.Layout(IconTextButton.Content, style, false,
                GUILayout.Width(style.CalcSize(IconTextButton.Content).x), GUILayout.MinHeight(DEFAULT_BUTTON_SIZE));
            if (Event.current.type == EventType.Repaint)
            {
                Rect button = GUILayoutUtility.GetLastRect();
                Sprite sprite = icon.GetIcon();
                if (sprite)
                    DrawSprite(new Rect(button.x + GUI.skin.button.padding.left, button.y, DEFAULT_BUTTON_SIZE, button.height), sprite);
            }
            return new ChangesToken(clicked | scripted).UnfocusOnChange(LatestInteractionEvent.Click);
        }

        // Draws a (possibly atlas-packed) sprite fitted and centred in the area.
        private static void DrawSprite(Rect area, Sprite img)
        {
            var outer = UnityEngine.Sprites.DataUtility.GetOuterUV(img);
            Rect uv = Rect.MinMaxRect(outer.x, outer.y, outer.z, outer.w);
            float width = uv.width * img.texture.width;
            float height = uv.height * img.texture.height;
            float scale = Mathf.Min((area.width - 6) / width, (area.height - 4) / height);
            Rect image = new(area.center.x - width * scale * 0.5f,
                area.center.y - height * scale * 0.5f, width * scale, height * scale);

            if (img.packed)
            {
                if (img.packingRotation == SpritePackingRotation.FlipHorizontal || img.packingRotation == SpritePackingRotation.Rotate180)
                {
                    uv.x += uv.width;
                    uv.width = -uv.width;
                }
                if (img.packingRotation == SpritePackingRotation.FlipVertical || img.packingRotation == SpritePackingRotation.Rotate180)
                {
                    uv.y += uv.height;
                    uv.height = -uv.height;
                }
            }
            GUI.DrawTextureWithTexCoords(image, img.texture, uv, true);
        }

        private static class SpriteButton
        {
            internal static readonly GUIContent Content = new();
            internal static readonly System.Collections.Generic.Dictionary<int, GUILayoutOption[]> Layouts = new();
        }

        public static ChangesToken Click(Sprite img, string toolTip = null, int size = DEFAULT_BUTTON_SIZE)
        {
            if (Readout.Active) { Readout.Action(toolTip); return ChangesToken.False; }
            if (!img)
                return Click(img.GetTexture_orEmpty(), toolTip, size);
            if (currentMode == PegiPaintingMode.UI_Toolkit)
                return Toolkit.Click(img, toolTip, size);

            bool navigationIcon = img == Icon.Enter.GetIcon() || img == Icon.Exit.GetIcon() || img == Icon.ExitToList.GetIcon();
            if (BlurButton.NavigationStarted && !BlurButton.ExitNavigation && img == Icon.Enter.GetIcon())
            {
                BlurButton.NavigationHasIcon = false;
                return BlurButton.NavigationClick(toolTip).FeedChanges_Internal(LatestInteractionEvent.Click);
            }

            if (Styles.DecorateNavigationRows && BlurButton.NavigationStarted && !BlurButton.ExitNavigation)
            {
                if (Event.current.type == EventType.Repaint)
                {
                    DrawSprite(BlurButton.DrawNavigationIconBackground(BlurButton.NavigationIconRect), img);
                }
                return BlurButton.NavigationClick(toolTip).FeedChanges_Internal(LatestInteractionEvent.Click);
            }

            CheckLine();
            // The Back arrow of a page header (Icon.Exit) takes taps over at least EXIT_TAP_WIDTH; the arrow keeps its own
            // size and place at the left of that area (quiz, 2026-11-12, task 412: a header's Back is hit with a thumb).
            bool exitArrow = img == Icon.Exit.GetIcon() && !BlurButton.NavigationStarted;
            int layoutKey = exitArrow ? -size : size;
            if (!SpriteButton.Layouts.TryGetValue(layoutKey, out var layout))
            {
                layout = new[] { GUILayout.Width(exitArrow ? Mathf.Max(size + 5, EXIT_TAP_WIDTH) : size + 5), GUILayout.Height(size) };
                SpriteButton.Layouts.Add(layoutKey, layout);
            }
            SpriteButton.Content.tooltip = toolTip;
            bool clicked = navigationIcon
                ? BlurButton.LayoutPlain(SpriteButton.Content, Styles.ImageButton.Current, layout)
                : BlurButton.Layout(SpriteButton.Content, Styles.ImageButton.Current, false, layout);

            if (Event.current.type == EventType.Repaint)
            {
                Rect area = BlurButton.NavigationStarted ? BlurButton.NavigationIconRect : GUILayoutUtility.GetLastRect();
                if (exitArrow) area.width = size + 5;
                DrawSprite(area, img);
            }

            return clicked.FeedChanges_Internal(LatestInteractionEvent.Click);
        }

        public static ChangesToken Click(Texture img, int size = DEFAULT_BUTTON_SIZE)
        {
            if (Readout.Active) { Readout.Action(null); return ChangesToken.False; }

            if (!img) img = Icon.Empty.GetIcon().texture;

#if UNITY_EDITOR
            if (!PaintingGameViewUI)
                return PegiEditorOnly.Click(img, size);
#endif

            CheckLine();
            return BlurButton.Layout(ImageAndTip(img, null), GUI.skin.button, false, GUILayout.MaxWidth(size + 5), GUILayout.MaxHeight(size)).FeedChanges_Internal(LatestInteractionEvent.Click);

        }

        public static ChangesToken Click(Texture img, string toolTip, int size = DEFAULT_BUTTON_SIZE)
        {
            if (!img)
                img = Icon.Empty.GetIcon().texture;
            
            switch (currentMode) 
            {
                case PegiPaintingMode.GameViewGUI:
                    CheckLine();
                    return BlurButton.Layout(ImageAndTip(img, toolTip), GUI.skin.button, false, GUILayout.MaxWidth(size + 5), GUILayout.MaxHeight(size)).FeedChanges_Internal(LatestInteractionEvent.Click);
#if UNITY_EDITOR
                case PegiPaintingMode.EditorInspector:
                    return PegiEditorOnly.ClickImage(ImageAndTip(img, toolTip), size);
#endif

                case PegiPaintingMode.UI_Toolkit:
                    return Toolkit.Click(img, toolTip, size);

                case PegiPaintingMode.Readout:
                    Readout.Action(toolTip);
                    return ChangesToken.False;

                default: Debug.LogError(QcLog.CaseNotImplemented(currentMode)); return ChangesToken.False;
            }
        }

        public static ChangesToken Click(Texture img, string toolTip, int width, int height)
        {
            if (Readout.Active) { Readout.Action(toolTip); return ChangesToken.False; }
            if (!img) img = Icon.Empty.GetIcon().texture;

            var cnt = ImageAndTip(img, toolTip);

#if UNITY_EDITOR
            if (!PaintingGameViewUI)
                return PegiEditorOnly.ClickImage(cnt, width, height);
#endif
            CheckLine();
            return BlurButton.Layout(cnt, GUI.skin.button, false, GUILayout.MaxWidth(width), GUILayout.MaxHeight(height)).FeedChanges_Internal(LatestInteractionEvent.Click);
        }

        public static ChangesToken Click(this Icon icon, string toolTip, int width, int height)
        {
            if (!icon.TryGetTexture(out var tex))
                return icon.GetText().ClickUnFocus();

            return Click(tex.texture, toolTip, width, height);
        }

        public static ChangesToken Click(this Icon icon, System.Action onClick, string toolTip) => icon.Click(toolTip: toolTip).OnChanged(onClick);

        public static ChangesToken Click_Selected(this Icon icon)
        {
            using (SetBgColorDisposable(SELECTED_COLOR))
            {
                return icon.Click();
            }
        }

        public static ChangesToken Click_Selected(this Icon icon, System.Action onClick)
        {
            using (SetBgColorDisposable(SELECTED_COLOR))
            {
                return icon.Click().OnChanged(onClick);
            }
        }
        public static ChangesToken Click(this Icon icon, System.Action onClick)
        {
            var hint = onClick.Method.Name;
            if (hint.Contains("Inspect"))
                hint = icon.GetText().label;

            return icon.Click(toolTip: hint).OnChanged(onClick);
        }

        public static ChangesToken Click(this Icon icon)
        {
            if (!icon.TryGetTexture(out var tex))
                return icon.GetText().Click();
            
            return Click(tex, icon.GetText().label);
        }

        public static ChangesToken ClickUnFocus(this Icon icon)
        {
            if (!icon.TryGetTexture(out var tex))
                return icon.GetText().ClickUnFocus();

            return Click(tex, icon.GetText().label).UnfocusOnChange();
        }

        public static ChangesToken ClickUnFocus(this Icon icon, string toolTip, int size = DEFAULT_BUTTON_SIZE)
        {
            if (toolTip.IsNullOrEmpty())
                toolTip = icon.GetText().label;

            if (!icon.TryGetTexture(out var tex)) 
            {
                var label = icon.GetText();
                label.toolTip = toolTip;
                return label.ClickUnFocus();
            }

            return Click(tex, toolTip, size).UnfocusOnChange();
        }

        public static ChangesToken Click(this Icon icon, int size)
        {
            if (!icon.TryGetTexture(out var tex))
                return icon.GetText().Click();

            return Click(tex.texture, size);
        }

        public static ChangesToken Click(this Icon icon, string toolTip, int size = DEFAULT_BUTTON_SIZE)
        {
            if (!icon.TryGetTexture(out var tex))
                return icon.GetText(toolTip).Click();

            return Click(tex, toolTip, size);
        }

        public static ChangesToken Click(Color col)
        {
            using (SetBgColorDisposable(Color.clear))
            {
                using (SetGuiColorDisposable(col))
                {
                    return Icon.Empty.Click();
                }
            }
        }

        public static ChangesToken Ping(this ChangesToken onChange, Object objToPing) 
        {
            #if UNITY_EDITOR
                if (onChange.IgnoreChanges(LatestInteractionEvent.Click))
                {
                    UnityEditor.EditorGUIUtility.PingObject(objToPing);
                }
            #endif

            return onChange;
        }

        public static ChangesToken ClickHighlight(Object obj, int width = DEFAULT_BUTTON_SIZE) =>
           ClickHighlight(obj, Icon.Ping.GetIcon().texture, width).IgnoreChanges();

        public static ChangesToken ClickHighlight(Object obj, Texture tex, int width = DEFAULT_BUTTON_SIZE)
        {
#if UNITY_EDITOR
            if (obj && pegi.Click(tex, Msg.HighlightElement.GetText()).IgnoreChanges())
            {
                UnityEditor.EditorGUIUtility.PingObject(obj);
                return ChangesToken.True;
            }
#endif

            return ChangesToken.False;
        }

        public static ChangesToken ClickHighlight(Object obj, string hint, int width = DEFAULT_BUTTON_SIZE)
        {
#if UNITY_EDITOR
            if (obj && Icon.Ping.Click(hint).IgnoreChanges(LatestInteractionEvent.Click))
            {
                UnityEditor.EditorGUIUtility.PingObject(obj);
                return ChangesToken.True;
            }
#endif

            return ChangesToken.False;
        }

        public static StateToken isAttentionWrite (this INeedAttention attention, bool canBeNull = false) 
        {
            string warningMsg;

            if (attention.IsNullOrDestroyed_Obj())
            {
                if (canBeNull)
                    return StateToken.False;

                warningMsg = "Object is null";
            }
            else
                warningMsg = attention.NeedAttention();

            if (warningMsg != null)
            {
                if (Icon.Warning.Click("Copy to Clipboard"))
                    SetCopyPasteBuffer(warningMsg);

                warningMsg.PL(Styles.Text.Warning).Write();
                return StateToken.True;
            }

            return StateToken.False;
        }

        public static ChangesToken Click_Enter(this object target, string hint = null)
        {
            if (target is Sprite entrySprite && entrySprite)
                return Click(entrySprite, hint ?? Icon.Enter.GetText().label).UnfocusOnChange();

            if (!target.IsNullOrDestroyed_Obj() && target is IHaveIcon withIcon
                && withIcon.TryGetIcon(out Sprite sprite, out Icon fallbackIcon))
            {
                if (sprite)
                    return Click(sprite, hint ?? Icon.Enter.GetText().label).UnfocusOnChange();
                if (fallbackIcon != Icon.NO_ICON)
                    return fallbackIcon.ClickUnFocus(hint);
            }

            return Icon.Enter.ClickUnFocus(hint);
        }

        public static ChangesToken Click_Enter_Attention(this INeedAttention attention, Icon icon = Icon.Enter, string hint = "", bool canBeNull = true)
        {
            if (attention.IsNullOrDestroyed_Obj())
            {
                if (!canBeNull)
                    return Icon.Warning.ClickUnFocus("Object is null; {0}".F(hint));
            }
            else
            {
                var msg = attention.NeedAttention();
                if (msg != null)
                {
                    Icon.Warning.Draw(msg);
                    return attention.Click_Enter(hint);
                }
            }

            if (hint.IsNullOrEmpty())
                hint = icon.GetText().label;

            return icon == Icon.Enter ? attention.Click_Enter(hint) : icon.ClickUnFocus(hint);
        }

    
    }
}
