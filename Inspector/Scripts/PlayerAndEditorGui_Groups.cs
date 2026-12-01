using System.Collections;
using System.Reflection;
using QuizCanners.Utils;
using UnityEngine;

namespace QuizCanners.Inspect
{
    public static partial class pegi
    {
        private static bool _groupStarted;
        private static int _dataGroupDepth;
        private static uint _groupContentVersion, _groupSplitCheckpoint, _previousGroupSplitCheckpoint;
        private static readonly GUILayoutOption[] SplitterOptions = { GUILayout.ExpandWidth(true) };

        // Runtime BeginVertical doesn't expose its rect. Read the parent's last entry without
        // consuming controls, boxing Rect, caching an earlier frame or adding layout entries.
        private static class GroupRect
        {
            private static readonly FieldInfo Current = typeof(GUILayoutUtility).GetField("current", BindingFlags.Static | BindingFlags.NonPublic);
            private static readonly FieldInfo Groups = Current?.FieldType.GetField("layoutGroups", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            private static readonly FieldInfo TopLevel = Current?.FieldType.GetField("topLevel", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            internal static readonly bool Available = Groups != null && TopLevel != null
                && typeof(Stack).IsAssignableFrom(Groups.FieldType);

            internal static Rect Get()
            {
                object cache = Current.GetValue(null);
                var groups = (Stack)Groups.GetValue(cache);
                object group = groups.Pop();
                object parent;
                try
                {
                    parent = groups.Peek();
                }
                finally
                {
                    groups.Push(group);
                }

                TopLevel.SetValue(cache, parent);
                try
                {
                    return GUILayoutUtility.GetLastRect();
                }
                finally
                {
                    TopLevel.SetValue(cache, group);
                }
            }
        }

        private static class DataGroupShader
        {
            internal static readonly int SizeId = Shader.PropertyToID("_PegiGroupSize");
        }

        private static uint BeginDataGroup()
        {
            GUIStyle style = Styles.DataGroup.Current;
            Texture texture = null;
            Material material = null;
            bool blurred = false;
            if (currentMode == PegiPaintingMode.GameViewGUI && Event.current.type == EventType.Repaint
                && GroupRect.Available)
            {
                var provider = Singleton.Get<IWorldBlurProvider>();
                blurred = provider != null && !(provider is Object unityObject && !unityObject)
                    && provider.IsSingletonActive && provider is IWorldBlurButtonProvider panels
                    && panels.TryGetWorldBlurButton(out texture, out material)
                    && texture && material && material.shader.isSupported
                    && material.HasProperty(DataGroupShader.SizeId) && material.passCount > 2;
            }

            Color previousTint = GUI.backgroundColor;
            GUI.backgroundColor = Color.white;
            bool started = false;
            try
            {
                GUILayout.BeginVertical(blurred ? BlurButton.Foreground(style) : style);
                started = true;
                if (blurred)
                {
                    Rect rect = GroupRect.Get();
                    Vector2 origin = GUIUtility.GUIToScreenPoint(rect.position);
                    float pixelsPerUnit = (GUIUtility.GUIToScreenPoint(rect.position + Vector2.right) - origin).magnitude;
                    material.SetTexture(BlurButton.WorldBlurId, texture);
                    material.SetVector(DataGroupShader.SizeId, new Vector4(rect.width, rect.height,
                        Mathf.Min(style.border.left, Mathf.Min(rect.width, rect.height) * 0.5f), 1 / pixelsPerUnit));
                    // Paint before any child; list headers and rows share this same background.
                    Graphics.DrawTexture(rect, texture, new Rect(0, 0, 1, 1), 0, 0, 0, 0, GUI.color, material, 2);
                }
            }
            catch
            {
                if (started)
                    GUILayout.EndVertical();
                throw;
            }
            finally
            {
                GUI.backgroundColor = previousTint;
            }

            uint previousCheckpoint = _groupSplitCheckpoint;
            _groupSplitCheckpoint = _groupContentVersion;
            _dataGroupDepth++;
            return previousCheckpoint;
        }

        private static void EndDataGroup(uint previousCheckpoint)
        {
            try
            {
                NL();
                GUILayout.EndVertical();
            }
            finally
            {
                _dataGroupDepth--;
                _groupSplitCheckpoint = previousCheckpoint;
            }
        }

        public static void DrawGroupSplitter()
        {
            if (_dataGroupDepth == 0 || _groupContentVersion == _groupSplitCheckpoint)
                return;

            NL();
            float screenPixelsPerPoint = 1;
#if UNITY_EDITOR
            if (!PaintingGameViewUI)
                screenPixelsPerPoint = UnityEditor.EditorGUIUtility.pixelsPerPoint;
#endif
            float pixelsPerUnit = (GUIUtility.GUIToScreenPoint(Vector2.up)
                - GUIUtility.GUIToScreenPoint(Vector2.zero)).magnitude * screenPixelsPerPoint;
            Rect rect = GUILayoutUtility.GetRect(0, 1 / pixelsPerUnit, SplitterOptions);
            float screenY = GUIUtility.GUIToScreenPoint(rect.position).y * screenPixelsPerPoint;
            rect.y += (Mathf.Round(screenY) - screenY) / pixelsPerUnit;
            if (Event.current.type == EventType.Repaint)
            {
                Color color = GUI.color;
                try
                {
                    GUI.color = color * (PaintingGameViewUI
                        ? new Color(1, 1, 1, 0.2f) : new Color(0, 0, 0, 0.2f));
                    GUI.DrawTexture(rect, Texture2D.whiteTexture);
                }
                finally { GUI.color = color; }
            }
            _groupSplitCheckpoint = _groupContentVersion;
        }

        // Groups are siblings: a second Start closes the first, just as NL closes a row.
        public static void StartGroup(bool show = true)
        {
            EndGroup();
            if (!show || currentMode == PegiPaintingMode.UI_Toolkit)
                return;

            NL();
            _previousGroupSplitCheckpoint = BeginDataGroup();
            _groupStarted = true;
        }

        public static void EndGroup()
        {
            if (!_groupStarted)
                return;

            _groupStarted = false;
            EndDataGroup(_previousGroupSplitCheckpoint);
        }
    }
}
