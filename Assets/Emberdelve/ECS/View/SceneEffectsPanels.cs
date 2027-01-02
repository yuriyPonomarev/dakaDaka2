using System;
using UnityEngine;
using UnityEngine.Events;

namespace DakaDaka.CryptDemo
{
    /// <summary>Builds the J panel. The UI assembly is above this one, so the app puts its panel in here.</summary>
    internal static class SceneEffectsPanels
    {
        /// <summary>Parent, what to do after a change, what to do on its close button, rows.</summary>
        internal static Func<Transform, Action, UnityAction, EffectsPanelKind, ISceneEffectsPanel> Create;
    }
}
