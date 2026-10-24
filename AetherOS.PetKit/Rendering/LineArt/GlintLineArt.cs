namespace AetherOS.PetKit.Rendering.LineArt;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

using Dalamud.Bindings.ImGui;

using static AetherOS.PetKit.Rendering.LineArt.LineShell;

/// <summary>
/// The Glint, drawn: Earth's geode. A squat pitted stone with a V bite broken out of its upper
/// right, four crystals in the hollow behind the bite, and the face on a smooth cut plate that
/// never moves. The two rind halves hinge at the base on <see cref="Ch.Retreat"/> and close on the
/// bite; the crystals' light is <see cref="Ch.Glow"/>. Geometry is the approved concept's own
/// paths in its 512 space (ground at y 440), mapped into the cell by <see cref="Cv"/>.
/// </summary>
public static class GlintLineArt
{
    public const float Cell = 384f;

    public const float CX = 192f;

    private const float Ground = 309f;

    private const float S = 0.78f;

    public static float InkWidth { get; set; } = 10.5f;

    private const float LeftSpan = 1.8f;

    private const float RightSpan = 2.6f;

    private const float MaxRetreat = 2.2f;

    private const float TiltPerShake = 0.42f;

    private const float HollowV = 0.50f;

    private const float CrystalDark = 0.86f;

    private const float EyeDx = 34f;

    private const float EyeY = 232f;

    private const float MouthY = 281f;

    private const float FaceLift = 42f;

    private const float BlushDx = 68f;

    private const float BlushY = 261f;

    private static readonly EyeRig Rig = new(
        Dx: EyeDx, Y: EyeY, Rx: 32f, Ry: 39f,
        PupilRx: 21.5f, PupilRy: 28.5f, RingW: 10f, PupilOut: 4f,
        BigDx: 9.5f, BigDy: 16f, BigR: 8.2f,
        SmallDx: 8f, SmallDy: 13f, SmallR: 4f,
        ShutBow: 20f, LashW: 11f);

    public static readonly Material Stuff = new(Springiness: 0.06f, TrimLag: 0.30f);

    private static readonly Vector2 LeftHinge = Cv(256f, 438f);

    private static readonly Vector2 RightHinge = Cv(300f, 438f);

    private static readonly Vector2 NubL = Cv(140f, 400f);

    private static readonly Vector2 NubR = Cv(372f, 400f);

    private const float NubR0 = 19f * S;

    private const float NubRing = 26f * S;

    private const string LeftInner =
        " L 313 211 L 298 203 L 284 204 L 266 208 L 250 213 L 232 221 L 214 230 L 200 238 L 192 248 L 188 260 L 186 276 L 200 300 L 300 300 Z";

    private const string LeftEdge =
        "M 300 438 L 214 438 C 202 438 189 435 178 430 C 168 426 158 419 151 411 C 143 403 138 392 134 382 C 130 371 127 358 126 346"
        + " C 124 333 124 319 125 306 C 125 293 126 280 129 268 C 131 256 135 243 140 232 C 146 220 153 208 162 198"
        + " C 171 188 182 180 194 174 C 206 168 219 163 232 160 C 245 157 259 155 272 155 C 284 155 296 156 308 159 C 317 161 326 164 334 170";

    private static readonly Vector2[] LeftOutline = Poly(LeftEdge);

    private static readonly Vector2[] LeftShadow = Poly(LeftEdge + LeftInner);

    private static readonly Vector2[] LeftLit = Poly(
        "M 293 426 L 211 426 C 199 426 187 423 177 418 C 167 414 158 408 151 400 C 143 392 138 382 134 372 C 130 361 128 350 127 338"
        + " C 125 325 125 312 126 300 C 126 288 127 275 130 263 C 132 252 135 240 140 229 C 146 217 152 206 161 197"
        + " C 170 187 181 180 192 174 C 203 168 216 163 228 160 C 241 157 253 156 266 156 C 278 155 289 157 301 159 C 309 161 318 164 325 170 L 334 170"
        + LeftInner);

