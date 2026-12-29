using System;
using Emberdelve.Data;
using Emberdelve.Components;
using UnityEngine;

namespace Emberdelve.Core
{
    /// <summary>Presentation hooks bound by the application before any lobby or raid UI is created.</summary>
    public static class LobbyAccess
    {
        public delegate ICharacterPortrait CreatePortrait(GameObject prefab, IArmorSource source, out RenderTexture texture);
        public static ILobbyFlow Flow { get; private set; }
        public static ILobbySession Online { get; private set; }
        public static Func<IClassCard, GameObject> Model { get; private set; }
        public static Func<string, Sprite> Icon { get; private set; }
        public static CreatePortrait Portrait { get; private set; }

        public static void Bind(ILobbyFlow flow, ILobbySession online, Func<IClassCard, GameObject> model,
            Func<string, Sprite> icon, CreatePortrait portrait)
        {
            Flow = flow;
            Online = online;
            Model = model;
            Icon = icon;
            Portrait = portrait;
        }
    }
}
