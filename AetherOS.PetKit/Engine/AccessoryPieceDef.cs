using System;
using System.Numerics;
using System.Text.Json.Serialization;

namespace AetherOS.PetKit.Engine;

/// <summary>A textured attachment from an accessory's atlas: crop and pin in pixels, size and offset
/// in 256-space. A pair of ears can therefore ride two independently animated pins without two assets.</summary>
public sealed class AccessoryPieceDef
{
    [JsonPropertyName("region")]
    public int[] Region { get; set; } = [];

    [JsonPropertyName("origin")]
    public float[] Origin { get; set; } = [0f, 0f];

    [JsonPropertyName("width")]
    public float Width { get; set; }

    [JsonPropertyName("height")]
    public float Height { get; set; }

    [JsonPropertyName("anchor")]
    public string Anchor { get; set; } = string.Empty;

    [JsonPropertyName("offset")]
    public float[] Offset { get; set; } = [0f, 0f];

    [JsonPropertyName("rotation")]
    public float Rotation { get; set; }

    [JsonPropertyName("motion")]
    public string Motion { get; set; } = "none";

    [JsonPropertyName("response")]
    public float Response { get; set; } = 0.35f;

    [JsonPropertyName("behind")]
    public bool? Behind { get; set; }

    [JsonIgnore]
    public Vector2 OffsetPoint => Offset is { Length: >= 2 }
        ? new Vector2(Offset[0], Offset[1]) : Vector2.Zero;

    [JsonIgnore]
    public Vector2 LogicalOrigin => Region is { Length: >= 4 } && Region[2] > 0 && Region[3] > 0
        && Origin is { Length: >= 2 }
        ? new Vector2(Origin[0] * Width / Region[2], Origin[1] * Height / Region[3])
        : Vector2.Zero;

    public bool IsValid(int[] atlasSize) => atlasSize is { Length: >= 2 }
        && atlasSize[0] > 0 && atlasSize[1] > 0
        && Region is { Length: >= 4 } && Region[0] >= 0 && Region[1] >= 0
        && Region[2] > 0 && Region[3] > 0
        && (long)Region[0] + Region[2] <= atlasSize[0]
        && (long)Region[1] + Region[3] <= atlasSize[1]
        && Width > 0f && Height > 0f && float.IsFinite(Width) && float.IsFinite(Height)
        && float.IsFinite(Rotation) && float.IsFinite(Response)
        && float.IsFinite(LogicalOrigin.X) && float.IsFinite(LogicalOrigin.Y)
        && float.IsFinite(OffsetPoint.X) && float.IsFinite(OffsetPoint.Y)
        && !string.IsNullOrEmpty(Anchor)
        && (Motion is "none" or "ear" or "tail")
        && (Motion != "ear" || Anchor is "earL" or "earR")
        && (Motion != "tail" || Anchor == "tail");

    public bool DrawsBehind(AccessoryDef accessory, AtlasManifest manifest) =>
        !(Motion == "ear" && manifest.EarsFront)
        && (manifest.BehindFor(accessory.Slot, accessory.Name) ?? Behind ?? accessory.Behind);
}
