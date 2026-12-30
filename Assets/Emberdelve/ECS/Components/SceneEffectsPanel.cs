using UnityEngine;

namespace DakaDaka.CryptDemo
{
    public enum Effect { Noise, Normals, Roughness, AO, Shadows, Scatter, Reflection, Caustics, Fresnel, Fog, Bloom, ACES, Contrast, Brightness, WorldStone }

    public interface ISceneEffectsPanel
    {
        Canvas Canvas { get; }
        bool ClassicFloor { get; }
        void SetAvailable(bool available);
        void Show(bool visible);
        void Save();
        float Value(Effect effect);
    }
}
