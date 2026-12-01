using QuizCanners.Utils;
using UnityEngine;



#if UNITY_EDITOR
using  UnityEditor;
#endif

// ReSharper disable InconsistentNaming
#pragma warning disable IDE0011 // Add braces
#pragma warning disable IDE0008 // Use explicit type

namespace QuizCanners.Inspect
{
    public static partial class pegi
    {
        private static readonly TextToken TEXT_TOK = new();

        private static readonly GUIContent _textAndToolTip = new();
        internal static GUIContent ToGUIContext(this TextLabel text)
        {
            _textAndToolTip.text = text.label;
            _textAndToolTip.tooltip = text.toolTip;
            return _textAndToolTip;
        }

        public static TextLabel ConstL(this string label, Styles.PegiGuiStyle style)
        {
            var pgi = new TextLabel(label, style: style);
            if (Readout.Active) return pgi; // Width is layout only; GUI.skin is unavailable outside OnGUI.

            pgi.width = 10 + Mathf.CeilToInt(GUI.skin.label.CalcSize(pgi.ToGUIContext()).x);
            pgi.automaticWidth = true;

            return pgi;
        }
        public static TextLabel ConstL(this string label, string toolTip = null, Styles.PegiGuiStyle style = null) 
        {
            var pgi = new TextLabel(label, toolTip: toolTip, style: style);
            if (Readout.Active) return pgi; // Width is layout only; GUI.skin is unavailable outside OnGUI.

            pgi.width = 5 + Mathf.CeilToInt(GUI.skin.label.CalcSize(pgi.ToGUIContext()).x) + IndentLevel * 10;
            pgi.automaticWidth = true;

            return pgi;
        }

        public static TextLabel PL(this string label, float widthFraction) => new(label, null, Mathf.FloorToInt(widthFraction * Screen.width), null);
        public static TextLabel PL(this string label, int width) => new(label, null, width, null);
        public static TextLabel PL(this string label, Styles.PegiGuiStyle style) => new(label, null, -1, style);
        public static TextLabel PL(this string label, int width, Styles.PegiGuiStyle style) => new(label, null, width, style);
        public static TextLabel PL(this string label, string toolTip, float widthFraction, Styles.PegiGuiStyle style = null) => new(label, toolTip, Mathf.FloorToInt(widthFraction * Screen.width), style);
        public static TextLabel PL(this string label, string toolTip = null, int width = -1, Styles.PegiGuiStyle style = null) => new(label, toolTip, width, style);

        public static TextToken Write(this TextLabel label)
        {
            return label.TryWrite();
        }
        public static TextToken Write_Selected(this TextLabel label)
        {
            using (SetBgColorDisposable(SELECTED_COLOR))
            {
                label.style = Styles.Text.Selected;
                return label.TryWrite();
            }
        }
        internal static TextToken Write(TextLabel label, float defaultWidthFraction)
        {
            label.FallbackWidthFraction = defaultWidthFraction;
            return label.TryWrite();
        }

        public struct TextLabel
        {
            internal string label;
            internal string key;
            internal bool secret;
           
            private int _width;
            internal bool automaticWidth;
            internal int width
            {
                readonly get => _width;
                set { _width = value; automaticWidth = false; }
            }
            internal string toolTip;
            internal Styles.PegiGuiStyle style;

            internal System.Func<string> FallbackHint 
            { 
                set 
                {
                    if (!GotToolTip)
                        toolTip = value.Invoke();
                } 
            }

            internal int FallbackWidth
            {
                set
                {
                    if (!GotWidth)
                        width = value;
                }
            }

            internal float FallbackWidthFraction
            {
                set 
                {
                    if (!GotWidth)
                        width = Mathf.FloorToInt(value * Screen.width);
                }
            }

            public TextLabel ApproxWidth() 
            {
                if (!Readout.Active && GotWidth == false)
                {
                    width = Utils.GuiMaxWidthFrom(label);
                    automaticWidth = true;
                }
                return this;
            }

            internal readonly bool IsInitialized => !label.IsNullOrEmpty();
            internal readonly bool GotWidth => width > 0;
            internal readonly bool GotToolTip => !toolTip.IsNullOrEmpty();
            internal readonly bool GotStyle => style != null;

