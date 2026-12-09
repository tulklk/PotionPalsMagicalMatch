using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Daily Magic Streak sprites (Assets/_PotionPals/Art/UI/DailyStreak/…), drawn with the same anti-aliased SDF pipeline and
    /// purple / gold palette as the other feature art: floating stone platform for the diorama, the day nodes (locked / today /
    /// completed / legendary), the rune for progress days, the track and its fill, a flame for the streak counter, the counter
    /// medallion, speech bubble + tooltip (9-slice) with tails, the "today" marker and soft light rays. Transparent PNGs, no text.
    /// The Wizard Cat, cauldron, books, potions, mushrooms and chests are the existing production art (referenced in place).
    /// </summary>
    public static partial class PotionPalsSettingsArt
    {
        public const string StreakRoot = PotionPalsPaths.Root + "/Art/UI/DailyStreak";
        static string DS(string name) => StreakRoot + "/" + name + ".png";

        public static readonly string StreakPlatform = DS("Streak_Platform"), StreakNodeLocked = DS("Streak_Node_Locked"),
                                      StreakNodeCurrent = DS("Streak_Node_Current"), StreakNodeCompleted = DS("Streak_Node_Completed"),
                                      StreakNodeLegendary = DS("Streak_Node_Legendary"), StreakRune = DS("Streak_Rune"),
                                      StreakTrack = DS("Streak_Track"), StreakTrackFill = DS("Streak_Track_Fill"), StreakFlame = DS("Streak_Flame"),
                                      StreakMedal = DS("Streak_Medal"), StreakSpeech = DS("Streak_Speech"), StreakSpeechTail = DS("Streak_Speech_Tail"),
                                      StreakTooltip = DS("Streak_Tooltip"), StreakTooltipTail = DS("Streak_Tooltip_Tail"), StreakToday = DS("Streak_Today"),
                                      StreakRays = DS("Streak_Rays");

        public static string[] StreakAll => new[] { StreakPlatform, StreakNodeLocked, StreakNodeCurrent, StreakNodeCompleted, StreakNodeLegendary, StreakRune,
                                                    StreakTrack, StreakTrackFill, StreakFlame, StreakMedal, StreakSpeech, StreakSpeechTail, StreakTooltip,
                                                    StreakTooltipTail, StreakToday, StreakRays };

        [MenuItem("Tools/Potion Pals/Daily Streak/Generate Daily Streak Art", priority = 150)]
        public static void GenerateStreakMenu() => Debug.Log("[PotionPals] " + string.Join("\n", GenerateStreak()));

        public static List<string> GenerateStreak()
        {
            var log = new List<string>();
            Write(StreakPlatform, PlatformArt(768, 360), 0, log);
            Write(StreakNodeLocked, NodeArt(H("#2F1C4F"), H("#47307A"), H("#6E52A3"), H("#3B2763"), 5f), 0, log);
            Write(StreakNodeCurrent, NodeArt(H("#D98F2B"), H("#FFE08A"), GoldLight, GoldEdge, 8f), 0, log);
            Write(StreakNodeCompleted, NodeArt(H("#2E9E6C"), H("#8BF0C2"), GoldLight, GoldDark, 7f), 0, log);
            Write(StreakNodeLegendary, NodeArt(H("#4A2484"), H("#8A4FD0"), GoldLight, GoldEdge, 10f), 0, log);
            Write(StreakRune, RuneArt(128), 0, log);
            Write(StreakTrack, TrackArt(512, 48, H("#1B0F30"), H("#2C1A4A"), H("#7D5CB8")), 0, log, new Vector4(24, 0, 24, 0));
            Write(StreakTrackFill, TrackArt(512, 48, H("#E0A23C"), H("#FFE28F"), GoldEdge), 0, log);
            Write(StreakFlame, FlameArt(128), 0, log);
            Write(StreakMedal, MedalArt(256), 0, log);
            Write(StreakSpeech, BubbleArt(256, 192, Cream, H("#FFFDF6"), GoldDark), 0, log, new Vector4(64, 64, 64, 64));
            Write(StreakSpeechTail, TailArt(96, Cream, GoldDark), 0, log);
            Write(StreakTooltip, BubbleArt(256, 192, H("#2A1749"), H("#3F2668"), GoldLight), 0, log, new Vector4(64, 64, 64, 64));
            Write(StreakTooltipTail, TailArt(96, H("#2A1749"), GoldLight), 0, log);
            Write(StreakToday, TodayArt(96), 0, log);
            Write(StreakRays, RaysArt(512), 0, log);
            AssetDatabase.SaveAssets();
            log.Add("Daily Streak art: " + StreakAll.Length + " sprites in " + StreakRoot);
            return log;
        }

        static float Ellipse(float x, float y, float cx, float cy, float rx, float ry)
        {
            float px = (x - cx) / rx, py = (y - cy) / ry;
            return (Mathf.Sqrt(px * px + py * py) - 1f) * Mathf.Min(rx, ry);
        }

        // ==================================================================== floating stone platform
        static Canvas PlatformArt(int w, int h)
        {
            var c = new Canvas(w, h);
            float cx = w / 2f, top = 268f;
            // rocky underside: a jagged cone narrowing to a crystal tip
            var under = new[]
            {
                V(cx - 352, top - 8), V(cx - 300, top - 70), V(cx - 236, top - 96), V(cx - 190, top - 150), V(cx - 120, top - 168),
                V(cx - 70, top - 218), V(cx - 18, top - 236), V(cx + 30, top - 214), V(cx + 92, top - 176), V(cx + 160, top - 150),
                V(cx + 214, top - 100), V(cx + 290, top - 80), V(cx + 352, top - 8),
            };
            Sdf rock = (x, y) => Poly(x, y, under);
            c.Fill(Shift(rock, 0, -6), A(Ink, 0.45f), 8f);
            c.Fill(rock, H("#22163A"));
            c.Fill(Grow(rock, -4), VGrad(H("#2E2148"), H("#5A4880"), top - 236, top));
            // facets
            foreach (var (a, b) in new[] { (V(cx - 190, top - 60), V(cx - 150, top - 140)), (V(cx - 40, top - 70), V(cx - 30, top - 200)), (V(cx + 110, top - 60), V(cx + 150, top - 140)) })
                c.Fill((x, y) => Mathf.Max(Capsule(x, y, a.x, a.y, b.x, b.y, 3), rock(x, y) + 6), A(H("#8D7AB8"), 0.35f), 1.5f);
            // hanging crystals
            foreach (var (x0, len, wid) in new[] { (cx - 150f, 70f, 20f), (cx + 132f, 60f, 18f) }) // none under the centre: the counter sits there
            {
                var cr = new[] { V(x0 - wid, top - 150 + 40), V(x0 + wid, top - 150 + 40), V(x0 + wid * 0.5f, top - 150 - len * 0.6f), V(x0, top - 150 - len), V(x0 - wid * 0.5f, top - 150 - len * 0.6f) };
                Sdf cs = (x, y) => Poly(x, y, cr);
                c.Fill(Grow(cs, 10), A(H("#C58BFF"), 0.35f), 10f);
                c.Fill(cs, H("#4B1F86"));
                c.Fill(Grow(cs, -3), VGrad(H("#8A4FD0"), H("#E4C2FF"), top - 150 - len, top - 110));
            }
            // top slab: side band + walkable surface + engraved gold rune ring
            Sdf slab = (x, y) => Ellipse(x, y, cx, top - 14, 360, 70);
            c.Fill(slab, H("#2A1E44"));
            c.Fill(Grow(slab, -3), H("#4A3A6E"));
            Sdf surface = (x, y) => Ellipse(x, y, cx, top, 352, 62);
            c.Fill(surface, H("#2A1E44"));
            c.Fill(Grow(surface, -3), VGrad(H("#6B5A92"), H("#A693CF"), top - 62, top + 62));
            c.Fill((x, y) => Mathf.Max(Ellipse(x, y, cx - 80, top + 18, 180, 26), Grow(surface, -10)(x, y)), A(Color.white, 0.14f), 6f);
            Sdf ring = (x, y) => Mathf.Abs(Ellipse(x, y, cx, top, 250, 40)) - 3.5f;
            c.Fill(Grow(ring, 6), A(GoldLight, 0.35f), 8f);
            c.Fill(ring, GoldLight);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                float rx = cx + Mathf.Cos(a) * 250, ry = top + Mathf.Sin(a) * 40;
                c.Fill((x, y) => Poly(x, y, new[] { V(rx, ry + 9), V(rx + 7, ry), V(rx, ry - 9), V(rx - 7, ry) }), GoldLight);
            }
            return c;
        }

        // ==================================================================== day nodes
        static Canvas NodeArt(Color fillBottom, Color fillTop, Color rim, Color rimDark, float rimWidth)
        {
            int s = 160;
            var c = new Canvas(s, s);
            float m = s / 2f, r = 64f;
            Sdf disc = (x, y) => Circle(x, y, m, m, r);
            c.Fill(Shift(disc, 0, -6), A(Ink, 0.5f), 6f);
            c.Fill(Grow(disc, 2), rimDark);
            c.Fill(disc, VGrad(rimDark, rim, m - r, m + r));
            Sdf face = Grow(disc, -rimWidth);
            c.Fill(face, H("#1A0E2B"));
            c.Fill(Grow(face, -2), VGrad(fillBottom, fillTop, m - r, m + r));
            c.Fill((x, y) => Mathf.Max(Circle(x, y, m - 16, m + 24, 30), Grow(face, -4)(x, y)), A(Color.white, 0.22f), 6f); // gloss
            return c;
        }

        static Canvas RuneArt(int s)
        {
            var c = new Canvas(s, s);
            float m = s / 2f;
            Sdf ring = (x, y) => Mathf.Abs(Circle(x, y, m, m, 40)) - 5f;
            var star = new[] { V(m, m + 34), V(m + 9, m + 9), V(m + 34, m), V(m + 9, m - 9), V(m, m - 34), V(m - 9, m - 9), V(m - 34, m), V(m - 9, m + 9) };
            Sdf glyph = (x, y) => Mathf.Min(ring(x, y), Poly(x, y, star));
            c.Fill(Grow(glyph, 7), A(Color.white, 0.35f), 8f);
            c.Fill(glyph, Color.white);
            return c;
        }

        static Canvas TrackArt(int w, int h, Color bottom, Color top, Color edge)
        {
            var c = new Canvas(w, h);
            Sdf bar = (x, y) => RBox(x, y, w / 2f, h / 2f, w / 2f - 4, h / 2f - 6, h / 2f - 6);
            c.Fill(bar, edge);
            c.Fill(Grow(bar, -3), VGrad(bottom, top, 6, h - 6));
            c.Fill((x, y) => Mathf.Max(RBox(x, y, w / 2f, h - 15, w / 2f - 18, 4, 4), Grow(bar, -4)(x, y)), A(Color.white, 0.25f), 2f);
            return c;
        }

        static Canvas FlameArt(int s)
        {
            var c = new Canvas(s, s);
            float m = s / 2f;
            Sdf outer = (x, y) => Mathf.Min(Circle(x, y, m, 46, 34), Poly(x, y, new[] { V(m - 33, 52), V(m - 12, 92), V(m - 4, 120), V(m + 14, 96), V(m + 30, 76), V(m + 33, 52) }) - 4f);
            Sdf inner = (x, y) => Mathf.Min(Circle(x, y, m, 40, 18), Poly(x, y, new[] { V(m - 17, 44), V(m - 4, 74), V(m + 4, 88), V(m + 12, 66), V(m + 18, 44) }) - 2f);
            c.Fill(Grow(outer, 6), A(H("#FFB347"), 0.35f), 8f);
            c.Fill(outer, H("#8A2E12"));
            c.Fill(Grow(outer, -3), VGrad(H("#E2531F"), H("#FFB347"), 12, 120));
            c.Fill(inner, VGrad(H("#FFD36B"), H("#FFF6C8"), 22, 90));
            return c;
        }

        static Canvas MedalArt(int s)
        {
            var c = new Canvas(s, s);
            float m = s / 2f, r = 116f;
            Sdf disc = (x, y) => Circle(x, y, m, m, r);
            c.Fill(Shift(disc, 0, -8), A(Ink, 0.5f), 8f);
            c.Fill(disc, GoldEdge);
            c.Fill(Grow(disc, -4), VGrad(GoldDark, GoldLight, m - r, m + r));
            Sdf face = Grow(disc, -16);
            c.Fill(face, H("#3A1E5F"));
            c.Fill(Grow(face, -3), VGrad(H("#4A2484"), H("#8A4FD0"), m - r, m + r));
            c.Fill((x, y) => Mathf.Max(Circle(x, y, m - 30, m + 40, 50), Grow(face, -6)(x, y)), A(Color.white, 0.16f), 10f);
            return c;
        }

        // ==================================================================== bubbles
        static Canvas BubbleArt(int w, int h, Color fill, Color light, Color edge)
        {
            var c = new Canvas(w, h);
            Sdf box = (x, y) => RBox(x, y, w / 2f, h / 2f, w / 2f - 10, h / 2f - 10, 52);
            c.Fill(Shift(box, 0, -5), A(Ink, 0.35f), 6f);
            c.Fill(box, edge);
            c.Fill(Grow(box, -5), VGrad(fill, light, 10, h - 10));
            return c;
        }

        static Canvas TailArt(int s, Color fill, Color edge)
        {
            var c = new Canvas(s, s);
            float m = s / 2f;
            Sdf tri = (x, y) => Poly(x, y, new[] { V(m - 30, s - 4), V(m + 30, s - 4), V(m, 12) });
            c.Fill(tri, edge);
            c.Fill((x, y) => Poly(x, y, new[] { V(m - 22, s + 2), V(m + 22, s + 2), V(m, 22) }), fill);
            return c;
        }

        static Canvas TodayArt(int s)
        {
            var c = new Canvas(s, s);
            float m = s / 2f;
            Sdf arrow = (x, y) => Poly(x, y, new[] { V(m - 28, 70), V(m + 28, 70), V(m, 26) }) - 6f;
            c.Fill(Grow(arrow, 6), A(GoldLight, 0.45f), 8f);
            c.Fill(arrow, GoldEdge);
            c.Fill(Grow(arrow, -3), VGrad(GoldDark, GoldLight, 26, 76));
            return c;
        }

        static Canvas RaysArt(int s)
        {
            var c = new Canvas(s, s);
            float m = s / 2f;
            const int n = 12;
            Paint fade = (x, y) => A(Color.white, Mathf.Clamp01(1f - Mathf.Sqrt((x - m) * (x - m) + (y - m) * (y - m)) / (m - 6)) * 0.85f);
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n, da = Mathf.PI / n * 0.45f;
                var tri = new[] { V(m, m), V(m + Mathf.Cos(a - da) * m, m + Mathf.Sin(a - da) * m), V(m + Mathf.Cos(a + da) * m, m + Mathf.Sin(a + da) * m) };
                c.Fill((x, y) => Poly(x, y, tri), fade, 6f);
            }
            return c;
        }
    }
}
