using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Procedural source of the 22 Settings sprites (Assets/_PotionPals/Art/UI/Settings/…): every shape is an anti-aliased
    /// signed-distance field (rounded boxes, circles, capsules, polygons, arcs) composited in layers — no external tools,
    /// no reused sprites, no text baked in. Deterministic: re-running rewrites a PNG only when its pixels change, then
    /// (re)applies the import settings (Sprite, 9-slice borders where the art stretches). Palette: Royal Purple #8546BF,
    /// Deep Purple #2D1B46, Light Purple #B47CE4, Magic Gold #F5C45D, Warm Cream #FFF0D6, Potion Mint #65DEA2, Ruby #D94C65.
    /// </summary>
    public static partial class PotionPalsSettingsArt
    {
        public const string Root = PotionPalsPaths.Root + "/Art/UI/Settings";
        public static string P(string folder, string name) => Root + "/" + folder + "/" + name + ".png";

        public static readonly string PanelBG = P("Panels", "Settings_Panel_BG"), SectionBG = P("Panels", "Settings_Section_BG");
        public static readonly string Header = P("Headers", "Settings_Header");
        public static readonly string Divider = P("Decorations", "Settings_Divider"), Star = P("Decorations", "Settings_Decoration_Star");
        public static readonly string BtnPrimary = P("Buttons", "Settings_Button_Primary"), BtnSecondary = P("Buttons", "Settings_Button_Secondary"),
                                      BtnDisabled = P("Buttons", "Settings_Button_Disabled"), CircleBase = P("Buttons", "Settings_Circle_Button_Base"),
                                      Close = P("Buttons", "Settings_Close_Button");
        /// <summary>Secondary button with tighter corners (r 36) and 9-slice borders that contain the whole corner + lip.</summary>
        public static readonly string BtnSecondarySquare = P("Buttons", "Settings_Button_Secondary_Square");
        public static readonly Vector4 SquareBorders = new Vector4(58, 72, 58, 58);
        public static readonly string IconMusic = P("Icons", "Settings_Icon_Music"), IconSound = P("Icons", "Settings_Icon_Sound"),
                                      IconHaptics = P("Icons", "Settings_Icon_Haptics"), IconAlerts = P("Icons", "Settings_Icon_Alerts"),
                                      IconLanguage = P("Icons", "Settings_Icon_Language"), IconFeedback = P("Icons", "Settings_Icon_Feedback"),
                                      IconHome = P("Icons", "Settings_Icon_Home"), IconCheck = P("Icons", "Settings_Icon_Check"),
                                      IconCross = P("Icons", "Settings_Icon_Cross"), IconArrow = P("Icons", "Settings_Icon_Arrow");
        public static readonly string BadgeOn = P("Badges", "Settings_Badge_On"), BadgeOff = P("Badges", "Settings_Badge_Off");

        public static string[] All => new[]
        {
            PanelBG, Header, SectionBG, Divider, Star, BtnPrimary, BtnSecondary, BtnSecondarySquare, BtnDisabled, CircleBase, Close,
            IconMusic, IconSound, IconHaptics, IconAlerts, IconLanguage, IconFeedback, IconHome, IconCheck, IconCross, IconArrow,
            BadgeOn, BadgeOff,
        };

        // palette
        /// <summary>"#RRGGBB" → Color (pure C#, so the art can also be previewed outside the Editor).</summary>
        static Color H(string hex)
        {
            int v = Convert.ToInt32(hex.TrimStart('#'), 16);
            return new Color(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f, 1f);
        }
        static readonly Color Royal = H("#8546BF"), Deep = H("#2D1B46"), LightP = H("#B47CE4"), Gold = H("#F5C45D"), GoldLight = H("#FFE28F"),
                              GoldDark = H("#C98A2E"), GoldEdge = H("#7A4A16"), Cream = H("#FFF0D6"), CreamShade = H("#F0D7AE"),
                              Mint = H("#65DEA2"), MintDark = H("#2FA872"), Ruby = H("#D94C65"), RubyDark = H("#A62C45"), Ink = H("#1A0E2B");

        [MenuItem("Tools/Potion Pals/Settings/Generate Settings Art", priority = 120)]
        public static void GenerateMenu() => Debug.Log("[PotionPals] " + string.Join("\n", Generate()));

        public static List<string> Generate()
        {
            var log = new List<string>();
            // ---------------- panels / header / decorations
            Write(PanelBG, Panel(256, 256), 84, log);
            Write(SectionBG, Section(256, 256), 56, log);
            Write(Header, HeaderArt(1024, 256), 0, log, new Vector4(150, 0, 150, 0));
            Write(Divider, DividerArt(512, 32), 0, log);
            Write(Star, StarArt(256), 0, log);
            // ---------------- buttons
            Write(BtnPrimary, Pill(512, 192, Gold, GoldLight, GoldDark, GoldEdge, H("#B8711F")), 0, log, new Vector4(90, 40, 90, 60));
            Write(BtnSecondary, Pill(512, 192, H("#7C44B8"), H("#A46BDD"), H("#5B2C93"), H("#E9C46A"), H("#3E1F6A")), 0, log, new Vector4(90, 40, 90, 60));
            WriteSquareSecondary(log);
            Write(BtnDisabled, Pill(512, 192, H("#6E687D"), H("#8C8699"), H("#575265"), H("#A9A2B6"), H("#3F3B4A")), 0, log, new Vector4(90, 40, 90, 60));
            Write(CircleBase, CircleButton(256, H("#9A5BD6"), H("#6B34A8"), H("#3E1F6A")), 0, log);
            Write(Close, CloseArt(256), 0, log);
            // ---------------- icons (cream, soft drop shadow, consistent stroke ≈ 18 px at 256)
            Write(IconMusic, Icon(MusicShape), 0, log);
            Write(IconSound, Icon(SoundShape), 0, log);
            Write(IconHaptics, Icon(HapticsShape), 0, log);
            Write(IconAlerts, Icon(BellShape), 0, log);
            Write(IconLanguage, Icon(GlobeShape), 0, log);
            Write(IconFeedback, Icon(BubbleShape), 0, log);
            Write(IconHome, Icon(HomeShape), 0, log);
            Write(IconCheck, Icon(CheckShape), 0, log);
            Write(IconCross, Icon(CrossShape), 0, log);
            Write(IconArrow, Icon(ArrowShape), 0, log);
            // ---------------- state badges
            Write(BadgeOn, Badge(Mint, MintDark, true), 0, log);
            Write(BadgeOff, Badge(Ruby, RubyDark, false), 0, log);
            AssetDatabase.SaveAssets();
            log.Add("Settings art: " + All.Length + " sprites in " + Root);
            return log;
        }

        // ==================================================================== raster
        delegate float Sdf(float x, float y);
        delegate Color Paint(float x, float y);

        sealed class Canvas
        {
            public readonly int W, Hh;
            public readonly Color[] Px;
            public Canvas(int w, int h) { W = w; Hh = h; Px = new Color[w * h]; }

            /// <summary>Composite a shape (anti-aliased edge; <paramref name="soft"/> &gt; 1 = blurred, for shadows / glows).</summary>
            public void Fill(Sdf sdf, Paint paint, float soft = 1f)
            {
                for (int y = 0; y < Hh; y++)
                    for (int x = 0; x < W; x++)
                    {
                        float fx = x + 0.5f, fy = y + 0.5f;
                        float d = sdf(fx, fy);
                        float cov = Mathf.Clamp01(0.5f - d / soft);
                        if (cov <= 0f) continue;
                        var c = paint(fx, fy);
                        float a = c.a * cov;
                        if (a <= 0f) continue;
                        int i = y * W + x;
                        var dst = Px[i];
                        float outA = a + dst.a * (1f - a);
                        if (outA <= 0f) continue;
                        Px[i] = new Color((c.r * a + dst.r * dst.a * (1f - a)) / outA, (c.g * a + dst.g * dst.a * (1f - a)) / outA,
                                          (c.b * a + dst.b * dst.a * (1f - a)) / outA, outA);
                    }
            }

            public void Fill(Sdf sdf, Color c, float soft = 1f) => Fill(sdf, (x, y) => c, soft);
        }

        // ==================================================================== SDF primitives (pixel space, y up)
        static float Circle(float x, float y, float cx, float cy, float r) => Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - r;

        static float RBox(float x, float y, float cx, float cy, float hw, float hh, float r)
        {
            float qx = Mathf.Abs(x - cx) - (hw - r), qy = Mathf.Abs(y - cy) - (hh - r);
            float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        static float Capsule(float x, float y, float ax, float ay, float bx, float by, float r)
        {
            float pax = x - ax, pay = y - ay, bax = bx - ax, bay = by - ay;
            float h = Mathf.Clamp01((pax * bax + pay * bay) / (bax * bax + bay * bay));
            float dx = pax - bax * h, dy = pay - bay * h;
            return Mathf.Sqrt(dx * dx + dy * dy) - r;
        }

        /// <summary>Exact signed distance to a polygon (any shape, CCW or CW).</summary>
        static float Poly(float x, float y, Vector2[] v)
        {
            float d = (x - v[0].x) * (x - v[0].x) + (y - v[0].y) * (y - v[0].y);
            float s = 1f;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
            {
                float ex = v[j].x - v[i].x, ey = v[j].y - v[i].y, wx = x - v[i].x, wy = y - v[i].y;
                float t = Mathf.Clamp01((wx * ex + wy * ey) / (ex * ex + ey * ey));
                float bx = wx - ex * t, by = wy - ey * t;
                d = Mathf.Min(d, bx * bx + by * by);
                bool c1 = y >= v[i].y, c2 = y < v[j].y, c3 = ex * wy > ey * wx;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
            }
            return s * Mathf.Sqrt(d);
        }

        /// <summary>Round-capped arc of radius <paramref name="ra"/>, half-aperture <paramref name="aperture"/> (rad), facing <paramref name="dirDeg"/>.</summary>
        static float Arc(float x, float y, float cx, float cy, float dirDeg, float aperture, float ra, float rb)
        {
            float ang = (90f - dirDeg) * Mathf.Deg2Rad; // rotate so the arc opens towards +y
            float px = x - cx, py = y - cy;
            float rx = px * Mathf.Cos(ang) - py * Mathf.Sin(ang), ry = px * Mathf.Sin(ang) + py * Mathf.Cos(ang);
            rx = Mathf.Abs(rx);
            float sx = Mathf.Sin(aperture), sy = Mathf.Cos(aperture);
            if (sy * rx > sx * ry) { float dx = rx - sx * ra, dy = ry - sy * ra; return Mathf.Sqrt(dx * dx + dy * dy) - rb; }
            return Mathf.Abs(Mathf.Sqrt(rx * rx + ry * ry) - ra) - rb;
        }

        static Sdf Union(params Sdf[] s) => (x, y) => { float d = float.MaxValue; foreach (var f in s) d = Mathf.Min(d, f(x, y)); return d; };
        static Sdf Sub(Sdf a, Sdf b) => (x, y) => Mathf.Max(a(x, y), -b(x, y));
        static Sdf Shift(Sdf s, float dx, float dy) => (x, y) => s(x - dx, y - dy);
        static Sdf Grow(Sdf s, float r) => (x, y) => s(x, y) - r;
        static Paint VGrad(Color bottom, Color top, float y0, float y1) => (x, y) => Color.Lerp(bottom, top, Mathf.InverseLerp(y0, y1, y));
        static Color A(Color c, float a) { c.a = a; return c; }
        static Vector2 V(float x, float y) => new Vector2(x, y);

        // ==================================================================== panels / header / decorations
        static Canvas Panel(int w, int h)
        {
            var c = new Canvas(w, h);
            Sdf outer = (x, y) => RBox(x, y, w / 2f, h / 2f, w / 2f - 6, h / 2f - 6, 58);
            c.Fill(outer, GoldEdge);                                                   // dark outer line
            c.Fill(Grow(outer, -3), VGrad(GoldDark, GoldLight, 0, h));                // warm gold rim
            c.Fill(Grow(outer, -14), H("#5A3A1E"));                                   // inner bevel line
            Sdf inner = Grow(outer, -16);
            c.Fill(inner, VGrad(H("#22143A"), H("#3C2566"), 0, h));                    // deep purple well
            c.Fill(Sub(inner, Shift(inner, 0, -10)), A(LightP, 0.35f));               // soft top inner highlight
            return c;
        }

        static Canvas Section(int w, int h)
        {
            var c = new Canvas(w, h);
            Sdf box = (x, y) => RBox(x, y, w / 2f, h / 2f, w / 2f - 4, h / 2f - 4, 44);
            c.Fill(box, A(H("#8A63C2"), 0.9f));
            c.Fill(Grow(box, -3), VGrad(A(H("#170C29"), 0.86f), A(H("#24143D"), 0.86f), 0, h));
            return c;
        }

        static Canvas HeaderArt(int w, int h)
        {
            var c = new Canvas(w, h);
            Sdf plaque = (x, y) => RBox(x, y, w / 2f, h / 2f + 6, w / 2f - 14, 92, 86);
            c.Fill(Shift(plaque, 0, -10), A(Ink, 0.55f), 6f);                         // soft drop shadow
            c.Fill(plaque, GoldEdge);
            c.Fill(Grow(plaque, -4), VGrad(GoldDark, GoldLight, h / 2f - 90, h / 2f + 96));
            Sdf inner = Grow(plaque, -16);
            c.Fill(inner, VGrad(H("#6A33A8"), H("#A468E0"), h / 2f - 80, h / 2f + 84));
            Sdf gloss = (x, y) => RBox(x, y, w / 2f, h / 2f + 52, w / 2f - 70, 22, 22);
            c.Fill((x, y) => Mathf.Max(gloss(x, y), inner(x, y)), A(Color.white, 0.18f), 3f);
            foreach (float gx in new[] { 64f, w - 64f })                              // small gold studs at the ends
            {
                c.Fill((x, y) => Circle(x, y, gx, h / 2f + 6, 16), GoldEdge);
                c.Fill((x, y) => Circle(x, y, gx, h / 2f + 6, 12), VGrad(GoldDark, GoldLight, h / 2f - 6, h / 2f + 18));
            }
            return c;
        }

        static Canvas DividerArt(int w, int h)
        {
            var c = new Canvas(w, h);
            c.Fill((x, y) => Capsule(x, y, 24, h / 2f, w - 24, h / 2f, 3), (x, y) => A(Gold, Mathf.Clamp01(1f - Mathf.Abs(x - w / 2f) / (w / 2f - 20)) * 0.95f));
            c.Fill((x, y) => Poly(x, y, new[] { V(w / 2f, h / 2f + 11), V(w / 2f + 11, h / 2f), V(w / 2f, h / 2f - 11), V(w / 2f - 11, h / 2f) }), GoldLight);
            return c;
        }

        static Vector2[] StarPts(float cx, float cy, float ro, float ri)
        {
            var v = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float a = Mathf.Deg2Rad * (90f + i * 36f), r = i % 2 == 0 ? ro : ri;
                v[i] = V(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r);
            }
            return v;
        }

        static Canvas StarArt(int s)
        {
            var c = new Canvas(s, s);
            var pts = StarPts(s / 2f, s / 2f - 6, 112, 50);
            Sdf star = (x, y) => Poly(x, y, pts) - 8f; // rounded tips
            c.Fill(Shift(star, 0, -6), A(Ink, 0.4f), 4f);
            c.Fill(star, GoldEdge);
            c.Fill(Grow(star, -5), VGrad(H("#E9A53A"), H("#FFE48F"), 20, s - 20));
            c.Fill((x, y) => Mathf.Max(Grow(star, -5)(x, y), -(y - s / 2f - 6)), A(Color.white, 0.22f)); // upper-half sheen
            return c;
        }

        // ==================================================================== buttons
        /// <summary>Rounded pill button with a darker lip underneath (3D), outline, gradient face and a top gloss band.</summary>
        /// <summary>Only the squarer secondary button (no other art is regenerated).</summary>
        public static void WriteSquareSecondary(List<string> log) =>
            Write(BtnSecondarySquare, Pill(512, 192, H("#7C44B8"), H("#A46BDD"), H("#5B2C93"), H("#E9C46A"), H("#3E1F6A"), 36f), 0, log, SquareBorders);

        static Canvas Pill(int w, int h, Color face, Color faceTop, Color faceBottom, Color outline, Color lip, float r = 70f)
        {
            var c = new Canvas(w, h);
            Sdf body = (x, y) => RBox(x, y, w / 2f, h / 2f + 8, w / 2f - 10, h / 2f - 22, r);
            Sdf lipShape = Shift(body, 0, -12);
            c.Fill(Shift(lipShape, 0, -4), A(Ink, 0.35f), 4f);
            c.Fill(lipShape, outline);
            c.Fill(Grow(lipShape, -3), lip);
            c.Fill(body, outline);
            c.Fill(Grow(body, -4), VGrad(faceBottom, faceTop, h / 2f - 50, h / 2f + 60));
            Sdf gloss = (x, y) => RBox(x, y, w / 2f, h / 2f + 46, w / 2f - 60, 16, 16);
            c.Fill((x, y) => Mathf.Max(gloss(x, y), Grow(body, -8)(x, y)), A(Color.white, 0.28f), 2f);
            return c;
        }

        static Canvas CircleButton(int s, Color top, Color bottom, Color lip)
        {
            var c = new Canvas(s, s);
            float cx = s / 2f, cy = s / 2f + 6, r = 112f;
            c.Fill((x, y) => Circle(x, y, cx, cy - 10, r), A(Ink, 0.45f), 4f);
            c.Fill((x, y) => Circle(x, y, cx, cy - 8, r), lip);                                  // lip
            c.Fill((x, y) => Circle(x, y, cx, cy, r), GoldEdge);
            c.Fill((x, y) => Circle(x, y, cx, cy, r - 3), VGrad(GoldDark, GoldLight, cy - r, cy + r)); // gold ring
            c.Fill((x, y) => Circle(x, y, cx, cy, r - 13), H("#4A2672"));
            c.Fill((x, y) => Circle(x, y, cx, cy, r - 15), VGrad(bottom, top, cy - r, cy + r));
            c.Fill((x, y) => Mathf.Max(Circle(x, y, cx, cy + 36, r - 40), Circle(x, y, cx, cy, r - 22)), A(Color.white, 0.16f), 3f);
            return c;
        }

        static Canvas CloseArt(int s)
        {
            var c = new Canvas(s, s);
            float cx = s / 2f, cy = s / 2f + 4, r = 110f;
            c.Fill((x, y) => Circle(x, y, cx, cy - 10, r), A(Ink, 0.45f), 4f);
            c.Fill((x, y) => Circle(x, y, cx, cy - 8, r), H("#7A1E32"));
            c.Fill((x, y) => Circle(x, y, cx, cy, r), GoldEdge);
            c.Fill((x, y) => Circle(x, y, cx, cy, r - 3), VGrad(GoldDark, GoldLight, cy - r, cy + r));
            c.Fill((x, y) => Circle(x, y, cx, cy, r - 14), VGrad(RubyDark, H("#EE6F86"), cy - r, cy + r));
            c.Fill((x, y) => Mathf.Max(Circle(x, y, cx, cy + 36, r - 40), Circle(x, y, cx, cy, r - 20)), A(Color.white, 0.18f), 3f);
            float k = 44f;
            Sdf x1 = (x, y) => Capsule(x, y, cx - k, cy - k, cx + k, cy + k, 15);
            Sdf x2 = (x, y) => Capsule(x, y, cx - k, cy + k, cx + k, cy - k, 15);
            var cross = Union(x1, x2);
            c.Fill(Shift(cross, 0, -5), A(H("#6E1528"), 0.6f), 2f);
            c.Fill(cross, VGrad(CreamShade, Cream, cy - k, cy + k));
            return c;
        }

        // ==================================================================== icons (256 px, ~200 px design box)
        static Canvas Icon(Sdf shape)
        {
            var c = new Canvas(256, 256);
            c.Fill(Shift(shape, 0, -7), A(Ink, 0.45f), 5f);                         // soft drop shadow (light from the top)
            c.Fill(Grow(shape, 2.5f), A(H("#4A2672"), 0.85f));                       // thin deep outline: reads on any purple
            c.Fill(shape, VGrad(CreamShade, Cream, 40, 216));                         // cream face, slightly shaded at the bottom
            return c;
        }

        static float MusicShape(float x, float y)
        {
            float head1 = Ellipse(x, y, 92, 70, 30, 22, -20f), head2 = Ellipse(x, y, 176, 92, 30, 22, -20f);
            float stem1 = Capsule(x, y, 116, 78, 116, 204, 9), stem2 = Capsule(x, y, 200, 100, 200, 222, 9);
            float beam = Poly(x, y, new[] { V(107, 214), V(209, 232), V(209, 202), V(107, 184) });
            return Mathf.Min(Mathf.Min(head1, head2), Mathf.Min(Mathf.Min(stem1, stem2), beam - 3f));
        }

        static float Ellipse(float x, float y, float cx, float cy, float rx, float ry, float rotDeg)
        {
            float a = rotDeg * Mathf.Deg2Rad, px = x - cx, py = y - cy;
            float qx = px * Mathf.Cos(a) + py * Mathf.Sin(a), qy = -px * Mathf.Sin(a) + py * Mathf.Cos(a);
            float k = Mathf.Sqrt(qx * qx / (rx * rx) + qy * qy / (ry * ry));
            return (k - 1f) * Mathf.Min(rx, ry);
        }

        static float SoundShape(float x, float y)
        {
            float body = RBox(x, y, 70, 128, 22, 32, 8);
            float cone = Poly(x, y, new[] { V(84, 100), V(138, 58), V(138, 198), V(84, 156) }) - 4f;
            float w1 = Arc(x, y, 142, 128, 0f, 0.85f, 40, 9), w2 = Arc(x, y, 142, 128, 0f, 0.9f, 78, 10);
            return Mathf.Min(Mathf.Min(body, cone), Mathf.Min(w1, w2));
        }

        static float HapticsShape(float x, float y)
        {
            float phone = Mathf.Abs(RBox(x, y, 128, 128, 44, 74, 16)) - 9f;
            float notch = Capsule(x, y, 116, 186, 140, 186, 5);
            float r1 = Arc(x, y, 128, 128, 0f, 0.42f, 76, 8), r2 = Arc(x, y, 128, 128, 0f, 0.36f, 102, 8);
            float l1 = Arc(x, y, 128, 128, 180f, 0.42f, 76, 8), l2 = Arc(x, y, 128, 128, 180f, 0.36f, 102, 8);
            return Mathf.Min(Mathf.Min(phone, notch), Mathf.Min(Mathf.Min(r1, r2), Mathf.Min(l1, l2)));
        }

        static float BellShape(float x, float y)
        {
            float dome = Circle(x, y, 128, 146, 56);
            float skirt = Poly(x, y, new[] { V(70, 88), V(186, 88), V(174, 142), V(82, 142) }) - 2f;
            float rim = RBox(x, y, 128, 82, 84, 13, 13);
            float knob = Circle(x, y, 128, 210, 13);
            float clapper = Circle(x, y, 128, 54, 17);
            return Mathf.Min(Mathf.Min(Mathf.Min(dome, skirt), rim), Mathf.Min(knob, clapper));
        }

        static float GlobeShape(float x, float y)
        {
            float ring = Mathf.Abs(Circle(x, y, 128, 128, 86)) - 9f;
            float meridian = Mathf.Abs(Ellipse(x, y, 128, 128, 36, 86, 0f)) - 7f;
            float axis = Capsule(x, y, 128, 46, 128, 210, 7);
            float equator = Capsule(x, y, 46, 128, 210, 128, 7);
            float lat1 = Capsule(x, y, 62, 172, 194, 172, 6), lat2 = Capsule(x, y, 62, 84, 194, 84, 6);
            float inside = Circle(x, y, 128, 128, 86);
            float lines = Mathf.Max(Mathf.Min(Mathf.Min(meridian, axis), Mathf.Min(equator, Mathf.Min(lat1, lat2))), inside);
            return Mathf.Min(ring, lines);
        }

        static float BubbleShape(float x, float y)
        {
            float box = RBox(x, y, 128, 142, 96, 68, 38);
            float tail = Poly(x, y, new[] { V(66, 96), V(112, 92), V(54, 40) }) - 3f;
            float shape = Mathf.Min(box, tail);
            float dots = Mathf.Min(Circle(x, y, 86, 142, 13), Mathf.Min(Circle(x, y, 128, 142, 13), Circle(x, y, 170, 142, 13)));
            return Mathf.Max(shape, -dots); // dots cut out (the purple button shows through)
        }

        static float HomeShape(float x, float y)
        {
            float roof = Poly(x, y, new[] { V(128, 214), V(30, 124), V(226, 124) }) - 6f;
            float body = RBox(x, y, 128, 88, 64, 52, 10);
            float chimney = RBox(x, y, 180, 176, 13, 26, 4);
            float door = RBox(x, y, 128, 62, 19, 30, 9);
            return Mathf.Max(Mathf.Min(Mathf.Min(roof, body), chimney), -door);
        }

        static float CheckShape(float x, float y) => Mathf.Min(Capsule(x, y, 58, 132, 106, 84, 18), Capsule(x, y, 106, 84, 200, 178, 18));
        static float CrossShape(float x, float y) => Mathf.Min(Capsule(x, y, 72, 72, 184, 184, 18), Capsule(x, y, 72, 184, 184, 72, 18));
        static float ArrowShape(float x, float y) => Mathf.Min(Capsule(x, y, 100, 58, 164, 128, 17), Capsule(x, y, 164, 128, 100, 198, 17));

        // ==================================================================== badges
        static Canvas Badge(Color face, Color dark, bool on)
        {
            var c = new Canvas(128, 128);
            float cx = 64, cy = 66, r = 54;
            c.Fill((x, y) => Circle(x, y, cx, cy - 5, r), A(Ink, 0.45f), 3f);
            c.Fill((x, y) => Circle(x, y, cx, cy, r), Cream);                                   // cream border
            c.Fill((x, y) => Circle(x, y, cx, cy, r - 6), VGrad(dark, face, cy - r, cy + r));
            c.Fill((x, y) => Mathf.Max(Circle(x, y, cx, cy + 22, r - 20), Circle(x, y, cx, cy, r - 10)), A(Color.white, 0.22f), 2f);
            Sdf glyph = on ? (Sdf)((x, y) => Mathf.Min(Capsule(x, y, 40, 66, 58, 48, 8), Capsule(x, y, 58, 48, 90, 84, 8)))
                           : (x, y) => Mathf.Min(Capsule(x, y, 44, 46, 84, 86, 8), Capsule(x, y, 44, 86, 84, 46, 8));
            c.Fill(Shift(glyph, 0, -3), A(dark, 0.7f), 2f);
            c.Fill(glyph, Color.white);
            return c;
        }

        // ==================================================================== write + import
        static void Write(string path, Canvas c, int border, List<string> log, Vector4? borders = null)
        {
            var tex = new Texture2D(c.W, c.Hh, TextureFormat.RGBA32, false);
            tex.SetPixels(c.Px); tex.Apply();
            var bytes = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            var full = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            bool changed = !File.Exists(full) || !File.ReadAllBytes(full).SequenceEqual(bytes);
            if (changed) { File.WriteAllBytes(full, bytes); AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate); log.Add("wrote " + path); }
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            if (imp == null) return;
            var b = borders ?? new Vector4(border, border, border, border);
            int maxSize = Mathf.NextPowerOfTwo(Mathf.Max(c.W, c.Hh));
            var android = imp.GetPlatformTextureSettings("Android");
            bool needs = changed || imp.textureType != TextureImporterType.Sprite || imp.spriteBorder != b || imp.mipmapEnabled || imp.isReadable
                         || imp.wrapMode != TextureWrapMode.Clamp || !android.overridden || android.format != TextureImporterFormat.ASTC_4x4;
            if (!needs) return;
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.spriteBorder = b;
            imp.alphaIsTransparency = true;
            imp.mipmapEnabled = false;
            imp.isReadable = false;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.filterMode = FilterMode.Bilinear;
            imp.maxTextureSize = maxSize;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            android.overridden = true; android.maxTextureSize = maxSize; android.format = TextureImporterFormat.ASTC_4x4; // crisp edges + smooth gradients
            imp.SetPlatformTextureSettings(android);
            imp.SaveAndReimport();
        }
    }
}
