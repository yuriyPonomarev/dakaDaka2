namespace Emberdelve.Components
{
    /// <summary>Scene actors expose only the life state used when settling their clothing.</summary>
    public interface IClothOwner
    {
        bool IsDead { get; }
    }
}
