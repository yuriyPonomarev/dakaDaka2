using System.Collections.Generic;
using UnityEngine;

namespace Emberdelve.Interaction
{
    internal sealed class LampOutput : MonoBehaviour
    {
        private Renderer[] _glow;
        private ParticleSystem[] _particles;
        private Light _source;

        internal static void Bind(Light source, bool lit)
        {
            if (!source.TryGetComponent<LampOutput>(out var view)) view = source.gameObject.AddComponent<LampOutput>();
            view.Collect(source);
            view.Apply(lit);
        }

        internal static void Change(Light source, bool lit)
        {
            if (source && source.TryGetComponent<LampOutput>(out var view)) view.Apply(lit);
        }

        private void Collect(Light source)
        {
            _source = source;
            Emberdelve.Feedback.WorldLightAppearance.Configure(source);
            var glow = new List<Renderer>();
            foreach (var renderer in source.GetComponentsInChildren<Renderer>(true))
            {
                string name = renderer.name.ToLowerInvariant();
                if (name.Contains("flame") || name.Contains("coal") || name.Contains("glow") || name.Contains("halo") || name.Contains("volume") || name.Contains("haze")) glow.Add(renderer);
            }
            // Existing braziers author their flame beside the light, rather than under it.
            if (source.transform.parent != null)
                foreach (var renderer in source.transform.parent.GetComponentsInChildren<Renderer>(true))
                    if (renderer.name == "Brazier_Flame" && Vector3.SqrMagnitude(renderer.transform.position - source.transform.position) < .25f && !glow.Contains(renderer)) glow.Add(renderer);
            _glow = glow.ToArray();
            foreach (var renderer in _glow) renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _particles = source.GetComponentsInChildren<ParticleSystem>(true);
        }

        private void Apply(bool lit)
        {
            if (_source != null) _source.enabled = lit;
            if (_glow != null) foreach (var renderer in _glow) if (renderer != null) renderer.enabled = lit;
            if (_particles != null) foreach (var particles in _particles) if (particles != null)
            {
                if (lit) particles.Play(true); else particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }
    }
}
