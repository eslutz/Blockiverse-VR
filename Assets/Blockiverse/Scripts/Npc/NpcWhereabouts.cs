using Blockiverse.WorldGen;
using Blockiverse.Voxel;

namespace Blockiverse.Npc
{
    // Where residents can be found, from the clock alone. State-free, so the
    // field journal can answer it on a guest without the host's simulation (#63).
    public static class NpcWhereabouts
    {
        internal static bool GardenHours(float time) => time >= .44f && time < .61f;
        internal static bool RestHours(float time) => time >= .62f || time < WorldConstants.DayStartNormalizedTime;
        // The phase origin is 06:00. The inn has a late shift with a morning rest.
        public static bool SleepHours(NpcKind kind, float time) => kind switch
        {
            NpcKind.Kate => false,
            NpcKind.Mara => time is >= .02f and < .31f,
            NpcKind.Owen => time < .1f,
            NpcKind.Lamptender => time is >= .69f and < .96f,
            _ => RestHours(time)
        };
        // Allow time for the whole crossing. Begin the trip to the lodge
        // before dawn so Kate can meet Nell on the morning rounds.
        // The clock decides the road warden's alternate days, so the journal can
        // predict them from the world tick without the host's NPC day counter.
        internal static bool HarbourPatrol(bool harbour, long tick, WorldCalendar calendar) =>
            harbour && (tick / SimulationTime.DayTicks(calendar) & 1) == 1;

        // The town each resident works in and is known by. Some sleep elsewhere:
        // Iri rooms in Glassway. Small worlds have no harbour town.
        public static string HomeTown(NpcKind kind, bool harbour) => kind switch
        {
            NpcKind.Nell or NpcKind.Kate or NpcKind.Lamptender => WorldSites.Shelter,
            NpcKind.Della or NpcKind.Caretaker or NpcKind.Baker => WorldSites.Village,
            NpcKind.Tess or NpcKind.Ben or NpcKind.Pondkeeper => harbour ? WorldSites.Reedwater :
                kind == NpcKind.Ben ? WorldSites.Market : WorldSites.Village,
            NpcKind.Iri or NpcKind.Mason or NpcKind.Salvager or NpcKind.Archivist => WorldSites.Kiln,
            _ => WorldSites.Market
        };

        internal static int PatrolStop(float time) => time switch
        {
            < .12f => 0, < .23f => 1, < .40f => 2, < .52f => 1,
            < .65f => 0, < .76f => 1, < .87f => 2, < .95f => 1, _ => 0
        };

        // Beyond the replicated area the field journal can suggest a destination
        // without needing actor positions from the other side of the world.
        public static string DailySite(NpcKind kind, float time, bool harbour = false, long tick = 0,
            WorldCalendar calendar = WorldCalendar.Dawn) => kind switch
        {
            NpcKind.Nell => WorldSites.Shelter,
            NpcKind.Della => WorldSites.Village,
            NpcKind.Mara => WorldSites.Inn,
            NpcKind.Owen => time >= .1f && time < .21f ? WorldSites.Market : WorldSites.Inn,
            NpcKind.Ben => time < .31f || harbour && RestHours(time) ? WorldSites.Landing : WorldSites.Dock,
            NpcKind.Tess => WorldSites.Landing,
            NpcKind.Clara when GardenHours(time) => WorldSites.Village,
            NpcKind.Iri when !RestHours(time) => WorldSites.Kiln,
            NpcKind.Kate => PatrolStop(time) switch
            {
                0 => WorldSites.Shelter, 1 => HarbourPatrol(harbour, tick, calendar) ? WorldSites.Reedwater : WorldSites.Village,
                _ => WorldSites.Market
            },
            _ => WorldSites.Market
        };
    }
}
