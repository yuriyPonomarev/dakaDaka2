#if UNITY_EDITOR || DEVELOPMENT_BUILD
namespace Emberdelve.Rules
{
    public static class TrainingTeams
    {
        public const int Solo = 0;
        public const int Monsters = 1;
        public const int PartyLimit = 3;
        public static int Party(int partyId) => partyId <= 0 ? Solo : partyId + 1;
    }
}
#endif
