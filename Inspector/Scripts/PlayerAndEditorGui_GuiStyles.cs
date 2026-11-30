using QuizCanners.Utils;
using System;
using UnityEngine;

namespace QuizCanners.Inspect
{

    public static partial class pegi
    {
        public static class Styles
        {
            public static bool InList;
            internal static bool MouseHoverEnabled = true;
            internal static bool DecorateNavigationRows;

#if UNITY_6000_0_OR_NEWER
            internal const TextClipping ClipLongLabels = TextClipping.Ellipsis;
#else
            internal const TextClipping ClipLongLabels = TextClipping.Clip;
#endif

            internal static readonly PegiGuiStyle RecessedField = new(() => RecessedInput(GUI.skin.textField));
            internal static readonly PegiGuiStyle RecessedArea = new(() => RecessedInput(GUI.skin.textArea));
            private static GUIStyle RecessedInput(GUIStyle source)
            {
                // Own the surface instead of inheriting a native skin's focused/pressed face.
                var style = new GUIStyle(GUIStyle.none)
                {
                    alignment = source.alignment,
                    border = new RectOffset(6, 6, 6, 6),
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
                    clipping = source.clipping
                };
                Texture2D inset = Dropdown.RoundedBackground(new Color(0, 0, 0, 0.40f), new Color(0, 0, 0, 0.80f));
                style.normal.background = style.hover.background = style.active.background = style.focused.background = inset;
                style.onNormal.background = style.onHover.background = style.onActive.background = style.onFocused.background = inset;
                style.normal.textColor = style.hover.textColor = style.active.textColor = style.focused.textColor = source.normal.textColor;
                style.onNormal.textColor = style.onHover.textColor = style.onActive.textColor = style.onFocused.textColor = source.normal.textColor;
                return style;
            }
            internal readonly struct InputScope : IDisposable
            {
                private readonly bool _active;
                private readonly GUISkin _skin;
                private readonly GUIStyle _field, _area;
                private readonly bool _mouseHoverEnabled, _decorateNavigationRows;
                internal InputScope(bool active, bool mouseHoverEnabled, bool decorateNavigationRows)
                {
                    _active = active;
                    _skin = GUI.skin;
                    _field = _skin.textField;
                    _area = _skin.textArea;
                    _mouseHoverEnabled = MouseHoverEnabled;
                    _decorateNavigationRows = DecorateNavigationRows;
                    if (!active) return;
                    MouseHoverEnabled = mouseHoverEnabled;
                    DecorateNavigationRows = decorateNavigationRows;
                    GUIStyle field = RecessedField.Current, area = RecessedArea.Current;
                    _skin.textField = field;
                    _skin.textArea = area;
                }
                public void Dispose()
                {
                    if (!_active) return;
                    MouseHoverEnabled = _mouseHoverEnabled;
                    DecorateNavigationRows = _decorateNavigationRows;
                    _skin.textField = _field;
                    _skin.textArea = _area;
                }
            }


            private static bool InGameView => PaintingGameViewUI
#if UNITY_EDITOR
            || UnityEditor.EditorGUIUtility.isProSkin
#endif
        ;

            public static Color listReadabilityRed = new(0.9f, 0.8f, 0.8f, 1);
            public static Color listReadabilityBlue = new(0.8f, 0.8f, 0.9f, 1);

            public delegate GUIStyle CreateGUI();

            public class PegiGuiStyle : IPEGI
            {
                private GUIStyle editorGui;
                private GUIStyle playtime;
                private GUIStyle editorGuiInList;
                private GUIStyle playtimeInList;

                private readonly CreateGUI generator;

                public GUIStyle Current
                {
                    get
                    {
                        if (InGameView)
                        {
                            if (InList)
                            {
                                playtimeInList ??= generator();
                                return playtimeInList;
                            }

                            playtime ??= generator();

                            return playtime;
                        }

                        if (InList)
                        {
                            editorGuiInList ??= generator();

                            return editorGuiInList;
                        }

                        editorGui ??= generator();

                        return editorGui;
                    }
                }

