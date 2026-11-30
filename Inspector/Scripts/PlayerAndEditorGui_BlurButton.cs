using System.Collections.Generic;
using QuizCanners.Utils;
using UnityEngine;

namespace QuizCanners.Inspect
{
    public static partial class pegi
    {
        private static class BlurButton
        {
            internal static readonly GUIContent Content = new();
            internal static readonly int SizeId = Shader.PropertyToID("_PegiButtonSize");
            internal static readonly int SelectedId = Shader.PropertyToID("_PegiButtonSelected");
            internal static readonly int PressedId = Shader.PropertyToID("_PegiButtonPressed");
            internal static readonly int HoverId = Shader.PropertyToID("_PegiButtonHover");
            internal static readonly int RefractionAxesId = Shader.PropertyToID("_PegiButtonRefractionAxes");
            internal static readonly int WorldBlurId = Shader.PropertyToID("_PegiWorldBlur");
            internal static readonly int ToggleStateId = Shader.PropertyToID("_PegiToggleState");
            internal static readonly int TogglePendingId = Shader.PropertyToID("_PegiTogglePending");
            private const float ToggleGoldenRatio = 1.618033989f;
            private const float ToggleEffectPadding = 0.40f;
            private static readonly GUILayoutOption[] ToggleOptions =
            {
                GUILayout.Width(DEFAULT_TOGGLE_BUTTON_SIZE * ToggleGoldenRatio),
                GUILayout.Height(DEFAULT_TOGGLE_BUTTON_SIZE)
            };

            private static readonly Dictionary<GUIStyle, GUIStyle> Foregrounds = new();

            internal static GUIStyle Foreground(GUIStyle source)
            {
                if (!Foregrounds.TryGetValue(source, out var style))
                {
                    // Cloned skin buttons retain a native face even after their textures are cleared.
                    // Start with Unity's empty style and copy only layout, typography and text colors.
                    style = new GUIStyle(GUIStyle.none)
                    {
                        alignment = source.alignment,
                        border = source.border,
                        padding = source.padding,
                        margin = source.margin,
                        overflow = source.overflow,
                        contentOffset = source.contentOffset,
                        fixedWidth = source.fixedWidth,
                        fixedHeight = source.fixedHeight,
                        stretchWidth = source.stretchWidth,
                        stretchHeight = source.stretchHeight,
                        font = source.font,
                        fontSize = source.fontSize,
                        fontStyle = source.fontStyle,
                        imagePosition = source.imagePosition,
                        richText = source.richText,
                        wordWrap = source.wordWrap,
                        clipping = source.clipping,
                        normal = { textColor = source.normal.textColor },
                        hover = { textColor = source.hover.textColor },
                        active = { textColor = source.active.textColor },
                        focused = { textColor = source.focused.textColor },
                        onNormal = { textColor = source.onNormal.textColor },
                        onHover = { textColor = source.onHover.textColor },
                        onActive = { textColor = source.onActive.textColor },
                        onFocused = { textColor = source.onFocused.textColor }
                    };
                    Foregrounds.Add(source, style);
                }
                // ClickText reuses a style at different font sizes.
                style.fontSize = source.fontSize;
                return style;
            }

            private static readonly GUILayoutOption[] RowCaptionOptions = { GUILayout.ExpandWidth(true) };

            private static readonly int NavigationRowHint = "PEGI Navigation Row".GetHashCode();
            private static readonly GUIContent RowContent = new();
            private const int NavigationIconSize = 24;
            private const float NavigationIconInset = 2f;
            private const int NavigationRowPadding = 8;
            private static readonly GUILayoutOption[] NavigationIconOptions = { GUILayout.ExpandWidth(false) };

            internal static Rect DrawNavigationIconBackground(Rect slot)
            {
                Rect rect = Rect.MinMaxRect(slot.xMin + NavigationIconInset, slot.yMin + NavigationIconInset,
                    slot.xMax - NavigationIconInset, slot.yMax - NavigationIconInset);
                GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 1f,
                    new Color(1, 1, 1, 0.18f), Vector4.zero, Vector4.one * 5);
                return rect;
            }

            private static Rect ReserveNavigationIcon(Rect row)
            {
                GUILayout.Space(NavigationRowPadding);
                Rect slot = GUILayoutUtility.GetRect(NavigationIconSize, NavigationIconSize, NavigationIconOptions);
                slot.y = row.center.y - slot.height * 0.5f;
                return slot;
            }

