using QuizCanners.Utils;
using UnityEngine;

namespace QuizCanners.Inspect
{
    public static partial class pegi
    {
        public enum LatestInteractionEvent { None, Click, SliderScroll, Enter, Exit, FoldOut, FoldIn, ToggleOn, ToggleOff }

        public static int ContextVersion { get; private set; }

        public static class GameView
        {
            private static readonly Gate.Frame _interactionFrame = new();
            private static LatestInteractionEvent _latestEvent;

            // The existing GUI owners publish their input surfaces while drawing.
            // Query each physical finger, rather than the primary/centroid hover bit.
            private static readonly Window[] _screenInputWindows = new Window[16];
            private static int _screenInputCount, _screenInputFrame = -1;

            public static bool IsScreenPointOverUI(Vector2 screen)
            {
                if (_screenInputFrame < Time.frameCount - 1) return false;
                for (int i = 0; i < _screenInputCount; i++)
                    if (_screenInputWindows[i].ScreenInputRect.Contains(screen)) return true;
                return false;
            }



            public static LatestInteractionEvent LatestEvent
            {
                get
                {
                    if (_interactionFrame.TryConsume())
                        _latestEvent = LatestInteractionEvent.None;

                    return _latestEvent;
                }

                set
                {
                    _interactionFrame.TryConsume();
                    _latestEvent = value;

                    switch (_latestEvent) 
                    {
                        case LatestInteractionEvent.Enter:
                        case LatestInteractionEvent.Exit:
                            ContextVersion++;
                            ScrollState.Current?.CaptureNavigationScroll();
                            break;
                    }
                }
            }

            private static System.Type _gameViewType;
            private static int _mouseOverUi = -1;

            public static void ShowNotification(string text)
            {
#if UNITY_EDITOR
                if (Application.isPlaying)
                {
                    if (_gameViewType == null)
                        _gameViewType = typeof(UnityEditor.EditorWindow).Assembly.GetType("UnityEditor.GameView");

                    if (_gameViewType != null)
                    {
                        UnityEditor.EditorWindow ed = UnityEditor.EditorWindow.GetWindow(_gameViewType);
                        if (ed != null)
                            ed.ShowNotification(new GUIContent(text));
                    }
                }
                else
                {
                    var lst = Resources.FindObjectsOfTypeAll<UnityEditor.SceneView>();

                    foreach (var w in lst)
                        w.ShowNotification(new GUIContent(text));

                }
#endif
            }

            public static bool MouseOverUI
            {
                get => Toolkit.MouseOverUI || (_mouseOverUi >= Time.frameCount - 1); // || EventSystem.current.IsPointerOverGameObject();
                set
                {
                    if (value) _mouseOverUi = Time.frameCount;
                }
            }

            public delegate void WindowFunction();

            private static string _tooltip;
            private static int _tooltipDelay;

            public class Window
            {
                // Explicit bounds use full-screen layout at every scale; Screen.safeArea coordinates (bottom-left origin).
                public Rect? ScreenSafeArea_Optional;
                public float RightPadding = 40f; // Screen pixels reserved by the layout, without narrowing the drawing clip.
                public float TopPadding; // Screen pixels between the safe-area top and the first row.
                public bool MouseHoverEnabled = true;
                public bool DecorateNavigationRows;
                public Rect HostedControlRegion;
                public Rect HostedViewport { get; private set; }
                private Vector2 _hostedScreenOrigin;

                // Called inside the full-screen scroll view. GUIToScreenPoint scales a local point,
                // but returns the nested clip translations in layout units. Scale those with the row.
                private Vector2 HostedScreenPoint(Vector2 point)
                {
                    Vector2 clipOrigin = GUIUtility.GUIToScreenPoint(Vector2.zero) - _hostedScreenOrigin;
                    Vector2 pixels = (clipOrigin + point) * Upscale;
                    return new Vector2(pixels.x, Screen.height - pixels.y);
                }

                public Rect GetHostedControlRect(Rect row)
                {
                    Vector2 bottomLeft = HostedScreenPoint(new Vector2(row.xMin, row.yMax));
                    return new Rect(bottomLeft, row.size * Upscale);
                }

                public void ScrollHostedControl(float screenDeltaY) =>
                    _scroll.Position.y = Mathf.Max(0, _scroll.Position.y + screenDeltaY / Upscale);

