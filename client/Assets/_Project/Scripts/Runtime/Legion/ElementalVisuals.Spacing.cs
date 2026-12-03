using ElementalLegion.Shared.Net;
using WorldPoint = System.Numerics.Vector2;

namespace ElementalLegion.Client.Legion
{
    public sealed partial class ElementalVisuals
    {
        private readonly DisplayUnit[] displayUnits = new DisplayUnit[Protocol.MaxUnits];

        private struct DisplayUnit
        {
            internal NetworkUnit Unit;
            internal WorldPoint Position;
        }

        private int CollectDisplayUnits(SnapshotTimeline timeline, int owner, WorldPoint offset, double tick, byte selectedSquad)
        {
            int count = 0;
            for (int index = 0; index < timeline.Count; index++)
            {
                NetworkUnit unit = timeline.GetLatest(index);
                if (unit.Element >= profiles.Length || !timeline.TrySampleDisplay(unit, tick, owner, selectedSquad, offset, out WorldPoint position)) continue;
                displayUnits[count++] = new DisplayUnit { Unit = unit, Position = position };
            }
            return count;
        }
    }
}
