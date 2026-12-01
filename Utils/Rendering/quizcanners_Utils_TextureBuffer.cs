using QuizCanners.Inspect;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Experimental.Rendering;


namespace QuizCanners.Utils
{
    public static class OnDemandRenderTexture
    {
        public static void Set(this ShaderProperty.TextureValue tex, RenderTextureBufferBase buff) => tex.GlobalValue = buff.GetOrCreateTexture;


        public class ScreenSize : RenderTextureBufferBase, IPEGI
        {
            private readonly string _name;
            private readonly bool depth;
            private readonly bool _isColor;
            private readonly bool _resizeOnAccess;
            private RenderTexture _actualTexture;
          

            public bool IsInitialized
            {
                get => _actualTexture;
                set
                {
                    if (value)
                        _actualTexture = GetOrCreateTexture;
                    else
                        Clear();
                }
            }

            public RenderTexture GetIfExists => _actualTexture;

            public override RenderTexture GetOrCreateTexture
            {
                get
                {
                    if (!_actualTexture || _resizeOnAccess && (_actualTexture.width != Screen.width || _actualTexture.height != Screen.height))
                    {
                        Clear();
                        _actualTexture = new RenderTexture(width: Screen.width, height: Screen.height, depth ? 24 : 0, RenderTextureFormat.ARGB32, readWrite: _isColor ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear) { name = _name };
                        RegisterAllocation(_actualTexture);
                        Version++;
                    }
                    return _actualTexture;
                }
            }

            // A frozen screenshot can keep its old dimensions until a producer writes a new one.
            public RenderTexture PrepareForWrite()
            {
                if (_actualTexture && (_actualTexture.width != Screen.width || _actualTexture.height != Screen.height))
                    Clear();
                return GetOrCreateTexture;
            }

            void IPEGI.Inspect()
            {
                var init = IsInitialized;
                "{0}".F(_name).PL().ToggleIcon(ref init).NL().OnChanged(() => IsInitialized = init);

                if (IsInitialized)
                {
                    pegi.Draw(_actualTexture, width: 256, alphaBlend: false).NL();
                }
            }


            public void Clear()
            {
                if (ReferenceEquals(_actualTexture, null))
                    return;

                Untrack(_actualTexture);
                if (_actualTexture) _actualTexture.DestroyWhatever();
                _actualTexture = null;
            }

            public ScreenSize(string name, bool useDepth, bool isColor, bool resizeOnAccess = true)
            {
                depth = useDepth;
                _name = name;
                _isColor = isColor;
                _resizeOnAccess = resizeOnAccess;
            }
        }


        public enum PrecisionType { Regular, Half, Float }

        public static RenderTextureFormat GetFormat_4Channels(this PrecisionType precision)
        {
            return precision switch
            {
                PrecisionType.Float => RenderTextureFormat.ARGBFloat,
                PrecisionType.Half => RenderTextureFormat.ARGBHalf,
                _ => RenderTextureFormat.ARGB32,
            };
        }

        public static RenderTextureFormat GetSupportedFormat_4Channels(this PrecisionType precision)
        {
            RenderTextureFormat preferred = precision.GetFormat_4Channels();

            if (SystemInfo.SupportsRenderTextureFormat(preferred))
                return preferred;

            if (precision == PrecisionType.Float && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf))
                return RenderTextureFormat.ARGBHalf;

            if (precision == PrecisionType.Half && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBFloat))
                return RenderTextureFormat.ARGBFloat;

