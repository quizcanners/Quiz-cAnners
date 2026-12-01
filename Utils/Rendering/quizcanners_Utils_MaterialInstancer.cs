using QuizCanners.Inspect;
using System;
using System.Collections.Generic;
using UnityEngine;
using static QuizCanners.Utils.OnDemandRenderTexture;

namespace QuizCanners.Utils
{
    public static class MaterialInstancer
    {
        [Serializable]
        public abstract class Base 
        {
            public abstract Material GetInstance();

            public Texture this[ShaderProperty.TextureValue prop]
            {
                set
                {
                    prop.SetOn(GetInstance(), value);
                }
            }
        }

#if QC_UGUI
        [Serializable]
        public class ForUiGraphics : Base, IPEGI
        {
            [SerializeField] public List<UnityEngine.UI.Graphic> materialUsers = new();
            [NonSerialized] private Material _materialInstance;
            [NonSerialized] private readonly bool _ownsRuntimeInstance;
            [NonSerialized] private List<(UnityEngine.UI.Graphic graphic, Material original)> _originalMaterials;



            public override Material GetInstance() 
            {
                if (_materialInstance)
                    return _materialInstance;

                ReleaseOwnedInstance();
                if (materialUsers.IsNullOrEmpty())
                {
                    QcLog.ChillLogger.LogErrorOnce("No Graphic Assigned", key: "NoGrph");
                    return null;
                }

                var first = materialUsers[0];

                if (!first)
                {
                    QcLog.ChillLogger.LogErrorOnce("First graphic is null", key: "NFGrNull");
                    return null;
                }

                if (!Application.isPlaying || QcUnity.IsPartOfAPrefab(first.gameObject))
                {
                    QcLog.ChillLogger.LogErrorOnce("Not playing or part of prefab", key: "NotPlOrPrf");
                    return first.material;
                }

                _materialInstance = UnityEngine.Object.Instantiate(first.material);
                if (_ownsRuntimeInstance)
                {
                    _materialInstance.hideFlags = HideFlags.HideAndDontSave;
                    _originalMaterials = new(materialUsers.Count);
#if UNITY_EDITOR
                    UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += ReleaseBeforeAssemblyReload;
#endif
                }

                foreach (var u in materialUsers)
                {
                    if (!u) continue;
                    _originalMaterials?.Add((u, u.material));
                    u.material = _materialInstance;
                }

                return _materialInstance;
            }

            public ForUiGraphics(UnityEngine.UI.Graphic graphic)
            {
                materialUsers.Add(graphic);
            }

            public ForUiGraphics(UnityEngine.UI.Graphic graphic, bool ownsRuntimeInstance) : this(graphic)
            {
                _ownsRuntimeInstance = ownsRuntimeInstance;
            }

            public void ReleaseOwnedInstance() => ReleaseOwnedInstance(immediate: false);

#if UNITY_EDITOR
            private void ReleaseBeforeAssemblyReload() => ReleaseOwnedInstance(immediate: true);
#endif

            private void ReleaseOwnedInstance(bool immediate)
            {
                if (_originalMaterials == null) return;
#if UNITY_EDITOR
                UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= ReleaseBeforeAssemblyReload;
#endif
                Material instance = _materialInstance;
                var originals = _originalMaterials;
                _materialInstance = null;
                _originalMaterials = null;
                try
                {
                    foreach (var (graphic, original) in originals)
                        if (graphic && ReferenceEquals(graphic.material, instance))
                            graphic.material = original;
                }
                finally
                {
                    if (instance)
                    {
                        if (immediate) UnityEngine.Object.DestroyImmediate(instance);
                        else instance.DestroyWhateverUnityObject();
                    }
                }
            }

            public ForUiGraphics()
            {

            }

            void IPEGI.Inspect()
            {
                "Instance".PL().Edit(ref _materialInstance).NL();
            }
        }

#endif
        [Serializable]
        public class ForMeshRenderer : Base, IPEGI, IPEGI_ListInspect
        {

            [SerializeField] public bool InstantiateInEditor;
            [SerializeField] public List<Renderer> materialUsers = new();
            [NonSerialized] private Material materialInstance;

            public Material GetMaterialInstance(Renderer rendy)
            {
                if (materialInstance)
                    return materialInstance;

                materialUsers.Clear();
                materialUsers.Add(rendy);

                return GetInstance();
            }

            public ForMeshRenderer()
            {

            }

            public ForMeshRenderer(Renderer rendy)
            {
                materialUsers.Add(rendy);
            }

            void IPEGI.Inspect()
            {
                "Material User".PL().Edit_List(materialUsers).NL();

                if (materialUsers.Count > 0 && materialUsers[0])
                    "Is Part of the PRefab: {0} ".F(QcUnity.IsPartOfAPrefab(materialUsers[0].gameObject)).NL();

                "Instance".PL().Edit(ref materialInstance).NL();
            }

