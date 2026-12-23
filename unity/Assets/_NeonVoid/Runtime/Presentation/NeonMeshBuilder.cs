using System.Collections.Generic;
using UnityEngine;

namespace NeonVoid.Presentation
{
    /// <summary>
    /// Small additive modeller for the game's own low-poly silhouettes. Vertex colour rgb is the
    /// surface and alpha is glow, which is the contract of the <c>NeonVoid/Model</c> shader.
    /// Nothing here is imported and nothing creates a collider.
    /// </summary>
    public sealed class NeonMeshBuilder
    {
        private readonly List<Vector3> _vertices = new List<Vector3>();
        private readonly List<Color> _colors = new List<Color>();
        private readonly List<int> _indices = new List<int>();
        private Matrix4x4 _at = Matrix4x4.identity;

        public int VertexCount => _vertices.Count;

        /// <summary>Where the following shapes are placed. Replaces the previous placement.</summary>
        public NeonMeshBuilder At(Vector3 position, Vector3 euler = default, float scale = 1f)
        {
            _at = Matrix4x4.TRS(position, Quaternion.Euler(euler), Vector3.one * scale);
            return this;
        }

        public NeonMeshBuilder AtOrigin() { _at = Matrix4x4.identity; return this; }

        private void Triangle(Vector3 a, Vector3 b, Vector3 c, Color color)
        {
            int n = _vertices.Count;
            _vertices.Add(_at.MultiplyPoint3x4(a));
            _vertices.Add(_at.MultiplyPoint3x4(b));
            _vertices.Add(_at.MultiplyPoint3x4(c));
            _colors.Add(color); _colors.Add(color); _colors.Add(color);
            _indices.Add(n); _indices.Add(n + 1); _indices.Add(n + 2);
        }

        private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
        {
            int n = _vertices.Count;
            _vertices.Add(_at.MultiplyPoint3x4(a));
            _vertices.Add(_at.MultiplyPoint3x4(b));
            _vertices.Add(_at.MultiplyPoint3x4(c));
            _vertices.Add(_at.MultiplyPoint3x4(d));
            for (int i = 0; i < 4; ++i) _colors.Add(color);
            _indices.Add(n); _indices.Add(n + 1); _indices.Add(n + 2);
            _indices.Add(n); _indices.Add(n + 2); _indices.Add(n + 3);
        }

        /// <summary>The surface colour with <paramref name="glow"/> written into alpha.</summary>
        public static Color Paint(Color color, float glow = 0f) => new Color(color.r, color.g, color.b, Mathf.Clamp01(glow));

        /// <summary>A box whose top may be smaller than its base, which is what gives plating a bevel.</summary>
        public NeonMeshBuilder Block(Vector3 center, Vector3 size, Color color, float glow = 0f, float topScale = 1f)
        {
            Color c = Paint(color, glow);
            Vector3 h = size * 0.5f;
            float tx = h.x * topScale, tz = h.z * topScale;
            Vector3 b0 = center + new Vector3(-h.x, -h.y, -h.z), b1 = center + new Vector3(-h.x, -h.y, h.z);
            Vector3 b2 = center + new Vector3(h.x, -h.y, h.z), b3 = center + new Vector3(h.x, -h.y, -h.z);
            Vector3 t0 = center + new Vector3(-tx, h.y, -tz), t1 = center + new Vector3(-tx, h.y, tz);
            Vector3 t2 = center + new Vector3(tx, h.y, tz), t3 = center + new Vector3(tx, h.y, -tz);
            Quad(t0, t1, t2, t3, c);
            Quad(b3, b2, b1, b0, c);
            Quad(b0, b1, t1, t0, c);
            Quad(b1, b2, t2, t1, c);
            Quad(b2, b3, t3, t2, c);
            Quad(b3, b0, t0, t3, c);
            return this;
        }

        /// <summary>An upright n-sided frustum. A zero radius makes a cone or a spike.</summary>
        public NeonMeshBuilder Prism(int sides, float bottomRadius, float topRadius, float bottom, float top,
            Color color, float glow = 0f, float turnDegrees = 0f)
        {
            Color c = Paint(color, glow);
            for (int i = 0; i < sides; ++i)
            {
                Vector3 p = Around(i, sides, turnDegrees), q = Around(i + 1, sides, turnDegrees);
                Vector3 a = p * bottomRadius + Vector3.up * bottom, b = q * bottomRadius + Vector3.up * bottom;
                Vector3 d = p * topRadius + Vector3.up * top, e = q * topRadius + Vector3.up * top;
                Quad(a, d, e, b, c);
                if (topRadius > 0.001f) Triangle(new Vector3(0f, top, 0f), e, d, c);
                if (bottomRadius > 0.001f) Triangle(new Vector3(0f, bottom, 0f), a, b, c);
            }
            return this;
        }

        /// <summary>A flat band around the vertical axis, optionally only part of the way round.</summary>
        public NeonMeshBuilder Band(int sides, float inner, float outer, float bottom, float top, Color color,
            float glow = 0f, float fromDegrees = 0f, float sweepDegrees = 360f)
        {
            Color c = Paint(color, glow);
            for (int i = 0; i < sides; ++i)
            {
                float a0 = (fromDegrees + sweepDegrees * i / sides) * Mathf.Deg2Rad;
                float a1 = (fromDegrees + sweepDegrees * (i + 1) / sides) * Mathf.Deg2Rad;
                var p = new Vector3(Mathf.Sin(a0), 0f, Mathf.Cos(a0));
                var q = new Vector3(Mathf.Sin(a1), 0f, Mathf.Cos(a1));
                Vector3 lo = Vector3.up * bottom, hi = Vector3.up * top;
                Quad(p * inner + hi, p * outer + hi, q * outer + hi, q * inner + hi, c);
                Quad(p * outer + lo, q * outer + lo, q * outer + hi, p * outer + hi, c);
                Quad(p * inner + hi, q * inner + hi, q * inner + lo, p * inner + lo, c);
                Quad(q * inner + lo, q * outer + lo, p * outer + lo, p * inner + lo, c);
                if (sweepDegrees >= 359.9f) continue;
                if (i == 0) Quad(p * inner + lo, p * outer + lo, p * outer + hi, p * inner + hi, c);
                if (i == sides - 1) Quad(q * inner + hi, q * outer + hi, q * outer + lo, q * inner + lo, c);
            }
            return this;
        }

        /// <summary>A two-ended crystal.</summary>
        public NeonMeshBuilder Crystal(int sides, float radius, float halfHeight, Color color, float glow = 0f)
        {
            Prism(sides, 0f, radius, -halfHeight, 0f, color, glow);
            return Prism(sides, radius, 0f, 0f, halfHeight, color, glow);
        }

        private static Vector3 Around(int i, int sides, float turnDegrees)
        {
            float a = (i / (float)sides * 360f + turnDegrees) * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            if (_vertices.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(_vertices);
            mesh.SetColors(_colors);
            mesh.SetTriangles(_indices, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
