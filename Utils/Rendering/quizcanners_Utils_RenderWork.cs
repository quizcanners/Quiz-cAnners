using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace QuizCanners.Utils
{
    public static partial class QcDebug
    {
        // Owner-held observations only. No registry, resource acquisition, collector or GPU completion signal.
        public sealed class RenderWork
        {
            public enum Phase { Never, Requested, Prepared, Recorded, Submitted, CpuReturned, Unavailable }
            public enum Issue { None, Unsupported, MissingMaterial, BackBuffer, MissingInput }
            public struct Counter
            {
                public int Frame, Calls;
                public long Total;
                public void Add(int count)
                {
                    int frame = Time.frameCount;
                    if (Calls == 0 || Frame != frame) { Frame = frame; Calls = 0; }
                    Calls += count; Total += count;
                }
            }
            public Phase State;
            public Issue Problem;
            public int StateFrame = -1, CameraFrame = -1;
#if UNITY_6000_6_OR_NEWER
            public EntityId CameraId;
#else
            public int CameraId;
#endif
            public CameraType CameraType;
            public Counter Requests, Preparations, Records, Submissions, Returns;
            public readonly Buffer Target = new(), Auxiliary = new();

            public void Request(Camera camera = null) { Requests.Add(1); Set(Phase.Requested, camera); Problem = Issue.None; }
            public void Prepare(Camera camera, int count = 1) { Preparations.Add(count); Set(Phase.Prepared, camera); }
            public void Record(Camera camera = null) { Records.Add(1); Set(Phase.Recorded, camera); }
            public void Submit(int count = 1) { if (count <= 0) return; Submissions.Add(count); Set(Phase.Submitted, null); }
            public void Returned() { Returns.Add(1); Set(Phase.CpuReturned, null); }
            public void Unavailable(Issue issue) { Problem = issue; Set(Phase.Unavailable, null); }
            private void Set(Phase phase, Camera camera)
            {
                State = phase; StateFrame = Time.frameCount;
                if (!camera) return;
                CameraFrame = Time.frameCount;
#if UNITY_6000_6_OR_NEWER
                CameraId = camera.GetEntityId();
#else
                CameraId = camera.GetInstanceID();
#endif
                CameraType = camera.cameraType;
            }

            public sealed class Buffer
            {
                public enum Lifetime { None, Retained, Borrowed, GraphDeclared }
                public Lifetime State;
                public int Width, Height, Slices, Samples, ObservedFrame = -1;
                public GraphicsFormat Color, Depth;
                public long EstimatedBytes;
                public bool Created, EstimateAvailable;
                public string FormatName, DepthName;

                // The caller already owns the resource. Never call through an allocating texture getter to observe it.
                public void Observe(RenderTexture texture, Lifetime lifetime = Lifetime.Retained)
                {
                    if (!texture) { Release(); return; }
                    var descriptor = texture.descriptor;
                    int slices = descriptor.dimension == UnityEngine.Rendering.TextureDimension.Cube ? 6 : descriptor.volumeDepth;
                    Describe(descriptor.width, descriptor.height, slices, descriptor.msaaSamples,
                        descriptor.graphicsFormat, descriptor.depthStencilFormat, lifetime);
                    Created = texture.IsCreated();
                }
                public void Describe(int width, int height, int slices, int samples, GraphicsFormat color,
                    GraphicsFormat depth, Lifetime lifetime)
                {
                    State = lifetime; ObservedFrame = Time.frameCount;
                    Width = width; Height = height; Slices = slices; Samples = samples;
                    FormatName = Format(color == GraphicsFormat.None ? depth : color);
                    DepthName = color != GraphicsFormat.None && depth != GraphicsFormat.None ? Format(depth) : null;
                    Color = color; Depth = depth;
                    // Logical base-level estimate: excludes mipmaps, resolve copies, alignment and driver overhead.
                    EstimateAvailable = Width > 0 && Height > 0 && Slices > 0 && Samples > 0
                        && (color != GraphicsFormat.None || depth != GraphicsFormat.None);
                    EstimatedBytes = SurfaceBytes(color) + SurfaceBytes(depth);
                    Created = false;
                }
                private long SurfaceBytes(GraphicsFormat format)
                {
                    if (format == GraphicsFormat.None || Width <= 0 || Height <= 0) return 0;
                    long bw = GraphicsFormatUtility.GetBlockWidth(format), bh = GraphicsFormatUtility.GetBlockHeight(format);
                    if (bw <= 0 || bh <= 0) { EstimateAvailable = false; return 0; }
                    return ((Width + bw - 1) / bw) * ((Height + bh - 1) / bh) * GraphicsFormatUtility.GetBlockSize(format)
                        * System.Math.Max(1, Slices) * System.Math.Max(1, Samples);
                }
                // Literals for the owner's ordinary render formats; no Enum.ToString in render work.
                // Other backend formats remain exact typed values in the explicit diagnostic readout.
                private static string Format(GraphicsFormat format) => format switch
                {
                    GraphicsFormat.None => "None",
                    GraphicsFormat.R8_UNorm => "R8_UNorm",
                    GraphicsFormat.R8_SRGB => "R8_SRGB",
                    GraphicsFormat.R8G8B8A8_UNorm => "R8G8B8A8_UNorm",
                    GraphicsFormat.R8G8B8A8_SRGB => "R8G8B8A8_SRGB",
                    GraphicsFormat.B8G8R8A8_UNorm => "B8G8R8A8_UNorm",
                    GraphicsFormat.B8G8R8A8_SRGB => "B8G8R8A8_SRGB",
                    GraphicsFormat.R16_UNorm => "R16_UNorm",
                    GraphicsFormat.R16_SFloat => "R16_SFloat",
                    GraphicsFormat.R32_SFloat => "R32_SFloat",
                    GraphicsFormat.R16G16B16A16_UNorm => "R16G16B16A16_UNorm",
                    GraphicsFormat.R16G16B16A16_SFloat => "R16G16B16A16_SFloat",
                    GraphicsFormat.R32G32B32A32_SFloat => "R32G32B32A32_SFloat",
                    GraphicsFormat.D16_UNorm => "D16_UNorm",
                    GraphicsFormat.D24_UNorm => "D24_UNorm",
                    GraphicsFormat.D24_UNorm_S8_UInt => "D24_UNorm_S8_UInt",
                    GraphicsFormat.D32_SFloat => "D32_SFloat",
                    GraphicsFormat.D32_SFloat_S8_UInt => "D32_SFloat_S8_UInt",
                    _ => "GraphicsFormat (?)",
                };
                public void Release()
                {
                    State = Lifetime.None; Created = EstimateAvailable = false; EstimatedBytes = 0; ObservedFrame = Time.frameCount;
                    Width = Height = Slices = Samples = 0; Color = Depth = GraphicsFormat.None; FormatName = DepthName = null;
                }
            }
        }
    }
}
