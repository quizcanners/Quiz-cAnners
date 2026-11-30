using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using QuizCanners.Utils;
using UnityEngine;

namespace QuizCanners.Inspect
{
    // Readout painting mode: the same Inspect() body that draws the Inspector is walked once more with every Write/Edit turned into
    // text for an agent, clicks never firing and enter-sites chosen by keyword instead of by the saved entered index.
    // Rules for bodies: see PEGiCulture.md (hide defaults, attention budgeting, keys not labels, readouts never act).
    public static partial class pegi
    {
        public static bool IsReadout => currentMode == PegiPaintingMode.Readout;

        /// <summary>False only in a targeted check run (selftest.owner.check) for another check: skip that check's work, not just its row.</summary>
        public static bool Wants(string check) => currentMode != PegiPaintingMode.Readout || Readout.WantsCheck(check);

        /// <summary>One row for the Inspector, the readout and tests. Inspector: a label that is tinted when it fails.
        /// Readout: a passing check is silent (counted), a failing one is a line, and a check named by the keywords answers its detail.</summary>
        public static bool Check(string key, bool ok, string detail = null)
        {
            if (currentMode == PegiPaintingMode.Readout)
            {
                Readout.CheckResult(key, ok ? Readout.Outcome.Pass : Readout.Outcome.Fail, detail);
                return ok;
            }
            if (ok) return true; // Normal checks are silent in every reader.
            using (SetBgColorDisposable(AttentionColor))
                ("FAIL " + key + (detail.IsNullOrEmpty() ? "" : " - " + detail)).PL().Write();
            NL();
            return ok;
        }

        /// <summary>The check does not apply on this device or build (not a failure). Say why in plain words.</summary>
        public static void Check_NotApplicable(string key, string reason)
        {
            if (currentMode == PegiPaintingMode.Readout)
            {
                Readout.CheckResult(key, Readout.Outcome.NotApplicable, reason);
                return;
            }
            ("n/a " + key + " - " + reason).PL().Write();
            NL();
        }

        /// <summary>A labelled fact: a label and its value in the Inspector, <c>key=value</c> in the readout. Never an edit control.</summary>
        public static TextToken Fact(this TextLabel label, string value)
        {
            if (currentMode == PegiPaintingMode.Readout)
            {
                Readout.Value(label, value);
                return TEXT_TOK;
            }
            label.Write();
            (value ?? "n/a").PL().Write();
            return TEXT_TOK;
        }

        public static TextLabel Key(this TextLabel label, string key)
        {
            label.key = key;
            return label;
        }

        public static TextLabel Secret(this TextLabel label)
        {
            label.secret = true;
            return label;
        }

        public static TextToken Fact(this TextLabel label, int value) => label.Fact(value.ToString(IsReadout ? CultureInfo.InvariantCulture : CultureInfo.CurrentCulture));
        public static TextToken Fact(this TextLabel label, long value) => label.Fact(value.ToString(IsReadout ? CultureInfo.InvariantCulture : CultureInfo.CurrentCulture));
        public static TextToken Fact(this TextLabel label, float value) => label.Fact(value.ToString(IsReadout ? CultureInfo.InvariantCulture : CultureInfo.CurrentCulture));
        public static TextToken Fact(this TextLabel label, double value) => label.Fact(value.ToString(IsReadout ? CultureInfo.InvariantCulture : CultureInfo.CurrentCulture));
        public static TextToken Fact(this TextLabel label, bool value) => label.Fact(value ? "true" : "false");

        public static partial class Readout
        {
            public enum Outcome { Pass, Fail, NotApplicable }

            public readonly struct CheckRecord
            {
                public readonly string Key, Detail;
                public readonly Outcome Result;
                public CheckRecord(string key, Outcome result, string detail) { Key = key; Result = result; Detail = detail; }
            }

