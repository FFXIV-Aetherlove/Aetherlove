using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AetherOS.PetKit.Engine;

namespace AetherOS.PetKit.Rendering;

/// <summary>The wearable catalogue: accessory defs, palettes and the map from store ItemRefs to
/// them. The store's ref is the one canonical key everywhere (the look, the grants, the shelf);
/// the defs carry display names, so this is where the two vocabularies meet. A def without a ref
/// mapping never surfaces, which is what keeps a stray asset from becoming an unownable item.</summary>
public sealed class PetCatalogue
{
    private readonly Dictionary<string, AccessoryDef> _byRef = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _refByName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Palette> _paletteByRef = new(StringComparer.OrdinalIgnoreCase);

    private PetCatalogue(string root)
    {
        AccessoryDirectory = Path.Combine(root, CoreAssets.AccessoryFolder);
        foreach (var def in AccessoryDef.LoadAll(AccessoryDirectory))
        {
            var itemRef = RefFor(def);
            if (itemRef.Length == 0 || _byRef.ContainsKey(itemRef))
            {
                continue;
            }
            _byRef[itemRef] = def;
            _refByName[def.Name] = itemRef;
        }

        Palettes = PaletteCollection.Load(Path.Combine(root, CoreAssets.PaletteFile)).Palettes;
        foreach (var palette in Palettes)
        {
            _paletteByRef[Slugify(palette.Name)] = palette;
        }
    }

    public string AccessoryDirectory { get; }

    public IReadOnlyList<Palette> Palettes { get; }

    public IReadOnlyCollection<AccessoryDef> Accessories => _byRef.Values;

    public AccessoryDef? Accessory(string itemRef) =>
        _byRef.TryGetValue(itemRef, out var def) ? def : null;

    public string? RefOf(AccessoryDef def) =>
        _refByName.TryGetValue(def.Name, out var itemRef) ? itemRef : null;

    /// <summary>The palette a store ref names; unknown refs fall back to the free base.</summary>
    public Palette PaletteByRef(string itemRef)
    {
        if (itemRef.Length > 0 && _paletteByRef.TryGetValue(itemRef, out var palette))
        {
            return palette;
        }
        return Palettes.FirstOrDefault(p => p.Name == "Dawn") ?? Palettes[0];
    }

    public string AccessoryImagePath(AccessoryDef def) =>
        Path.GetFullPath(Path.Combine(AccessoryDirectory, def.File));

    /// <summary>A code-drawn part's row thumbnail: <c>acc/thumbs/&lt;ref&gt;.png</c>, rendered by the vault's
    /// store_render tool. Every other item's thumbnail is its own sprite, and a part has none.</summary>
    public string AccessoryThumbPath(AccessoryDef def) =>
        RefOf(def) is { Length: > 0 } itemRef
            ? Path.GetFullPath(Path.Combine(AccessoryDirectory, "thumbs", itemRef + ".png"))
            : string.Empty;

    /// <summary>The far half of a wrap item, on the same terms: empty when there is none.</summary>
    public string AccessoryBackPath(AccessoryDef def) =>
        def.Back.Length == 0 ? string.Empty : Path.GetFullPath(Path.Combine(AccessoryDirectory, def.Back));