            // ConstL's initial size uses the skin label; navigation and toggles assign
            // their own (often larger) style later. Explicit caller widths stay fixed.
            internal readonly int WidthForStyle(GUIStyle actualStyle, bool ellipsisMargin = false)
            {
                if (!automaticWidth || !GotWidth)
                    return width;

                return Mathf.Max(width, Utils.ContentWidth(this.ToGUIContext(), actualStyle, ellipsisMargin));
            }

            public override readonly string ToString() => label;

            public readonly bool TryGetLabel(out string label)
            {
                label = this.label;
                return true;
            }

            public TextToken TryWrite() 
            {
                if (IsInitialized == false)
                    return TEXT_TOK;

                if (currentMode == PegiPaintingMode.Readout)
                {
                    Readout.Text(this);
                    return TEXT_TOK;
                }

                style ??= Styles.Text.Normal;

                using (TintLabel())
                {
                    if (GotWidth)
                        Write(label, toolTip, currentMode == PegiPaintingMode.GameViewGUI ? WidthForStyle(style.Current) : width, style);
                    else
                        Write(label, toolTip, style);
                }

                return TEXT_TOK;
            }

            internal TextLabel(string label, string toolTip = null, int width = -1, Styles.PegiGuiStyle style = null) 
            {
                this.label = label;
                key = null;
                secret = false;
                this.toolTip = toolTip;
                _width = width;
                automaticWidth = false;
                this.style = style;
            }

            private static TextToken Write(string text, string toolTip, int width, Styles.PegiGuiStyle style)
            {

                textAndTip.text = text;
                textAndTip.tooltip = toolTip;

                switch (currentMode)
                {
                    #if UNITY_EDITOR
                    case PegiPaintingMode.EditorInspector:
                        PegiEditorOnly.Write(textAndTip, width, style.Current);
                        return TEXT_TOK;
                    #endif

                    case PegiPaintingMode.GameViewGUI:
                        CheckLine();
                        GUILayout.Label(textAndTip, style.Current, GUILayout.MaxWidth(width));
                        return TEXT_TOK;

                    case PegiPaintingMode.UI_Toolkit:
                        Toolkit.Write(text, toolTip, width, style);
                        return TEXT_TOK;

                    case PegiPaintingMode.Readout:
                        Readout.Text(text);
                        return TEXT_TOK;

                    default: Debug.LogError(QcLog.CaseNotImplemented(currentMode)); return TEXT_TOK;
                }
            }

            private static TextToken Write(string text, string toolTip, Styles.PegiGuiStyle style)
            {
                textAndTip.text = text;
                textAndTip.tooltip = toolTip;


                switch (currentMode)
                {
#if UNITY_EDITOR
                    case PegiPaintingMode.EditorInspector:
                        PegiEditorOnly.Write(textAndTip, style.Current);
                        return TEXT_TOK;
#endif

                    case PegiPaintingMode.GameViewGUI:
                        CheckLine();
                        GUILayout.Label(textAndTip, style.Current);
                        return TEXT_TOK;

                    case PegiPaintingMode.UI_Toolkit:
                        Toolkit.Write(text, toolTip, style);
                        return TEXT_TOK;

                    case PegiPaintingMode.Readout:
                        Readout.Text(text);
                        return TEXT_TOK;

                    default: Debug.LogError(QcLog.CaseNotImplemented(currentMode)); return TEXT_TOK;
                }
            }


            internal static TextToken Write(string text, string toolTip)
            {

                textAndTip.text = text;
                textAndTip.tooltip = toolTip;

                switch (currentMode)
                {
#if UNITY_EDITOR
                    case PegiPaintingMode.EditorInspector:
                        PegiEditorOnly.Write(textAndTip);
                        return TEXT_TOK;
#endif

                    case PegiPaintingMode.GameViewGUI:
                        CheckLine();
                        GUILayout.Label(textAndTip, Utils.GuiMaxWidthOption);
                        return TEXT_TOK;

                    case PegiPaintingMode.UI_Toolkit:
                        Toolkit.Write(text, toolTip);
                        return TEXT_TOK;

                    case PegiPaintingMode.Readout:
                        Readout.Text(text);
                        return TEXT_TOK;

                    default: Debug.LogError(QcLog.CaseNotImplemented(currentMode)); return TEXT_TOK;
                }
            }