            public static bool Active => currentMode == PegiPaintingMode.Readout;
            internal static bool EnterAll => s_enterAll;
            public static bool IsCheckRun => Active && s_enterAll;
            internal static bool WantsCheck(string key)
            {
                Leaf(key);
                return !s_help && (s_onlyCheck == null || s_onlyCheck == key);
            }

            private const int MaxChildrenListed = 20;

            private static readonly List<string> s_parts = new();
            private readonly struct Row
            {
                internal readonly int Priority, Sequence;
                internal readonly string Key, Text;
                internal Row(int priority, int sequence, string key, string text) { Priority = priority; Sequence = sequence; Key = key; Text = text; }
            }
            private static readonly List<Row> s_rows = new();
            private static readonly List<string> s_leaves = new();
            private static int s_partPriority, s_sequence, s_page, s_totalRows;
            private static string s_partKey;
            private static bool s_help, s_foundLeaf;
            private static int s_discoverLevel = -1, s_scan;
            private const int MaximumPage = 31, MaximumPayloadLines = 128;
            private static readonly List<List<string>> s_siteKeys = new();
            private static readonly List<List<string>> s_siteLabels = new();
            private static List<int> s_levels = new();
            private static List<string> s_children = new();
            private static string s_targetKey, s_onlyCheck;
            private static bool s_enterAll;
            private static readonly List<CheckRecord> s_records = new();
            private static bool s_collect;
            private static int s_maxLines, s_passed, s_failed, s_notApplicable;

            // Context level i is entered at index s_levels[i] while a readout runs (the saved entered index is never touched).
            internal static int EnteredFor(int level) => level >= 0 && level < s_levels.Count ? s_levels[level]
                : level == s_discoverLevel ? int.MaxValue : -1;

            internal static void Text(string text)
            {
                if (!s_collect || s_help || s_targetKey != null || text.IsNullOrEmpty()) return;
                s_parts.Add("~ " + OneLine(text.Trim()));
            }

            internal static void Text(in TextLabel label)
            {
                if (!label.key.IsNullOrEmpty()) Value(label, label.label);
                else Text(label.secret ? "[redacted]" : label.label);
            }

            // A warning is never the normal state, so it ranks with attention rows.
            internal static void Warning(in TextLabel label)
            {
                if (!label.key.IsNullOrEmpty()) { Value(label, label.label); s_partPriority = Math.Min(s_partPriority, 1); return; }
                if (!s_collect || s_help || s_targetKey != null || label.label.IsNullOrEmpty()) return;
                s_parts.Add("warning=" + (label.secret ? "[redacted]" : OneLine(label.label.Trim())));
                s_partPriority = Math.Min(s_partPriority, 1);
            }

            private static string OneLine(string value) => value?.Replace("\r", " ").Replace("\n", " ");

            private static void Leaf(string key)
            {
                if (key.IsNullOrEmpty()) return;
                if (!s_leaves.Contains(key)) s_leaves.Add(key);
                if (key == s_targetKey) s_foundLeaf = true;
            }

            internal static void Value(in TextLabel label, string value)
            {
                Leaf(label.key);
                if (!s_collect || s_help || s_targetKey != null && s_targetKey != label.key) return;
                bool unknown = value == null;
                string key = label.key.IsNullOrEmpty() ? "~" + label.label.Trim() : label.key;
                s_parts.Add(key + "=" + (label.secret ? "[redacted]" : unknown ? "n/a" : OneLine(value)));
                s_partPriority = Math.Min(s_partPriority, unknown ? 2 : 3);
                s_partKey ??= key;
            }

            internal static void Value(in TextLabel label, bool value) => Value(label, value ? "true" : "false");
            internal static void Value(in TextLabel label, int value) => Value(label, value.ToString(CultureInfo.InvariantCulture));
            internal static void Value(in TextLabel label, long value) => Value(label, value.ToString(CultureInfo.InvariantCulture));
            internal static void Value(in TextLabel label, float value) => Value(label, value.ToString("0.###", CultureInfo.InvariantCulture));
            internal static void Value(in TextLabel label, double value) => Value(label, value.ToString("0.###", CultureInfo.InvariantCulture));