    private static readonly Vector2[] LeftLip = Poly(
        "M 328 167 L 311 204 L 299 198 L 283 200 L 265 204 L 249 209 L 230 218 L 212 227 L 198 235 L 189 247 L 186 259 L 184 276"
        + " L 188 276 L 190 261 L 195 249 L 202 241 L 216 233 L 234 224 L 251 217 L 267 212 L 285 208 L 297 208 L 315 218 L 340 173 Z");

    private static readonly Vector2[] LeftCatch = Poly("M 138 300 Q 136 230 178 184");

    private const string RightEdge =
        "M 370 206 C 374 214 378 222 381 230 C 385 242 387 254 388 266 C 390 279 390 293 390 306 C 390 319 389 333 386 346"
        + " C 383 358 380 371 374 382 C 369 393 362 403 354 411 C 347 419 338 425 328 430 C 319 434 308 438 298 438 L 288 438";

    private const string RightInner =
        " L 288 330 L 340 300 L 362 272 L 356 259 L 350 249 L 340 237 L 336 222 L 370 206 Z";

    private static readonly Vector2[] RightOutline = Poly(RightEdge);

    private static readonly Vector2[] RightShadow = Poly(RightEdge + RightInner);

    private static readonly Vector2[] RightLit = Poly(
        "M 360 204 C 363 212 368 219 370 227 C 374 238 376 250 377 262 C 379 274 379 287 379 300 C 379 313 378 325 375 338"
        + " C 373 350 369 361 364 372 C 359 382 352 392 345 400 C 337 407 329 414 320 418 C 311 422 301 426 291 426 L 282 426"
        + " L 288 330 L 340 300 L 362 272 L 356 259 L 350 249 L 340 237 L 336 222 Z");

    private static readonly Vector2[] RightLip = Poly(
        "M 367 200 L 330 219 L 336 239 L 347 251 L 353 260 L 358 271 L 362 269 L 359 258 L 353 247 L 344 235 L 342 225 L 373 212 Z");

    /// <summary>The hollow behind the crystals. Its first two points are the bite floor's ends,
    /// which ride the two halves; the rest sit under the rind and the plate.</summary>
    private static readonly Vector2[] Hollow = Poly(
        "M 313 211 L 336 222 L 360 226 L 372 290 L 178 294 L 176 262 L 182 244 L 196 230 L 220 216 L 250 202 L 280 194 L 300 194 Z");

    private static readonly Vector2[] Plate = Poly(
        "M 186 272 L 222 272 L 256 271 L 300 269 L 334 266 L 358 266 L 368 304 L 370 340 L 350 382 L 318 405 L 256 414 L 192 406 L 158 384 L 142 340 L 146 304 Z");

    private static readonly Vector2[] PlateTop = Poly("M 186 272 L 222 272 L 256 271 L 300 269 L 334 266 L 358 266");

    private static readonly Vector2[] PlateSheen = Poly("M 186 278 L 222 278 L 256 276 L 300 274 L 334 272 L 350 270");

    /// <summary>Four prisms, each a lit half, a shaded half and its outline. Never five: points
    /// this close to a face read as teeth.</summary>
    private static readonly (Vector2[] Lit, Vector2[] Dark, Vector2[] Edge)[] Crystals =
    [
        (Poly("M 277 286 L 302 228 L 328 209 L 292 292 Z"), Poly("M 292 292 L 328 209 L 332 241 L 307 298 Z"), Poly("M 277 286 L 302 228 L 328 209 L 332 241 L 307 298 Z")),
        (Poly("M 253 294 L 247 242 L 257 219 L 266 292 Z"), Poly("M 266 292 L 257 219 L 273 239 L 279 290 Z"), Poly("M 253 294 L 247 242 L 257 219 L 273 239 L 279 290 Z")),
        (Poly("M 316 278 L 333 264 L 353 260 L 322 286 Z"), Poly("M 322 286 L 353 260 L 346 279 L 328 294 Z"), Poly("M 316 278 L 333 264 L 353 260 L 346 279 L 328 294 Z")),
        (Poly("M 215 297 L 203 265 L 206 245 L 224 294 Z"), Poly("M 224 294 L 206 245 L 221 258 L 233 291 Z"), Poly("M 215 297 L 203 265 L 206 245 L 221 258 L 233 291 Z")),
    ];