                private WindowFunction _function;
                private Rect _windowRect;
                public Rect ScreenInputRect;
                private readonly ScrollState _scroll = new();
                private readonly bool _useExactSize;
                private readonly int _maxWidth;
                private readonly int _maxHeight;
                private bool _foldedIn;
                private bool _customUpscale;
                private float _upscale;

                private bool _dragging;
                private Vector2 _lastPos;
                private Rect _scrollViewRect;
                private bool _pointerDown;
                private Vector2 _pressPos;
                private const float DragThresholdPx = 8f;
                private const int ScrollDragControlHint = 0x50454749;

                private int _prewarmStyle;
                private readonly GUIContent _prewarmText = new();

                // Call once per budgeted Repaint. This creates no interactive controls or inspector state.
                public bool Prewarm(string characters)
                {
                    if (_prewarmStyle >= 30)
                        return true;
                    if (Event.current.type != EventType.Repaint)
                        return false;

                    PegiPaintingMode previousMode = currentMode;
                    bool previousInList = Styles.InList;
                    Matrix4x4 previousMatrix = GUI.matrix;
                    currentMode = PegiPaintingMode.GameViewGUI;
                    Styles.InList = false;
                    try
                    {
                        GUIStyle style = _prewarmStyle switch
                        {
                            0 => GUI.skin.label,
                            1 => GUI.skin.button,
                            2 => GUI.skin.textField,
                            3 => Styles.Text.Normal.Current,
                            4 => Styles.Text.Bald.Current,
                            5 => Styles.Text.EnterLabel.Current,
                            6 => Styles.Text.ExitLabel.Current,
                            7 => Styles.Text.Hint.Current,
                            8 => Styles.Text.Warning.Current,
                            9 => Styles.Dropdown.Field.Current,
                            10 => Styles.Dropdown.OpenField.Current,
                            11 => Styles.Dropdown.Panel.Current,
                            12 => Styles.Dropdown.Option.Current,
                            13 => Styles.Dropdown.SelectedOption.Current,
                            14 => Styles.Dropdown.Search.Current,
                            15 => Styles.Dropdown.Indicator.Current,
                            16 => Styles.ListSelector.Row.Current,
                            17 => Styles.ListSelector.SelectedRow.Current,
                            18 => Styles.ListSelector.Label.Current,
                            19 => Styles.ListSelector.Info.Current,
                            20 => Styles.DataGroup.Current,
                            21 => Styles.BlurButtonFallback.Current,
                            22 => Styles.BlurButtonForeground.Current,
                            23 => Styles.ToggleFallback.Current,
                            24 => Styles.RecessedField.Current,
                            25 => Styles.RecessedArea.Current,
                            26 => Styles.SelectionBar.Current,
                            27 => Styles.SelectionOption.Current,
                            28 => Styles.SelectedSelectionOption.Current,
                            _ => Styles.Text.Confirmation.Current,
                        };

                        float scale = _customUpscale ? _upscale
                            : Mathf.Max(1, Mathf.Min(Screen.width, Screen.height) / 320f);
                        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
                        _prewarmText.text = _prewarmStyle == 15 ? "▼▲✓" : _prewarmStyle == 19 ? "i" : characters;
                        style.CalcSize(_prewarmText);
                        BlurButton.Foreground(style);
                        if (_prewarmStyle == 20)
                            _ = GroupRect.Available;
                        // Exercise the same scaled text path without showing a window or taking input.
                        GUI.Label(new Rect(-10000, -10000, 1000, 40), _prewarmText, style);
                        _prewarmStyle++;
                        return _prewarmStyle >= 30;
                    }
                    finally
                    {
                        GUI.matrix = previousMatrix;
                        Styles.InList = previousInList;
                        currentMode = previousMode;
                    }
                }

                public void SetUpscale(float upscale) 
                {
                    _upscale = upscale;
                    _customUpscale = true;
                }

                public float Upscale 
                {
                    get => _upscale;
                }