            private static void DrawNavigationSeparator(Rect row, float captionLeft)
            {
                if (!Styles.DecorateNavigationRows || Event.current.type != EventType.Repaint || row.width <= 0)
                    return;

                float scale = (GUIUtility.GUIToScreenPoint(Vector2.up) - GUIUtility.GUIToScreenPoint(Vector2.zero)).magnitude;
                float thickness = 1f / Mathf.Max(1f, scale);
                Rect line = new(captionLeft, row.yMax - thickness,
                    Mathf.Max(0f, row.xMax - NavigationRowPadding - captionLeft), thickness);
                GUI.DrawTexture(line, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 1f,
                    new Color(1, 1, 1, 0.22f), Vector4.zero, Vector4.zero);
            }

            internal static bool NavigationRow(TextLabel label, bool entered, Icon icon, object target, System.Action inline, bool interactive)
            {
                CheckLine();
                Rect row = default, excluded = default;
                float captionLeft = 0f;
                bool clickedRow;
                GUILayout.BeginHorizontal(NavigationOptions);
                try
                {
                    if (Event.current.type != EventType.Layout && Event.current.type != EventType.Used)
                        row = GroupRect.Get();
                    Sprite sprite = target as Sprite;
                    if (!entered && target is IHaveIcon provider && provider.TryGetIcon(out Sprite supplied, out Icon fallback))
                    { sprite = supplied; icon = fallback; }
                    if (entered) Icon.Exit.Draw();
                    else if (Styles.DecorateNavigationRows)
                    {
                        Rect iconRect = ReserveNavigationIcon(row);
                        if (Event.current.type == EventType.Repaint
                            && (sprite || icon != Icon.NO_ICON && icon != Icon.Enter && icon.TryGetTexture(out sprite)))
                            DrawSprite(DrawNavigationIconBackground(iconRect), sprite);
                    }
                    else if (sprite) pegi.Draw(sprite, NavigationIconSize);
                    else if (icon != Icon.NO_ICON && icon != Icon.Enter) icon.Draw();
                    RowContent.text = label.label;
                    RowContent.tooltip = label.toolTip;
                    GUIStyle caption = Foreground((entered ? Context.ExitLabelStyle : Styles.Text.EnterLabel).Current);
                    TextClipping previousClipping = caption.clipping;
                    try
                    {
                        caption.clipping = TextClipping.Overflow;
                        Vector2 size = caption.CalcSize(RowContent);
                        float width = Mathf.Max(label.width, size.x);
                        // The horizontal layout allocates the remaining space after the icon,
                        // inline control and arrow. Let it shrink the caption when necessary;
                        // clipping again against a separately retrieved group rect can truncate it.
                        Rect captionRect = GUILayoutUtility.GetRect(entered ? Mathf.Min(width, size.x) : 0, width, size.y, size.y, caption, RowCaptionOptions);
                        captionLeft = captionRect.x + caption.padding.left;
                        caption.clipping = TextClipping.Ellipsis;
                        GUI.Label(captionRect, RowContent, caption);
                    }
                    finally { caption.clipping = previousClipping; }
                    if (!entered && inline != null)
                    {
                        GUILayout.BeginHorizontal();
                        try
                        {
                            if (interactive && Event.current.type != EventType.Layout && Event.current.type != EventType.Used)
                                excluded = GroupRect.Get();
                            inline();
                        }
                        finally { GUILayout.EndHorizontal(); }
                    }
                    if (!entered)
                    {
                        Icon.Enter.Draw(Styles.DecorateNavigationRows ? NavigationIconSize : DEFAULT_BUTTON_SIZE);
                        if (Styles.DecorateNavigationRows)
                            GUILayout.Space(NavigationRowPadding);
                    }
                    clickedRow = RowClick(row, excluded);
                }
                finally { GUILayout.EndHorizontal(); }
                if (entered) Line(new Color(1, 1, 1, 0.25f));
                else DrawNavigationSeparator(row, captionLeft);
                return clickedRow;
            }

            internal static bool RowClick(Rect row, Rect excluded)
            {
                int id = GUIUtility.GetControlID(NavigationRowHint, FocusType.Keyboard, row);
                Event evt = Event.current;
                bool inside = row.Contains(evt.mousePosition) && !excluded.Contains(evt.mousePosition);
                switch (evt.GetTypeForControl(id))
                {
                    case EventType.MouseDown:
                        if (GUI.enabled && inside && evt.button == 0)
                        { GUIUtility.hotControl = id; GUIUtility.keyboardControl = id; evt.Use(); }
                        break;
                    case EventType.MouseDrag:
                        if (GUIUtility.hotControl == id) evt.Use();
                        break;
                    case EventType.MouseUp:
                        if (GUIUtility.hotControl == id && evt.button == 0)
                        {
                            GUIUtility.hotControl = 0;
                            evt.Use();
                            return GUI.enabled && inside;
                        }
                        break;
                    case EventType.KeyDown:
                        if (GUI.enabled && GUIUtility.keyboardControl == id
                            && (evt.keyCode == KeyCode.Space || evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter))
                        { evt.Use(); return true; }
                        break;
                }
                return false;
            }