            private static TextToken Write(string text, string toolTip, int width)
            {

                textAndTip.text = text;
                textAndTip.tooltip = toolTip;

                switch (currentMode)
                {
#if UNITY_EDITOR
                    case PegiPaintingMode.EditorInspector:
                        PegiEditorOnly.Write(textAndTip, width);
                        return TEXT_TOK;
#endif

                    case PegiPaintingMode.GameViewGUI:
                        CheckLine();
                        GUILayout.Label(textAndTip, GUILayout.MaxWidth(width));
                        return TEXT_TOK;

                    case PegiPaintingMode.UI_Toolkit:
                        Toolkit.Write(text, toolTip);
                        return TEXT_TOK;

                    case PegiPaintingMode.Readout:
                        Readout.Text(text);
                        return TEXT_TOK;

                    default: Debug.LogError(QcLog.CaseNotImplemented(currentMode)); return TEXT_TOK;
                }
            }
        }

        public class TextToken 
        {
            internal TextToken() { }
        }

        #region GUI Contents
        private static readonly GUIContent imageAndTip = new();

        private static GUIContent ImageAndTip(Texture tex, string toolTip)
        {
            imageAndTip.image = tex;
            imageAndTip.tooltip = toolTip;
            return imageAndTip;
        }

        private static readonly GUIContent textAndTip = new();

        private static GUIContent TextAndTip(string text)
        {
            textAndTip.text = text;
            textAndTip.tooltip = null;
            return textAndTip;
        }

        private static GUIContent TextAndTip(TextLabel text)
        {
            textAndTip.text = text.label;
            textAndTip.tooltip = text.toolTip;
            return textAndTip;
        }

        #endregion

        #region Unity Object

        public static TextToken Write<T>(T field) where T : Object
        {
#if UNITY_EDITOR
            if (!PaintingGameViewUI)
                PegiEditorOnly.Write(field);
#endif

            return  TEXT_TOK;
        }

        public static TextToken Write<T>(this TextLabel label, T field) where T : Object
        {
            Write(label);
            return Write(field);

        }

        public static TextToken Draw(Sprite sprite, int width = DEFAULT_BUTTON_SIZE, bool alphaBlend = true) =>
            Draw(sprite, Color.white, width: width, alphaBlend: alphaBlend);

        private static Color SELECTED_COLOR = new(0.27f, 0.37f, 0.48f, 1f);

        public static TextToken Draw_Selected(Sprite sprite, int width = DEFAULT_BUTTON_SIZE, bool alphaBlend = true) =>
            Draw_Selected(sprite.GetTexture_orEmpty(), width, alphaBlend: alphaBlend);