                public bool FoldedIn 
                {
                    get => _foldedIn;
                    set 
                    {
                        _foldedIn = value;

                        if (value)
                            Collapse();
                        else
                        {
                            if (_useExactSize)
                            {
                                _windowRect.width = _maxWidth;
                                _windowRect.height = _maxHeight;
                            }
                            else
                            {
                                _windowRect.width = Screen.width * 0.5f;
                                _windowRect.height = Screen.height - 20;
                            }
                        }
                    }
                }

                protected bool UseWindow => Mathf.Approximately(Upscale, 1) && !ScreenSafeArea_Optional.HasValue;

                private float ScrollbarWidth
                {
                    get
                    {
                        float configuredWidth = GUI.skin.verticalScrollbar.fixedWidth;
                        return configuredWidth > 0f ? configuredWidth : 16f;
                    }
                }

                private Rect ScrollDragRect
                {
                    get
                    {
                        Rect result = _scrollViewRect;
                        result.width = Mathf.Max(0f, result.width - ScrollbarWidth);
                        return result;
                    }
                }

                private void DoScrollDrag(int dragControlId, bool useFullView)
                {
                    var e = Event.current;

                    if (e.type == EventType.MouseDown && e.button == 0)
                    {
                        if (!useFullView && !ScrollDragRect.Contains(e.mousePosition))
                            return;

                        if (useFullView && HostedControlRegion.width > 0 && HostedControlRegion.Contains(HostedScreenPoint(e.mousePosition)))
                            return;
                        _pointerDown = true;
                        _dragging = false;
                        _pressPos = e.mousePosition;
                        _lastPos = e.mousePosition;
                    }

                    if (e.type == EventType.MouseDrag && _pointerDown)
                    {
                        if (!_dragging)
                        {
                            Vector2 totalDelta = e.mousePosition - _pressPos;

                            if (Mathf.Abs(totalDelta.y) >= DragThresholdPx)
                            {
                                _dragging = true;
                                GUIUtility.hotControl = dragControlId;
                                _lastPos = e.mousePosition;
                            }
                        }

                        if (_dragging && GUIUtility.hotControl == dragControlId)
                        {
                            Vector2 delta = e.mousePosition - _lastPos;
                            _lastPos = e.mousePosition;

                            // Direct manipulation: the content follows the pointer.
                            _scroll.Position -= delta;
                            _scroll.Position.x = Mathf.Max(0f, _scroll.Position.x);
                            _scroll.Position.y = Mathf.Max(0f, _scroll.Position.y);

                            GUI.changed = true;
                            e.Use();
                        }
                    }

                    if (e.type == EventType.MouseUp && e.button == 0)
                    {
                        if (_dragging)
                            e.Use();

                        if (GUIUtility.hotControl == dragControlId)
                            GUIUtility.hotControl = 0;

                        _pointerDown = false;
                        _dragging = false;
                    }

                    if (e.rawType == EventType.MouseUp)
                    {
                        if (GUIUtility.hotControl == dragControlId)
                            GUIUtility.hotControl = 0;

                        _pointerDown = false;
                        _dragging = false;
                    }
                }

                private static void ExpandClipToScreen(Vector2 screenOrigin)
                {
                    // Clip offsets are pixels. Remove the user scale while replacing bounds and retain the native origin.
                    Matrix4x4 matrix = GUI.matrix;
                    GUI.matrix = Matrix4x4.identity;
                    Vector2 contentOrigin = GUIUtility.GUIToScreenPoint(Vector2.zero);
                    GUI.EndClip();
                    Vector2 min = GUIUtility.ScreenToGUIPoint(screenOrigin);
                    Vector2 max = GUIUtility.ScreenToGUIPoint(screenOrigin + new Vector2(Screen.width, Screen.height));
                    Rect screenRect = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
                    Vector2 offset = GUIUtility.ScreenToGUIPoint(contentOrigin) - screenRect.position;
                    GUI.BeginClip(screenRect, offset, Vector2.zero, resetOffset: false);
                    GUI.matrix = matrix;
                }

                // IMGUI opens its native keyboard on MouseDown. Apply the Inspector
                // policy before drawing fields; each app input applies its own on open.
                internal static void PrepareNativeInputPreview()
                {
                    if (Event.current.type == EventType.MouseDown && TouchScreenKeyboard.isSupported)
                        TouchScreenKeyboard.hideInput = false;
                }