    private static readonly (Vector2 At, float R)[] LeftPores =
    [
        (Cv(170f, 230f), 4f * S),
        (Cv(208f, 184f), 3.5f * S),
        (Cv(160f, 268f), 3.5f * S),
        (Cv(242f, 170f), 3.5f * S),
        (Cv(290f, 172f), 4f * S),
    ];

    private static readonly (Vector2 At, float R)[] RightPores =
    [
        (Cv(366f, 240f), 3.5f * S),
        (Cv(374f, 294f), 4f * S),
    ];

    private static readonly int[] LeftShadowTris = Triangulate(LeftShadow);

    private static readonly int[] LeftLitTris = Triangulate(LeftLit);

    private static readonly int[] LeftLipTris = Triangulate(LeftLip);

    private static readonly int[] RightShadowTris = Triangulate(RightShadow);

    private static readonly int[] RightLitTris = Triangulate(RightLit);

    private static readonly int[] RightLipTris = Triangulate(RightLip);

    private static readonly int[] HollowTris = Triangulate(Hollow);

    private static Key K(float retreat, float glow, float sx, float sy, float dy, EyeState eye, bool blush = false, float rock = 0f)
    {
        var c = Neutral();
        c[(int)Ch.Retreat] = retreat;
        c[(int)Ch.Glow] = glow;
        c[(int)Ch.Sx] = sx;
        c[(int)Ch.Sy] = sy;
        c[(int)Ch.Dy] = dy;
        c[(int)Ch.Rock] = rock;
        return new Key(c, eye, blush);
    }

    private static readonly Key[] Poses =
    [
        // idle 0-7: one slow breath. The halves close on the bite while the crystals brighten.
        K(0.000f, 1.00f, 1f, 1f, 0f, Open),
        K(0.146f, 1.13f, 1f, 1f, 0f, Open),
        K(0.500f, 1.45f, 1f, 1f, 0f, Open),
        K(0.854f, 1.77f, 1f, 1f, 0f, Open),
        K(1.000f, 1.90f, 1f, 1f, 0f, Open),
        K(0.854f, 1.77f, 1f, 1f, 0f, Open),
        K(0.500f, 1.45f, 1f, 1f, 0f, Open),
        K(0.146f, 1.13f, 1f, 1f, 0f, Open),

        // 8-10: blink
        K(0f, 1f, 1f, 1f, 0f, Open),
        K(0f, 1f, 1f, 1f, 0f, Shut),
        K(0f, 1f, 1f, 1f, 0f, HalfShut),

        // boop 11-16: the halves snap shut and the crystals flare
        K(1.20f, 2.00f, 1.020f, 0.980f, 1f, Squint),
        K(1.70f, 2.60f, 1.040f, 0.965f, 2f, Shut),
        K(1.50f, 2.40f, 1.010f, 0.990f, 1f, Shut),
        K(0.90f, 2.00f, 1.000f, 1.000f, 0f, Squint),
        K(0.40f, 1.60f, 1.000f, 1.000f, 0f, Happy, true),
        K(0.10f, 1.30f, 1.000f, 1.000f, 0f, Happy, true),

        // nap 17-22: halves held near closed, the light at a quarter
        K(0.80f, 0.25f, 1.010f, 0.990f, 1.5f, Shut, true),
        K(0.84f, 0.27f, 1.012f, 0.988f, 1.8f, Shut, true),
        K(0.88f, 0.30f, 1.014f, 0.986f, 2.0f, Shut, true),
        K(0.86f, 0.28f, 1.012f, 0.988f, 1.8f, Shut, true),
        K(0.82f, 0.26f, 1.010f, 0.990f, 1.6f, Shut, true),
        K(0.80f, 0.25f, 1.010f, 0.990f, 1.5f, Shut, true),

        // hop 23-32: a rigid solid, low and heavy; the landing claps the halves shut
        K(0.20f, 1.10f, 1.030f, 0.970f, 2f, Open, rock: -1.5f),
        K(0.50f, 1.30f, 1.050f, 0.955f, 4f, Squint, rock: -2.5f),
        K(0.00f, 1.50f, 0.985f, 1.020f, -10f, Wide, rock: 1f),
        K(0.00f, 1.60f, 0.980f, 1.030f, -22f, Wide, rock: 2f),
        K(0.00f, 1.50f, 0.985f, 1.020f, -25f, Open, rock: 1.5f),
        K(0.00f, 1.40f, 0.990f, 1.010f, -15f, Open),
        K(0.10f, 1.30f, 1.000f, 1.000f, -3f, Wide, rock: -1f),
        K(1.10f, 2.20f, 1.050f, 0.955f, 4f, Squint),
        K(0.50f, 1.50f, 1.015f, 0.985f, 1f, Open),
        K(0.00f, 1.10f, 1.000f, 1.000f, 0f, Open),

        // 33-37: the five rest-registered eye rungs
        K(0f, 1f, 1f, 1f, 0f, ThreeQ),
        K(0f, 1f, 1f, 1f, 0f, HalfShut),
        K(0f, 1f, 1f, 1f, 0f, Quarter),
        K(0f, 1f, 1f, 1f, 0f, Drowsy),
        K(0f, 1f, 1f, 1f, 0f, Heavy),
    ];