                public PegiGuiStyle(CreateGUI generator)
                {
                    this.generator = generator;
                }

                #region Inspector

                private readonly EnterExitContext _inspectedProperty = new();

                void IPEGI.Inspect()
                {
                    using (_inspectedProperty.StartContext())
                    {

                        var cur = Current;

                        var al = cur.alignment;

                        if ("Allignment".ConstL().Edit_Enum(ref al).NL())
                            cur.alignment = al;

                        var fs = cur.fontSize;
                        if ("Font Size".ConstL().Edit(ref fs).NL())
                            cur.fontSize = fs;

                        if ("Padding".PL().IsFoldout().NL())
                        {
                            RectOffset pad = cur.padding;

                            if (Edit(ref pad, -15, 15).NL())
                                cur.padding = pad;
                        }

                        if ("Margins".PL().IsFoldout().NL())
                        {
                            RectOffset mar = cur.margin;

                            if (Edit(ref mar, -15, 15).NL())
                                cur.margin = mar;
                        }
                    }
                }

                #endregion
            }

            #region Button

            public static PegiGuiStyle ImageButton = new(() => new GUIStyle(GUI.skin.button)
            {
                clipping = ClipLongLabels,
                overflow = new RectOffset(-3, -3, 0, 0),
                margin = new RectOffset(1, -3, 1, 1)
            });

 

            public static PegiGuiStyle ScalableBlueText(int fontSize)
            {
                _scalableBlueText.Current.fontSize = fontSize;
                return _scalableBlueText;
            }

            private static readonly PegiGuiStyle _scalableBlueText = new(() => new GUIStyle(GUI.skin.label)
            {
                wordWrap = false,
                fontStyle = FontStyle.Bold,
                clipping = ClipLongLabels,
                normal = { textColor = InGameView ? new Color32(120, 120, 255, 255) : new Color32(40, 40, 255, 255) },
                margin = new RectOffset(0, 0, 0, -15),
                fontSize = 14
            });

            #endregion

            public static readonly PegiGuiStyle BlurButtonFallback = new(() => new GUIStyle(Dropdown.Field.Current)
            {
                alignment = TextAnchor.MiddleCenter,
                fixedHeight = 36,
                padding = new RectOffset(12, 12, 0, 0)
            });

            public static readonly PegiGuiStyle BlurButtonForeground = new(() =>
            {
                var style = new GUIStyle(BlurButtonFallback.Current);
                style.normal.background = null;
                style.hover.background = null;
                style.active.background = null;
                style.focused.background = null;
                style.onNormal.background = null;
                style.onHover.background = null;
                style.onActive.background = null;
                style.onFocused.background = null;
                return style;
            });

            internal static readonly PegiGuiStyle ToggleFallback = new(() => new GUIStyle
            {
                normal = { background = Dropdown.RoundedBackground(Color.white, Color.white, radius: 16) },
                border = new RectOffset(16, 16, 16, 16)
            });

            public static readonly PegiGuiStyle DataGroup = new(() => new GUIStyle
            {
                normal = { background = Dropdown.RoundedBackground(
                    InGameView ? new Color32(34, 39, 47, 255) : new Color32(255, 255, 255, 255),
                    InGameView ? new Color32(45, 51, 60, 255) : new Color32(224, 227, 233, 255), radius: 10) },
                border = new RectOffset(10, 10, 10, 10),
                padding = new RectOffset(12, 12, 8, 8),
                margin = new RectOffset(0, 0, 6, 10),
                stretchWidth = true
            });

            internal static readonly PegiGuiStyle SelectionBar = new(() => new GUIStyle
            {
                normal = { background = Dropdown.RoundedBackground(new Color32(10, 12, 15, 245), new Color32(10, 12, 15, 245), radius: 16) },
                border = new RectOffset(16, 16, 16, 16),
                padding = new RectOffset(4, 4, 4, 4),
                margin = new RectOffset(0, 0, 3, 3),
                stretchWidth = false
            });