    public static PetCatalogue? Load()
    {
        var root = CoreAssets.ResolveRoot();
        if (root is null)
        {
            return null;
        }
        try
        {
            return new PetCatalogue(root);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>A palette or worn accessory's store ref is its slugified name, unless
    /// <see cref="WornRefs"/> names it; the arms carry job-coded refs the seed invented, resolved
    /// through <see cref="ArmsRefs"/>.</summary>
    private static string RefFor(AccessoryDef def)
    {
        if (def.Slot == AccessoryDef.ArmsSlot)
        {
            return ArmsRefs.TryGetValue(def.Name, out var armRef) ? armRef : "";
        }
        return WornRefs.TryGetValue(def.Name, out var wornRef) ? wornRef : Slugify(def.Name);
    }

    private static string Slugify(string name)
    {
        var chars = new List<char>(name.Length);
        foreach (var c in name.ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                chars.Add(c);
            }
            else if (c is ' ' or '-')
            {
                if (chars.Count > 0 && chars[^1] != '-')
                {
                    chars.Add('-');
                }
            }
        }
        while (chars.Count > 0 && chars[^1] == '-')
        {
            chars.RemoveAt(chars.Count - 1);
        }
        return new string(chars.ToArray());
    }

    /// <summary>Worn def name to store ref, for the Christmas items whose refs are Yumi Mobile's
    /// (<c>xmas-*</c>) and so cannot be their names' slugs. The defs carry the store's English
    /// names because the wardrobe shows a def's name.</summary>
    private static readonly Dictionary<string, string> WornRefs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Crown x red bow"] = "xmas-holly-wreath-crown-a",
        ["Crown x gold bells"] = "xmas-holly-wreath-crown-c",
        ["Light crown x warm white"] = "xmas-light-crown-b",
        ["Light crown x red and green"] = "xmas-light-crown-c",
        ["Antlers x soft"] = "xmas-reindeer-antlers-headband-a",
        ["Antlers x holly"] = "xmas-reindeer-antlers-headband-c",
        ["Pompoms x 3"] = "xmas-snowball-pompom-headband-b",
        ["Pompoms x posts"] = "xmas-snowball-pompom-headband-c",
        ["Mistletoe band"] = "xmas-mistletoe-headband-a",
        ["Bauble band"] = "xmas-bauble-headband-a",
        ["Tree star"] = "xmas-tree-topper-star-a",
        ["Santa hat"] = "xmas-santa-hat-c",
        ["Elf hat x green"] = "xmas-elf-hat-a",
        ["Elf hat x spiral"] = "xmas-elf-hat-c",
        ["Winter hat x trees"] = "xmas-cosy-winter-hat-a",
        ["Winter hat x snowflakes"] = "xmas-cosy-winter-hat-b",
        ["Winter hat x red knit"] = "xmas-cosy-winter-hat-c",
        ["Reindeer nose"] = "xmas-red-reindeer-nose-a",
        ["Bauble nose x green"] = "xmas-bauble-nose-b",
        ["Bauble nose x gold"] = "xmas-bauble-nose-c",
        ["Carrot nose"] = "xmas-carrot-nose-a",
        ["Tree nose"] = "xmas-christmas-tree-nose-a",
        ["Grumpy brows"] = "xmas-grumpy-green-eyebrows-c",
        ["Elf ears"] = "xmas-elf-ears-b",
        ["Reindeer ears x plain"] = "xmas-reindeer-ears-antlers-a",
        ["Reindeer ears x bells"] = "xmas-reindeer-ears-antlers-b",
        ["Reindeer ears x holly"] = "xmas-reindeer-ears-antlers-c",
        ["Reindeer tail"] = "xmas-reindeer-tail-c",
    };