    public static Channels WithAmbient(Channels target, int[] frames, float beat, out bool clipDrives, out float driven)
        => LineShell.WithAmbient(target, Poses, frames, beat, out clipDrives, out driven);

    public static Channels PoseAt(int prev, int cell, int next, int after, float phase)
        => LineShell.PoseAt(Poses, prev, cell, next, after, phase);

    public static (EyeState Eye, float Blush) FaceAt(int cell, int next, float phase)
        => (LineShell.EyeAt(Poses, cell, next, phase), LineShell.BlushAt(Poses, cell, next, phase));

    public static Vector2 Anchor0(string name) => name switch
    {
        "head" => Cv(256f, 162f),
        "face" => new Vector2(CX, EyeY - FaceLift),
        "body" => Cv(256f, 330f),
        "handL" => NubL,
        "handR" => NubR,
        "mouth" => new Vector2(CX, MouthY),
        "earL" => Cv(192f, 183f),
        "earR" => Cv(320f, 170f),
        "tail" => Cv(236f, 410f),
        _ => Cv(256f, 330f),
    };

    /// <summary>A worn pin under a pose. Head pins ride the crown half, hands ride their own
    /// half's nub, and the face and everything else take only the whole-body transform, because
    /// the plate never moves.</summary>
    public static Vector2 Pin(string name, PinKind kind, Vector2 rest, Channels c)
    {
        if (kind == PinKind.Hand)
        {
            return name == "handL" ? LeftXf(c).Of(NubL) : RightXf(c).Of(NubR);
        }

        if (kind == PinKind.Head)
        {
            return LeftXf(c).Of(rest);
        }

        return new Xf(c, LeftHinge, 0f).Of(rest);
    }