            internal static readonly PegiGuiStyle SelectionOption = new(() => new GUIStyle(GUI.skin.label)
            {
                padding = new RectOffset(12, 12, 5, 5),
                margin = new RectOffset(0, 0, 0, 0),
                alignment = TextAnchor.MiddleCenter,
                fontSize = 14,
                wordWrap = false,
                normal = { textColor = new Color32(205, 209, 217, 255) },
                hover = { textColor = Color.white },
                active = { textColor = new Color32(255, 225, 145, 255) }
            });

            internal static readonly PegiGuiStyle SelectedSelectionOption = new(() => new GUIStyle(SelectionOption.Current)
            {
                normal = { background = Dropdown.RoundedBackground(new Color32(66, 72, 82, 255), new Color32(91, 97, 107, 255), radius: 12), textColor = Color.white },
                border = new RectOffset(12, 12, 12, 12)
            });
            public static class Dropdown
            {
                public static readonly PegiGuiStyle Field = new(() => CreateButton(false, false));
                public static readonly PegiGuiStyle OpenField = new(() => CreateButton(false, true));
                public static readonly PegiGuiStyle Option = new(() => CreateButton(true, false));
                public static readonly PegiGuiStyle SelectedOption = new(() => CreateButton(true, true));
                public static readonly PegiGuiStyle Panel = new(() => new GUIStyle
                {
                    normal = { background = RoundedBackground(
                        InGameView ? new Color32(23, 27, 33, 255) : new Color32(242, 243, 245, 255),
                        InGameView ? new Color32(61, 69, 80, 255) : new Color32(177, 182, 191, 255)) },
                    border = new RectOffset(6, 6, 6, 6),
                    padding = new RectOffset(5, 5, 5, 5),
                    margin = new RectOffset(0, 0, 4, 6)
                });
                public static readonly PegiGuiStyle Search = new(() =>
                {
                    var style = InGameView ? RecessedInput(GUI.skin.textField) : CreateButton(false, false);
                    style.padding = new RectOffset(10, 10, 0, 0);
                    style.margin = new RectOffset(0, 0, 0, 5);
                    style.fixedHeight = 30;
                    return style;
                });
                public static readonly PegiGuiStyle Indicator = new(() => new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 12,
                    wordWrap = false,
                    normal = { textColor = InGameView ? new Color32(245, 206, 112, 255) : new Color32(126, 88, 18, 255) }
                });

                private static GUIStyle CreateButton(bool option, bool selected)
                {
                    Color text = InGameView ? new Color32(230, 233, 239, 255) : new Color32(36, 40, 48, 255);
                    Color accent = InGameView ? new Color32(245, 206, 112, 255) : new Color32(126, 88, 18, 255);
                    Color fill = InGameView ? new Color32(35, 41, 50, 255) : new Color32(250, 251, 252, 255);
                    Color border = InGameView ? new Color32(77, 87, 101, 255) : new Color32(168, 177, 190, 255);
                    Color hover = InGameView ? new Color32(48, 58, 72, 255) : new Color32(225, 232, 243, 255);
                    Color pressed = InGameView ? new Color32(29, 35, 44, 255) : new Color32(207, 217, 232, 255);
                    if (selected)
                    {
                        border = accent;
                        if (option)
                        {
                            fill = InGameView ? new Color32(64, 56, 36, 255) : new Color32(247, 235, 205, 255);
                            text = accent;
                        }
                    }

                    var style = new GUIStyle(GUI.skin.button)
                    {
                        alignment = TextAnchor.MiddleLeft,
                        fontSize = 13,
                        fontStyle = FontStyle.Normal,
                        richText = false,
                        wordWrap = false,
                        clipping = ClipLongLabels,
                        fixedWidth = 0,
                        fixedHeight = option ? 30 : 32,
                        stretchWidth = true,
                        border = new RectOffset(6, 6, 6, 6),
                        padding = option ? new RectOffset(28, 10, 0, 0) : new RectOffset(10, 28, 0, 0),
                        margin = new RectOffset(0, 0, 1, 1),
                        normal = { background = option && !selected ? null : RoundedBackground(fill, border), textColor = text },
                        hover = { background = RoundedBackground(hover, border), textColor = text },
                        active = { background = RoundedBackground(pressed, border), textColor = text },
                        focused = { background = RoundedBackground(hover, border), textColor = text }
                    };
                    return style;
                }

