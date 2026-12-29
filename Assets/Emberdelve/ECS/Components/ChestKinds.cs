using Emberdelve.Feedback;
using Unity.Mathematics;

namespace Emberdelve.Interaction
{
    /// <summary>
    /// How a chest behaves and how good its table is. The variant is data on the component and decides the
    /// open rules and the blockout shape; it is never compared against an id or a display name.
    /// </summary>
    public enum ChestVariant
    {
        /// <summary>Quick, common, small table. Opened with one press.</summary>
        Supply = 0,
        /// <summary>Richer table, but it has to be held open, so it costs the player time in a hostile level.</summary>
        Ember = 1,
        /// <summary>Sealed until the run has proven itself: only opens once the player has recovered enough value.</summary>
        Sealed = 2,
        /// <summary>A small jeweler's casket (jewelry table). Opened with a short hold, like an Ember chest.</summary>
        Jeweler = 3,
    }

    public interface IGuideLight { }

    public static class ChestKinds
    {
        public static float3 SizeFor(ChestVariant variant)
        {
            switch (variant)
            {
                case ChestVariant.Ember: return new float3(1.25f, 0.85f, 0.85f);
                case ChestVariant.Sealed: return new float3(1.35f, 1.05f, 0.95f);
                case ChestVariant.Jeweler: return new float3(0.62f, 0.42f, 0.42f);
                default: return new float3(1.05f, 0.7f, 0.7f);
            }
        }

        public static WorldSound ChestCue(ChestVariant kind) => kind switch
        {
            ChestVariant.Supply => WorldSound.ChestOpenSupply,
            ChestVariant.Sealed => WorldSound.ChestOpenSealed,
            ChestVariant.Jeweler => WorldSound.ChestOpenJeweler,
            _ => WorldSound.ChestOpenEmber
        };
    }

}
