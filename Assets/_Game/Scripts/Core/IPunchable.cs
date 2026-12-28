namespace DeliveryDriver.Core
{
    /// <summary>
    /// Anything the player's Punch Through can smash. (Godot: like checking has_method("punch"),
    /// but type-safe: an interface the player looks for on colliders it overlaps.)
    /// </summary>
    public interface IPunchable
    {
        bool CanBePunched { get; }
        void Punch(UnityEngine.Vector3 hitDirection);
    }
}
