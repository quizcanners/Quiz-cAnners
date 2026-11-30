using System;
using System.Collections.Generic;

namespace QuizCanners.Inspect
{
    public static partial class pegi
    {
        public static partial class Readout
        {
            private static bool s_runCompleted, s_navigationProbe;
            private static readonly List<EnterExitContext> s_navigationContexts = new();
            private static readonly HashSet<int> s_navigationAmbiguousContexts = new();
            private static readonly HashSet<(int Level, int Index)> s_navigationExplicitSites = new();

            private static void ObserveNavigationContext(int level, EnterExitContext context, int index, string explicitKey)
            {
                if (!s_navigationProbe) return;
                while (s_navigationContexts.Count <= level) s_navigationContexts.Add(null);
                var previous = s_navigationContexts[level];
                if (previous != null && !ReferenceEquals(previous, context)) s_navigationAmbiguousContexts.Add(level);
                s_navigationContexts[level] = context;
                if (EnterExitContext.IsStableKey(explicitKey)) s_navigationExplicitSites.Add((level, index));
            }

            private static void ClearNavigationContexts()
            {
                if (!s_navigationProbe) return;
                s_navigationContexts.Clear();
                s_navigationAmbiguousContexts.Clear();
                s_navigationExplicitSites.Clear();
            }

            // A read-only probe creates this; an explicit UI navigation owner commits it.
            public sealed class NavigationPlan
            {
                private readonly EnterExitContext[] _contexts;
                private readonly string[] _keys;
                private readonly EnterExitContext _terminal;
                internal NavigationPlan(EnterExitContext[] contexts, string[] keys, EnterExitContext terminal)
                { _contexts = contexts; _keys = keys; _terminal = terminal; }
                public bool CanApply => !InspectorStarted && !Active;
                public bool Apply()
                {
                    if (!CanApply) return false;
                    _terminal?.ExitAll();
                    for (int i = 0; i < _keys.Length; i++) _contexts[i].TryEnterKey(_keys[i]);
                    for (int i = 0; i + 1 < _keys.Length; i++)
                        _contexts[i].RememberPlannedChild(_contexts[i + 1], _keys[i]);
                    return true;
                }
            }

            public static bool TryPlanNavigation(IPEGI target, string[] keys, out NavigationPlan plan, out string error)
            {
                plan = null;
                error = null;
                if (target == null) { error = "owner_unavailable"; return false; }
                if (InspectorStarted || Active) { error = "busy"; return false; }
                keys ??= Array.Empty<string>();
                if (keys.Length > 16) { error = "path_too_deep"; return false; }
                foreach (string key in keys)
                    if (!EnterExitContext.IsStableKey(key)) { error = "invalid_key"; return false; }
                var probe = new string[keys.Length + 1];
                Array.Copy(keys, probe, keys.Length);
                probe[keys.Length] = "help";
                s_navigationProbe = true;
                try
                {
                    Run(target, probe);
                    var contexts = new EnterExitContext[keys.Length];
                    for (int level = 0; level < keys.Length; level++)
                    {
                        if (level >= s_siteKeys.Count) { error = "unknown_key"; return false; }
                        int matches = 0;
                        int matchedIndex = -1;
                        for (int index = 0; index < s_siteKeys[level].Count; index++)
                            if (s_siteKeys[level][index] == keys[level]) { matches++; matchedIndex = index; }
                        if (matches == 0) { error = "unknown_key"; return false; }
                        if (matches != 1 || s_navigationAmbiguousContexts.Contains(level))
                        { error = "ambiguous_key"; return false; }
                        if (!s_navigationExplicitSites.Contains((level, matchedIndex)))
                        { error = "unstable_key"; return false; }
                        if (level >= s_navigationContexts.Count || s_navigationContexts[level] == null)
                        { error = "unsupported_context"; return false; }
                        contexts[level] = s_navigationContexts[level];
                    }
                    if (!s_runCompleted) { error = "unsupported_body"; return false; }
                    int terminalLevel = keys.Length;
                    if (s_navigationAmbiguousContexts.Contains(terminalLevel))
                    { error = "ambiguous_context"; return false; }
                    var terminal = terminalLevel < s_navigationContexts.Count ? s_navigationContexts[terminalLevel] : null;
                    plan = new NavigationPlan(contexts, (string[])keys.Clone(), terminal);
                    return true;
                }
                finally
                {
                    s_navigationProbe = false;
                    s_navigationContexts.Clear();
                    s_navigationAmbiguousContexts.Clear();
                    s_navigationExplicitSites.Clear();
                }
            }
        }
    }
}