        public static TextToken Draw(Sprite sprite, Color color, int width = DEFAULT_BUTTON_SIZE, bool alphaBlend = true)
        {
            if (Readout.Active) return TEXT_TOK; // An image says nothing in text.
            if (!sprite)
            {
                Icon.Empty.Draw(width);
                return TEXT_TOK;
            }

            CheckLine();

            Rect c = sprite.textureRect;

            float max = Mathf.Max(c.width, c.height);

            float scale = width / max;
            float spriteW = c.width * scale;
            float spriteH = c.height * scale;
            bool useNavigationSlot = Styles.DecorateNavigationRows && BlurButton.NavigationStarted && !BlurButton.ExitNavigation;
            bool repaint = Event.current.type == EventType.Repaint;
            Rect rect = useNavigationSlot ? BlurButton.NavigationIconRect
                : GUILayoutUtility.GetRect(spriteW, spriteH, GUILayout.ExpandWidth(false));
            if (BlurButton.NavigationStarted)
            {
                BlurButton.NavigationHasIcon = true;
                Rect iconRect = useNavigationSlot && repaint
                    ? BlurButton.DrawNavigationIconBackground(BlurButton.NavigationIconRect)
                    : BlurButton.NavigationIconRect;
                if (useNavigationSlot && repaint)
                    iconRect = new Rect(iconRect.x + iconRect.width * 0.1f, iconRect.y + iconRect.height * 0.1f,
                        iconRect.width * 0.8f, iconRect.height * 0.8f);
                float iconScale = iconRect.width / Mathf.Max(spriteW, spriteH);
                rect = new Rect(iconRect.center.x - spriteW * iconScale * 0.5f,
                    iconRect.center.y - spriteH * iconScale * 0.5f, spriteW * iconScale, spriteH * iconScale);
            }

            if (!repaint)
                return TEXT_TOK;

            if (sprite.packed)
            {
                var tex = sprite.texture;
                c.xMin /= tex.width;
                c.xMax /= tex.width;
                c.yMin /= tex.height;
                c.yMax /= tex.height;

                using (SetGuiColorDisposable(color))
                {
                    GUI.DrawTextureWithTexCoords(rect, tex, c, alphaBlend);
                }
                return TEXT_TOK;
            }

            GUI.DrawTexture(rect, sprite.texture, ScaleMode.ScaleToFit, alphaBlend, 1, color,
                Vector4.zero, Vector4.zero);

            return TEXT_TOK;
        }

        public sealed class HeartbeatState
        {
            private float _previousTimeSinceLastOne;
            private bool _hasPreviousTime;
            private readonly Gate.UnityTimeSinceStartup _sinceReceived = new();

            internal Color GetColor(float timeSinceLastOne, Color heartbeatColor)
            {
                if (float.IsNaN(timeSinceLastOne) || float.IsInfinity(timeSinceLastOne))
                {
                    if (Event.current.type == EventType.Repaint)
                    {
                        _hasPreviousTime = false;
                        _sinceReceived.ValueIsDefined = false;
                    }
                    return Color.black;
                }

                timeSinceLastOne = Mathf.Max(0, timeSinceLastOne);

                // Layout must not consume a new heartbeat before the visible pass.
                if (Event.current.type == EventType.Repaint)
                {
                    if (_hasPreviousTime && _previousTimeSinceLastOne > timeSinceLastOne)
                        _sinceReceived.Start();

                    _previousTimeSinceLastOne = timeSinceLastOne;
                    _hasPreviousTime = true;

                    if (timeSinceLastOne < 60)
                        RepaintEditor();
                }

                float pulseAge = timeSinceLastOne;
                if (_sinceReceived.TryPeekElapsed(out float sinceReceived))
                    pulseAge = Mathf.Min(pulseAge, sinceReceived);

                float pulse = 1f - Mathf.Clamp01(pulseAge * 3f);
                Color color = Color.Lerp(GetHeartbeatColor(timeSinceLastOne, heartbeatColor),
                    Color.Lerp(heartbeatColor, Color.white, 0.75f), pulse);
                color.a *= Mathf.Lerp(0.5f, 1f, pulse);
                return color;
            }
        }

        public static TextToken HeartBeat(HeartbeatState heartbeatState, float timeSinceLastOne,
            int width = DEFAULT_BUTTON_SIZE) =>
            HeartBeat(heartbeatState, timeSinceLastOne, Icon.Empty, Color.green, width);

        public static TextToken HeartBeat(HeartbeatState heartbeatState, float timeSinceLastOne, Color heartbeatColor,
            int width = DEFAULT_BUTTON_SIZE) =>
            HeartBeat(heartbeatState, timeSinceLastOne, Icon.Empty, heartbeatColor, width);

        public static TextToken HeartBeat(HeartbeatState heartbeatState, float timeSinceLastOne, Icon icon,
            int width = DEFAULT_BUTTON_SIZE) =>
            HeartBeat(heartbeatState, timeSinceLastOne, icon, Color.green, width);

        public static TextToken HeartBeat(HeartbeatState heartbeatState, float timeSinceLastOne, Icon icon,
            Color heartbeatColor, int width = DEFAULT_BUTTON_SIZE) =>
            HeartBeat(heartbeatState, timeSinceLastOne, icon.GetIcon(), heartbeatColor, width);

