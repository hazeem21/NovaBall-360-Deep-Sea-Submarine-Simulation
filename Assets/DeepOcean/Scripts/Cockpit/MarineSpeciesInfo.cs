using System.Collections.Generic;

/// <summary>
/// Short field-guide entries for the Marine Scanner: scientific name, typical depth and one research note per
/// species in The Meg. Add a line here when you add a species (the key is the species' name in the scene).
/// </summary>
public static class MarineSpeciesInfo
{
    public struct Entry
    {
        public string scientific, habitat, note;
        public bool extinctOrMythic;
        public Entry(string scientific, string habitat, string note, bool extinctOrMythic = false)
        { this.scientific = scientific; this.habitat = habitat; this.note = note; this.extinctOrMythic = extinctOrMythic; }
    }

    static readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>(System.StringComparer.OrdinalIgnoreCase)
    {
        { "Angler Fish", new Entry("Melanocetus johnsonii", "1,000–4,000 m", "Lures prey with a bioluminescent esca.") },
        { "Atlantic Blue Marlin", new Entry("Makaira nigricans", "0–200 m", "Fast pelagic predator, up to 5 m.") },
        { "Atlantic Bonito", new Entry("Sarda sarda", "0–200 m", "Schooling tuna relative.") },
        { "Atlantic Sailfish", new Entry("Istiophorus albicans", "0–200 m", "Raises its sail to herd bait fish.") },
        { "Blue Shark", new Entry("Prionace glauca", "0–350 m", "Wide-ranging open-ocean shark.") },
        { "Cod", new Entry("Gadus morhua", "0–600 m", "Demersal schooling fish.") },
        { "Common Bottlenose Dolphin", new Entry("Tursiops truncatus", "0–300 m", "Echolocating marine mammal.") },
        { "Common Cuttlefish", new Entry("Sepia officinalis", "0–200 m", "Changes colour and texture to hide.") },
        { "Common Dentex", new Entry("Dentex dentex", "0–200 m", "Rocky-reef predator.") },
        { "Common Dolphin", new Entry("Delphinus delphis", "0–200 m", "Travels in large fast pods.") },
        { "Common Octopus", new Entry("Octopus vulgaris", "0–200 m", "Highly intelligent cephalopod.") },
        { "Damselfish", new Entry("Chromis chromis", "0–40 m", "Small reef schooling fish.") },
        { "Dungon", new Entry("Dugong dugon", "0–40 m", "Seagrass-grazing marine mammal.") },
        { "European Anchovy", new Entry("Engraulis encrasicolus", "0–400 m", "Forms dense bait balls.") },
        { "European Hake", new Entry("Merluccius merluccius", "70–1,000 m", "Hunts at night in mid-water.") },
        { "European Pilchard", new Entry("Sardina pilchardus", "0–100 m", "Filter-feeding schooling fish.") },
        { "European Squid", new Entry("Loligo vulgaris", "0–500 m", "Jet-propelled cephalopod.") },
        { "Fin Whale", new Entry("Balaenoptera physalus", "0–500 m", "Second-largest animal on Earth.") },
        { "Giant Manta", new Entry("Mobula birostris", "0–1,000 m", "Filter feeder, wingspan up to 7 m.") },
        { "Great White Shark", new Entry("Carcharodon carcharias", "0–1,200 m", "Apex predator, senses electric fields.") },
        { "Green Crab", new Entry("Carcinus maenas", "seabed 0–60 m", "Bottom-dwelling crustacean.") },
        { "Grouper", new Entry("Epinephelus marginatus", "0–300 m", "Ambush predator of rocky reefs.") },
        { "Hawksbill Sea Turtle", new Entry("Eretmochelys imbricata", "0–100 m", "Critically endangered reef turtle.") },
        { "Jellyfish", new Entry("Scyphozoa", "0–1,000 m", "Drifting cnidarian; stinging tentacles.") },
        { "Kraken", new Entry("Unclassified cephalopod", "unknown", "Legendary giant — no confirmed record.", true) },
        { "Little Tunny", new Entry("Euthynnus alletteratus", "0–150 m", "Fast coastal tuna.") },
        { "Loggerhead Sea Turtle", new Entry("Caretta caretta", "0–200 m", "Crushes shellfish with a powerful jaw.") },
        { "Mahi Mahi", new Entry("Coryphaena hippurus", "0–85 m", "Fast-growing surface predator.") },
        { "Manta Ray", new Entry("Mobula alfredi", "0–700 m", "Filter-feeding ray; visits cleaning stations.") },
        { "Mediterranean Parrotfish", new Entry("Sparisoma cretense", "0–50 m", "Grazes algae from rock.") },
        { "Megalodon", new Entry("Otodus megalodon", "thought extinct", "PREHISTORIC APEX PREDATOR — keep your distance.", true) },
        { "Monk Seal", new Entry("Monachus monachus", "0–80 m", "One of the rarest seals.") },
        { "Mosasaurus", new Entry("Mosasaurus hoffmannii", "extinct (Cretaceous)", "Marine reptile, up to 17 m.", true) },
        { "Myctophids", new Entry("Myctophidae (lanternfish)", "200–1,000 m", "Migrates to the surface every night.") },
        { "Ocean Sunfish", new Entry("Mola mola", "0–600 m", "Heaviest bony fish.") },
        { "Orca", new Entry("Orcinus orca", "0–300 m", "Pack-hunting apex predator.") },
        { "Pacific Viperfish", new Entry("Chauliodus macouni", "200–4,000 m", "Fang-toothed deep-sea predator.") },
        { "Pliosaurus", new Entry("Pliosaurus kevani", "extinct (Jurassic)", "Short-necked marine reptile.", true) },
        { "Red Mullet", new Entry("Mullus barbatus", "0–300 m", "Feels for food with chin barbels.") },
        { "Sea Bass", new Entry("Dicentrarchus labrax", "0–100 m", "Coastal predator.") },
        { "Shortfin Mako", new Entry("Isurus oxyrinchus", "0–500 m", "Fastest shark, bursts over 18 m/s.") },
        { "Striped Dolphin", new Entry("Stenella coeruleoalba", "0–200 m", "Acrobatic open-ocean dolphin.") },
        { "Swordfish", new Entry("Xiphias gladius", "0–1,000 m", "Heats its eyes to hunt in cold depths.") },
        { "Thresher Shark", new Entry("Alopias vulpinus", "0–550 m", "Stuns prey with its long tail.") },
        { "Whale Shark", new Entry("Rhincodon typus", "0–1,900 m", "Largest fish; filter feeder.") },
    };

    public static bool TryGet(string species, out Entry e) => entries.TryGetValue(species, out e);
}
