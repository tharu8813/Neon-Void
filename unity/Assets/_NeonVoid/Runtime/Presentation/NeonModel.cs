using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeonVoid.Presentation
{
    public enum ModelMotion { Still, Spin, Swing, Bob, Orbit }

    /// <summary>One moving piece of a model. Motion is decoration: nothing reads it back.</summary>
    public sealed class ModelPart
    {
        public Mesh Mesh;
        public Vector3 Offset;
        public ModelMotion Motion;
        public Vector3 Axis = Vector3.up;
        /// <summary>Spin: degrees per second. Swing: degrees. Bob: units.</summary>
        public float Amount;
        public float Hertz;
        public float Phase;
        /// <summary>Swing only while the body is travelling, for legs and treads.</summary>
        public bool WhenMoving;
    }

    /// <summary>
    /// A generated silhouette. Specs are cached by key and their meshes are shared by every body
    /// that uses them, so a room of enemies costs a handful of meshes and one material.
    /// </summary>
    public sealed class ModelSpec
    {
        public readonly List<ModelPart> Parts = new List<ModelPart>();
        public float GroundGlowRadius = 0.8f;
        public Color Signal = Color.white;
        public float HoverUnits = 0.04f;
        public float LeanDegrees = 9f;

        private static readonly Dictionary<string, ModelSpec> Cache = new Dictionary<string, ModelSpec>();

        /// <summary>How many different silhouettes this session has built. Read by tests.</summary>
        public static int CachedCount => Cache.Count;

        public static ModelSpec Cached(string key, Func<ModelSpec> build)
        {
            if (Cache.TryGetValue(key, out ModelSpec spec) && spec.Parts.Count > 0 && spec.Parts[0].Mesh != null)
                return spec;
            spec = build();
            Cache[key] = spec;
            return spec;
        }

        public ModelSpec Add(NeonMeshBuilder mesh, string name, Vector3 offset = default,
            ModelMotion motion = ModelMotion.Still, Vector3 axis = default, float amount = 0f,
            float hertz = 0f, float phase = 0f, bool whenMoving = false)
        {
            Parts.Add(new ModelPart
            {
                Mesh = mesh.ToMesh(name), Offset = offset, Motion = motion,
                Axis = axis == default ? Vector3.up : axis.normalized,
                Amount = amount, Hertz = hertz, Phase = phase, WhenMoving = whenMoving,
            });
            return this;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlaySession()
        {
            foreach (ModelSpec spec in Cache.Values)
                foreach (ModelPart part in spec.Parts)
                    if (part.Mesh != null) UnityEngine.Object.Destroy(part.Mesh);
            Cache.Clear();
        }
    }

    /// <summary>The one shared material every generated model draws with.</summary>
    public static class NeonModelMaterial
    {
        private static Material _shared;

        public static Material Shared
        {
            get
            {
                if (_shared != null) return _shared;
                Shader shader = Resources.Load<Shader>("NeonVoidModel");
                if (shader == null)
                {
                    Debug.LogError("Missing NeonVoidModel shader; generated models cannot be drawn.");
                    return null;
                }
                _shared = new Material(shader) { name = "Neon model (shared runtime)" };
                return _shared;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlaySession() => _shared = null;
    }
}
