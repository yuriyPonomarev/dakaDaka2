using UnityEngine;

namespace DakaDaka.CryptDemo
{
    public enum Effect { Noise, Normals, Roughness, AO, Shadows, Scatter, Reflection, Caustics, Fresnel, Fog, Bloom, ACES, Contrast, Brightness, WorldStone, FloorMist }

    /// <summary>Which rows the J panel has.</summary>
    public enum EffectsPanelKind
    {
        /// <summary>A study scene, without or with water.</summary>
        Study, WaterStudy,
        /// <summary>Floor 1 of the raid.</summary>
        Raid,
        /// <summary>The rooms of floor 1 in the editor, which have no floor mist.</summary>
        RaidPreview,
        /// <summary>Floors 2 and 3. They share this one setting with floor 1.</summary>
        MistOnly
    }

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