                internal static Texture2D RoundedBackground(Color fill, Color border, float radius = 6)
                {
                    const int size = 32;
                    var pixels = new Color[size * size];
                    for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        var point = new Vector2(x + 0.5f, y + 0.5f);
                        var center = new Vector2(Mathf.Clamp(point.x, radius, size - radius), Mathf.Clamp(point.y, radius, size - radius));
                        float distance = Vector2.Distance(point, center) - radius;
                        Color color = Color.Lerp(fill, border, Mathf.Clamp01(distance + 1.5f));
                        color.a *= Mathf.Clamp01(0.5f - distance);
                        pixels[y * size + x] = color;
                    }
                    var texture = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
                    {
                        hideFlags = HideFlags.HideAndDontSave,
                        wrapMode = TextureWrapMode.Clamp,
                        filterMode = FilterMode.Bilinear
                    };
                    texture.SetPixels(pixels);
                    texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
                    return texture;
                }
            }

            public static class ListSelector
            {
                public static readonly PegiGuiStyle Row = new(() => CreateRow(false));
                public static readonly PegiGuiStyle SelectedRow = new(() => CreateRow(true));
                public static readonly PegiGuiStyle Label = new(() => new GUIStyle(GUI.skin.button)
                {
                    fixedHeight = 32,
                    stretchWidth = true,
                    alignment = TextAnchor.MiddleLeft,
                    fontSize = 14,
                    richText = false,
                    wordWrap = false,
                    clipping = ClipLongLabels,
                    margin = new RectOffset(0, 4, 0, 0),
                    padding = new RectOffset(4, 4, 0, 0),
                    normal = { background = null, textColor = InGameView ? new Color32(230, 233, 239, 255) : new Color32(36, 40, 48, 255) },
                    hover = { background = null, textColor = InGameView ? Color.white : Color.black },
                    active = { background = null, textColor = InGameView ? new Color32(190, 210, 240, 255) : new Color32(0, 93, 190, 255) },
                    focused = { background = null, textColor = InGameView ? new Color32(190, 210, 240, 255) : new Color32(0, 93, 190, 255) }
                });
                public static readonly PegiGuiStyle Info = new(() =>
                {
                    Color blue = InGameView ? new Color32(107, 173, 255, 255) : new Color32(0, 100, 215, 255);
                    return new GUIStyle(GUI.skin.button)
                    {
                        fixedWidth = 32,
                        fixedHeight = 32,
                        alignment = TextAnchor.MiddleCenter,
                        fontSize = 16,
                        fontStyle = FontStyle.Bold,
                        margin = new RectOffset(0, 0, 0, 0),
                        padding = new RectOffset(0, 0, 0, 0),
                        border = new RectOffset(15, 15, 15, 15),
                        normal = { background = Dropdown.RoundedBackground(Color.clear, blue, 15), textColor = blue },
                        hover = { background = Dropdown.RoundedBackground(new Color(blue.r, blue.g, blue.b, 0.12f), blue, 15), textColor = blue },
                        active = { background = Dropdown.RoundedBackground(new Color(blue.r, blue.g, blue.b, 0.25f), blue, 15), textColor = blue },
                        focused = { background = Dropdown.RoundedBackground(new Color(blue.r, blue.g, blue.b, 0.12f), blue, 15), textColor = blue }
                    };
                });