            internal static void NewLine()
            {
                if (s_parts.Count > 0) AddLine(string.Join(" ", s_parts), s_partPriority, s_partKey);
                s_parts.Clear();
                s_partPriority = 3;
                s_partKey = null;
            }

            internal static void Action(string name) { } // Observation cannot fire or invent an action.

            private static int Compare(Row left, Row right)
            {
                int order = left.Priority.CompareTo(right.Priority);
                if (order == 0 && left.Key != null && right.Key != null)
                    order = string.CompareOrdinal(left.Key, right.Key);
                return order != 0 ? order : left.Sequence.CompareTo(right.Sequence);
            }

            private static void AddLine(string line, int priority = 3, string key = null)
            {
                if (!s_collect) return;
                s_totalRows++;
                int capacity = s_maxLines * (s_page + 1);
                var row = new Row(priority, s_sequence++, key, OneLine(line));
                int at = s_rows.Count;
                while (at > 0 && Compare(row, s_rows[at - 1]) < 0) at--;
                if (at >= capacity) return;
                s_rows.Insert(at, row);
                if (s_rows.Count > capacity) s_rows.RemoveAt(s_rows.Count - 1);
            }

            internal static void CheckResult(string key, Outcome outcome, string detail)
            {
                Leaf(key);
                if (s_onlyCheck != null && s_onlyCheck != key) return;
                switch (outcome)
                {
                    case Outcome.Pass: s_passed++; break;
                    case Outcome.Fail: s_failed++; break;
                    default: s_notApplicable++; break;
                }
                if (!s_collect) return;
                s_records.Add(new CheckRecord(key, outcome, detail));
                if (s_help || s_targetKey != null && s_targetKey != key || outcome == Outcome.Pass && s_targetKey != key) return;
                AddLine(key + " " + (outcome == Outcome.Pass ? "pass" : outcome == Outcome.Fail ? "fail" : "n/a")
                    + (detail.IsNullOrEmpty() ? "" : " " + OneLine(detail)),
                    outcome == Outcome.Fail ? 0 : outcome == Outcome.NotApplicable ? 1 : 3, key);
            }

            // Called by every enter-site while a readout runs: remembers the site's key for routing and lists closed sites as children.
            internal static void EnterSite(in TextLabel label)
            {
                if (!EnterExitContext.TryGetCurrent(out var context)) return;
                int level = EnterExitContext.s_contexts.Count - 1;
                ObserveNavigationContext(level, context, context._currentIndex, label.key);
                int index = context._currentIndex;
                while (s_siteKeys.Count <= level) { s_siteKeys.Add(new List<string>()); s_siteLabels.Add(new List<string>()); }
                var keys = s_siteKeys[level];
                var labels = s_siteLabels[level];
                while (keys.Count <= index) { keys.Add(null); labels.Add(null); }
                keys[index] = label.key.IsNullOrEmpty() ? "#" + index.ToString(CultureInfo.InvariantCulture) : label.key;
                labels[index] = label.label;
                if (s_collect && s_targetKey == null && level == s_levels.Count && EnteredFor(level) != index
                    && !s_children.Contains(keys[index]))
                    s_children.Add(keys[index]);
            }