    public static void Draw(
        LineCanvas c,
        ImDrawListPtr dl,
        Vector2 bottomCentre,
        float displaySize,
        Channels ch,
        Channels trimCh,
        EyeState eye,
        float blush,
        Vector4 body,
        Vector4 accent,
        Vector4 eyeTint,
        Vector4 ink,
        Vector2 outer,
        bool flip = false)
    {
        c.Begin(dl, bottomCentre, displaySize, Cell, outer, flip);

        var left = LeftXf(ch);
        var right = RightXf(ch);
        var still = new Xf(ch, LeftHinge, 0f);

        var glow = MathF.Max(0f, ch[(int)Ch.Glow]);
        var pulse = Math.Clamp((glow - 1f) / 0.9f, 0f, 1f);
        var dim = 1f - Math.Clamp(glow, 0f, 1f);

        var shadow = Tint(body, Shadow);
        var lit = Tint(body, Base);
        var rim = Tint(body, Rim);
        var hollow = Tint(body, HollowV);
        var crystalLit = Mix(Mix(Tint(accent, AccRim), Spark, 0.45f), hollow, dim);
        var crystalDark = Mix(Tint(accent, CrystalDark), hollow, dim);
        var pore = ink with { W = ink.W * 0.3f };

        Span<Vector2> buf = stackalloc Vector2[Hollow.Length];
        for (var i = 0; i < Hollow.Length; i++)
        {
            buf[i] = i == 0 ? left.Of(Hollow[i]) : i == 1 ? right.Of(Hollow[i]) : still.Of(Hollow[i]);
        }

        FillTris(c, buf, HollowTris, hollow);
        if (pulse > 0.01f)
        {
            FillTris(c, buf, HollowTris, rim with { W = 0.12f * pulse });
        }

        foreach (var (litHalf, darkHalf, edge) in Crystals)
        {
            Path(c, still, litHalf);
            c.Fill(crystalLit);
            Path(c, still, darkHalf);
            c.Fill(crystalDark);
            if (pulse > 0.01f)
            {
                Path(c, still, edge);
                c.Fill(Spark with { W = 0.9f * pulse });
            }

            Path(c, still, edge);
            c.Stroke(ink, 8f * S);
        }

        c.MoveTo(left.Of(Cv(313f, 211f)));
        c.LineTo(right.Of(Cv(336f, 222f)));
        c.Stroke(ink, 10f * S, closed: false);

        DrawHalf(c, left, NubL, LeftShadow, LeftShadowTris, LeftLit, LeftLitTris, LeftOutline, LeftLip, LeftLipTris, LeftPores, body, shadow, lit, pore, ink);
        Path(c, left, LeftCatch);
        c.Stroke(rim, 9f * S, closed: false);
        DrawHalf(c, right, NubR, RightShadow, RightShadowTris, RightLit, RightLitTris, RightOutline, RightLip, RightLipTris, RightPores, body, shadow, lit, pore, ink);

        Path(c, still, Plate);
        c.Fill(lit);
        c.Ellipse(still.Of(Cv(252f, 352f)), 84f * S * still.Sx, 50f * S * still.Sy, rim with { W = 0.3f });
        Path(c, still, PlateSheen);
        c.Stroke(rim, 6f * S, closed: false);
        Path(c, still, PlateTop);
        c.Stroke(ink with { W = ink.W * 0.35f }, 5f * S, closed: false);

        if (blush > 0f)
        {
            for (var side = -1; side <= 1; side += 2)
            {
                c.Ellipse(still.Of(new Vector2(CX + (side * BlushDx), BlushY)), 14f * still.Ex, 9f * still.Ey, BlushTint(blush));
            }
        }

        DrawEyes(c, Rig, eye, side => still.Of(new Vector2(CX + (side * EyeDx), EyeY)), still.Ex, still.Ey, eyeTint, ink);
    }

    /// <summary>One rind half: nub, shaded and lit fills, pores, outline and the inked lip
    /// along the hollow, all under that half's hinge.</summary>
    private static void DrawHalf(
        LineCanvas c,
        Xf xf,
        Vector2 nub,
        Vector2[] shade,
        int[] shadeTris,
        Vector2[] litPoly,
        int[] litTris,
        Vector2[] outline,
        Vector2[] lip,
        int[] lipTris,
        (Vector2 At, float R)[] pores,
        Vector4 body,
        Vector4 shadow,
        Vector4 lit,
        Vector4 pore,
        Vector4 ink)
    {
        var at = xf.Of(nub);
        c.Ellipse(at, NubRing * xf.Sx, NubRing * xf.Sy, ink);
        c.Ellipse(at, NubR0 * xf.Sx, NubR0 * xf.Sy, Tint(body, NubFill));

        Span<Vector2> buf = stackalloc Vector2[Math.Max(shade.Length, Math.Max(litPoly.Length, lip.Length))];
        FillTris(c, Map(xf, shade, buf), shadeTris, shadow);
        FillTris(c, Map(xf, litPoly, buf), litTris, lit);

        foreach (var (p, r) in pores)
        {
            c.Ellipse(xf.Of(p), r * xf.Sx, r * xf.Sy, pore);
        }

        Path(c, xf, outline);
        c.Stroke(ink, InkWidth, closed: false);

        FillTris(c, Map(xf, lip, buf), lipTris, ink);
    }

