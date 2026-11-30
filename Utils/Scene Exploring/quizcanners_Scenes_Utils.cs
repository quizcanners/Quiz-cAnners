using QuizCanners.Inspect;
using System.Collections.Generic;
using UnityEngine;

namespace QuizCanners.Utils
{
    public static partial class QcScenes
    {
        // References whose own load operation is running; they load side by side, nothing waits for another.
        private static readonly List<ReferenceInspectable> s_admittedLoads = new();

        public static bool IsAnyLoading
        { 
            get 
            {
#if UNITY_EDITOR
                if (!Application.isPlaying)
                    return false;
#endif

                if (!s_afterLastLoad.IsFramesPassed_OrNotStarted(3))
                    return true;

                if (s_admittedLoads.Count > 0)
                {
                    s_afterLastLoad.TryConsume();
                    return true;
                }

                return false;
            }
        }
        private static readonly Gate.Frame s_afterLastLoad = new();

        private static readonly pegi.CollectionInspectorMeta _loadingList = new("Loading Scenes");

        public static void Inspect() 
        {
            if (s_admittedLoads.Count == 0)
            {
                "All Scenes Loaded".NL();
                return;
            }

            _loadingList.Edit_List(s_admittedLoads).NL();
        }
    }
}