        public static TextToken HeartBeat(HeartbeatState heartbeatState, float timeSinceLastOne, Sprite icon,
            int width = DEFAULT_BUTTON_SIZE) =>
            HeartBeat(heartbeatState, timeSinceLastOne, icon, Color.green, width);

        public static TextToken HeartBeat(HeartbeatState heartbeatState, float timeSinceLastOne, Sprite icon,
            Color heartbeatColor, int width = DEFAULT_BUTTON_SIZE) =>
            Draw(icon, heartbeatState.GetColor(timeSinceLastOne, heartbeatColor), width);

        private static Color GetHeartbeatColor(float timeSinceLastOne, Color heartbeatColor)
        {
            if (float.IsNaN(timeSinceLastOne) || float.IsPositiveInfinity(timeSinceLastOne))
                return Color.black;

            timeSinceLastOne = Mathf.Max(0, timeSinceLastOne);

            if (timeSinceLastOne <= 1)
                return Color.Lerp(heartbeatColor, Color.grey, timeSinceLastOne);

            if (timeSinceLastOne <= 10)
                return Color.Lerp(Color.grey, Color.blue, Mathf.InverseLerp(1, 10, timeSinceLastOne));

            return Color.Lerp(Color.blue, Color.black, Mathf.InverseLerp(10, 60, timeSinceLastOne));
        }


        public static TextToken Draw_Selected(Texture tex, int width = DEFAULT_BUTTON_SIZE, bool alphaBlend = true)
        {
            using (SetBgColorDisposable(SELECTED_COLOR))
                Click(tex, width);
            return TEXT_TOK;
        }

        public static TextToken Draw(this TextLabel text, Texture image, bool alphaBlend = false) 
        {
            text.Write().NL();
            var ret = Draw(image, width: Screen.width, alphaBlend: alphaBlend);
            NL();
            return ret;
        }

        public static TextToken Draw(Texture img, int width = DEFAULT_BUTTON_SIZE, bool alphaBlend = false)
        {
            if (Readout.Active) return TEXT_TOK; // An image says nothing in text.
            if (!img)
                return TEXT_TOK;

#if UNITY_EDITOR
            if (!PaintingGameViewUI)
            {
                PegiEditorOnly.Draw(img, width, alphaBlend: alphaBlend);
                return TEXT_TOK;
            }
#endif
            
            SetBgColor(Color.clear);
            Click(img, width);
            RestoreBGColor();
            
            return TEXT_TOK;
        }

        public static TextToken Draw(Texture img, string toolTip, int width = DEFAULT_BUTTON_SIZE)
        {
            if (Readout.Active) return TEXT_TOK; // An image says nothing in text.
#if UNITY_EDITOR
            if (!PaintingGameViewUI)
            {
                PegiEditorOnly.Draw(img, toolTip, width, width);
                return TEXT_TOK;
            }
#endif

            SetBgColor(Color.clear);
            Click(img, toolTip, width, width);
            RestoreBGColor();
            
            return TEXT_TOK;
        }

        public static TextToken Draw(Texture img, string toolTip, int width, int height)
        {
            if (Readout.Active) return TEXT_TOK; // An image says nothing in text.

#if UNITY_EDITOR
            if (!PaintingGameViewUI)
            {
                PegiEditorOnly.Draw(img, toolTip, width, height);
                return TEXT_TOK;
            }
#endif

            SetBgColor(Color.clear);
            Click(img, toolTip, width, height);
            RestoreBGColor();
            return TEXT_TOK;
        }

        #endregion

        #region Icon

        public static TextToken Draw_Selected(this Icon icon, int size = DEFAULT_BUTTON_SIZE) => Draw_Selected(icon.GetIcon(), size, alphaBlend: true);

        public static TextToken Draw(this Icon icon, int size = DEFAULT_BUTTON_SIZE) => Draw(icon.GetIcon(), size, alphaBlend: true);

        public static TextToken Draw(this Icon icon, string toolTip, int size = DEFAULT_BUTTON_SIZE) => Readout.Active ? TEXT_TOK : Draw(icon.GetIcon().texture, toolTip, size);

