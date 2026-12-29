namespace Emberdelve.Interaction
{
    public interface ISceneLight { bool IsLit { get; } }
    public interface ISceneDoor { bool IsSecret { get; } }
    public interface ISceneCombatant { }
    public interface IRoomGeometry { float WallHeight { get; } }
}
