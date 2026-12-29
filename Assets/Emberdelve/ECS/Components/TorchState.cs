namespace Emberdelve.Components
{
    public static class TorchState
    {
        public const string WeaponId = "pitch_torch";
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public interface ITorchBearer
    {
        bool IsDead { get; }
        bool IsExtracted { get; }
    }
#endif
}
