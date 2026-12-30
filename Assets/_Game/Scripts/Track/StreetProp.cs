using UnityEngine;

namespace DeliveryDriver.Track
{
    /// <summary>
    /// Marks a roadside decoration (street light, tree, hydrant, bench, parked bike...). Pure scenery: no
    /// collider, never an obstacle. The marker makes TrackSegment's stretch treat the whole model as ONE item,
    /// so a street light's 20 m of wire stretches with the road and still meets the next pole.
    /// </summary>
    [DisallowMultipleComponent]
    public class StreetProp : MonoBehaviour { }
}