            /// <summary>Walks target.Inspect() as text. keywords select nested enter-sites by key ("#2" addresses an unkeyed site by position);
            /// a trailing "help" lists the node's children. Main thread, outside any GUI event.</summary>
            public static string Run(IPEGI target, string[] keywords, int maxLines = 60)
            {
                s_runCompleted = false;
                if (target == null) return "err readout_no_target\n";
                if (InspectorStarted) return "err readout_busy; the Inspector is drawing\n";
                keywords ??= Array.Empty<string>();
                int routed = keywords.Length;
                s_help = false;
                s_page = 0;
                s_scan = 0;
                while (routed > 0)
                {
                    string option = keywords[routed - 1];
                    if (option == "help") { s_help = true; routed--; continue; }
                    if (option != null && option.StartsWith("scan=", StringComparison.Ordinal))
                    {
                        if (!int.TryParse(option.Substring(5), NumberStyles.None, CultureInfo.InvariantCulture, out s_scan)
                            || s_scan > 1048575) return "err readout_scan range=0..1048575\n";
                        routed--; continue;
                    }
                    if (option != null && option.StartsWith("page=", StringComparison.Ordinal))
                    {
                        if (!int.TryParse(option.Substring(5), NumberStyles.None, CultureInfo.InvariantCulture, out s_page)
                            || s_page > MaximumPage) return "err readout_page range=0.." + MaximumPage + "\n";
                        routed--; continue;
                    }
                    break;
                }
                var previousMode = currentMode;
                currentMode = PegiPaintingMode.Readout;
                InspectorStarted = true;
                s_onlyCheck = null;
                s_enterAll = false;
                try
                {
                    s_levels = new List<int>();
                    s_maxLines = Math.Max(1, Math.Min(MaximumPayloadLines, maxLines));
                    string leaf = null;
                    for (int level = 0; level < routed; level++)
                    {
                        s_discoverLevel = level;
                        s_onlyCheck = level == routed - 1 ? keywords[level] : null;
                        Pass(target, collect: false, keywords[level]);
                        var keys = level < s_siteKeys.Count ? s_siteKeys[level] : null;
                        int found = keys == null ? -1 : keys.IndexOf(keywords[level]);
                        if (found >= 0) s_levels.Add(found);
                        else
                        {
                            if (level == routed - 1)
                            {
                                s_discoverLevel = -1;
                                Pass(target, collect: false, keywords[level]);
                                if (s_leaves.Contains(keywords[level])) { leaf = keywords[level]; break; }
                                keys = level < s_siteKeys.Count ? s_siteKeys[level] : null;
                            }
                            var available = new List<string>();
                            if (keys != null) foreach (string key in keys) if (key != null && !available.Contains(key)) available.Add(key);
                            foreach (string key in s_leaves) if (!available.Contains(key)) available.Add(key);
                            available.Sort(StringComparer.Ordinal);
                            int count = Math.Min(MaxChildrenListed, available.Count);
                            return "err readout_unknown_key " + string.Join(".", keywords, 0, level + 1)
                                + "; children=" + (count == 0 ? "none" : string.Join(",", available.GetRange(0, count)))
                                + (available.Count > count ? "; +" + (available.Count - count) + " more; use help" : "") + "\n";
                        }
                    }
                    s_discoverLevel = -1;
                    s_onlyCheck = leaf;
                    Pass(target, collect: true, leaf);
                    if (routed == 0 && !s_help && target is INeedAttention attention)
                    {
                        string issue = attention.NeedAttention();
                        if (!string.IsNullOrWhiteSpace(issue)) AddLine("attention=" + issue, 1, "attention");
                    }
                    NewLine();
                    if (leaf != null && !s_foundLeaf) return "err readout_unavailable " + leaf + "\n";
                    s_children.Sort(StringComparer.Ordinal);
                    if (s_help)
                    {
                        int level = Math.Max(0, s_levels.Count);
                        if (level < s_siteLabels.Count)
                            for (int i = 0; i < s_siteLabels[level].Count; i++)
                                if (s_siteKeys[level][i] != null && s_children.Contains(s_siteKeys[level][i]))
                                    AddLine("  " + s_siteKeys[level][i] + ": " + OneLine(s_siteLabels[level][i]), 3, s_siteKeys[level][i]);
                        s_leaves.Sort(StringComparer.Ordinal);
                        foreach (string key in s_leaves) AddLine("  " + key, 3, key);
                    }
                    var result = new StringBuilder("ok diagnose\n");
                    int start = s_page * s_maxLines;
                    int end = Math.Min(s_rows.Count, start + s_maxLines);
                    for (int i = start; i < end; i++) result.Append(s_rows[i].Text).Append('\n');
                    int checks = s_failed + s_notApplicable + s_passed;
                    if (checks > 0 && !s_help)
                    {
                        result.Append("checks=").Append(checks);
                        if (s_failed > 0) result.Append(" fail=").Append(s_failed);
                        if (s_notApplicable > 0) result.Append(" n/a=").Append(s_notApplicable);
                        result.Append('\n');
                    }
                    if (s_children.Count > 0 && !s_help)
                    {
                        result.Append("children=");
                        for (int i = 0; i < s_children.Count && i < MaxChildrenListed; i++)
                            result.Append(i == 0 ? "" : ",").Append(s_children[i]);
                        if (s_children.Count > MaxChildrenListed) result.Append(",+").Append(s_children.Count - MaxChildrenListed).Append("; use help");
                        result.Append('\n');
                    }
                    int remaining = Math.Max(0, s_totalRows - (start + s_maxLines));
                    if (remaining > 0)
                    {
                        result.Append("+").Append(remaining).Append(" more; ");
                        if (s_page < MaximumPage) result.Append("page=").Append(s_page + 1);
                        else result.Append("narrow query");
                        result.Append('\n');
                    }
                    if (start > 0 && start >= s_totalRows) result.Append("page_empty; rows=").Append(s_totalRows).Append("\n");
                    s_runCompleted = true;
                    return result.ToString();
                }
                catch (Exception ex)
                {
                    return "err readout_unsupported " + ex.GetType().Name
                        + "; a pegi primitive in this body may have no Readout case\n";
                }
                finally
                {
                    currentMode = previousMode;
                    InspectorStarted = false;
                    s_levels.Clear();
                    s_targetKey = null;
                    s_collect = false;
                    s_records.Clear();
                    s_help = false;
                    s_onlyCheck = null;
                    s_discoverLevel = -1;
                }
            }

