using System;
using System.Collections.Generic;

namespace AetherOS.Apps.Aetherling.Ui;

/// <summary>The client's shell roster: store ref to asset folder and display name. An earned form's name is
/// the creature's own, literal English like <c>ReactionDef</c> names, identical in every language. A form
/// named after an animal (the Reindeer) carries a string key instead, because that word has a translation.</summary>
internal static class ShellCatalog
{
    internal readonly record struct ShellDef(string Ref, string Folder, string Name, string NameKey = "")
    {
        /// <summary>The name to show: the translated one when the form has a key, the creature's own otherwise.</summary>
        public string Label(Func<string, string> localize) => NameKey.Length > 0 ? localize(NameKey) : Name;
    }

    /// <summary>Every drawn shell, in roster order.</summary>
    public static readonly IReadOnlyList<ShellDef> All =
    [
        new("shell-jellyv1", "jellyv1", "Bellow"),
        new("shell-pufferv1", "pufferv1", "Bloat"),
        new("shell-crabv1", "crabv1", "Pinch"),
        new("shell-serpentv1", "serpentv1", "Rattle"),
        new("shell-nautilusv1", "nautilusv1", "Curl"),
        new("shell-mothv1", "mothv1", "Flit"),
        new("shell-spintopv1", "spintopv1", "Whirl"),
        new("shell-lanternv1", "lanternv1", "Lumen"),
        new("shell-smoulderv1", "smoulderv1", "Smoulder"),
        new("shell-pennantv1", "pennantv1", "Furl"),
        new("shell-grumblev1", "grumblev1", "Grumble"),
        new("shell-mufflev1", "mufflev1", "Muffle"),
        new("shell-chimev1", "chimev1", "Chime"),
        new("shell-glintv1", "glintv1", "Glint"),
        new("shell-creasev1", "creasev1", "Crease"),
        new("shell-blazev1", "blazev1", "Blaze"),
        new("shell-jitterv1", "jitterv1", "Jitter"),
        new("shell-driftv1", "driftv1", "Drift"),
        new("shell-nuzzlev1", "nuzzlev1", "Nuzzle"),
        new("shell-rifflev1", "rifflev1", "Riffle"),
        new("shell-ochrev1", "ochrev1", "Ochre"),
        new("shell-liltv1", "liltv1", "Lilt"),
        new("shell-kindlev1", "kindlev1", "Kindle"),
        new("shell-fizzv1", "fizzv1", "Fizz"),
        new("shell-glistenv1", "glistenv1", "Glisten"),
        new("shell-reindeerv1", "reindeerv1", "Reindeer", "os.aetherling_shell_reindeer"),
    ];

    public static ShellDef? Find(string itemRef)
    {
        foreach (var def in All)
        {
            if (string.Equals(def.Ref, itemRef, StringComparison.OrdinalIgnoreCase))
            {
                return def;
            }
        }
        return null;
    }

    /// <summary>The element's first-milestone shell ref, a deliberate MIRROR of the server's
    /// <c>AetherlingCatalog.ShellRef</c> (the GameScoring precedent): the meters on the pet page
    /// read ownership against these, and a pick changed on one side alone draws wrong meters.</summary>
    public static string FirstFor(string elementKey) => elementKey switch
    {
        "fire" => "shell-lanternv1",
        "ice" => "shell-mufflev1",
        "wind" => "shell-mothv1",
        "earth" => "shell-serpentv1",
        "lightning" => "shell-pennantv1",
        "water" => "shell-jellyv1",
        _ => "",
    };

    /// <summary>And the second milestone's, mirroring <c>AetherlingCatalog.SecondShellRef</c>.</summary>
    public static string SecondFor(string elementKey) => elementKey switch
    {
        "fire" => "shell-smoulderv1",
        "ice" => "shell-chimev1",
        "wind" => "shell-spintopv1",
        "earth" => "shell-nautilusv1",
        "lightning" => "shell-grumblev1",
        "water" => "shell-pufferv1",
        _ => "",
    };

    /// <summary>And the third milestone's, mirroring <c>AetherlingCatalog.ThirdShellRef</c>.</summary>
    public static string ThirdFor(string elementKey) => elementKey switch
    {
        "fire" => "shell-blazev1",
        "ice" => "shell-driftv1",
        "wind" => "shell-creasev1",
        "earth" => "shell-glintv1",
        "lightning" => "shell-jitterv1",
        "water" => "shell-crabv1",
        _ => "",
    };

    /// <summary>And the fourth milestone's, the kit evolutions, mirroring <c>AetherlingCatalog.FourthShellRef</c>.</summary>
    public static string FourthFor(string elementKey) => elementKey switch
    {
        "fire" => "shell-kindlev1",
        "ice" => "shell-glistenv1",
        "wind" => "shell-liltv1",
        "earth" => "shell-ochrev1",
        "lightning" => "shell-fizzv1",
        "water" => "shell-rifflev1",
        _ => "",
    };

    /// <summary>The shared kit, earned on total feeds rather than one diet; mirrors
    /// <c>AetherlingCatalog.SharedFormRef</c>. It has no element.</summary>
    public const string SharedForm = "shell-nuzzlev1";

    /// <summary>The element a form attunes the creature to: the one whose diet earned it. Read off the
    /// milestone tables above rather than a separate one, exactly as the server reads its own. Empty
    /// for the trueform and for a form nothing grants, where the born element stands.</summary>
    public static string ElementOf(string itemRef)
    {
        foreach (var key in ElementKeys)
        {
            if (string.Equals(FirstFor(key), itemRef, StringComparison.OrdinalIgnoreCase)
                || string.Equals(SecondFor(key), itemRef, StringComparison.OrdinalIgnoreCase)
                || string.Equals(ThirdFor(key), itemRef, StringComparison.OrdinalIgnoreCase)
                || string.Equals(FourthFor(key), itemRef, StringComparison.OrdinalIgnoreCase))
            {
                return key;
            }
        }
        return string.Empty;
    }

    private static readonly string[] ElementKeys = ["fire", "ice", "wind", "earth", "lightning", "water"];
}
