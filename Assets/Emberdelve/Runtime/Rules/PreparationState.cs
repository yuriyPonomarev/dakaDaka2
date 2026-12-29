namespace Emberdelve.Items
{
    public enum PreparationArea { Stash, Bag, Equipment }

    public sealed class PreparationState
    {
        public long Revision;
        public int Gold;
        public string ActiveRaid = "";
        public string Supplied = "";
        public ContainerSnapshot Stash;
        public LoadoutSnapshot Ready;
        public OfflineAmmunition Ammunition = new OfflineAmmunition();
        public PreparationState Clone() => new PreparationState { Revision = Revision, Gold = Gold,
            ActiveRaid = ActiveRaid, Supplied = Supplied, Stash = Stash.Clone(), Ready = Ready.Clone(), Ammunition = Ammunition.Clone() };
        public ContainerSnapshot Container(PreparationArea area) => area == PreparationArea.Stash ? Stash :
            area == PreparationArea.Bag ? Ready.bag : Ready.equipment;
    }
}
