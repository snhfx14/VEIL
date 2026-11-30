using System.Collections.Generic;
using UnityEngine;

namespace AulaFSM.Visuals
{
    /// <summary>Malhas planas simples geradas por código (anéis, discos) para marcadores no chão.</summary>
    public static class MeshUtil
    {
        private static readonly Dictionary<string, Mesh> Cache = new Dictionary<string, Mesh>();

        /// <summary>
        /// Anel plano (XZ) entre os raios "inner" e "outer". "gaps" &gt; 0 parte o anel em segmentos
        /// (estilo mira tática).
        /// </summary>
        public static Mesh Ring(float inner, float outer, int segments, int gaps = 0, float gapFraction = 0.35f)
        {
            string key = $"ring{inner}_{outer}_{segments}_{gaps}_{gapFraction}";
            if (Cache.TryGetValue(key, out var cached) && cached != null) return cached;

            var verts = new List<Vector3>();
            var tris = new List<int>();
            var uvs = new List<Vector2>();
            for (int i = 0; i < segments; i++)
            {
                float a0 = i / (float)segments, a1 = (i + 1) / (float)segments;
                if (gaps > 0)
                {
                    // ângulo dentro do segmento atual (0..1); salta a fração de intervalo
                    float local = Mathf.Repeat((a0 + a1) * 0.5f * gaps, 1f);
                    if (local > 1f - gapFraction) continue;
                }
                float r0 = a0 * Mathf.PI * 2f, r1 = a1 * Mathf.PI * 2f;
                int b = verts.Count;
                verts.Add(new Vector3(Mathf.Sin(r0) * inner, 0f, Mathf.Cos(r0) * inner));
                verts.Add(new Vector3(Mathf.Sin(r0) * outer, 0f, Mathf.Cos(r0) * outer));
                verts.Add(new Vector3(Mathf.Sin(r1) * inner, 0f, Mathf.Cos(r1) * inner));
                verts.Add(new Vector3(Mathf.Sin(r1) * outer, 0f, Mathf.Cos(r1) * outer));
                uvs.Add(new Vector2(a0, 0)); uvs.Add(new Vector2(a0, 1)); uvs.Add(new Vector2(a1, 0)); uvs.Add(new Vector2(a1, 1));
                tris.AddRange(new[] { b, b + 1, b + 3, b, b + 3, b + 2 });
            }
            var mesh = new Mesh { name = key };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            Cache[key] = mesh;
            return mesh;
        }

        /// <summary>Material brilhante (não iluminado) para marcas planas, visível dos dois lados.</summary>
        public static Material FlatMaterial(Color color)
        {
            var m = Gfx.MakeGlow(color);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
            m.renderQueue = 3010; // por cima das marcas de sangue e do cone das lanternas
            return m;
        }

        /// <summary>Disco plano (XZ).</summary>
        public static Mesh Disc(float radius, int segments = 24) => Ring(0f, radius, segments);

        /// <summary>Cruz plana (X) — destino inacessível.</summary>
        public static Mesh Cross(float size, float thickness)
        {
            string key = $"cross{size}_{thickness}";
            if (Cache.TryGetValue(key, out var cached) && cached != null) return cached;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            foreach (float ang in new[] { 45f, -45f })
            {
                var q = Quaternion.Euler(0f, ang, 0f);
                int b = verts.Count;
                verts.Add(q * new Vector3(-size, 0f, -thickness));
                verts.Add(q * new Vector3(-size, 0f, thickness));
                verts.Add(q * new Vector3(size, 0f, thickness));
                verts.Add(q * new Vector3(size, 0f, -thickness));
                tris.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
            }
            var mesh = new Mesh { name = key };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            Cache[key] = mesh;
            return mesh;
        }
    }
}
