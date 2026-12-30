#if UNITY_EDITOR
using Emberdelve.Flow;
using Emberdelve.Items;
using Emberdelve.Player;
using Emberdelve.Skills;

namespace Emberdelve
{
    // Tests inspect mutable slot internals and component ownership. Keep that access
    // out of the interfaces used by the player and the scene coordinator.
    public static class FixtureParts
    {
        public static RaidSession FixtureLoot(this RunDirector scene) => (RaidSession)scene.Session;
        public static Level.ChestSpawner FixtureChests(this RunDirector scene) => (Level.ChestSpawner)scene.Chests;
        public static Inventory FixtureBag(this PlayerRig actor) => (Inventory)actor.Inventory;
        public static Inventory FixtureBag(this RunDirector scene) => (Inventory)scene.Inventory;
        public static Equipment FixtureEquipment(this PlayerRig actor) => (Equipment)actor.Equipment;
        public static SkillCaster FixtureSkills(this PlayerRig actor) => (SkillCaster)actor.Skills;
    }
}
#endif
