using System;
using System.Collections.Generic;
using UnityEngine;

namespace QuizCanners.Inspect
{
    public static partial class pegi
    {
        // Presentation state belongs to the scroll view, even when contexts are shared by windows.
        public class ScrollState
        {
            internal static ScrollState Current;
            public Vector2 Position;

            private struct Entry
            {
                public object Owner;
                public int Index;
                public int Revision;
                public Vector2 PreviousScroll;
            }

            private enum RestorePhase { None, AwaitLayout, AwaitRepaint }

            private readonly List<Entry> _entered = new();
            private readonly List<Entry> _drawn = new();
            private object _root;
            private EventType _eventType;
            private Vector2 _scrollBeforeDraw;
            private Vector2? _navigationScroll_Optional;
            private RestorePhase _restorePhase;

            public readonly struct DrawingScope : IDisposable
            {
                private readonly ScrollState _previous;
                internal DrawingScope(ScrollState previous) => _previous = previous;
                public void Dispose() => Current = _previous;
            }

            public DrawingScope BeginDraw(object root, EventType eventType)
            {
                if (!ReferenceEquals(_root, root))
                {
                    _root = root;
                    _entered.Clear();
                    Position = Vector2.zero;
                    _navigationScroll_Optional = null;
                    _restorePhase = RestorePhase.AwaitLayout;
                }

                _eventType = eventType;
                _scrollBeforeDraw = Position;
                _drawn.Clear();
                var previous = Current;
                Current = this;
                return new DrawingScope(previous);
            }

            internal void CaptureNavigationScroll()
            {
                _navigationScroll_Optional ??= Position;
            }

            // Record the route during Layout; input events can draw a mixture of both pages.
            public int RecordEntered(object owner, int index, int revision = 0)
            {
                if (_eventType != EventType.Layout)
                    return -1;

                int slot = _drawn.Count;
                _drawn.Add(new Entry { Owner = owner, Index = index, Revision = revision });
                return slot;
            }

            public void UpdateEntered(int slot, int index, int revision)
            {
                if (slot < 0 || slot >= _drawn.Count)
                    return;

                var entry = _drawn[slot];
                entry.Index = index;
                entry.Revision = revision;
                _drawn[slot] = entry;
            }

            public void AcceptScroll(Vector2 position)
            {
                // Keep the checkpoint until the destination content rect has been laid out.
                if (_restorePhase == RestorePhase.None
                    || (_restorePhase == RestorePhase.AwaitRepaint && _eventType == EventType.Repaint))
                    Position = position;
            }

            public void EndDraw()
            {
                if (_eventType == EventType.Repaint)
                {
                    if (_restorePhase == RestorePhase.AwaitRepaint)
                        _restorePhase = RestorePhase.None;
                    return;
                }

                if (_eventType != EventType.Layout)
                    return;

                int count = 0;
                for (int i = 0; i < _drawn.Count; i++)
                    if (_drawn[i].Index >= 0)
                        _drawn[count++] = _drawn[i];
                _drawn.RemoveRange(count, _drawn.Count - count);

                int common = 0;
                while (common < _entered.Count && common < _drawn.Count)
                {
                    var old = _entered[common];
                    var next = _drawn[common];
                    if (!ReferenceEquals(old.Owner, next.Owner) || old.Index != next.Index || old.Revision != next.Revision)
                        break;
                    common++;
                }

                if (common != _entered.Count || common != _drawn.Count)
                {
                    Vector2 destination = common < _entered.Count
                        ? _entered[common].PreviousScroll
                        : _navigationScroll_Optional ?? _scrollBeforeDraw;

                    _entered.RemoveRange(common, _entered.Count - common);
                    for (int i = common; i < _drawn.Count; i++)
                    {
                        var entry = _drawn[i];
                        entry.PreviousScroll = destination;
                        _entered.Add(entry);
                        destination = Vector2.zero;
                    }

                    Position = destination;
                    _restorePhase = RestorePhase.AwaitRepaint;
                }
                else if (_restorePhase == RestorePhase.AwaitLayout)
                    _restorePhase = RestorePhase.AwaitRepaint;

                _navigationScroll_Optional = null;
            }
        }
    }
}