            private static bool _joinedStarted;
            internal static bool NavigationStarted;
            internal static bool ExitNavigation;
            internal static bool NavigationHasIcon;
            internal static Rect NavigationIconRect;
            private static bool _navigationInput;
            private static float? _navigationCaptionLeft;
            private static Rect _navigationRect;
            private static readonly GUIContent NavigationContent = new();
            private static readonly GUIContent NavigationChevron = new("›");
            private static readonly GUILayoutOption[] ChevronOptions = { GUILayout.Width(NavigationIconSize), GUILayout.Height(NavigationIconSize) };
            private static readonly GUILayoutOption[] NavigationOptions = { GUILayout.ExpandWidth(true) };

            internal readonly struct JoinedScope : System.IDisposable
            {
                private readonly bool _started;
                private readonly bool _exit;

                internal JoinedScope(bool join, bool exit = false)
                {
                    _exit = exit && currentMode == PegiPaintingMode.GameViewGUI && !_joinedStarted;
                    _started = join && currentMode == PegiPaintingMode.GameViewGUI
                        && GroupRect.Available && !_joinedStarted;
                    if (!_started)
                        return;

                    CheckLine();
                    GUILayout.BeginHorizontal(NavigationOptions);
                    _joinedStarted = true;
                    NavigationStarted = true;
                    ExitNavigation = _exit;
                    NavigationHasIcon = true;
                    _navigationInput = false;
                    _navigationCaptionLeft = null;
                    try
                    {
                        _navigationRect = Event.current.type == EventType.Layout || Event.current.type == EventType.Used
                            ? default : GroupRect.Get();
                        NavigationIconRect = Styles.DecorateNavigationRows && !_exit
                            ? ReserveNavigationIcon(_navigationRect)
                            : new Rect(_navigationRect.x + 6, _navigationRect.center.y - NavigationIconSize * 0.5f,
                                NavigationIconSize, NavigationIconSize);
                    }
                    catch
                    {
                        _joinedStarted = false;
                        NavigationStarted = false;
                        ExitNavigation = false;
                        _navigationInput = false;
                        GUILayout.EndHorizontal();
                        throw;
                    }
                }

                public void Dispose()
                {
                    if (_started)
                    {
                        NavigationStarted = false;
                        try
                        {
                            if (!_exit)
                            {
                                GUILayout.FlexibleSpace();
                                if (Icon.Enter.TryGetTexture(out Sprite arrow))
                                    pegi.Draw(arrow, NavigationIconSize);
                                else
                                    GUI.Label(GUILayoutUtility.GetRect(NavigationChevron, GUI.skin.label, ChevronOptions),
                                        NavigationChevron, GUI.skin.label);
                                if (Styles.DecorateNavigationRows)
                                    GUILayout.Space(NavigationRowPadding);
                            }
                        }
                        finally
                        {
                            _joinedStarted = false;
                            ExitNavigation = false;
                            _navigationInput = false;
                            GUILayout.EndHorizontal();
                        }
                    }
                    if (_exit)
                        Line(new Color(1, 1, 1, 0.25f));
                    else if (_started)
                        DrawNavigationSeparator(_navigationRect, _navigationCaptionLeft ?? NavigationIconRect.xMax);
                }
            }

            internal static bool LayoutPlain(GUIContent content, GUIStyle style, params GUILayoutOption[] options)
            {
                Rect rect = GUILayoutUtility.GetRect(content, style, options);
                return NavigationStarted ? Button(rect, content, style) : GUI.Button(rect, content, Foreground(style));
            }

            internal static bool NavigationClick(string hint)
            {
                Content.text = string.Empty;
                Content.image = null;
                Content.tooltip = hint;
                return Button(_navigationRect, Content, GUI.skin.button);
            }

            internal static bool Layout(GUIContent content, GUIStyle style, bool selected, params GUILayoutOption[] options)
            {
                Rect rect = GUILayoutUtility.GetRect(content, style, options);
                return Button(rect, content, style, selected: selected);
            }

