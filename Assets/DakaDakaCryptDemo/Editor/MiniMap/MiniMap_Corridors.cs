using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        /// <summary>Corridors module (placeholder: paved floor and one lamp; replaced by the module's own build).</summary>
        private static void MM_Corridors(MiniModule m)
        {
            MiniFloor(m, -15.5f, -15.5f, 15.5f, 15.5f, 0f, Floor, 0.2f);
            MiniCeiling(m, -15.5f, -15.5f, 15.5f, 15.5f, m.wallHeight);
            m.Lamp(new Vector3(0, 4f, 0), new Vector3(1.6f, 1.0f, 0.45f), 0.25f, 2f, new Vector3(-15.5f, -0.5f, -15.5f), new Vector3(15.5f, m.wallHeight, 15.5f));
        }
    }
}