            public override Material GetInstance()
            {
                if (materialInstance)
                    return materialInstance;

                if (materialUsers.Count == 0)
                {
                    QcLog.ChillLogger.LogErrorOnce("No Renderer Assigned", key: "No Rnd");
                    return null;
                }

                var first = materialUsers[0];

                if (!first)
                    return null;

                if ((!InstantiateInEditor && !Application.isPlaying) || QcUnity.IsPartOfAPrefab(first.gameObject))
                    return first.sharedMaterial;

                if (!first.sharedMaterial)
                    return null;

                materialInstance = UnityEngine.Object.Instantiate(first.sharedMaterial);

                materialInstance.name = "Instanced material of {0}".F(first.name);

                _authoredMaterials = new(materialUsers.Count);
                foreach (var u in materialUsers)
                    if (u)
                    {
                        _authoredMaterials.Add((u, u.sharedMaterial));
                        u.sharedMaterial = materialInstance;
                    }

                return materialInstance;
            }

            [NonSerialized] private List<(Renderer renderer, Material authored)> _authoredMaterials;

            // The copy is this instancer's own: the owner releases it on disable, which gives each renderer
            // back its authored material, so the next enable starts from the asset like a cold start.
            public void ReleaseInstance()
            {
                Material instance = materialInstance;
                var authored = _authoredMaterials;
                materialInstance = null;
                _authoredMaterials = null;
                try
                {
                    if (authored != null)
                        foreach (var (renderer, original) in authored)
                            if (renderer && ReferenceEquals(renderer.sharedMaterial, instance))
                                renderer.sharedMaterial = original;
                }
                finally
                {
                    if (instance) instance.DestroyWhateverUnityObject();
                }
            }

            public void InspectInList(ref int edited, int index)
            {
                if (Icon.Enter.Click())
                    edited = index;
            
                var first = materialUsers.TryGet(0);

                "Material User (x{0})".F(materialUsers.Count).ConstL().Edit(ref first).NL(()=> materialUsers.ForceSet(0,first));
            }
        }

        [Serializable]
        public class Unmanaged : Base, IPEGI, IPEGI_ListInspect
        {
            public Material sourceMaterial;
            [NonSerialized] private Material instance;

            public void Clear()
            {
                instance.DestroyWhateverUnityObject();
                instance = null;
            }

            public override Material GetInstance()
            {
                if (instance)
                    return instance;

                if (!sourceMaterial)
                    QcLog.ChillLogger.LogErrorOnce("No sourceMaterial in material instancer", key: "noSrcMat");
                else
                    instance = new Material(sourceMaterial);

                return instance;
            }

            void IPEGI.Inspect()
            {
                 "Source Material".ConstL().Edit(ref sourceMaterial).NL(Clear);

                if (instance)
                    "Instance".PL().Edit(ref instance).NL();

            }

            public void InspectInList(ref int edited, int index)
            {
                if (Icon.Enter.Click())
                    edited = index;

                "Source Material".ConstL().Edit(ref sourceMaterial).NL(Clear);
            }

            public Unmanaged()
            {

            }
        
            public Unmanaged(Material sourceMaterial)
            {
                this.sourceMaterial = sourceMaterial;
            }
        }

        [Serializable]
        public class ByShader : Base, IPEGI, IPEGI_ListInspect
        {
            [SerializeField] private Shader shaderToUse;
            [NonSerialized] private Material instance;

            public void Clear()
            {
                instance.DestroyWhateverUnityObject();
                instance = null;
            }

            public Material Get (Shader shader)
            {
                if (!instance)
                {
                    instance = new Material(shader);
                }
                else if (instance.shader != shader)
                {
                    instance.shader = shader;
                }

                return instance;
            }

            public override Material GetInstance()
            {
                if (!shaderToUse)
                {
                    QcLog.ChillLogger.LogErrorOnce("Shader not set", key: "ShNst");
                    return null;
                }

                return Get(shaderToUse);
            }

            public ByShader() { }

            public ByShader(Shader shader)
            {
                this.shaderToUse = shader;
            }

            #region Inspector
            void IPEGI.Inspect()
            {
                "Shader to Use: ".PL().Edit(ref shaderToUse).NL(Clear);
                //"Material Instance".PegiLabel().Edit(ref instance).Nl();
            }

            public void InspectInList(ref int edited, int index)
            {
                if (Icon.Enter.Click())
                    edited = index;

                "Shader to Use: ".ConstL().Edit(ref shaderToUse).NL(Clear);
            }

            #endregion
        }
    }
}

