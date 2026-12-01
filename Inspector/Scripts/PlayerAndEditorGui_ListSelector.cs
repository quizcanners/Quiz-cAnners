using System;
using System.Collections.Generic;
using QuizCanners.Utils;
using UnityEngine;

namespace QuizCanners.Inspect
{
    public static partial class pegi
    {
        private static readonly GUIContent _listSelectorLabel = new();
        private static readonly GUILayoutOption[] _listSelectorExpand = { GUILayout.ExpandWidth(true), GUILayout.MinWidth(0) };

        // The caller owns the horizontal row and decides what inspection navigation means.
        private static bool ClickInspectEnterButton(string toolTip = null)
        {
            bool previousDataChanged = GlobChanged;
            bool previousGuiChanged = GUI.changed;
            Color previousBackground = GUI.backgroundColor;
            Color previousColor = GUI.color;
            GUI.backgroundColor = Color.white;
            try
            {
                return Icon.Enter.ClickUnFocus(toolTip ?? Msg.InspectElement.GetText(), size: 32);
            }
            finally
            {
                GlobChanged = previousDataChanged;
                GUI.changed = previousGuiChanged;
                GUI.backgroundColor = previousBackground;
                GUI.color = previousColor;
            }
        }

        // The row reports intent. The collection decides whether this is single or multiple selection.
        public static void Select_List_Row(this TextLabel label, out bool enterClicked, ref bool selected)
        {
            NL();
            bool previousGuiChanged = GUI.changed;
            Color previousBackground = GUI.backgroundColor;
            Color previousColor = GUI.color;
            GUI.backgroundColor = Color.white;
            try
            {
                using (new GUILayout.HorizontalScope(
                    selected ? Styles.ListSelector.SelectedRow.Current : Styles.ListSelector.Row.Current, _listSelectorExpand))
                {
                    _listSelectorLabel.text = label.label;
                    _listSelectorLabel.tooltip = label.label;
                    GUI.color = selected ? previousColor * new Color(1f, 0.84f, 0.25f, 1f) : previousColor;
                    if (BlurButton.LayoutPlain(_listSelectorLabel, Styles.ListSelector.Label.Current, _listSelectorExpand))
                    {
                        selected = !selected;
                        UnFocus();
                        GameView.LatestEvent = LatestInteractionEvent.Click;
                    }

                    GUI.color = previousColor;
                    enterClicked = ClickInspectEnterButton();
                }
            }
            finally
            {
                GUI.changed = previousGuiChanged;
                GUI.backgroundColor = previousBackground;
                GUI.color = previousColor;
            }
        }

        public static ChangesToken Select_List_Edit<T>(this CollectionInspectorMeta listMeta, List<T> list, ref int selected)
        {
            int previousSelection = selected;
            ChangesToken changed = SelectListEdit(listMeta, list, ref selected, null);
            if (previousSelection != selected)
                changed |= true.FeedChanges_Internal(LatestInteractionEvent.Click);
            return changed;
        }

        public static ChangesToken Select_List_Edit<T>(this CollectionInspectorMeta listMeta, List<T> list, List<T> selected)
        {
            if (selected == null)
                throw new ArgumentNullException(nameof(selected));
            if (ReferenceEquals(list, selected))
                throw new ArgumentException("The options and selected items must be different lists.", nameof(selected));

            int singleSelection = -1;
            ChangesToken changed = SelectListEdit(listMeta, list, ref singleSelection, selected);
            if (list != null)
            {
                for (int i = selected.Count - 1; i >= 0; i--)
                {
                    if (list.Contains(selected[i]))
                        continue;
                    selected.RemoveAt(i);
                    changed |= true.FeedChanges_Internal(LatestInteractionEvent.Click);
                }
            }
            return changed;
        }

        private static ChangesToken SelectListEdit<T>(CollectionInspectorMeta listMeta, List<T> list,
            ref int singleSelection, List<T> multipleSelection_Optional)
        {
            if (listMeta == null)
                throw new ArgumentNullException(nameof(listMeta));

            bool previousChanged = GlobChanged;
            bool previousGuiChanged = GUI.changed;
            GlobChanged = false;
            GUI.changed = false;
            try
            {
                if (list == null)
                {
                    "List is null".PL().WriteWarning().NL();
                    return ChangesToken.False;
                }

                bool hadSelection = singleSelection >= 0 && singleSelection < list.Count;
                T selectedItem = hadSelection ? list[singleSelection] : default;
                if (!hadSelection)
                    singleSelection = -1;
                if (listMeta.InspectedElement < -1 || listMeta.InspectedElement >= list.Count)
                    listMeta.InspectedElement = -1;

                int previousInspected = listMeta.InspectedElement;
                using (collectionInspector.Write_Search_ListLabel(listMeta, list))
                {
                    // Search, Back and header clicks are presentation changes.
                    GlobChanged = false;
                    GUI.changed = false;
                    if (listMeta.IsAnyEntered)
                        collectionInspector.ExitOrDrawPEGI(list, ref listMeta.inspectedElement_Internal, listMeta);
                    else
                    {
                        collectionInspector.Edit_List_Order(list, listMeta);
                        if (list != collectionInspector.reordering)
                        {
                            T added = default;
                            collectionInspector.TryShowListAddNewOption(list, ref added, listMeta);
                            NL();
                            if (hadSelection)
                                singleSelection = list.IndexOf(selectedItem);

                            if (list.Count == 0)
                                "Empty List of {0}".F(listMeta.Label).PL(Styles.Text.Header).NL();

                            foreach (T element in collectionInspector.InspectionIndexes(list, listMeta))
                            {
                                int index = collectionInspector.Index;
                                bool selected = multipleSelection_Optional != null
                                    ? multipleSelection_Optional.Contains(element) : index == singleSelection;
                                bool wasSelected = selected;
                                bool enterClicked;
                                if (element is IPEGI_ListSelector custom)
                                    custom.InspectInList(out enterClicked, ref selected);
                                else
                                    element.GetNameForInspector().PL().Select_List_Row(out enterClicked, ref selected);
                                NL();

                                if (multipleSelection_Optional != null && selected != wasSelected)
                                {
                                    if (selected)
                                        multipleSelection_Optional.Add(element);
                                    else
                                        multipleSelection_Optional.Remove(element);
                                    true.FeedChanges_Internal(LatestInteractionEvent.Click);
                                }
                                else if (multipleSelection_Optional == null && selected && index != singleSelection)
                                {
                                    singleSelection = index;
                                    selectedItem = element;
                                    hadSelection = true;
                                    true.FeedChanges_Internal(LatestInteractionEvent.Click);
                                }

                                if (enterClicked)
                                {
                                    listMeta.InspectedElement = index;
                                    GameView.LatestEvent = LatestInteractionEvent.Enter;
                                    break;
                                }
                            }
                            if (!listMeta.IsAnyEntered)
                            {
                                collectionInspector.TryShowListCreateNewOptions(list, ref added, listMeta);
                                CopyPaste.InspectOptions<T>(listMeta);
                            }
                        }
                    }
                }

                if (multipleSelection_Optional == null)
                    singleSelection = hadSelection ? list.IndexOf(selectedItem) : -1;
                if (previousInspected != listMeta.inspectedElement_Internal)
                    listMeta.OnChanged();
                NL();
                return new ChangesToken(GlobChanged);
            }
            finally
            {
                GlobChanged |= previousChanged;
                GUI.changed |= previousGuiChanged;
            }
        }
    }
}
