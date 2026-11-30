using QuizCanners.Utils;
using UnityEngine;

namespace QuizCanners.Inspect
{
    public static partial class pegi
    {
        private const int DEFAULT_TOGGLE_BUTTON_SIZE = 30;

        public static ChangesToken ToggleInt(ref int val)
        {
            if (Readout.Active) { Readout.Value("Value".PL(), val); return ChangesToken.False; }
            var before = val > 0;
            if (Toggle(ref before).FeedChanges_Toggle(before))
            {
                val = before ? 1 : 0;
                return ChangesToken.True;
            }
            return ChangesToken.False;
        }

        public static ChangesToken Toggle(ref bool val)
        {
            if (Readout.Active) { Readout.Value("Value".PL(), val); return ChangesToken.False; }
#if UNITY_EDITOR
            if (!PaintingGameViewUI)
                return PegiEditorOnly.Toggle(ref val);
#endif

            if (BlurButton.TryToggle(val, string.Empty, out bool clicked))
            {
                if (!clicked)
                    return ChangesToken.False;
                val = !val;
                return ChangesToken.True.FeedChanges_Toggle(val);
            }

            _START();
            val = GUILayout.Toggle(val, "", GUILayout.MaxWidth(30));
            return _END().FeedChanges_Toggle(val);

        }

        private static ChangesToken Toggle(ref bool val, Icon TrueIcon, Icon FalseIcon, string tip, int width, Styles.PegiGuiStyle style)
            {
            if (Readout.Active) { Readout.Value("Value".PL(), val); return ChangesToken.False; }
            return Toggle(ref val, TrueIcon.GetIcon(), FalseIcon.GetIcon(), tip, width, style.Current);
        }

        public static ChangesToken Toggle(ref bool val, Icon TrueIcon, Icon FalseIcon, string tip, int width = DEFAULT_BUTTON_SIZE)
            {
            if (Readout.Active) { Readout.Value("Value".PL(), val); return ChangesToken.False; }
            return Toggle(ref val, TrueIcon.GetIcon(), FalseIcon.GetIcon(), tip, width);
        }

        public static ChangesToken Toggle(ref bool val, Icon TrueIcon, Icon FalseIcon, GUIStyle style = null) {
            if (Readout.Active) { Readout.Value("Value".PL(), val); return ChangesToken.False; }
            return Toggle(ref val, TrueIcon.GetIcon(), FalseIcon.GetIcon(), "", DEFAULT_BUTTON_SIZE, style);
        }

        public static ChangesToken ToggleIcon(this Icon icon, bool isOn, System.Action<bool> onChanged)
        {
            if (Readout.Active) { Readout.Value("Toggle".PL(), isOn); return ChangesToken.False; }
            var changed = ChangeTrackStart();

            if (currentMode == PegiPaintingMode.GameViewGUI)
            {
                icon.Draw(24);
                bool value = isOn;
                if (ToggleIcon(ref value, icon.GetTranslations().text))
                    onChanged(value);
                return changed;
            }

            if (isOn)
                icon.Click_Selected(() => onChanged(false)).FeedChanges_Toggle(false);
            else
                icon.Click(() => onChanged(true)).FeedChanges_Toggle(true);

            return changed;
        }

        public static ChangesToken ToggleIcon(ref bool val, string toolTip = "Toggle On/Off", bool isRunning = true)
        {
            if (Readout.Active) { Readout.Value("Value".PL(), val); return ChangesToken.False; }
            if (BlurButton.TryToggle(val, toolTip, out bool clicked, isRunning))
            {
                if (!clicked.FeedChanges_Internal(LatestInteractionEvent.Click).FeedChanges_Toggle(!val))
                    return ChangesToken.False;
                val = !val;
                return ChangesToken.True;
            }

            using (SetBgColorDisposable(Color.clear))
            {
                return Toggle(ref val, Icon.True, Icon.False, toolTip, DEFAULT_TOGGLE_BUTTON_SIZE, Styles.ToggleButton);
            }
        }
    
        public static ChangesToken ToggleIcon(this TextLabel label, ref bool val, bool hideTextWhenTrue = false, bool isRunning = true)
        {
            if (currentMode == PegiPaintingMode.Readout)
            {
                Readout.Value(label, val);
                return ChangesToken.False;
            }

            var changed = ChangeTrackStart();

            ToggleIcon(ref val, label.toolTip, isRunning);

            if ((!val || !hideTextWhenTrue))
            {
                label.style = Styles.ToggleLabel(val);
                if (label.ClickLabel().FeedChanges_Toggle(!val))
                {
                    val = !val;
                }
            }

            return changed;
        }

        public static ChangesToken Toggle_Sprite_Icon(this TextLabel label, ref bool val, Sprite sprite, Icon fallbackIcon = Icon.NO_ICON)
        {
            if (Readout.Active) { Readout.Value(label, val); return ChangesToken.False; }
            var changed = ToggleIcon(ref val, label.toolTip);
            if (sprite)
                Draw(sprite, 24);
            else if (fallbackIcon != Icon.NO_ICON)
                fallbackIcon.Draw(24);

            label.style = Styles.ToggleLabel(val);
            if (label.ClickLabel().FeedChanges_Toggle(!val))
            {
                val = !val;
                changed |= ChangesToken.True;
            }
            return changed;
        }