        public static TextToken Write(this Icon icon, string toolTip, int width, int height) => Readout.Active ? TEXT_TOK : Draw(icon.GetIcon().texture, toolTip, width, height);

        #endregion

        #region String

        public static TextToken WriteBig(this TextLabel text, string contents)
        {
            text.NL();
            contents.PL().WriteBig();
            NL();
            return TEXT_TOK;
        }

        public static TextToken WriteBig(this TextLabel text, TextLabel contents)
        {
            text.NL();
            contents.WriteBig();
            NL();
            return TEXT_TOK;
        }

        public static TextToken WriteBig(this TextLabel text)
        {
            text.style = Styles.Text.Overflow;
            text.Write();
            NL();
            return TEXT_TOK;
        }

        public static ChangesToken Write_ForCopy(this TextLabel text, bool showCopyButton = false, bool writeAsEditField = false)
        {
#if UNITY_EDITOR
            if (!PaintingGameViewUI && !writeAsEditField)
                PegiEditorOnly.Write_ForCopy(text);
            else
#endif
            {
                var tmp = text.label;
                Edit(ref tmp);
            }

            if (showCopyButton && Icon.Copy.Click("Copy text to clipboard"))
                SetCopyPasteBuffer(text.label);

            return ChangesToken.False;
        }

        public static ChangesToken Write_ForCopy(this TextLabel text, int width, bool showCopyButton = false)
        {
#if UNITY_EDITOR
            if (!PaintingGameViewUI)
                PegiEditorOnly.Write_ForCopy(text);
            else
#endif
            {
                var tmp = text.label;
                Edit(ref tmp);
            }

            if (showCopyButton && Icon.Copy.Click("Copy text to clipboard"))
                SetCopyPasteBuffer(text.label);

            return ChangesToken.False;

        }

        public static ChangesToken Write_ForCopy(this TextLabel label, string value, bool showCopyButton = false)
        {
            if (!label.TryGetLabel(out var hint))
                hint = "Unlabeled buffer";

            Write(label, 0.33f);
            var ret = Edit(ref value);

            if (showCopyButton && Icon.Copy.Click("Copy {0} to clipboard".F(label)))
                SetCopyPasteBuffer(value, hint);

            return ret;

        }

        private const int TEXT_LINE_HEIGHT = 17;

        public static ChangesToken Write_ForCopy_Big(this TextLabel value, bool showCopyButton = false, int lines = 5)
        {

            var text = value.label;
            if (showCopyButton)
                WriteCopyTextButton();// && "Copy text to clipboard".PL().Click().Nl())
            
            bool tooLong = text.Length > 2000;

            if (PaintingGameViewUI && !text.IsNullOrEmpty() && (tooLong || ContainsAtLeast(value.label, '\n', 5)))
            {// Due to MGUI BUG
                var toShow = text.FirstLine();
                if (toShow.Length > 50)
                    toShow = toShow[..50] + "...";

                ".....   Big Text Has Many Lines: {0}".F(toShow).PL().Write().NL();
                WriteCopyTextButton();
            }
            else
            {
                return Edit_Big(ref text, height: lines * TEXT_LINE_HEIGHT);

            }
            return ChangesToken.False;

            void WriteCopyTextButton()
            {
                if ("Copy text to clipboard".PL().Click().NL())
                    SetCopyPasteBuffer(text);
            }


        }

        public static ChangesToken Write_ForCopy_Big(this TextLabel label, string value, bool showCopyButton = false, int lines = 5)
        {
            if (!label.TryGetLabel(out var hint))
                hint = "Unlabeled buffer";

            Write(label, 0.33f);

            if (showCopyButton && Icon.Copy.Click("Copy text to clipboard"))
                SetCopyPasteBuffer(value, hint);

            NL();

            if (PaintingGameViewUI && !value.IsNullOrEmpty() && ContainsAtLeast(value, '\n', 5)) // Due to MGUI BUG
                ".....   Big Text Has Many Lines: {0}".F(value.FirstLine()).PL().Write();
            else
                return Edit_Big(ref value, lines * TEXT_LINE_HEIGHT);

            return ChangesToken.False;
        }

