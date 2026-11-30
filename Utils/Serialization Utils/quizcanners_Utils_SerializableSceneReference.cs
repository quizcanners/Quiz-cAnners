using QuizCanners.Inspect;
using System;
using UnityEngine;

namespace QuizCanners.Utils
{
    public static partial class QcScenes
    {
        [Serializable]
        public class SerializableSceneReference : IPEGI, INeedAttention
        {
            [SerializeField] public string ScenePath;

            [SerializeField] private UnityEngine.Object _asset;//UnityEditor.SceneAsset _asset;

#if UNITY_EDITOR

            [NonSerialized] UnityEditor.SceneAsset _assetAsScene;
            [NonSerialized] private bool _triedToGet = false;
            private UnityEditor.SceneAsset Asset 
            {
                get 
                {
                    // The cache is valid only while it still mirrors the serialized _asset (picker, undo, clear).
                    if (_triedToGet && (UnityEngine.Object)_assetAsScene == _asset)
                        return _assetAsScene;

                    _triedToGet = true;
                    _assetAsScene = null;

                    try
                    {
                        if (_asset)
                        {
                            _assetAsScene = _asset as UnityEditor.SceneAsset;
                        }

                        if (_assetAsScene)
                            return _assetAsScene;

                        _assetAsScene = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(ScenePath);
                        _asset = _assetAsScene;
                    } catch (Exception ex) 
                    {
                        Debug.LogException(ex);
                    }
                    return _assetAsScene;
                }
            }
#endif

            public bool IsValid =>
                ScenePath.IsNullOrEmpty() == false
#if UNITY_EDITOR
                && Asset
#endif
                ;
            public bool ScenePathDirty
            {
                get
                {
                    var path = GetAssetPath();
                    return !path.IsNullOrEmpty() && !path.Equals(ScenePath);
                }
            }

            private string GetAssetPath() =>
#if UNITY_EDITOR
                Asset ? UnityEditor.AssetDatabase.GetAssetPath(Asset) : "";
#else
            "";
#endif

#if UNITY_EDITOR
            // First assignment, replacement and clear all refresh the cache and the path together.
            private void AssignAsset_Editor(UnityEditor.SceneAsset asset)
            {
                _asset = asset;
                _assetAsScene = asset;
                _triedToGet = true;
                ScenePath = asset ? UnityEditor.AssetDatabase.GetAssetPath(asset) : "";
            }

            public void SetScene_Editor(UnityEditor.SceneAsset asset)
            {
                AssignAsset_Editor(asset);
            }

            // The serialized asset's own path, read without the lazy reload from ScenePath, so a reader sees whether path and asset agree.
            public string SerializedAssetPath_Editor => _asset ? UnityEditor.AssetDatabase.GetAssetPath(_asset) : "";
#endif

            #region Inspector
            void IPEGI.Inspect()
            {
                if (Application.isEditor)
                {
#if UNITY_EDITOR
                    var ass = Asset;
                    pegi.Edit(ref ass).OnChanged(() => AssignAsset_Editor(ass));
#endif
                    Inspect_SceneVaidity();
                }
                else
                {
                    pegi.Edit_Scene(ref ScenePath);
                }
            }

            public void Inspect_SceneVaidity() 
            {
                if (ScenePathDirty)
                {
                    var path = GetAssetPath();
                    Icon.Warning.Draw("Scene pas has changed");
                    if ("Update Path".PL(path).Click())
                        ScenePath = path;
                }
            }

            public string NeedAttention()
            {
                var path = GetAssetPath();

                if (!path.IsNullOrEmpty() && !path.Equals(ScenePath))
                    return "Path has changed";

                return null;
            }

            public override string ToString() => ScenePath;
            #endregion
        }
    }
}