        public static ChangesToken ToggleIconConfirm(this TextLabel label, ref bool val, string confirmationTag, string tip = null, bool hideTextWhenTrue = false)
        {
            if (Readout.Active) { Readout.Value(label, val); return ChangesToken.False; }
            var changed = ChangeTrackStart();
            using (SetBgColorDisposable(Color.clear))
            {
                if (ToggleConfirmButton(val, confirmationTag, tip, label.label).FeedChanges_Toggle(!val))
                    val = !val;
            }

            if (!ConfirmationDialogue.IsRequestedFor(confirmationTag) && (!val || !hideTextWhenTrue))
            {
                label.style = Styles.ToggleLabel(val);
                if (label.ClickLabelConfirm(confirmationTag: confirmationTag).FeedChanges_Toggle(!val))
                    val = !val;
            }
            else
                // The icon and label have separate confirmation slots, even when the
                // pending icon prompt (or hideTextWhenTrue) hides the label.
                ConfirmationDialogue.NextControl();

            return changed;
        }

        private static ChangesToken ToggleConfirmButton(bool isOn, string confirmationTag, string toolTip, string caption)
        {
            ConfirmationDialogue.NextControl();
            if (ConfirmationDialogue.IsRequestedFor(confirmationTag))
                return ConfirmClick();

            var icon = isOn ? Icon.True : Icon.False;
            ChangesToken click = BlurButton.TryToggle(isOn, toolTip, out bool clicked)
                ? clicked.FeedChanges_Internal(LatestInteractionEvent.Click).UnfocusOnChange()
                : icon.ClickUnFocus(toolTip, DEFAULT_TOGGLE_BUTTON_SIZE);
            if (click)
                ConfirmationDialogue.Request(confirmationTag, null,
                    toolTip.IsNullOrEmpty() ? icon.GetTranslations().text : toolTip, caption);
            return ChangesToken.False;
        }

        private static ChangesToken Toggle(ref bool val, Sprite TrueIcon, Sprite FalseIcon, string tip, int width = DEFAULT_BUTTON_SIZE, GUIStyle style = null)
        {
            if (Readout.Active) { Readout.Value("Value".PL(), val); return ChangesToken.False; }
            var icon = val ? TrueIcon : FalseIcon;

            if (currentMode == PegiPaintingMode.GameViewGUI)
            {
                if (icon) Draw(icon, 24);
                return ToggleIcon(ref val, tip);
            }

            if (ClickImage(ImageAndTip(icon ? icon.texture : null, tip), width, style).FeedChanges_Toggle(!val))
            {
                val = !val;
                return ChangesToken.True;
            }
            return ChangesToken.False;
        }

        private static ChangesToken Toggle(ref bool val, Texture2D TrueIcon, Texture2D FalseIcon, string tip, int width = DEFAULT_BUTTON_SIZE, GUIStyle style = null)
        {
            if (Readout.Active) { Readout.Value("Value".PL(), val); return ChangesToken.False; }
            if (currentMode == PegiPaintingMode.GameViewGUI)
            {
                var icon = val ? TrueIcon : FalseIcon;
                if (icon) Draw(icon, 24);
                return ToggleIcon(ref val, tip);
            }

            if (ClickImage(ImageAndTip(val ? TrueIcon : FalseIcon, tip), width, style).FeedChanges_Toggle(!val))
            {
                val = !val;
                return ChangesToken.True;
            }
            return ChangesToken.False;
        }

        public static ChangesToken Toggle(this Texture img, ref bool val)
        {
            if (Readout.Active) { Readout.Value("Value".PL(), val); return ChangesToken.False; }
            Draw(img, 25);
            return Toggle(ref val);
        }

        public static ChangesToken ToggleInt(this TextLabel text, ref int val)
        {
            if (Readout.Active) { Readout.Value(text, val); return ChangesToken.False; }
            Write(text);
            return ToggleInt(ref val);
        }

        public static ChangesToken Toggle(this TextLabel text, ref bool val)
        {
            if (Readout.Active) { Readout.Value(text, val); return ChangesToken.False; }
            Write(text);
            return Toggle(ref val);
        }

        public static ChangesToken Toggle_CompileDirective(string text, string keyword)
        {
            if (Readout.Active) return ChangesToken.False;
    
#if UNITY_EDITOR
            var val = QcUnity.GetPlatformDirective(keyword);

            if (text.PL().ToggleIconConfirm(ref val, confirmationTag: keyword, tip: "Changing Compile directive will force scripts to recompile. {0} {1}? ".F(val ? "Disable" : "Enable", keyword)))
                QcUnity.SetPlatformDirective(keyword, val);
#endif

            return ChangesToken.False;
        }

        public static ChangesToken Toggle_CompileDirective(string text, string keyword, bool expectedValue)
        {
            if (Readout.Active) return ChangesToken.False;
#if UNITY_EDITOR
            var val = QcUnity.GetPlatformDirective(keyword);

            (expectedValue == val ? Icon.Done : Icon.Warning).Draw();

            if (text.PL().ToggleIconConfirm(ref val, confirmationTag: keyword, tip: "Changing Compile directive will force scripts to recompile. {0} {1}? ".F(val ? "Disable" : "Enable", keyword)))
                QcUnity.SetPlatformDirective(keyword, val);
#endif

            return ChangesToken.False;
        }

        public static bool Toggle_DefaultInspector(Object target)
        {
#if UNITY_EDITOR

            if (!PaintingGameViewUI)
                return PegiEditorOnly.ToggleDefaultInspector(target);
#endif

            return ChangesToken.False;
        }



    }
}