    private static Span<Vector2> Map(Xf xf, Vector2[] src, Span<Vector2> buf)
    {
        for (var i = 0; i < src.Length; i++)
        {
            buf[i] = xf.Of(src[i]);
        }

        return buf[..src.Length];
    }

    private static void Path(LineCanvas c, Xf xf, Vector2[] pts)
    {
        c.MoveTo(xf.Of(pts[0]));
        for (var i = 1; i < pts.Length; i++)
        {
            c.LineTo(xf.Of(pts[i]));
        }
    }

    /// <summary>Fills a non-convex polygon from its precomputed triangles. The canvas only fans,
    /// and a rind half with the hollow cut out of it is not star-shaped about any point.</summary>
    private static void FillTris(LineCanvas c, ReadOnlySpan<Vector2> p, int[] tris, Vector4 colour)
    {
        for (var i = 0; i + 2 < tris.Length; i += 3)
        {
            c.MoveTo(p[tris[i]]);
            c.LineTo(p[tris[i + 1]]);
            c.LineTo(p[tris[i + 2]]);
            c.Fill(colour);
        }
    }

    private static Xf LeftXf(Channels c) => new(c, LeftHinge, LeftSpan * Retreat(c));

    private static Xf RightXf(Channels c) => new(c, RightHinge, -RightSpan * Retreat(c));

    private static float Retreat(Channels c) => Math.Clamp(c[(int)Ch.Retreat], 0f, MaxRetreat);

    /// <summary>Concept space (512, ground at y 440, face on x 256) to the cell.</summary>
    private static Vector2 Cv(float x, float y) => new(CX + ((x - 256f) * S), Ground + ((y - 440f) * S));

    /// <summary>A hinge rotation for one half, then the whole-body squash about the ground and the
    /// tilt about the ground's centre.</summary>
    private readonly struct Xf
    {
        private readonly Vector2 hinge;
        private readonly float hingeCos;
        private readonly float hingeSin;
        private readonly LinePose q;
        private readonly Vector2 tiltAt;
        private readonly float tiltCos;
        private readonly float tiltSin;

        public Xf(Channels c, Vector2 hinge, float hingeDegrees)
        {
            this.hinge = hinge;
            var h = hingeDegrees * MathF.PI / 180f;
            this.hingeCos = MathF.Cos(h);
            this.hingeSin = MathF.Sin(h);
            this.q = new LinePose(c[(int)Ch.Sx], c[(int)Ch.Sy], c[(int)Ch.Dy], CX, Ground);
            this.tiltAt = this.q.Pt(CX, Ground);
            var t = (c[(int)Ch.Rock] + (c[(int)Ch.Shake] * TiltPerShake)) * MathF.PI / 180f;
            this.tiltCos = MathF.Cos(t);
            this.tiltSin = MathF.Sin(t);
        }

        public float Sx => this.q.Sx;

        public float Sy => this.q.Sy;

        public float Ex => this.q.Ex;

        public float Ey => this.q.Ey;

        public Vector2 Of(Vector2 p)
        {
            var d = p - this.hinge;
            var r = this.hinge + new Vector2((d.X * this.hingeCos) - (d.Y * this.hingeSin), (d.X * this.hingeSin) + (d.Y * this.hingeCos));
            var g = this.q.Pt(r.X, r.Y) - this.tiltAt;
            return this.tiltAt + new Vector2((g.X * this.tiltCos) - (g.Y * this.tiltSin), (g.X * this.tiltSin) + (g.Y * this.tiltCos));
        }
    }

