namespace DeliveryDriver.Player
{
    /// <summary>What a Priority Mystery Parcel (?) can give you. PowerUpManager runs them.</summary>
    public enum PowerUpType
    {
        EspressoOverdrive,   // speed boost + invincible: obstacles shatter on contact
        BubbleWrapShield,    // absorbs one hazard hit, then pops
        PackageMagnet,       // pulls nearby packages in all 3 lanes to the driver
        ExpressDroneLift,    // hover above ground obstacles for a few seconds
        DoubleTipMultiplier, // 2x Tips on every delivery that lands
    }
}