        private static string _copyPasteCached;
        private static Gate.Frame _copyPasteBufferCheck = new();

        public static string CopyPasteBuffer 
        {
            get
            {
                if (_copyPasteBufferCheck.TryConsume())
                    _copyPasteCached = GUIUtility.systemCopyBuffer;

                return _copyPasteCached;
            }
            set
            {
                _copyPasteBufferCheck.TryConsume();
                GUIUtility.systemCopyBuffer = value;
                _copyPasteCached = value;
            }
        }

        // Host applications can present completed copy actions in their own feedback UI.
        public static System.Action CopyCompleted;

        public static void SetCopyPasteBuffer(string value, string hint = "", bool sendNotificationIn3Dview = true)
        {
            CopyPasteBuffer = value;

            if (sendNotificationIn3Dview)
            {
                if (CopyCompleted != null) CopyCompleted();
                else GameView.ShowNotification("{0} Copied to clipboard".F(hint));
            }
        }

        private static bool ContainsAtLeast(string text, char symbols = '\n', int occurances = 1)
        {

            if (text.IsNullOrEmpty())
                return false;

            foreach (var c in text)
            {
                if (c == symbols)
                {
                    occurances--;
                    if (occurances <= 0)
                        return true;
                }
            }

            return false;
        }


        #endregion

        #region Warning & Hints
        public static TextToken Write(System.Exception ex)
        {
            ex.ToString().PL().WriteWarning();
            if ("Log".PL().Click())
                Debug.LogException(ex);
            NL();
            return TEXT_TOK;
        }

        public static TextToken WriteWarning(this TextLabel text)
        {
            if (Readout.Active) { NL(); Readout.Warning(text); NL(); return TEXT_TOK; } // No icon or Copy button in text.
            NL();
            Icon.Warning.Draw();
            // The message fills the row, so Copy sits at its right end, apart from the alert (operator, 2026-10-17).
            text.width = -1;
            text.style = Styles.Text.Overflow;
            text.Write();
            if (Icon.Copy.Click("Copy message to clipboard"))
                SetCopyPasteBuffer(text.label);
            NL();
            return TEXT_TOK;
        }

        public static TextToken Write_Hint(this TextLabel text, bool startNewLineAfter = true)
        {
            if (Readout.Active)
            {
                Readout.Text(text);
                if (startNewLineAfter)
                    NL();
                return TEXT_TOK;
            }
#if UNITY_EDITOR
            if (!PaintingGameViewUI)
            {
                PegiEditorOnly.WriteHint(text, MessageType.Info);
                if (startNewLineAfter)
                    NL();
                return TEXT_TOK;
            }
#endif

            CheckLine();
            GUILayout.Label(text.label, Styles.Text.Hint.Current, Utils.GuiMaxWidthOption);
            if (startNewLineAfter)
                NL();

            return TEXT_TOK;
        }
        
        public static StateToken WriteOneTimeHint(this TextLabel text, string key)
        {

            if (PlayerPrefs.GetInt(key) != 0) return StateToken.False;

            NL();

#if UNITY_EDITOR
            if (!PaintingGameViewUI)
            {
                PegiEditorOnly.WriteHint(text, MessageType.Info);
            }
            else
#endif
            {
                CheckLine();
                GUILayout.Label(text.label, Styles.Text.Hint.Current, Utils.GuiMaxWidthOption);
            }

            if (Icon.Done.ClickUnFocus("Got it").NL()) 
                QcPlayerPrefs.SetInt(key, 1);

            return StateToken.True;
        }

        #endregion

        #region Progress Bar


        private const int PROGRESS_BAR_HEIGHT = 22;
        private const int PROGRESS_BAR_ICON_WIDTH = PROGRESS_BAR_HEIGHT + 5;
        private static readonly GUILayoutOption _progressBarIconMaxWidth = GUILayout.MaxWidth(PLAYTIME_GUI_WIDTH + PROGRESS_BAR_ICON_WIDTH);
        private static readonly GUIContent _progressBarText = new();

        public static TextToken DrawProgressBar(this TextLabel text, float value01, bool addPercentage = false)
            => DrawProgressBar(text, value01, addPercentage, null);