            return RenderTextureFormat.ARGB32;
        }

        public static RenderTextureFormat GetFormat_SingleChannel(this PrecisionType precision)
        {
            return precision switch
            {
                PrecisionType.Float => RenderTextureFormat.RFloat,
                PrecisionType.Half => RenderTextureFormat.RHalf,
                _ => RenderTextureFormat.R8,
            };
        }

        public static RenderTextureFormat GetSupportedFormat_SingleChannel(this PrecisionType precision)
        {
            RenderTextureFormat preferred = precision.GetFormat_SingleChannel();

            if (SystemInfo.SupportsRenderTextureFormat(preferred))
                return preferred;

            if (precision == PrecisionType.Float && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RHalf))
                return RenderTextureFormat.RHalf;

            if (precision == PrecisionType.Half && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RFloat))
                return RenderTextureFormat.RFloat;

            if (SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.R8))
                return RenderTextureFormat.R8;

            return RenderTextureFormat.Default;
        }

        public class DoubleBuffer : RenderTextureBufferBase, IPEGI, IPEGI_ListInspect
        {
            private readonly string _name;
            public readonly int Width;
            public readonly int Height;
            private PrecisionType _precision;

            private readonly bool _clearOnCreate;
            private readonly bool _isColor;
            private bool _latestIsZero;
            private readonly bool _allocateSpareOnFirstUse = true;
            private readonly RenderTextureFormat? _preferredFormat;
            private static readonly ShaderProperty.TextureValue _PREVIOUS_TEXTURE = new("_PreviousTex");
            readonly bool _singleChannel;


            public bool IsInitialized => _renderTextures != null && _renderTextures.Count > 0;

            // Unscaled time of the last slot access and of the last access to the spare, for ReleaseSpareWhenIdle and ClearWhenIdle.
            private float _lastUsedAt, _lastSpareUsedAt;

            public void Swap()
            {
                _latestIsZero = !_latestIsZero;
                _lastUsedAt = _lastSpareUsedAt = Time.unscaledTime;
            }

            public ScreenSize OriginalScreenSizeSource { get; private set; }
            public ShaderProperty.TextureValue ValueToUpdate { get; private set; }
            private int _OriginalTexturesVersion;

            private bool IsScreenSizeTargetSet => OriginalScreenSizeSource != null && OriginalScreenSizeSource.Version == _OriginalTexturesVersion;

            private void TryReturnPreviousSetNew(ScreenSize newTargetTexture)
            {
                if (IsScreenSizeTargetSet && newTargetTexture != OriginalScreenSizeSource)
                {
                    BlitInternal(this, OriginalScreenSizeSource);
                    ValueToUpdate.GlobalValue = OriginalScreenSizeSource.GetOrCreateTexture;
                    OriginalScreenSizeSource = null;
                    ValueToUpdate = null;
                }

                OriginalScreenSizeSource = newTargetTexture;
                _OriginalTexturesVersion = newTargetTexture.Version;
            }

            protected List<RenderTexture> _renderTextures;

   

            private List<RenderTexture> RenderTextures
            {
                get
                {
                    if (!_renderTextures.IsNullOrEmpty())
                        return _renderTextures;

                    _renderTextures = new List<RenderTexture>(2) { null, null };
                    if (_allocateSpareOnFirstUse)
                        for (int i = 0; i < 2; i++)
                            _renderTextures[i] = CreateTexture(i);

                    return _renderTextures;
                }
            }

            private RenderTexture CreateTexture(int index)
            {
                RenderTextureFormat format;
                if (_preferredFormat is RenderTextureFormat preferred
                    && SupportsRenderTextureFormat(GraphicsFormatUtility.GetGraphicsFormat(preferred, _isColor)))
                    format = preferred;
                else
                    format = _singleChannel ? _precision.GetSupportedFormat_SingleChannel() : _precision.GetSupportedFormat_4Channels();

                RenderTexture tex = new(width: Width, height: Height, depth: 0, format: format,
                    readWrite: _isColor ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear)
                {
                    filterMode = FilterMode.Bilinear,
                    name = "{0} {1}".F(_name, index)
                };

                RegisterAllocation(tex);
                if (_clearOnCreate)
                    tex.Clear(Color.clear);
                return tex;
            }

            private static bool SupportsRenderTextureFormat(GraphicsFormat format)
            {
#if UNITY_6000_0_OR_NEWER
                return SystemInfo.IsFormatSupported(format,
                    GraphicsFormatUsage.Render | GraphicsFormatUsage.Sample | GraphicsFormatUsage.Linear);
#else
                return SystemInfo.IsFormatSupported(format, FormatUsage.Render)
                    && SystemInfo.IsFormatSupported(format, FormatUsage.Sample)
                    && SystemInfo.IsFormatSupported(format, FormatUsage.Linear);
#endif
            }

            // A slot emptied by ReleaseSpare comes back the first time something reads or writes it.
            private RenderTexture GetSlot(int index)
            {
                _lastUsedAt = Time.unscaledTime;
                List<RenderTexture> textures = RenderTextures;
                RenderTexture tex = textures[index];
                if (!tex)
                    textures[index] = tex = CreateTexture(index);
                return tex;
            }

            /// <summary>Frees the texture that is not the latest result. It is recreated, cleared if the buffer clears on create, when the next Blit needs it.
            /// Call it only when no readback or pending draw still needs the previous contents. False when there was no spare to free.</summary>
            public bool ReleaseSpare()
            {
                if (_renderTextures == null || _renderTextures.Count != 2)
                    return false;
                int index = _latestIsZero ? 1 : 0;
                RenderTexture spare = _renderTextures[index];
                if (!spare)
                    return false;
                Untrack(spare);
                spare.DestroyWhatever();
                _renderTextures[index] = null;
                return true;
            }

            /// <summary>Frees the spare once nothing has swapped or read Previous for <paramref name="delaySeconds"/>. Call it every frame from the owner's idle state.
            /// Same safety rules as ReleaseSpare. True on the frame the spare was freed.</summary>
            public bool ReleaseSpareWhenIdle(float delaySeconds = 1f) =>
                IsInitialized && Time.unscaledTime - _lastSpareUsedAt >= delaySeconds && ReleaseSpare();

            /// <summary>Frees both textures once no slot has been read or written for <paramref name="delaySeconds"/>. For buffers whose result is copied elsewhere,
            /// so the owner's idle state keeps no scratch memory. The next Blit or Target read recreates them. True on the frame they were freed.</summary>
            public bool ClearWhenIdle(float delaySeconds = 1f)
            {
                if (!IsInitialized || Time.unscaledTime - _lastUsedAt < delaySeconds)
                    return false;
                Clear();
                return true;
            }

            public void Clear() 
            {
                if (_renderTextures.IsNullOrEmpty())
                    return;

                foreach (var t in _renderTextures) 
                {
                    Untrack(t);
                    if (t)
                        t.DestroyWhatever();
                }
                _renderTextures = null;
            }

            public RenderTexture Target
            {
                get => GetSlot(_latestIsZero ? 0 : 1);
                private set
                {
                    if (_latestIsZero)
                        RenderTextures[0] = value;
                    else
                        RenderTextures[1] = value;
                }
            }
            public RenderTexture Previous
            {
                get
                {
                    _lastSpareUsedAt = Time.unscaledTime;
                    return GetSlot(_latestIsZero ? 1 : 0);
                }
                private set
                {
                    if (_latestIsZero)
                        RenderTextures[1] = value;
                    else
                        RenderTextures[0] = value;
                }
            }


            public override RenderTexture GetOrCreateTexture => Target;

            // Read existing slots only; diagnostics must never enter RenderTextures' allocation path.
            public void ObserveBuffers(QcDebug.RenderWork work)
            {
                if (_renderTextures == null || _renderTextures.Count != 2)
                {
                    work.Target.Release(); work.Auxiliary.Release();
                    return;
                }
                RenderTexture target = _renderTextures[_latestIsZero ? 0 : 1], auxiliary = _renderTextures[_latestIsZero ? 1 : 0];
                if (target) work.Target.Observe(target); else work.Target.Release();
                if (auxiliary) work.Auxiliary.Observe(auxiliary); else work.Auxiliary.Release();
            }

            public void Blit(MaterialInstancer.Base material, bool andRelease) => Blit(material.GetInstance(), andRelease);

            public void Blit(Material material, bool andRelease) => Blit(material, andRelease, -1);

            public void Blit(Material material, bool andRelease, int pass)
            {
                Swap();
                RenderTexture previous = Previous;
                material.Set(_PREVIOUS_TEXTURE, previous);

                Graphics.Blit(previous, Target, material, pass);

                if (andRelease)
                    previous.Release();

                if (IsScreenSizeTargetSet)
                {
                    ValueToUpdate.GlobalValue = Target;
                }
            }

            public void Blit(ShaderProperty.TextureValue from, MaterialInstancer.Base mat, bool andRelease) => Blit(from.LatestValue, mat.GetInstance(), andRelease);


            public void Blit(Texture from, MaterialInstancer.Base mat, bool andRelease) => Blit(from, mat.GetInstance(), andRelease);
            

            public void Blit(Texture from, Material mat, bool andRelease)
            {
                Swap();
                mat.Set(_PREVIOUS_TEXTURE, Previous);
                Graphics.Blit(from, Target, mat);

                if (andRelease)
                    Previous.Release();
            }

            public void Blit_Override(Texture from, bool andRelease) 
            {
                Swap();
                Graphics.Blit(from, Target);

                if (andRelease)
                    Previous.Release();
            }

            public void Blit(Shader shader, bool andRelease)
            {
                Swap();
                var mat = RenderTextureBlit.MaterialReuse(shader);
                mat.Set(_PREVIOUS_TEXTURE, Previous);

                Graphics.Blit(Previous, Target, mat);

                if (andRelease)
                    Previous.Release();

                if (IsScreenSizeTargetSet)
                {
                    ValueToUpdate.GlobalValue = Target;
                }
            }

            public RenderTexture RenderFromAndSwapIn(RenderTexture previous, Shader shader, bool andRelease)
            {
                var result = Previous;
                Previous = previous;

                var mat = RenderTextureBlit.MaterialReuse(shader);
                mat.Set(_PREVIOUS_TEXTURE, previous);

                Graphics.Blit(previous, result, mat);

                if (andRelease)
                    previous.Release();

               return result;
            }

            public void BlitTargetWithPreviousAndSwap(ref RenderTexture previousResult, Shader shader, bool andRelease)
            {
                var mat = RenderTextureBlit.MaterialReuse(shader);
                mat.Set(_PREVIOUS_TEXTURE, previousResult);

                Graphics.Blit(Target, Previous, mat);

                if (andRelease)
                    Target.Release();

                (previousResult, Previous) = (Previous, previousResult);
            }

            public void SetSourceAndTarget(ScreenSize source, ScreenSize target, ShaderProperty.TextureValue shaderTexture, Shader copyDownscale)
            {
                TryReturnPreviousSetNew(target);

                BlitInternal(source, this, copyDownscale);
                ValueToUpdate = shaderTexture;
                Set(shaderTexture, source);
            }

            public void SetSourceAndTarget(ScreenSize sourceAndTarget, ShaderProperty.TextureValue shaderTexture, Shader copyDownscale)
            {
                TryReturnPreviousSetNew(sourceAndTarget);

                BlitInternal(sourceAndTarget, this, copyDownscale);

                ValueToUpdate = shaderTexture;

                Set(shaderTexture, sourceAndTarget);
            }

            public void BlitTo(RenderTexture newTarget, Shader shader, bool andRelease)
            {
                Graphics.Blit(Target, newTarget, RenderTextureBlit.MaterialReuse(shader));

                if (andRelease)
                    Target.Release();

            }

            #region Inspector
            void IPEGI.Inspect()
            {
                if (!_renderTextures.IsNullOrEmpty())
                {
                    _name.PL().Edit_List_UObj(_renderTextures).NL();
                    if ("Precision".PL().Edit_Enum(ref _precision).NL())
                    {
                        Clear();
                    }
                    Icon.Clear.Click(Clear);
                    pegi.Click(Swap).NL();
                    pegi.Draw(Target, width: 256).NL();
                }
                else
                    "{0} not initialized".F(_name).NL();

            
            }
            public override string ToString() => _name;

            public void InspectInList(ref int edited, int index)
            {
                _name.PL().ClickEnter(ref edited, index);

                 (IsInitialized ? Icon.Active : Icon.InActive).Draw();
            }
            #endregion

          

            public DoubleBuffer(string name, int size, PrecisionType precision, bool clearOnCreate, bool isColor, bool singleChannel = false)
                : this(name, size, precision, clearOnCreate, isColor, singleChannel, allocateSpareOnFirstUse: true)
            {
            }

            public DoubleBuffer(string name, int size, PrecisionType precision, bool clearOnCreate, bool isColor,
                bool singleChannel, bool allocateSpareOnFirstUse, RenderTextureFormat? preferredFormat = null)
            {
                _allocateSpareOnFirstUse = allocateSpareOnFirstUse;
                _preferredFormat = preferredFormat;
                _clearOnCreate = clearOnCreate;
                _precision = precision;
                _name = name;
                _singleChannel = singleChannel;
                CheckPowerOfTwo(ref size);

                Width = size;
                Height = size;
                _isColor = isColor;
            }

            public DoubleBuffer(string name, int width, int height, PrecisionType precision, bool clearOnCreate, bool isColor, bool singleChannel = false)
            {
                _clearOnCreate = clearOnCreate;
                _precision = precision;
                _name = name;
                _singleChannel = singleChannel;
                Width = width;
                Height = height;
                _isColor = isColor;
            }
        }

        public class Single : RenderTextureBufferBase, IPEGI
        {
            private readonly string _name;
            public readonly int Width;
            public readonly int Height;
           // private readonly bool _floatBuffer;
            private readonly bool _singleChannel;
            private readonly bool _isColor;
            private readonly DepthPrecision _depth;
            private Color _clearColor;
            private readonly PrecisionType _precision;

            protected RenderTexture _renderTexture;

            public override RenderTexture GetOrCreateTexture => GetRenderTexture();

            public bool IsInitialized() => _renderTexture;

            public void Blit(Shader shader)
            {
                var mat = RenderTextureBlit.MaterialReuse(shader);
                Graphics.Blit(null, GetRenderTexture(), mat);
            }

            public void Blit(Texture tex, MaterialInstancer.Base material) => Graphics.Blit(tex, GetRenderTexture(), material.GetInstance());
            public void Blit(Texture tex, Material material) => Graphics.Blit(tex, GetRenderTexture(), material);

            public void Blit(Material material) => Graphics.Blit(null, GetRenderTexture(), material);

            public void Blit(Texture textureToCopyFrom) => Graphics.Blit(textureToCopyFrom, GetRenderTexture());


            public RenderTexture GetRenderTexture(bool clearIfCreatingNew = false)
            {
                if (_renderTexture)
                    return _renderTexture;

                Clear();
                _renderTexture = new RenderTexture(width: Width, height: Height, depth: (int)_depth,
                    _singleChannel ? _precision.GetSupportedFormat_SingleChannel() : _precision.GetSupportedFormat_4Channels() // (_floatBuffer ? RenderTextureFormat.RFloat : RenderTextureFormat.RHalf) :
                                                                                                             // (_floatBuffer ? RenderTextureFormat.ARGBFloat : RenderTextureFormat.ARGBHalf)
                    ,
                    _isColor ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear
                    )
                {
                    name = "{0} {1}".F(_name, Height == Width ? Width : "{0}x{1}".F(Width, Height)),
                    filterMode = FilterMode.Bilinear
                };
                RegisterAllocation(_renderTexture);

                if (clearIfCreatingNew)
                    RenderTextureBlit.ClearTexture(_renderTexture, _clearColor);

                return _renderTexture;
            }

            public Single(string name, int size, PrecisionType precision, bool isColor , bool singleChannel = false, DepthPrecision depth = DepthPrecision.None, Color clearColor = default)
            {
                _depth = depth;
                _precision = precision;
                _name = name;
                _singleChannel = singleChannel;
                _isColor = isColor;
                CheckPowerOfTwo(ref size);

                Width = size;
                Height = size;
                _clearColor = clearColor;
            }

            public Single(string name, int width, int height, PrecisionType precision, bool isColor, bool singleChannel = false, DepthPrecision depth = DepthPrecision.None, Color clearColor = default)
            {
                _depth = depth;
                _precision = precision;
                _name = name;
                _singleChannel = singleChannel;
                _isColor = isColor;

                Width = width;
                Height = height;

                _clearColor = clearColor;
            }

            public void Clear() 
            {
                if (ReferenceEquals(_renderTexture, null))
                    return;
                Untrack(_renderTexture);
                if (_renderTexture) _renderTexture.DestroyWhatever();
                _renderTexture = null;
            }

            #region Inspector
            public override string ToString() => "{0} ({1}): {2}".F(_name, _precision.ToString(), _renderTexture ? "Initialized" : "Uninitialized");

            void IPEGI.Inspect()
            {
                if (_renderTexture)
                {
                    pegi.Edit(ref _renderTexture).NL();
                    pegi.Draw(_renderTexture, 256, alphaBlend: false);
                }
                else
                    "{0} not initialized".F(_name).NL();
            }
            #endregion
        }

        private static void CheckPowerOfTwo(ref int size)
        {
            if (!Mathf.IsPowerOfTwo(size))
            {
                var previous = size;
                size = Mathf.ClosestPowerOfTwo(size);
                Debug.LogWarning("Changing size ({0}) to Power of Two: {1}".F(previous, size));
            }
        }

        public abstract class RenderTextureBufferBase
        {
            // Creation provenance of project-owned textures (render buffers and tracked Texture2D), not total graphics memory
            // or current buffer ownership. Release keeps the reusable object; readers observe IsCreated separately.
            private static readonly AllocationRegistry _allocations = new();
            public static ReadOnlyCollection<Texture> AllocatedTextures { get; } = new(_allocations);
            public static int AllocationVersion;
            private static int _pruneAtCount = 64;

            /// <summary>Registers a texture the project allocated outside the buffers above. DestroyWhatever retires it again.</summary>
            public static T Track<T>(T texture) where T : Texture
            {
                if (texture)
                    RegisterAllocation(texture, pruneDestroyed: true);
                return texture;
            }

            protected static void RegisterAllocation(Texture texture, bool pruneDestroyed = false)
            {
                if (ReferenceEquals(texture, null) || _allocations.Contains(texture))
                    return;
                if (pruneDestroyed && _allocations.Count >= _pruneAtCount)
                {
                    // Textures destroyed some other way would otherwise stay listed until someone views their page.
                    _allocations.ForgetAllDestroyed();
                    _pruneAtCount = System.Math.Max(64, _allocations.Count * 2);
                }
                _allocations.Append(texture);
                AllocationVersion++;
            }

            public static void Untrack(Texture texture)
            {
                if (_allocations.Forget(texture))
                    AllocationVersion++;
            }

            public static void ForgetDestroyedAllocations(int start, int count)
            {
                AllocationVersion += _allocations.ForgetDestroyedPage(start, count);
            }

            private sealed class AllocationRegistry : IList<Texture>
            {
                private readonly Dictionary<Texture, int> _indices = new();
                private readonly List<Texture> _slots = new();

                public int Count => _indices.Count;

                public bool Contains(Texture texture) =>
                    !ReferenceEquals(texture, null) && _indices.ContainsKey(texture);

                internal void Append(Texture texture)
                {
                    // Keep slots bounded under churn even with Diagnostics closed. Each such
                    // compaction has at least as many retired slots as it has live slots.
                    int holes = _slots.Count - Count;
                    if (holes >= 64 && holes >= Count)
                        Compact();
                    _indices.Add(texture, _slots.Count);
                    _slots.Add(texture);
                }

                internal bool Forget(Texture texture)
                {
                    if (ReferenceEquals(texture, null) || !_indices.Remove(texture, out int index))
                        return false;
                    _slots[index] = null;
                    return true;
                }

                internal void ForgetAllDestroyed() => Compact(pruneDestroyed: true);

                internal int ForgetDestroyedPage(int start, int count)
                {
                    int first = System.Math.Clamp(start, 0, Count);
                    int amount = System.Math.Min(Count - first, System.Math.Clamp(count, 0, 32));
                    if (amount == 0) return 0;
                    Compact();
                    int forgotten = 0;
                    for (int i = first; i < first + amount; i++)
                        if (!_slots[i] && Forget(_slots[i]))
                            forgotten++;
                    return forgotten;
                }

                private void Compact(bool pruneDestroyed = false)
                {
                    if (_slots.Count == Count && !pruneDestroyed) return;
                    int next = 0;
                    for (int index = 0; index < _slots.Count; index++)
                    {
                        Texture texture = _slots[index];
                        if (ReferenceEquals(texture, null)) continue;
                        if (pruneDestroyed && !texture)
                        {
                            _indices.Remove(texture);
                            continue;
                        }
                        if (next != index)
                        {
                            _slots[next] = texture;
                            _indices[texture] = next;
                        }
                        next++;
                    }
                    _slots.RemoveRange(next, _slots.Count - next);
                }

                // Keep the existing live ReadOnlyCollection and defer ordered compaction to its readers.
                private List<Texture> Ordered { get { Compact(); return _slots; } }

                public Texture this[int index] => Ordered[index];
                public int IndexOf(Texture texture)
                {
                    if (!Contains(texture)) return -1;
                    Compact();
                    return _indices[texture];
                }
                public void CopyTo(Texture[] array, int index) => Ordered.CopyTo(array, index);
                public IEnumerator<Texture> GetEnumerator() => Ordered.GetEnumerator();
                IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

                bool ICollection<Texture>.IsReadOnly => true;
                Texture IList<Texture>.this[int index] { get => this[index]; set => throw new System.NotSupportedException(); }
                void ICollection<Texture>.Add(Texture item) => throw new System.NotSupportedException();
                void ICollection<Texture>.Clear() => throw new System.NotSupportedException();
                bool ICollection<Texture>.Remove(Texture item) => throw new System.NotSupportedException();
                void IList<Texture>.Insert(int index, Texture item) => throw new System.NotSupportedException();
                void IList<Texture>.RemoveAt(int index) => throw new System.NotSupportedException();
            }

            public int Version;
            public abstract RenderTexture GetOrCreateTexture { get; }

            protected static void BlitInternal(RenderTextureBufferBase from, RenderTextureBufferBase to, Shader shader = null)
            {
                if (shader)
                {
                    Graphics.Blit(from.GetOrCreateTexture, to.GetOrCreateTexture, RenderTextureBlit.MaterialReuse(shader));
                }
                else
                    Graphics.Blit(from.GetOrCreateTexture, to.GetOrCreateTexture);
            }
        }

        public enum DepthPrecision { None = 0, D_16 = 16, D_24 = 24, D_32 = 32 }
    }

    public static class RenderTextureBlit
    {
        public static void ClearTexture(RenderTexture rt, Color color)
        {
            CommandBuffer commandBuffer = new();
            commandBuffer.SetRenderTarget(rt);
            commandBuffer.ClearRenderTarget(true, true, color);
            Graphics.ExecuteCommandBuffer(commandBuffer);
            commandBuffer.Release();
        }

        public static Material MaterialReuse(Shader shader) => MaterialInstancer.Get(shader);

        private static readonly MaterialInstancer.ByShader MaterialInstancer = new();

        public static void BlitGL(Texture source, RenderTexture destination, Material mat)
        {
            RenderTexture.active = destination;
            mat.mainTexture = source;//("_MainTex", source);
            GL.PushMatrix();
            GL.LoadOrtho();
            GL.invertCulling = true;
            mat.SetPass(0);
            GL.Begin(GL.QUADS);
            GL.MultiTexCoord2(0, 0.0f, 0.0f);
            GL.Vertex3(0.0f, 0.0f, 0.0f);
            GL.MultiTexCoord2(0, 1.0f, 0.0f);
            GL.Vertex3(1.0f, 0.0f, 0.0f);
            GL.MultiTexCoord2(0, 1.0f, 1.0f);
            GL.Vertex3(1.0f, 1.0f, 1.0f);
            GL.MultiTexCoord2(0, 0.0f, 1.0f);
            GL.Vertex3(0.0f, 1.0f, 0.0f);
            GL.End();
            GL.invertCulling = false;
            GL.PopMatrix();
        }

    }
}

/// <summary>Global namespace so a `new Texture2D(...).Track()` at an allocation site needs no using directive.</summary>
public static class ProjectTextureTracking
{
    /// <summary>Lists a texture allocated directly by project code in the Diagnostics texture list; DestroyWhatever removes it. Returns the texture.</summary>
    public static T Track<T>(this T texture) where T : Texture =>
        QuizCanners.Utils.OnDemandRenderTexture.RenderTextureBufferBase.Track(texture);
}