            internal static bool Button(Rect rect, GUIContent content, GUIStyle style, Material material = null, bool selected = false)
            {
                if (NavigationStarted)
                {
                    bool clicked = false;
                    GUIStyle navigationForeground = Foreground(style);
                    if (!_navigationInput)
                    {
                        _navigationInput = true;
                        NavigationContent.tooltip = content.tooltip;
                        clicked = GUI.Button(_navigationRect, NavigationContent, navigationForeground);
                    }
                    if (!string.IsNullOrEmpty(content.text))
                    {
                        _navigationCaptionLeft ??= rect.x + navigationForeground.padding.left;
                        TextClipping clipping = navigationForeground.clipping;
                        try
                        {
                            navigationForeground.clipping = TextClipping.Ellipsis;
                            GUI.Label(rect, content, navigationForeground);
                        }
                        finally
                        {
                            navigationForeground.clipping = clipping;
                        }
                    }
                    return clicked;
                }

                GUIStyle foreground = style;
                if (currentMode == PegiPaintingMode.GameViewGUI && Event.current.type == EventType.Repaint)
                {
                    var provider = Singleton.Get<IWorldBlurProvider>();
                    if (provider != null && !(provider is Object unityObject && !unityObject) && provider.IsSingletonActive)
                    {
                        Texture texture = null;
                        bool ready;
                        if (material)
                            ready = provider.TryGetWorldBlur(out texture) && material.shader.isSupported;
                        else
                            ready = provider is IWorldBlurButtonProvider buttons && buttons.TryGetWorldBlurButton(out texture, out material);
                        if (ready && texture && material)
                        {
                            Draw(rect, material, texture, selected);
                            foreground = Foreground(style);
                        }
                    }
                }
                EventType inputEvent = Event.current.type;
                bool buttonClicked = GUI.Button(rect, content, foreground);
                if (inputEvent == EventType.MouseDown && Event.current.type == EventType.Used && GUIUtility.hotControl != 0)
                {
                    _pressedControl = GUIUtility.hotControl;
                    _pressedScreenPosition = GUIUtility.GUIToScreenPoint(rect.position);
                }
                return buttonClicked;
            }

            internal static bool TryToggle(bool isOn, string toolTip, out bool clicked, bool isRunning = true)
            {
                clicked = false;
                if (currentMode != PegiPaintingMode.GameViewGUI)
                    return false;

                CheckLine();
                Content.text = string.Empty;
                Content.tooltip = toolTip;
                Content.image = null;
                GUIStyle style = GUI.skin.button;
                Rect rect = GUILayoutUtility.GetRect(Content, style, ToggleOptions);
                if (Event.current.type == EventType.Repaint)
                {
                    var provider = Singleton.Get<IWorldBlurProvider>();
                    if (provider != null && !(provider is Object unityObject && !unityObject)
                        && provider.IsSingletonActive && provider is IWorldBlurButtonProvider buttons
                        && buttons.TryGetWorldBlurButton(out Texture texture, out Material material)
                        && texture && material && material.shader.isSupported
                        && material.HasProperty(ToggleStateId) && material.passCount > 1
                        && (isRunning || !isOn || material.HasProperty(TogglePendingId)))
                    {
                        material.SetTexture(WorldBlurId, texture);
                        if (material.HasProperty(TogglePendingId)) material.SetFloat(TogglePendingId, isOn && !isRunning ? 1 : 0);
                        Vector2 origin = GUIUtility.GUIToScreenPoint(rect.position);
                        float pixelHeight = (GUIUtility.GUIToScreenPoint(rect.position
                            + Vector2.up * rect.height) - origin).magnitude;
                        material.SetVector(ToggleStateId, new Vector4(GUI.enabled ? 1 : 0,
                            isOn ? 1 : 0, GUI.enabled && rect.Contains(Event.current.mousePosition)
                                && (Styles.MouseHoverEnabled || (_pressedControl != 0 && GUIUtility.hotControl == _pressedControl
                                    && _pressedScreenPosition == origin)) ? 0.5f : 0,
                            1 / pixelHeight));
                        float padding = rect.height * ToggleEffectPadding;
                        Rect background = new(rect.x - padding, rect.y - padding,
                            rect.width + padding * 2, rect.height + padding * 2);
                        Graphics.DrawTexture(background, texture, new Rect(0, 0, 1, 1),
                            0, 0, 0, 0, GUI.color, material, 1);
                    }
                    else
                        DrawToggleFallback(rect, isOn, isRunning);
                    // Both renderers supply the switch face; input must never repaint a square.
                    style = Foreground(style);
                }
                EventType inputEvent = Event.current.type;
                clicked = GUI.Button(rect, Content, style);
                if (inputEvent == EventType.MouseDown && Event.current.type == EventType.Used && GUIUtility.hotControl != 0)
                {
                    _pressedControl = GUIUtility.hotControl;
                    _pressedScreenPosition = GUIUtility.GUIToScreenPoint(rect.position);
                }
                return true;
            }