        private static TextToken DrawProgressBar(TextLabel text, float value01, bool addPercentage, Icon? icon, bool dimmed = false)
        {
            int hundred = Mathf.FloorToInt(value01 * 100);

            
            CheckLine();

            var rect = GUILayoutUtility.GetRect(1, PROGRESS_BAR_HEIGHT, GUILayout.ExpandWidth(true),
                icon.HasValue ? _progressBarIconMaxWidth : Utils.GuiMaxWidthOption);

            if (Event.current.type != EventType.Repaint)
                return TEXT_TOK;

            if (icon.HasValue)
            {
                float iconWidth = Mathf.Min(PROGRESS_BAR_ICON_WIDTH, rect.width);
                if (icon.Value.TryGetTexture(out var sprite))
                    DrawSprite(new Rect(rect.x, rect.y, iconWidth, rect.height), sprite);
                rect.xMin += iconWidth;
            }

            value01 = Mathf.Clamp01(value01);

            var prevColor = GUI.color;

            GUI.color = new Color(0f, 0f, 0f, 0.65f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);

            // Red -> yellow -> green fill, inset by 1px so the dark frame stays visible.
            GUI.color = Color.Lerp(new Color(0.85f, 0.25f, 0.2f), new Color(0.25f, 0.8f, 0.3f), value01);
            if (dimmed) GUI.color = Color.Lerp(GUI.color, Color.black, .55f);
            GUI.DrawTexture(new Rect(rect.x + 1, rect.y + 1, (rect.width - 2) * value01, rect.height - 2), Texture2D.whiteTexture);

            GUI.color = prevColor;

            // Text sits on top of the bar: a dark shadow keeps it readable over both the fill and the empty part.
            var style = Styles.Text.ProgressBarLabel.Current;
            var cnt = _progressBarText;
            cnt.text = addPercentage ? "{0}: {1}%".F(text.label, hundred) : text.label;
            cnt.tooltip = text.toolTip;

            // A label starts at the bar's left edge and ends in "..." when it does not fit (quiz, 2026-11-14), never centred.
            style.alignment = TextAnchor.MiddleLeft;

            // Pointed: one blue text, no shadow layer (quiz, 2026-11-12: "the text gets doubled. Better just make it blue.").
            if (Styles.MouseHoverEnabled && rect.Contains(Event.current.mousePosition))
            {
                style.normal.textColor = new Color(0.35f, 0.65f, 1f);
                GUI.Label(rect, cnt, style);
            }
            else
            {
                style.normal.textColor = Color.black;
                GUI.Label(new Rect(rect.x + 1, rect.y + 1, rect.width, rect.height), cnt, style);
                style.normal.textColor = dimmed ? Color.gray : Color.white;
                GUI.Label(rect, cnt, style);
            }

            return TEXT_TOK;
        }

        // A panel with the Dropdown look and a wide left padding: the unfolded content of a row sits inside it, in the normal text style.
        private static readonly Styles.PegiGuiStyle _foldPanel = new(() => new GUIStyle(Styles.Dropdown.Panel.Current) { padding = new RectOffset(28, 6, 5, 5) });

        public static System.IDisposable FoldPanel()
        {
            NL();
            GUILayout.BeginVertical(_foldPanel.Current);
            return new FoldPanelScope();
        }

        private sealed class FoldPanelScope : System.IDisposable
        {
            public void Dispose() => GUILayout.EndVertical();
        }

        // One button that is also the bar: the fill is the button's background and the label sits on it (quiz, 2026-11-11).
        public static ChangesToken ClickProgressBar(this TextLabel text, float value01, Icon? icon = null, bool dimmed = false)
        {
            DrawProgressBar(text, value01, false, icon, dimmed);
            if (Readout.Active) return ChangesToken.False;
            var rect = GUILayoutUtility.GetLastRect();
            bool clicked = GUI.Button(rect, GUIContent.none, GUIStyle.none) | ScriptedInput.OnButton(text.label);
            return new ChangesToken(clicked).UnfocusOnChange(LatestInteractionEvent.Click);
        }

        #endregion
    }
}
