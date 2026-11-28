using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace SariDolmus
{
    /// <summary>
    /// Renders the scene's "render via scripting" reflection probes (the street probes saved by CityBake)
    /// a few per frame at startup, so the first frames are not one long hitch. The city is static, so once is enough.
    /// </summary>
    public class ReflectionProbeWarmup : MonoBehaviour
    {
        IEnumerator Start()
        {
            yield return null;   // let lighting / skybox settle first
            var probes = FindObjectsByType<ReflectionProbe>();
            int n = 0;
            foreach (var p in probes)
            {
                if (p.mode != ReflectionProbeMode.Realtime || p.refreshMode != ReflectionProbeRefreshMode.ViaScripting) continue;
                p.RenderProbe();
                if (++n % 4 == 0) yield return null;
            }
        }

        /// <summary>Re-render (e.g. after a time-of-day change).</summary>
        public void Refresh() { StopAllCoroutines(); StartCoroutine(Start()); }
    }
}