            /// <summary>Runs the checks of target.Inspect() with every enter-site entered, and returns each pegi.Check as a record
            /// (only = null: all; otherwise the body should skip other checks through pegi.Wants). Returns an error text, or null.
            /// An exception thrown by the body becomes a failed record named "exception".</summary>
            public static string RunChecks(IPEGI target, string only, out List<CheckRecord> records)
            {
                records = new List<CheckRecord>();
                if (target == null) return "err readout_no_target\n";
                if (InspectorStarted) return "err readout_busy; the Inspector is drawing\n";
                var previousMode = currentMode;
                currentMode = PegiPaintingMode.Readout;
                InspectorStarted = true;
                s_levels = new List<int>();
                s_onlyCheck = only;
                s_enterAll = true;
                s_maxLines = MaximumPayloadLines;
                s_page = 0;
                s_help = false;
                s_scan = 0;
                s_discoverLevel = -1;
                try
                {
                    Pass(target, collect: true, null);
                }
                catch (Exception ex)
                {
                    s_records.Add(new CheckRecord("exception", Outcome.Fail, ex.GetType().Name + ": " + ex.Message));
                }
                finally
                {
                    currentMode = previousMode;
                    InspectorStarted = false;
                    records.AddRange(s_records);
                    s_records.Clear();
                    s_onlyCheck = null;
                    s_enterAll = false;
                    s_collect = false;
                    s_levels = new List<int>();
                }
                return null;
            }

            private static void Pass(IPEGI target, bool collect, string targetKey)
            {
                ClearNavigationContexts();
                s_collect = collect;
                s_targetKey = targetKey;
                s_parts.Clear();
                s_rows.Clear();
                s_leaves.Clear();
                s_totalRows = s_sequence = 0;
                s_partPriority = 3;
                s_partKey = null;
                s_foundLeaf = false;
                s_children = new List<string>();
                s_passed = s_failed = s_notApplicable = 0;
                s_records.Clear();
                foreach (var keys in s_siteKeys) keys.Clear();
                foreach (var labels in s_siteLabels) labels.Clear();
                target.Inspect();
            }
        }
    }
}