                private void DrawFunctionWrapper(int windowID)
                {
                    PrepareNativeInputPreview();
                    using var inputs = new Styles.InputScope(currentMode == PegiPaintingMode.GameViewGUI, MouseHoverEnabled, DecorateNavigationRows);
                    bool matrixOverride = false;
                    Matrix4x4 matrix = new();
                    Rect safeArea = ScreenSafeArea_Optional ?? Screen.safeArea;
                    float rightMargin = Mathf.Clamp(RightPadding, 0f, Mathf.Max(0f, safeArea.width - 1f));
                    float leftMargin = Mathf.Min(40f, Mathf.Max(0f, safeArea.width - rightMargin - 1f));
                    float contentWidth = Mathf.Max(1f, safeArea.width - leftMargin - rightMargin);
                    float topMargin = Mathf.Clamp(TopPadding, 0f, Mathf.Max(0f, safeArea.height - 1f));

                    using (QcSharp.DisposableAction(() =>
                    {
                        if (matrixOverride)
                            GUI.matrix = matrix;       
                    }))
                    {
                        try
                        {
                            using var scrollScope = _scroll.BeginDraw(inspectedTarget, Event.current.type);
                            bool drawInspector = !FullWindow.ShowingPopup();

                            if (!UseWindow)
                            {
                                matrix = GUI.matrix;
                                matrixOverride = true;
                                GUI.matrix = Matrix4x4.TRS(new Vector3(0, 0, 0), Quaternion.identity,
                                    new Vector3(Upscale, Upscale, 1));

                                // Convert all area coordinates to layout units so screen insets stay fixed as controls scale.
                                var area = new Rect((leftMargin + safeArea.x) / Upscale, (Screen.height - safeArea.yMax + topMargin) / Upscale,
                                    contentWidth / Upscale, (safeArea.height - topMargin) / Upscale);

                                _hostedScreenOrigin = GUIUtility.GUIToScreenPoint(Vector2.zero);
                                HostedViewport = new Rect(safeArea.xMin + leftMargin, safeArea.yMin, contentWidth, safeArea.height - topMargin);
                                GUILayout.BeginArea(area);
                                ExpandClipToScreen(_hostedScreenOrigin);

                                FoldedIn = false;
                            }
                            else
                            {
                                if (Icon.FoldedOut.Click().NL())
                                    FoldedIn = !FoldedIn;
                            }

                            if (!FoldedIn)
                            {
                                int dragControlId = GUIUtility.GetControlID(ScrollDragControlHint, FocusType.Passive);

                                // Full-screen inspectors can start panning from anywhere in the Game View.
                                DoScrollDrag(dragControlId, useFullView: !UseWindow);

                                if (UseWindow)
                                {
                                    _scroll.AcceptScroll(GUILayout.BeginScrollView(_scroll.Position
                                        , GUILayout.Width(_windowRect.width * 0.9f)
                                        , GUILayout.Height(_windowRect.height * 0.9f)));
                                }
                                else
                                {
                                    _scroll.AcceptScroll(GUILayout.BeginScrollView(_scroll.Position
                                        , GUILayout.Width(contentWidth / Upscale)
                                        , GUILayout.Height((safeArea.height - topMargin) / Upscale))); // the area below the top padding, so the bottom is not cut off by it
                                    ExpandClipToScreen(_hostedScreenOrigin);
                                }

                                if (!UseWindow)
                                    Space();

                                if (drawInspector)
                                    _function();

                                var gotTooltip = !GUI.tooltip.IsNullOrEmpty();

                                if (gotTooltip)
                                {
                                    _tooltip = "{0}: {1}".F(Msg.ToolTip.GetText(), GUI.tooltip);
                                    _tooltipDelay = 50;
                                }
                                else
                                {
                                    _tooltipDelay--;
                                    _tooltip = _tooltipDelay > 0 ? _tooltip : " ";
                                }

                                NL();
                                // The hint row has no tooltip of its own: a touch that rests on it would otherwise show that text as the hint.
                                _tooltip.PL(Styles.Text.Hint).NL();
                                UnIndent();

                                if (!UseWindow)
                                    Space();
                            }

                            if (!FoldedIn)
                            {
                                GUILayout.EndScrollView();

                                if (Event.current.type == EventType.Repaint)
                                    _scrollViewRect = GUILayoutUtility.GetLastRect();

                                if (drawInspector)
                                    _scroll.EndDraw();
                            }

                            if (UseWindow)
                            {
#if ENABLE_LEGACY_INPUT_MANAGER
                                if (_windowRect.Contains(Input.mousePosition))
                                    MouseOverUI = true;
#endif

                                GUI.DragWindow(new Rect(0, 0, 3000, 40 * Upscale));
                            }
                            else
                            {
                                MouseOverUI = true;
                                GUILayout.EndArea();
                            }

                        }
                        catch (System.Exception ex)
                        {
                            Debug.LogException(ex);
                        }
                    }
                }
                public void Render(IPEGI p) => Render(p, p.Inspect, p.GetNameForInspector());
                public void Render(IPEGI p, string windowName) => Render(p, p.Inspect, windowName);
                public void Render(IPEGI target, WindowFunction doWindow, string c_windowName)
                {
                    using (StartInspector(target, PegiPaintingMode.GameViewGUI))
                    {
                        if (!_customUpscale)
                        {
                            _upscale = Mathf.Max(1, Mathf.Min(Screen.width, Screen.height) / 320f);
                        }

                        _function = doWindow;

                        if (UseWindow)
                        {
                            _windowRect.x = Mathf.Clamp(_windowRect.x, 0, Screen.width - 10);
                            _windowRect.y = Mathf.Clamp(_windowRect.y, 0, Screen.height - 10);

                            _windowRect.width = Mathf.Clamp(_windowRect.width, 10, Screen.width);
                            _windowRect.height = Mathf.Clamp(_windowRect.height, 10, Screen.height);

                            _windowRect = GUILayout.Window(0, _windowRect, DrawFunctionWrapper, c_windowName,
                                GUILayout.MaxWidth(360 * Upscale), GUILayout.ExpandHeight(IsFoldedOut), GUILayout.ExpandWidth(IsFoldedOut));
                        }
                        else
                        {
                            
                            DrawFunctionWrapper(0);
                        }

                        if (_screenInputFrame != Time.frameCount)
                        {
                            _screenInputFrame = Time.frameCount;
                            System.Array.Clear(_screenInputWindows, 0, _screenInputCount);
                            _screenInputCount = 0;
                        }
                        if (UseWindow)
                        {
                            Vector2 origin = GUIUtility.GUIToScreenPoint(Vector2.zero);
                            Vector2 min = GUIUtility.GUIToScreenPoint(_windowRect.min) - origin;
                            Vector2 max = GUIUtility.GUIToScreenPoint(_windowRect.max) - origin;
                            ScreenInputRect = new Rect(min.x, Screen.height - max.y, max.x - min.x, max.y - min.y);
                        }
                        else
                            // DoScrollDrag deliberately owns the entire GameView.
                            ScreenInputRect = new Rect(0, 0, Screen.width, Screen.height);
                        for (int i = 0; i < _screenInputCount; i++)
                            if (_screenInputWindows[i] == this) return;
                        if (_screenInputCount < _screenInputWindows.Length)
                            _screenInputWindows[_screenInputCount++] = this;
                    }
                }

                public void Collapse()
                {
                    _windowRect.width = 50;
                    _windowRect.height = 50;
                }

                public Window() 
                {

                }

                public Window(int windowWidth, int windowHeight)
                {
                    _upscale = 1;
                    _customUpscale = true;
                    _maxWidth = windowWidth;
                    _maxHeight = windowHeight;
                    _useExactSize = true;
                    _windowRect = new Rect(20, 50, 350, 400);
                    FoldedIn = true;
                }

                public Window(float customUpscale = 1)
                {
                    _customUpscale = true;
                    _upscale = customUpscale;
                    _windowRect = new Rect(20, 50, 350 * customUpscale, 400 * customUpscale);
                }
            }

            public static float AspectRatio
            {
                get
                {
                    var res = Resolution;
                    return res.x / res.y;
                }
            }
            public static int Width => (int)Resolution.x;
            public static int Height => (int)Resolution.y;
            public static Vector2 Resolution
            {
                get
                {
#if UNITY_EDITOR
                    return UnityEditor.Handles.GetMainGameViewSize();
#else
                    return new Vector2(Screen.width, Screen.height);
#endif
                }
            }
        }


    }
}
