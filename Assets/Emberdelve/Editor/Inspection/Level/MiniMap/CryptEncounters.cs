#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Emberdelve.Rules;

namespace DakaDaka.CryptDemo
{
    public sealed class CryptEncounters : CryptPostPlan
    {
        public CryptEncounters(MiniMapPlan plan, MiniMapModuleData[] rooms)
            : base(plan.seed, plan.startCell, plan.exitCell, System.Array.ConvertAll(rooms, room => Corner(room.moduleId))) { }
    }
}
#endif