                private static GUIStyle CreateRow(bool selected)
                {
                    return new GUIStyle
                    {
                        fixedHeight = 40,
                        stretchWidth = true,
                        border = new RectOffset(6, 6, 6, 6),
                        margin = new RectOffset(0, 0, 1, 1),
                        padding = new RectOffset(8, 4, 4, 4),
                        normal = { background = null }
                    };
                }
            }

            #region Toggle

            public static PegiGuiStyle ToggleButton = new(() => {
                var tmp = new GUIStyle(GUI.skin.button)
                {
                    border = new RectOffset(0, 0, 0, 0) // Remove borders
                };
                tmp.normal.background = null; // Remove background
                tmp.hover.background = null; // Remove hover background
                tmp.active.background = null; // Remove active background
                tmp.imagePosition = ImagePosition.ImageOnly; // Show only the image

                return tmp;
            });

            private static readonly PegiGuiStyle ToggleLabel_Off = new(() => new GUIStyle(GUI.skin.label)
            {
                contentOffset = new Vector2(0, 2),
                wordWrap = true,
                alignment = TextAnchor.LowerLeft,
                normal = { textColor = InGameView ? new Color32(255, 255, 255, 255) : new Color32(40, 40, 40, 255) }
            });

            private static readonly PegiGuiStyle ToggleLabel_On = new(() => new GUIStyle(GUI.skin.label)
            {
                contentOffset = new Vector2(0, 6),
                alignment = TextAnchor.LowerLeft,
                wordWrap = true
            });

            public static PegiGuiStyle ToggleLabel(bool isOn) => isOn ? ToggleLabel_On : ToggleLabel_Off;

            #endregion

            #region List

            public static PegiGuiStyle ListLabel = new(() => new GUIStyle(GUI.skin.label)
            {
                margin = new RectOffset(9, 1, 6, 1),
                fontSize = 14,
                clipping = ClipLongLabels,
                richText = true,
                wordWrap = false,
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                normal =
            {
                textColor = InGameView ? new Color32(255, 255, 255, 255) : new Color32(43, 30, 11, 255)
            }
            });

            #endregion

            public static class Text
            {

                #region Fold / Enter / Exit

                public static PegiGuiStyle EnterLabel = new(() => AddBgIfList(new GUIStyle
                {
                    padding = InGameView ? new RectOffset(8, 0, 4, 7) : new RectOffset(10, 10, 10, 0),
                    margin = InGameView ? new RectOffset(9, 0, 3, 3) : new RectOffset(9, 0, 0, 0),
                    fontSize = InGameView ? 14 : 12,
                    richText = true,
                    wordWrap = false,
                    clipping = InGameView ? ClipLongLabels : TextClipping.Overflow,
                    alignment = TextAnchor.MiddleLeft,
                    fontStyle = FontStyle.Bold,
                    contentOffset = InGameView ? new Vector2(0, 0) : new Vector2(0, -6),
                    normal = { textColor = InGameView ? new Color32(255, 255, 220, 255) : new Color32(43, 30, 77, 255) }
                }));

                public static PegiGuiStyle ExitLabel = new(() => AddBgIfList(new GUIStyle
                {
                    padding = InGameView ? new RectOffset(0, 0, 4, 7) : new RectOffset(10, 10, 10, 0),
                    margin = InGameView ? new RectOffset(9, 0, 3, 3) : new RectOffset(9, 0, 0, 0),
                    fontSize = 13,
                    richText = true,
                    wordWrap = false,
                    clipping = ClipLongLabels,
                    alignment = TextAnchor.MiddleLeft,
                    fontStyle = FontStyle.Italic,
                    contentOffset = InGameView ? new Vector2(0, 0) : new Vector2(0, -6),
                    normal = { textColor = InGameView ? new Color32(160, 160, 160, 255) : new Color32(77, 77, 77, 255) }
                }));

