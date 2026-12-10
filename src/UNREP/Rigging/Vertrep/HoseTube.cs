// Adapted from Foucault's VERTREP 0.5.5 rope kit. See LICENSE.
using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace UnrepRigging.Vertrep
{
    internal readonly struct HoseSurface(Renderer source, Vector2 uv, Vector2 uv2, Color32 color)
    {
        internal Renderer Source { get; } = source;
        internal Material Material => Source.sharedMaterial;
        internal Vector2 Uv { get; } = uv;
        internal Vector2 Uv2 { get; } = uv2;
        internal Color32 Color { get; } = color;
    }

    /// <summary>
    /// A hose drawn as a round tube. A LineRenderer is a flat ribbon turned toward the camera: where the hose points
    /// toward or away from the camera, or bends sharply, the ribbon collapses and the hose looks thinner. A tube has
    /// the same thickness from every side. One mesh, built once and moved each frame; no allocations after the
    /// constructor.
    ///
    /// Shading: 8 sides; normals and tangents (along the hose, as the shader's tangent space expects) per vertex; the
    /// stock hose material and paint sample when the station names one. The fallback rubber uses a darkened
    /// cable material with a softer highlight.
    /// </summary>
    internal class HoseTube
    {
        private const int Sides = 8;
        private const float RepeatMeters = 2f;
        private readonly GameObject _go;
        private readonly Mesh _mesh;
        private readonly MeshRenderer _mr;
        private readonly Vector3[] _v, _n;
        private readonly Vector4[] _t;
        private readonly int _count;
        private readonly float _radius;

        /// <param name="segmentMeters">The length of each segment, for the texture's repeat along the hose.</param>
        public HoseTube(Transform parent, Material material, int points, float radius, float segmentMeters, HoseSurface? surface = null)
        {
            _count = Mathf.Max(2, points);
            _radius = radius;
            _go = new GameObject("hose tube") { layer = 0 };
            _go.transform.SetParent(parent, false);
            _mesh = new Mesh { name = "HL hose" };
            _mesh.MarkDynamic();
            int ring = Sides + 1;                       // the seam vertex is doubled for the texture
            _v = new Vector3[_count * ring];
            _n = new Vector3[_count * ring];
            _t = new Vector4[_count * ring];
            var uv = new Vector2[_count * ring];
            var tri = new int[(_count - 1) * Sides * 6];
            float along = segmentMeters > 0f ? segmentMeters / RepeatMeters : 0.25f;
            for (int i = 0; i < _count; i++)
                for (int s = 0; s < ring; s++)
                {
                    _n[i * ring + s] = Vector3.up;
                    _t[i * ring + s] = new Vector4(1f, 0f, 0f, -1f);
                    uv[i * ring + s] = surface?.Uv ?? new Vector2(i * along, s / (float)Sides);
                }
            int k = 0;
            for (int i = 0; i < _count - 1; i++)
                for (int s = 0; s < Sides; s++)
                {
                    int a = i * ring + s, b = a + 1, c = a + ring, d = c + 1;
                    tri[k++] = a; tri[k++] = b; tri[k++] = c;
                    tri[k++] = b; tri[k++] = d; tri[k++] = c;
                }
            _mesh.vertices = _v;
            _mesh.normals = _n;
            _mesh.tangents = _t;
            _mesh.uv = uv;
            if (surface is { } stock)
            {
                var colors = new Color32[_v.Length];
                var secondary = new Vector2[_v.Length];
                Array.Fill(colors, stock.Color);
                Array.Fill(secondary, stock.Uv2);
                _mesh.colors32 = colors;
                _mesh.uv2 = secondary;
            }
            _mesh.triangles = tri;
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _mr = _go.AddComponent<MeshRenderer>();
            _mr.sharedMaterial = material;
            _mr.shadowCastingMode = ShadowCastingMode.Off;
            _mr.receiveShadows = surface?.Source.receiveShadows ?? false;
            if (surface is { } paint && paint.Source.HasPropertyBlock())
            {
                var properties = new MaterialPropertyBlock();
                paint.Source.GetPropertyBlock(properties);
                _mr.SetPropertyBlock(properties);
            }
            _mr.enabled = false;
        }

        /// <summary>
        /// Makes a dull rubber material owned by the line. Falls back to the shared cable material.
        /// </summary>
        public static Material RubberMaterial(Material cable)
        {
            try
            {
                var m = new Material(cable) { name = "HL hose rubber" };
                if (m.HasProperty("_Color")) m.SetColor("_Color", new Color(0.13f, 0.13f, 0.13f, 0f));
                if (m.HasProperty("_SpecColor")) m.SetColor("_SpecColor", new Color(0.25f, 0.25f, 0.25f, 1f));
                if (m.HasProperty("_SpecInt")) m.SetFloat("_SpecInt", 0.7f);       // the cable's is 9
                if (m.HasProperty("_Shininess")) m.SetFloat("_Shininess", 3.2f);   // the cable's is 4.45: a broader, softer highlight
                if (m.HasProperty("_Fresnel")) m.SetFloat("_Fresnel", 0.12f);      // the cable's is 0.424: less rim glare along the hose

                return m;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[UNREP rigging] Hose material: " + ex.Message);
                return cable;
            }
        }

        public bool Visible
        {
            get => _mr != null && _mr.enabled;
            set { if (_mr != null && _mr.enabled != value) _mr.enabled = value; }
        }

        /// <summary>Moves the tube along the given world points (at least as many as it was built for).</summary>
        public void Set(Vector3[] world, int count = -1)
        {
            if (count < 0) count = _count;
            if (count < 2 || count > _count || world.Length < count) return;
            Transform t = _go.transform;
            t.SetPositionAndRotation(world[0], Quaternion.identity);
            Vector3 lossy = t.lossyScale;
            float inv = Mathf.Abs(lossy.x) > 1e-6f ? 1f / lossy.x : 1f;   // the parent may be scaled
            int ring = Sides + 1;
            // A frame carried along the hose (parallel transport), so the tube doesn't twist at bends.
            Vector3 tan = Dir(world, 0, count);
            Vector3 side = Vector3.Cross(Mathf.Abs(tan.y) > 0.9f ? Vector3.forward : Vector3.up, tan).normalized;
            for (int i = 0; i < count; i++)
            {
                Vector3 nt = Dir(world, i, count);
                Vector3 axis = Vector3.Cross(tan, nt);
                float sin = axis.magnitude;
                if (sin > 1e-5f) side = Quaternion.AngleAxis(Mathf.Asin(Mathf.Min(1f, sin)) * Mathf.Rad2Deg, axis / sin) * side;
                tan = nt;
                side = (side - tan * Vector3.Dot(side, tan)).normalized;
                Vector3 up = Vector3.Cross(tan, side);
                Vector3 c = (world[i] - world[0]) * inv;
                // The texture's u runs along the hose, so the tangent is the hose's direction; v runs round it, the
                // way cross(normal, tangent) * w turns with w = -1.
                var tg = new Vector4(tan.x, tan.y, tan.z, -1f);
                for (int s = 0; s < ring; s++)
                {
                    float an = s / (float)Sides * Mathf.PI * 2f;
                    Vector3 r = side * Mathf.Cos(an) + up * Mathf.Sin(an);
                    _v[i * ring + s] = c + r * (_radius * inv);
                    _n[i * ring + s] = r;
                    _t[i * ring + s] = tg;
                }
            }
            if (count < _count) Array.Fill(_v, (world[count - 1] - world[0]) * inv, count * ring, (_count - count) * ring);
            _mesh.SetVertices(_v);
            _mesh.SetNormals(_n);
            _mesh.SetTangents(_t);
            _mesh.RecalculateBounds();
        }

        /// <summary>Unity requires the generated mesh to be destroyed separately from its object.</summary>
        public void Destroy() { UnityEngine.Object.Destroy(_mesh); UnityEngine.Object.Destroy(_go); }

        private static Vector3 Dir(Vector3[] p, int i, int count)
        {
            Vector3 d = p[Math.Min(i + 1, count - 1)] - p[Math.Max(i - 1, 0)];
            float m = d.magnitude;
            return m > 1e-7f ? d / m : Vector3.forward;
        }
    }
}