    /// <summary>An absolute SVG path (M, L, Q, C, Z) sampled into cell space.</summary>
    private static Vector2[] Poly(string d)
    {
        const int Steps = 8;
        var tok = d.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var outp = new List<Vector2>();
        var i = 0;
        var cmd = 'M';
        float Num() => float.Parse(tok[i++], CultureInfo.InvariantCulture);

        while (i < tok.Length)
        {
            if (char.IsLetter(tok[i][0]))
            {
                cmd = tok[i][0];
                i++;
                continue;
            }

            switch (cmd)
            {
                case 'Q':
                {
                    var a = outp[^1];
                    var b = Cv(Num(), Num());
                    var e = Cv(Num(), Num());
                    for (var k = 1; k <= Steps; k++)
                    {
                        var t = k / (float)Steps;
                        var u = 1f - t;
                        outp.Add((a * (u * u)) + (b * (2f * u * t)) + (e * (t * t)));
                    }

                    break;
                }

                case 'C':
                {
                    var a = outp[^1];
                    var b = Cv(Num(), Num());
                    var e = Cv(Num(), Num());
                    var f = Cv(Num(), Num());
                    for (var k = 1; k <= Steps; k++)
                    {
                        var t = k / (float)Steps;
                        var u = 1f - t;
                        outp.Add((a * (u * u * u)) + (b * (3f * u * u * t)) + (e * (3f * u * t * t)) + (f * (t * t * t)));
                    }

                    break;
                }

                default:
                {
                    outp.Add(Cv(Num(), Num()));
                    break;
                }
            }
        }

        var clean = new List<Vector2>(outp.Count);
        foreach (var p in outp)
        {
            if (clean.Count == 0 || Vector2.DistanceSquared(clean[^1], p) > 0.01f)
            {
                clean.Add(p);
            }
        }

        if (clean.Count > 2 && Vector2.DistanceSquared(clean[0], clean[^1]) < 0.01f)
        {
            clean.RemoveAt(clean.Count - 1);
        }

        return clean.ToArray();
    }

    /// <summary>Ear clipping, run once per polygon at load. A hinge turns a half rigidly, so the
    /// triangles stay valid under every pose.</summary>
    private static int[] Triangulate(Vector2[] p)
    {
        var idx = new List<int>(p.Length);
        var area = 0f;
        for (var k = 0; k < p.Length; k++)
        {
            idx.Add(k);
            area += Cross(p[k], p[(k + 1) % p.Length]);
        }

        var sign = area > 0f ? 1f : -1f;
        var tris = new List<int>(p.Length * 3);
        while (idx.Count > 3)
        {
            var clipped = false;
            var flat = -1;
            for (var k = 0; k < idx.Count && !clipped; k++)
            {
                var a = idx[(k + idx.Count - 1) % idx.Count];
                var b = idx[k];
                var e = idx[(k + 1) % idx.Count];
                var turn = Cross(p[b] - p[a], p[e] - p[b]) * sign;
                if (MathF.Abs(turn) < 1e-4f)
                {
                    flat = k;
                    continue;
                }

                if (turn < 0f)
                {
                    continue;
                }

                var ear = true;
                foreach (var j in idx)
                {
                    if (j != a && j != b && j != e && InTri(p[j], p[a], p[b], p[e]))
                    {
                        ear = false;
                        break;
                    }
                }

                if (ear)
                {
                    tris.Add(a);
                    tris.Add(b);
                    tris.Add(e);
                    idx.RemoveAt(k);
                    clipped = true;
                }
            }

            if (!clipped)
            {
                if (flat < 0)
                {
                    break;
                }

                idx.RemoveAt(flat);
            }
        }

        if (idx.Count == 3)
        {
            tris.Add(idx[0]);
            tris.Add(idx[1]);
            tris.Add(idx[2]);
        }

        return tris.ToArray();
    }

    private static float Cross(Vector2 a, Vector2 b) => (a.X * b.Y) - (a.Y * b.X);

    private static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        var d1 = Cross(b - a, p - a);
        var d2 = Cross(c - b, p - b);
        var d3 = Cross(a - c, p - c);
        var neg = d1 < 0f || d2 < 0f || d3 < 0f;
        var pos = d1 > 0f || d2 > 0f || d3 > 0f;
        return !(neg && pos);
    }

    private static Vector4 Mix(Vector4 a, Vector4 b, float t)
    {
        var u = Math.Clamp(t, 0f, 1f);
        return new Vector4(
            a.X + ((b.X - a.X) * u),
            a.Y + ((b.Y - a.Y) * u),
            a.Z + ((b.Z - a.Z) * u),
            a.W);
    }
}