                /// <summary>ExitLabel for the innermost (current) entered context: bold yellow.</summary>
                public static PegiGuiStyle ActiveExitLabel = new(() => AddBgIfList(new GUIStyle
                {
                    padding = InGameView ? new RectOffset(0, 0, 4, 7) : new RectOffset(10, 10, 10, 0),
                    margin = InGameView ? new RectOffset(9, 0, 3, 3) : new RectOffset(9, 0, 0, 0),
                    fontSize = 13,
                    richText = true,
                    wordWrap = false,
                    clipping = ClipLongLabels,
                    alignment = TextAnchor.MiddleLeft,
                    fontStyle = FontStyle.Bold,
                    contentOffset = InGameView ? new Vector2(0, 0) : new Vector2(0, -6),
                    normal = { textColor = InGameView ? new Color32(255, 220, 40, 255) : new Color32(150, 100, 0, 255) }
                }));

                public static PegiGuiStyle FoldedOut = new(() => new GUIStyle
                {
                    margin = new RectOffset(40, 10, 10, 10),
                    fontSize = 12,
                    richText = true,
                    wordWrap = false,
                    clipping = ClipLongLabels,
                    alignment = TextAnchor.MiddleLeft,
                    fontStyle = FontStyle.Bold,
                    imagePosition = ImagePosition.ImageLeft,
                    normal = { textColor = InGameView ? new Color32(200, 220, 220, 255) : new Color32(43, 77, 33, 255) }
                });

                #endregion


                public static PegiGuiStyle ClickableText = new(() => new GUIStyle(GUI.skin.label)
                {
                    wordWrap = false,
                    fontStyle = FontStyle.Bold,
                    //clipping = ClipLongLabels,
                    contentOffset = new Vector2(0, 4),
                    alignment = TextAnchor.MiddleLeft,
                    normal = { textColor = InGameView ? new Color32(220, 220, 255, 255) : new Color32(40, 40, 40, 255) }
                });

                public static PegiGuiStyle Header = new(() => new GUIStyle(GUI.skin.label)
                {
                    margin = new RectOffset(9, 1, 6, 1),
                    fontSize = 16,
                    clipping = ClipLongLabels,
                    richText = true,
                    wordWrap = false,
                    alignment = TextAnchor.MiddleLeft,
                    fontStyle = FontStyle.Bold,
                    normal =
                    {
                        textColor = InGameView ? new Color32(255, 128, 128, 255) : new Color32(255, 0, 0, 255)
                    }
                });

                public static PegiGuiStyle Normal = new(() => 
                {
                    var style = new GUIStyle(GUI.skin.label);
                    return  AddBgIfList(style);
                });

                public static PegiGuiStyle Bald = new(() => AddBgIfList(new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold }));

                // The question between Cancel and Confirm wraps, so a long one never shrinks or hides the buttons.
                public static PegiGuiStyle ConfirmationQuestion = new(() => new GUIStyle(GUI.skin.label)
                {
                    fontStyle = FontStyle.Bold,
                    wordWrap = true,
                    stretchWidth = true,
                    alignment = TextAnchor.MiddleCenter,
                });

                public static PegiGuiStyle Confirmation = new(() => new GUIStyle(GUI.skin.label)
                {
                    fontStyle = FontStyle.Bold,
                    wordWrap = false,
                    clipping = ClipLongLabels,
                    stretchWidth = true,
                });

                public static PegiGuiStyle Selected = new(() =>
                {
                    var style = new GUIStyle(GUI.skin.label) 
                    { 
                        fontStyle = FontStyle.Bold ,
                        contentOffset = new Vector2(0, 6),
                        normal = new GUIStyleState() {
                            
                            textColor = new Color(0.8f, 0.8f, 1f, 1f) } };
                    if (!InGameView)
                        style.normal.background = Texture2D.whiteTexture;
                    return AddBgIfList(style);
                });

                public static PegiGuiStyle Clipping = new(() => AddBgIfList(new GUIStyle(GUI.skin.label) { clipping = TextClipping.Clip }));

                public static PegiGuiStyle ProgressBarLabel = new(() => new GUIStyle(GUI.skin.label)
                {
                    clipping = ClipLongLabels,
                    wordWrap = false,
                    fontSize = 12,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(4, 4, 0, 0)
                });