    /// <summary>Arms def name to store ref, the client twin of the server's seed table. The two
    /// must agree ref for ref or an owned weapon renders as nothing.</summary>
    private static readonly Dictionary<string, string> ArmsRefs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Snowball"] = "xmas-snowball-a",
        ["Mitten x red"] = "xmas-cosy-mitten-a",
        ["Mitten x green"] = "xmas-cosy-mitten-b",
        ["Mitten x stripes"] = "xmas-cosy-mitten-c",
        ["Present"] = "xmas-christmas-present-c",
        ["Cocoa x red"] = "xmas-hot-chocolate-a",
        ["Cocoa x green"] = "xmas-hot-chocolate-b",
        ["Cocoa x cream"] = "xmas-hot-chocolate-c",
        ["Snow globe x tree"] = "xmas-snow-globe-a",
        ["Snow globe x snowman"] = "xmas-snow-globe-b",
        ["Snow globe x cottage"] = "xmas-snow-globe-c",
        ["Mistletoe"] = "xmas-mistletoe-sprig-b",
        ["Bauble x red"] = "xmas-christmas-bauble-a",
        ["Bauble x stripes"] = "xmas-christmas-bauble-b",
        ["Bauble x snowflake"] = "xmas-christmas-bauble-c",
        ["Pactmaker Shield"] = "arm-pactmaker-shield",
        ["Calling Horn"] = "arm-calling-horn",
        ["Kornago Gourd"] = "arm-kornago-gourd",
        ["Paladin's Sword"] = "arm-pld-sword",
        ["Paladin's Shield"] = "arm-pld-shield",
        ["Warrior's Axe"] = "arm-war",
        ["Dark Knight's Greatsword"] = "arm-drk",
        ["Gunbreaker's Gunblade"] = "arm-gnb",
        ["White Mage's Staff"] = "arm-whm",
        ["Scholar's Codex"] = "arm-sch",
        ["Astrologian's Star Globe"] = "arm-ast",
        ["Sage's Nouliths"] = "arm-sge",
        ["Monk's Fist Weapon"] = "arm-mnk-fist",
        ["Monk's Off-hand Fist"] = "arm-mnk-offfist",
        ["Dragoon's Lance"] = "arm-drg",
        ["Ninja's Dagger"] = "arm-nin-dagger",
        ["Ninja's Off-hand Dagger"] = "arm-nin-offdagger",
        ["Samurai's Katana"] = "arm-sam",
        ["Reaper's Scythe"] = "arm-rpr",
        ["Viper's Twinblade"] = "arm-vpr-blade",
        ["Viper's Off-hand Twinblade"] = "arm-vpr-offblade",
        ["Bard's Bow"] = "arm-brd",
        ["Machinist's Firearm"] = "arm-mch",
        ["Dancer's Chakram"] = "arm-dnc-chakram",
        ["Dancer's Off-hand Chakram"] = "arm-dnc-offchakram",
        ["Black Mage's Rod"] = "arm-blm",
        ["Summoner's Grimoire"] = "arm-smn",
        ["Red Mage's Rapier"] = "arm-rdm-rapier",
        ["Red Mage's Focus"] = "arm-rdm-focus",
        ["Pictomancer's Brush"] = "arm-pct-brush",
        ["Pictomancer's Palette"] = "arm-pct-palette",
        ["Blue Mage's Cane"] = "arm-blu",
        ["Miner's Pickaxe"] = "arm-min",
        ["Botanist's Hatchet"] = "arm-btn-hatchet",
        ["Botanist's Scythe"] = "arm-btn-scythe",
        ["Botanist's Grass Scythe"] = "arm-btn-scythe",
        ["Fisher's Fishing Rod"] = "arm-fsh",
        ["Carpenter's Saw"] = "arm-crp",
        ["Blacksmith's Cross-pein Hammer"] = "arm-bsm",
        ["Armorer's Raising Hammer"] = "arm-arm",
        ["Goldsmith's Mallet"] = "arm-gsm",
        ["Leatherworker's Round Knife"] = "arm-ltw",
        ["Weaver's Needle"] = "arm-wvr",
        ["Alchemist's Alembic"] = "arm-alc",
        ["Culinarian's Frypan"] = "arm-cul",
        ["Watermelon Wedge"] = "arm-melon",
        ["Evercold Shaved Ice"] = "arm-shavedice",
        ["Driftwood Boomerang"] = "arm-boomerang",
        ["Seabreeze Kite"] = "arm-kite",
        ["Palmshade Cooler"] = "arm-cooler",
        ["Tidesand Pail"] = "arm-pail",
        ["Relay Baton"] = "arm-baton",
        ["Runner's Bidon"] = "arm-bidon",
        ["Pacer's Stopwatch"] = "arm-stopwatch",
        ["Trophy Cup"] = "arm-trophy",
        ["Winner's Medal"] = "arm-handmedal",
        ["Wayfinder Compass"] = "arm-compass",
        ["Voxel Sword"] = "arm-pixelsword",
        ["Voxel Torch"] = "arm-pixeltorch",
        ["Swirl Lollipop"] = "arm-lollipop",
        ["Nutkin's Acorn"] = "arm-acorn",
        ["Mulled Cider"] = "arm-cidermug",
        ["Aether Crystal"] = "arm-crystal",
        ["Deploy Fuel"] = "arm-coffee",
        ["Debug Duck"] = "arm-rubberduck",
        ["Spectator Popcorn"] = "arm-popcorn",
        ["Rubber Chicken"] = "arm-rubberchicken",
        ["Doot Horn"] = "arm-doothorn",
        ["World's Tiniest Violin"] = "arm-tinyviolin",
        ["Pro Gamepad"] = "arm-gamepad",
        ["Hyper Fuel Can"] = "arm-energydrink",
        ["Glowmouse"] = "arm-rgbmouse",
        ["Pocket Console"] = "arm-handheld",
        ["Heart Balloon"] = "arm-heartballoon",
        ["Love-Text Phone"] = "arm-lovephone",
        ["Single Rose"] = "arm-rose",
    };

    /// <summary>Job abbreviation to the arm refs it carries, the client twin of the server's
    /// JobArms (used by arms-follow-job to pick what to equip from what is owned).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> JobArms =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["pld"] = ["arm-pld-sword", "arm-pld-shield"],
            ["war"] = ["arm-war"],
            ["drk"] = ["arm-drk"],
            ["gnb"] = ["arm-gnb"],
            ["whm"] = ["arm-whm"],
            ["sch"] = ["arm-sch"],
            ["ast"] = ["arm-ast"],
            ["sge"] = ["arm-sge"],
            ["mnk"] = ["arm-mnk-fist", "arm-mnk-offfist"],
            ["drg"] = ["arm-drg"],
            ["nin"] = ["arm-nin-dagger", "arm-nin-offdagger"],
            ["sam"] = ["arm-sam"],
            ["rpr"] = ["arm-rpr"],
            ["vpr"] = ["arm-vpr-blade", "arm-vpr-offblade"],
            ["brd"] = ["arm-brd"],
            ["mch"] = ["arm-mch"],
            ["dnc"] = ["arm-dnc-chakram", "arm-dnc-offchakram"],
            ["blm"] = ["arm-blm"],
            ["smn"] = ["arm-smn"],
            ["rdm"] = ["arm-rdm-rapier", "arm-rdm-focus"],
            ["pct"] = ["arm-pct-brush", "arm-pct-palette"],
            ["blu"] = ["arm-blu"],
            ["min"] = ["arm-min"],
            ["btn"] = ["arm-btn-hatchet"],
            ["fsh"] = ["arm-fsh"],
            ["crp"] = ["arm-crp"],
            ["bsm"] = ["arm-bsm"],
            ["arm"] = ["arm-arm"],
            ["gsm"] = ["arm-gsm"],
            ["ltw"] = ["arm-ltw"],
            ["wvr"] = ["arm-wvr"],
            ["alc"] = ["arm-alc"],
            ["cul"] = ["arm-cul"],
        };
}
