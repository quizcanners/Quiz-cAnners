#if UNITY_EDITOR

using UnityEngine;
using UnityEditor;
using QuizCanners.Utils;

namespace QuizCanners.Inspect
{
    [InitializeOnLoad]
    public class PlayerAndEditorGui_HierarchyWarnings
    {
        static PlayerAndEditorGui_HierarchyWarnings()
        {
#if UNITY_6000_6_OR_NEWER
            EditorApplication.hierarchyWindowItemByEntityIdOnGUI += HierarchyItemCB;
#else
            EditorApplication.hierarchyWindowItemOnGUI += HierarchyItemCB;
#endif
        }

#if UNITY_6000_6_OR_NEWER
        static void HierarchyItemCB(EntityId instanceId, Rect selectionRect)
            => DrawWarning(EditorUtility.EntityIdToObject(instanceId), selectionRect);
#else
        static void HierarchyItemCB(int instanceId, Rect selectionRect)
            => DrawWarning(EditorUtility.InstanceIDToObject(instanceId), selectionRect);
#endif

        private static void DrawWarning(Object inst, Rect selectionRect)
        {
            if (!inst)
                return;

            GameObject go = inst as GameObject;

            if (!go)
                return;

            var na = go.GetComponents<INeedAttention>();
            string msg = "";

            foreach (var a in na)
            {
                if (a.TryGetAttentionMessage(out var currentMessage))
                    msg += currentMessage;
            }

            if (msg.IsNullOrEmpty())
                return;

            Rect r = new(selectionRect)
            {
                x = 30,
                width = 18
            };

            GUIContent cnt = new(Icon.Warning.GetIcon().texture, msg);
            GUI.Label(r, cnt);
        }
    }
}
#endif
