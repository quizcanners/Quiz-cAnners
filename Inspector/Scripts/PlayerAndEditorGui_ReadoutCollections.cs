using System;
using System.Collections.Generic;
using System.Globalization;

namespace QuizCanners.Inspect
{
    public static partial class pegi
    {
        public static partial class Readout
        {
            // A diagnostic read examines a bounded slice. Unknown/unexamined is not healthy.
            public const int CollectionScanSize = 2048;
            internal static void Collection<T>(TextLabel label, IReadOnlyList<T> list)
            {
                string key = label.key ?? "~" + label.label;
                Leaf(label.key);
                if (!s_collect || s_help || s_targetKey != null && s_targetKey != label.key) return;
                if (list == null) { AddLine(key + "=n/a (collection unavailable)", 2, key); return; }
                if (label.secret) { AddLine(key + "=[redacted]", 3, key); return; }
                if (list.Count == 0) return;
                int start = (int)Math.Min(list.Count, (long)s_scan * CollectionScanSize);
                int end = Math.Min(list.Count, start + CollectionScanSize);
                int unknown = 0;
                bool needsAttention = false;
                for (int i = start; i < end; i++)
                {
                    if (!(list[i] is INeedAttention attention)) { unknown++; continue; }
                    string itemKey = key + "[#" + i.ToString(CultureInfo.InvariantCulture) + "]";
                    try
                    {
                        string issue = attention.NeedAttention();
                        if (!string.IsNullOrWhiteSpace(issue))
                        {
                            needsAttention = true;
                            AddLine("~" + itemKey + ": " + OneLine(issue), 1, itemKey);
                        }
                    }
                    catch (Exception ex)
                    {
                        needsAttention = true;
                        AddLine("~" + itemKey + ": n/a (" + ex.GetType().Name + ")", 1, itemKey);
                    }
                }
                int uninspected = list.Count - (end - start);
                AddLine(key + ".count=" + list.Count.ToString(CultureInfo.InvariantCulture)
                    + (unknown > 0 ? "; attention_unknown=" + unknown.ToString(CultureInfo.InvariantCulture) : "")
                    + (uninspected > 0 ? "; uninspected=" + uninspected.ToString(CultureInfo.InvariantCulture) : ""),
                    needsAttention ? 1 : 2, key);
                if (unknown > 0)
                    AddLine(key + ".attention_unknown=" + unknown.ToString(CultureInfo.InvariantCulture)
                        + " (items do not implement INeedAttention)", 2, key);
                if (start > 0 || end < list.Count)
                    AddLine(key + ".scan=" + start.ToString(CultureInfo.InvariantCulture) + ".." + end.ToString(CultureInfo.InvariantCulture)
                        + "; uninspected=" + (list.Count - (end - start)).ToString(CultureInfo.InvariantCulture)
                        + (end < list.Count ? "; scan=" + (s_scan + 1).ToString(CultureInfo.InvariantCulture) : "; scan=0"), 2, key);
            }
        }
    }
}