                public static PegiGuiStyle Overflow = new(() => AddBgIfList(new GUIStyle(GUI.skin.label)
                {
                    clipping = TextClipping.Overflow,
                    wordWrap = true,
                    fontSize = 12
                }));

                public static PegiGuiStyle Hint = new(() => new GUIStyle(GUI.skin.label)
                {
                    clipping = ClipLongLabels,
                    wordWrap = true,
                    fontSize = 10,
                    fontStyle = FontStyle.Italic,
                    normal =
                    {
                        textColor = InGameView ? new Color32(192, 192, 100, 255) : new Color32(64, 64, 11, 255)
                    }
                });

                public static PegiGuiStyle Warning = new(() => new GUIStyle(GUI.skin.label)
                {
                    clipping = ClipLongLabels,
                    wordWrap = true,
                    fontSize = 13,
                    fontStyle = FontStyle.BoldAndItalic,
                    normal =
                    {
                        textColor = InGameView ? new Color32(255, 20, 20, 255) : new Color32(255, 64, 64, 255)
                    }
                });
            }

            #region Line

            public static PegiGuiStyle HorizontalLine = new(() => new GUIStyle
            {
                normal = { background = Texture2D.whiteTexture },
                margin = new RectOffset(0, 0, 4, 4),
                fixedHeight = 1
            });

            #endregion

            public static class Background
            {
                public static BackgroundStyle ExitLabel = new(new Color(0.4f, 0.4f, 0.4f, 0.3f));
                public static BackgroundStyle ListLabel = new(new Color(0.6f, 0.6f, 0.5f, 0.5f));
                public static BackgroundStyle List = new(new Color(0.4f, 0.4f, 0.4f, 0.5f));
                public static BackgroundStyle SelectedLabel = new(new Color(0.4f, 0.4f, 0.8f, 1f));

                public class BackgroundStyle
                {
                    private Color _color;
                    private readonly GUIStyle style = new();
                    private Texture2D texture; // = new Texture2D(1, 1);


                    internal GUIStyle Get()
                    {
                        if (!texture)
                        {
                            texture = new Texture2D(1, 1);
                            texture.SetPixel(0, 0, _color);
                            texture.Apply();
                            style.normal.background = texture;
                        }

                        return style;
                    }

                    public IDisposable SetDisposible()
                    {
                        pegi.nextBgStyle.Add(this);
                        return QcSharp.DisposableAction(()=> pegi.nextBgStyle.Remove(this));
                    }

                    public BackgroundStyle(Color color)
                    {
                        _color = color;
                    }
                }
            }


            // Todo: Only give texture with BG for Lists
            private static GUIStyle AddBgIfList(GUIStyle style)
            {
                if (InList && !InGameView)
                    style.normal.background = Texture2D.whiteTexture;
                return style;
            }


            private static int _inspectedFont = -1;
            private static int _iteratiedFont;

            private static void InspectInteranl(string StyleName, PegiGuiStyle style)
            {
                if (StyleName.PL().IsEntered(ref _inspectedFont, _iteratiedFont).NL())
                {
                    "Example text in {0} style ".F(StyleName).PL(style: style).NL();
                    style.Nested_Inspect().NL();
                }

                _iteratiedFont++;
            }

            public static pegi.ChangesToken Inspect()
            {
                var changed = pegi.ChangeTrackStart();

                _iteratiedFont = 0;

                InspectInteranl("Clipping Text", Text.Clipping);

                InspectInteranl("Overfloaw text", Text.Overflow);

                InspectInteranl("Text Button", Text.ClickableText);

                InspectInteranl("Enter Label", Text.EnterLabel);

                InspectInteranl("Exit Label", Text.ExitLabel);
                InspectInteranl("Active Exit Label", Text.ActiveExitLabel);

                InspectInteranl("Hint Text", Text.Hint);

                InspectInteranl("Warning Text", Text.Warning);

                return changed;
            }
        }
    }
}
