using UnityEngine;

namespace SariDolmus
{
    /// <summary>Ring buffer of tyre-mark quads merged into one dynamic mesh.</summary>
    public class SkidMarks : MonoBehaviour
    {
        const int Max = 700;
        Vector3[] verts = new Vector3[Max * 4];
        int[] tris = new int[Max * 6];
        Mesh mesh;
        int next, count;
        bool dirty;

        public static SkidMarks Create(Transform parent)
        {
            var go = new GameObject("SkidMarks");
            go.transform.SetParent(parent, false);
            var s = go.AddComponent<SkidMarks>();
            s.mesh = new Mesh { name = "Skids" };
            s.mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = s.mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = MatLib.Flat(new Color(.08f, .08f, .08f), .1f);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            for (int i = 0; i < Max; i++)
            {
                int v = i * 4, t = i * 6;
                var tr = s.tris;
                tr[t] = v; tr[t + 1] = v + 2; tr[t + 2] = v + 1; tr[t + 3] = v + 1; tr[t + 4] = v + 2; tr[t + 5] = v + 3;
            }
            return s;
        }

        public void Add(float x, float z, float heading)
        {
            var c = new Vector3(x, .025f, z);
            var f = new Vector3(Mathf.Sin(heading), 0, Mathf.Cos(heading)) * .275f;
            var r = new Vector3(Mathf.Cos(heading), 0, -Mathf.Sin(heading)) * .12f;
            int v = next * 4;
            verts[v] = c - r - f; verts[v + 1] = c + r - f; verts[v + 2] = c - r + f; verts[v + 3] = c + r + f;
            next = (next + 1) % Max; count = Mathf.Min(Max, count + 1);
            dirty = true;
        }

        void LateUpdate()
        {
            if (!dirty) return;
            dirty = false;
            mesh.vertices = verts;
            if (mesh.triangles.Length != tris.Length) mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }
    }

    public static class Fx
    {
        /// <summary>Grey tyre smoke, emitted manually by the bus.</summary>
        public static ParticleSystem Smoke(Transform parent)
        {
            var go = new GameObject("TyreSmoke");
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false; main.playOnAwake = false;
            main.startLifetime = 1.1f; main.startSize = .6f; main.startSpeed = 0;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 200;
            main.startColor = new Color(.85f, .86f, .87f, .45f);
            var em = ps.emission; em.enabled = false;
            var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, 3.5f));
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                      new[] { new GradientAlphaKey(.45f, 0), new GradientAlphaKey(0, 1) });
            col.color = g;
            var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
            if (sh != null)
            {
                var m = new Material(sh);
                // transparent alpha blending for URP particles
                if (m.HasProperty("_Surface")) { m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0); m.SetOverrideTag("RenderType", "Transparent"); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 3000;
                    m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha); m.SetFloat("_ZWrite", 0); }
                go.GetComponent<ParticleSystemRenderer>().sharedMaterial = m;
            }
            ps.Play();
            return ps;
        }
    }
}