            private static void DrawToggleFallback(Rect rect, bool isOn, bool isRunning)
            {
                GUIStyle style = Styles.ToggleFallback.Current;
                Color color = GUI.color;
                Color backgroundColor = GUI.backgroundColor;
                try
                {
                    GUI.backgroundColor = Color.white;
                    GUI.color = color * (isOn ? isRunning ? new Color(0.08f, 0.45f, 0.08f, 1) : new Color(0.68f, 0.47f, 0.03f, 1) : new Color(0.32f, 0.34f, 0.38f, 1));
                    style.Draw(rect, GUIContent.none, false, false, false, false);
                    if (GUI.enabled)
                    {
                        float diameter = rect.height * 0.81f;
                        float x = isOn ? rect.xMax - rect.height * 0.5f : rect.x + rect.height * 0.5f;
                        Rect knob = new(x - diameter * 0.5f, rect.center.y - diameter * 0.5f, diameter, diameter);
                        GUI.color = color * (isOn ? new Color(0.92f, 0.92f, 0.92f, 1) : new Color(0.55f, 0.55f, 0.55f, 1));
                        GUI.DrawTexture(knob, style.normal.background);
                    }
                }
                finally
                {
                    GUI.color = color;
                    GUI.backgroundColor = backgroundColor;
                }
            }

            private static int _pressedControl;
            private static Vector2 _pressedScreenPosition;

            internal static void Draw(Rect rect, Material material, Texture texture, bool selected)
            {
                // Bind the retained image explicitly; GUI quad texture state is a separate concern.
                if (material.HasProperty(WorldBlurId))
                    material.SetTexture(WorldBlurId, texture);
                // GUI transforms and scroll/window offsets are resolved once per draw, not per fragment.
                Vector2 origin = GUIUtility.GUIToScreenPoint(rect.position);
                Vector2 right = GUIUtility.GUIToScreenPoint(rect.position + Vector2.right) - origin;
                Vector2 down = GUIUtility.GUIToScreenPoint(rect.position + Vector2.up) - origin;
                material.SetVector(RefractionAxesId, new Vector4(right.x / Screen.width, -right.y / Screen.height,
                    -down.x / Screen.width, down.y / Screen.height));
                bool pointerInside = GUI.enabled && rect.Contains(Event.current.mousePosition);
                float hover = Styles.MouseHoverEnabled && pointerInside ? 1 : 0;
                material.SetVector(SizeId, new Vector4(rect.width, rect.height, 0, 0));
                material.SetFloat(HoverId, hover);
                float pressed = pointerInside && _pressedControl != 0 && GUIUtility.hotControl == _pressedControl
                    && _pressedScreenPosition == origin ? 1 : 0;
                material.SetFloat(PressedId, pressed);
                material.SetFloat(SelectedId, selected ? 1 : 0);
                Graphics.DrawTexture(rect, texture, new Rect(0, 0, 1, 1), 0, 0, 0, 0, GUI.color, material, 0);
            }
        }

        // The caller owns one material instance; the provider only returns an existing screen image.
        public static ChangesToken Click_Blurred(this TextLabel text, Material material, bool reportChanges = true)
        {
            if (currentMode == PegiPaintingMode.UI_Toolkit)
            {
                bool previousChanges = GlobChanged;
                var toolkitResult = text.Click();
                if (!reportChanges)
                    GlobChanged = previousChanges;
                return toolkitResult;
            }

            CheckLine();
            BlurButton.Content.text = text.label;
            BlurButton.Content.tooltip = text.toolTip;
            GUIStyle fallback = Styles.BlurButtonFallback.Current;
            Rect rect = GUILayoutUtility.GetRect(BlurButton.Content, fallback);
            bool changedBefore = GlobChanged;
            bool guiChangedBefore = GUI.changed;
            var result = BlurButton.Button(rect, BlurButton.Content, fallback, material).FeedChanges_Internal(LatestInteractionEvent.Click);
            if (!reportChanges)
            {
                GlobChanged = changedBefore;
                GUI.changed = guiChangedBefore;
            }
            return result;
        }
    }
}
