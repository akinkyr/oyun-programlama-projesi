using System.Collections.Generic;
using UnityEngine;

namespace BombTag.Game
{
    /// <summary>
    /// Loads the particle VFX prefabs from <c>Resources/VFX/</c> (built by Tools ▸ Bomb Tag ▸ Rebuild VFX Prefabs)
    /// and spawns them. One-shot effects destroy themselves once every particle has died.
    /// </summary>
    public static class VfxLibrary
    {
        const string Folder = "VFX/";
        static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
        static readonly Dictionary<string, float> oneShotLifetimes = new Dictionary<string, float>();

        public static GameObject Prefab(string name)
        {
            if (prefabs.TryGetValue(name, out var p)) return p;
            p = Resources.Load<GameObject>(Folder + name);
            if (p == null) Debug.LogWarning("[VfxLibrary] Resources/" + Folder + name + " not found. Run Tools > Bomb Tag > Rebuild VFX Prefabs.");
            prefabs[name] = p;
            oneShotLifetimes[name] = p != null ? OneShotLifetime(p) : 0f;
            return p;
        }

        /// <summary>Spawns an effect at a world position. Looping effects live until <see cref="StopAndRelease"/>.</summary>
        public static GameObject Spawn(string name, Vector3 position, Quaternion rotation, Transform parent = null)
        {
            var prefab = Prefab(name);
            if (prefab == null) return null;
            var go = Object.Instantiate(prefab, position, rotation, parent);
            float life = oneShotLifetimes[name];
            if (life > 0f) Object.Destroy(go, life);
            return go;
        }

        /// <summary>Stops every particle system from emitting and destroys the object once its particles have faded.</summary>
        public static void StopAndRelease(GameObject go, float linger = 1.5f)
        {
            if (go == null) return;
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>())
                ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            foreach (var tr in go.GetComponentsInChildren<TrailRenderer>())
                tr.emitting = false;
            Object.Destroy(go, linger);
        }

        /// <summary>How long a non-looping effect needs to finish; 0 (never auto-destroyed) when any system loops,
        /// or when the prefab has no particle systems at all (e.g. the wall block).</summary>
        static float OneShotLifetime(GameObject prefab)
        {
            float longest = 0f;
            var systems = prefab.GetComponentsInChildren<ParticleSystem>(true);
            if (systems.Length == 0) return 0f;
            foreach (var ps in systems)
            {
                var main = ps.main;
                if (main.loop) return 0f;
                float end = main.duration + main.startDelay.constantMax + main.startLifetime.constantMax;
                longest = Mathf.Max(longest, end);
            }
            return longest + 0.1f;
        }
    }
}
